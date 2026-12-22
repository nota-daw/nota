// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Hosts the MCP tools over a loopback HTTP (Streamable HTTP / SSE) transport inside the running
// Nota process, so an MCP client (Claude Desktop / Claude Code) drives the live session. Bound to
// 127.0.0.1 only. The engine + UI-thread dispatch + refresh hook are handed in from Nota.App and
// shared into the Kestrel DI so the tool classes get them by constructor injection.
//
// Every tool call also goes through ToolCallErrors (below): a refusal the tool states itself
// reaches the client as its own message, not as "An error occurred invoking '<tool>'."

using System.Reflection;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Nota.Mcp;

public sealed class NotaMcpServer : IAsyncDisposable
{
    private WebApplication? _app;
    private IUserToolSource? _userTools;
    private McpServerPrimitiveCollection<McpServerTool>? _collection;

    public bool Running => _app is not null;
    public string? Url { get; private set; }

    /// <summary>Starts the loopback HTTP MCP server on <paramref name="port"/>. Idempotent.
    /// <paramref name="registerToolServices"/> supplies the live capabilities, dispatcher
    /// and app services used by the tools.</summary>
    public Task StartAsync(int port, Action<IServiceCollection> registerToolServices, IUserToolSource? userTools = null)
        => StartAsync(port, registerToolServices, userTools, Environment.GetCommandLineArgs());

    internal async Task StartAsync(int port, Action<IServiceCollection> registerToolServices,
        IUserToolSource? userTools, IEnumerable<string> arguments)
    {
        if (_app is not null) return;
        var toolsets = McpToolsets.FromArguments(arguments);

        // Content root = the app's own folder, not the process's current directory (#966).
        // ASP.NET watches the content root recursively for appsettings.json; launched from a
        // desktop menu the current directory is $HOME, and on Linux that put an inotify watch
        // on every folder in it — 25–40 s on the UI thread before the window showed.
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ContentRootPath = AppContext.BaseDirectory,
        });
        builder.Logging.ClearProviders();                    // don't spam the app's console
        builder.WebHost.ConfigureKestrel(k => k.ListenLocalhost(port));   // loopback only

        registerToolServices(builder.Services);

        builder.Services
            .AddMcpServer(o => { o.ServerInfo = new() { Name = "Nota", Version = "1" }; })
            .WithHttpTransport()
            .WithResourcesFromAssembly()
            .WithToolsFromAssembly();                        // discovers [McpServerToolType] in this assembly

        // Each tool's [ToolSafety] as the protocol's hints (specs/124 contracts/tools.md), and a
        // tool's own failure message in place of the SDK's generic one (#625).
        builder.Services.PostConfigure<McpServerOptions>(o =>
        {
            PublishSafety(o.ToolCollection);
            o.ToolCollection ??= [];
            ToolCallErrors.Wrap(o.ToolCollection);
            // An experimental feature that is off keeps its tools back (specs/127 FR-040).
            var enabled = toolsets?.EnabledNames();
            var heldBack = ToolSafety.HeldBack();
            foreach (var tool in o.ToolCollection.Where(t => heldBack.Contains(t.ProtocolTool.Name) ||
                (enabled != null && !enabled.Contains(t.ProtocolTool.Name))).ToList())
                o.ToolCollection.Remove(tool);
            if (enabled is null || enabled.Contains("search_skills")) o.ServerInstructions = Instructions;
            _collection = o.ToolCollection;
            SyncUserTools();
        });
        _userTools = toolsets?.IncludesUserTools == false || !ToolSafety.Offered(typeof(Tools.ScriptTools))
            ? null : userTools;
        if (_userTools is not null) _userTools.Changed += SyncUserTools;

        var app = builder.Build();
        app.MapMcp();                                        // Streamable HTTP endpoint at "/"

        await app.StartAsync();
        _app = app;
        Url = $"http://127.0.0.1:{port}";
    }

    /// <summary>What an MCP client is told about working in Nota, besides the tools' own descriptions.</summary>
    public const string Instructions =
        "Nota is a DAW; these tools read and change the open project. Look before acting: get_overview lists tracks, devices and clips with their ids. "
        + "Nota has skills: notes on how to make each genre, how to mix and master, and how to set each device. Before writing music in a style, "
        + "mixing, or setting a device, call search_skills with English words, read the match with get_skill, and work from it. "
        + "A skill with origin \"registry\" is not in Nota yet: install_downloads asks the musician and gets it.";

    /// <summary>readOnlyHint = Read, destructiveHint = Destroy, for every tool with a declared safety.</summary>
    public static void PublishSafety(IEnumerable<McpServerTool>? tools)
    {
        foreach (var tool in tools ?? [])
        {
            if (!ToolSafety.ByName.TryGetValue(tool.ProtocolTool.Name, out var safety)) continue;
            var a = tool.ProtocolTool.Annotations ??= new ModelContextProtocol.Protocol.ToolAnnotations();
            a.ReadOnlyHint = safety == Safety.Read;
            a.DestructiveHint = safety == Safety.Destroy;
        }
    }

    /// <summary>The user tools in the collection follow the source (specs/127 R7): removing and
    /// adding raises the collection's Changed, which the SDK sends as tools/list_changed.</summary>
    private void SyncUserTools()
    {
        if (_collection is not { } c) return;
        var want = _userTools?.Tools ?? [];
        lock (c)
        {
            foreach (var old in c.OfType<UserMcpTool>().ToList())
                if (!want.Contains(old.Info)) c.Remove(old);
            var have = c.OfType<UserMcpTool>().Select(t => t.Info).ToHashSet();
            foreach (var info in want)
                if (!have.Contains(info) && !c.TryGetPrimitive(info.Name, out _)) c.Add(new UserMcpTool(_userTools!, info));
        }
    }

    public async Task StopAsync()
    {
        if (_userTools is not null) _userTools.Changed -= SyncUserTools;
        _userTools = null;
        _collection = null;
        if (_app is { } a)
        {
            _app = null; Url = null;
            await a.StopAsync();
            await a.DisposeAsync();
        }
    }

    public async ValueTask DisposeAsync() => await StopAsync();
}

