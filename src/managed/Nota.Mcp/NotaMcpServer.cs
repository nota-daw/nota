// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Hosts the MCP tools over a loopback HTTP (Streamable HTTP / SSE) transport inside the running
// Nota process, so an MCP client (Claude Desktop / Claude Code) drives the live session. Bound to
// 127.0.0.1 only. The engine + UI-thread dispatch + refresh hook are handed in from Nota.App and
// shared into the Kestrel DI so the tool classes get them by constructor injection.

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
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
        // Each tool's [ToolSafety] as the protocol's hints (specs/124 contracts/tools.md).
        builder.Services.PostConfigure<McpServerOptions>(o =>
        {
            PublishSafety(o.ToolCollection);
            o.ToolCollection ??= [];
            // An experimental feature that is off keeps its tools back (specs/127 FR-040).
            var enabled = toolsets?.EnabledNames();
            var heldBack = ToolSafety.HeldBack();
            foreach (var tool in o.ToolCollection.Where(t => heldBack.Contains(t.ProtocolTool.Name) ||
                (enabled != null && !enabled.Contains(t.ProtocolTool.Name))).ToList())
                o.ToolCollection.Remove(tool);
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