/// <summary>A tool's own failure text, kept for the client (#625).
/// The ModelContextProtocol SDK turns every exception a tool throws into "An error occurred
/// invoking '&lt;tool&gt;'.", except an <see cref="McpException"/>, whose message passes through — so
/// the reason the tool classes state ("The project has never been saved — ask the user to save it
/// in Nota first.") never reached the caller. The wrapper below restores it: a failure with no
/// message of its own keeps the SDK's text, and the user tools, which already answer with what
/// their console printed, are left alone.</summary>
internal static class ToolCallErrors
{
    /// <summary>Publishes the tools of <paramref name="collection"/> with their failures carried
    /// through. Tools that already do it (a user tool, which reports its console's message) are
    /// left alone.</summary>
    internal static void Wrap(McpServerPrimitiveCollection<McpServerTool> collection)
    {
        foreach (var tool in collection.ToArray())
            if (tool is not (DescribingToolCallErrors or UserMcpTool))
            {
                collection.Remove(tool);
                collection.Add(new DescribingToolCallErrors(tool));
            }
    }

    private sealed class DescribingToolCallErrors(McpServerTool inner) : McpServerTool
    {
        public override Tool ProtocolTool => inner.ProtocolTool;
        public override IReadOnlyList<object> Metadata => inner.Metadata;

        public override async ValueTask<CallToolResult> InvokeAsync(
            RequestContext<CallToolRequestParams> request, CancellationToken cancellationToken = default)
        {
            try { return await inner.InvokeAsync(request, cancellationToken); }
            catch (McpException) { throw; }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
            catch (Exception e)
            {
                var message = Unwrap(e).Message?.Trim();
                if (string.IsNullOrEmpty(message)) throw;      // nothing to say: the SDK's own text
                throw new McpException(message, e);
            }
        }
    }

    /// <summary>The exception that carries the reason: a reflection wrapper is stepped through, and
    /// an aggregate (a call fanned out over the UI thread) takes its first exception with one.</summary>
    private static Exception Unwrap(Exception e) => e switch
    {
        TargetInvocationException { InnerException: { } inner } => Unwrap(inner),
        AggregateException { InnerExceptions: [var first, ..] } => Unwrap(first),
        _ => e,
    };
}
