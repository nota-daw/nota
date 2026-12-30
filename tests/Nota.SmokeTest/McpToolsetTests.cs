// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;
using Nota.Application.Assistant;
using Nota.Application.Tools;
using Nota.Mcp;

namespace Nota.SmokeTest;

internal static class McpToolsetTests
{
    private sealed class Source : IUserToolSource
    {
        public IReadOnlyList<UserToolInfo> Tools { get; private set; } = [];
        public event Action? Changed;
        public void Add()
        {
            Tools = [new(Guid.NewGuid(), "user_test", "Test", "Test", """{"type":"object"}""", Safety.Read)];
            Changed?.Invoke();
        }
        public Task<string> InvokeAsync(string name, JsonElement arguments, CancellationToken ct) =>
            Task.FromResult("true");
    }

    // The full tool list as clients receive it: 175,142 bytes after specs/143 part A, plus 2 % (research R9),
    // and 1,276 for generate_audio (specs/152).
    // Raise it only on purpose: every byte is context each client pays for on every connect.
    internal const int ToolListBudgetBytes = 179_921;

    public static IEnumerable<(bool, string)> Run()
    {
        static bool Invalid(params string[] args)
        {
            try { McpToolsets.FromArguments(args); }
            catch (ArgumentException) { return true; }
            return false;
        }
        yield return (McpToolsets.FromArguments(["--safe-graphics"]) == null &&
            McpToolsets.FromArguments(["--mcp-toolsets=all"]) == null &&
            Invalid("--mcp-toolsets") && Invalid("--mcp-toolsets=") && Invalid("--mcp-toolsets=mixer,") &&
            Invalid("--mcp-toolsets=mixre") && Invalid("--mcp-toolsets=core", "--mcp-toolsets=plugins"),
            "MCP toolsets: preserve default discovery and reject invalid selections");

        const string complete = "core,project,arrangement,session,mixer,devices,instruments,library,plugins,skills," +
            "controllers,export,ai,settings,scripting";
        foreach (string selection in new[] { "core", "Mixer,plugins,mixer", complete })
        {
            var result = Check(selection, selection == complete).GetAwaiter().GetResult();
            yield return result;
        }
    }

    private static async Task<(bool, string)> Check(string selection, bool complete)
    {
        using var engine = new Nota.Engine.Engine();
        await using var server = new NotaMcpServer();
        var user = new Source();
        await server.StartAsync(AssistantToolTests.FreePort(), services =>
        {
            AssistantToolTests.AddCapabilities(services, engine);
            services.AddSingleton<IEngineDispatch>(new SyncDispatch());
            services.AddSingleton<IArrangementRefresh>(new NoRefresh());
        }, user, ["--mcp-toolsets=" + selection]);
        await using var client = await McpClient.CreateAsync(new HttpClientTransport(
            new HttpClientTransportOptions { Endpoint = new Uri(server.Url!) }));
        var listed = new Dictionary<string, Tool>();
        int bytes = 0;
        string? cursor = null;
        do
        {
            var page = await client.ListToolsAsync(new ListToolsRequestParams { Cursor = cursor });
            bytes += JsonSerializer.SerializeToUtf8Bytes(page, McpJsonUtilities.DefaultOptions).Length;
            foreach (var tool in page.Tools) listed.Add(tool.Name, tool);
            cursor = page.NextCursor;
        } while (cursor != null);

        bool mix = selection != "core";
        bool ok = listed["get_overview"].Annotations?.ReadOnlyHint == true &&
            listed.ContainsKey("set_track_volume") == mix && listed.ContainsKey("set_master_pan") == mix &&
            listed.ContainsKey("get_track_meter") == mix && listed.ContainsKey("set_send") == mix &&
            listed.ContainsKey("describe_device") == mix &&
            (await client.CallToolAsync("get_overview")).IsError != true;
        if (complete)
            ok &= listed.Keys.ToHashSet().SetEquals(ToolSafety.Methods().Select(t => t.Name)) && bytes <= ToolListBudgetBytes;
        else
        {
            ok &= !listed.ContainsKey("list_device_kinds") && !listed.ContainsKey("remove_track");
            try { ok &= (await client.CallToolAsync("list_device_kinds")).IsError == true; }
            catch (McpProtocolException) { /* The SDK rejects unregistered calls. */ }
        }
        user.Add();
        ok &= (await client.ListToolsAsync()).Any(t => t.Name == "user_test") == complete;
        return (ok, $"MCP toolsets: {(complete ? "all groups" : selection)} listed {listed.Count} tools, {bytes} UTF-8 bytes");
    }

    // #625: a tool's refusal reaches the client as the message it states, not as the SDK's
    // "An error occurred invoking '<tool>'." Each tool below refuses for a reason it knows; what
    // it says is what the result carries.
    internal static async IAsyncEnumerable<(bool, string)> FailureReasons()
    {
        using var engine = new Nota.Engine.Engine();
        await using var server = new NotaMcpServer();
        await server.StartAsync(AssistantToolTests.FreePort(), services =>
        {
            AssistantToolTests.AddCapabilities(services, engine);
            services.AddSingleton<IEngineDispatch>(new SyncDispatch());
            services.AddSingleton<IArrangementRefresh>(new NoRefresh());
            // No project bundle: the version tools refuse a save and a switch, as #625 describes.
            services.AddSingleton<IProjectVersionsAccess>(new FakeProjectVersions(null, new Nota.Infrastructure.ProjectHistory("test")));
            services.AddSingleton<Nota.Application.IProjectHistory>(new Nota.Infrastructure.ProjectHistory("test"));
        });
        await using var client = await McpClient.CreateAsync(new HttpClientTransport(
            new HttpClientTransportOptions { Endpoint = new Uri(server.Url!) }));

        yield return await Refusal(client, "save_version", new Dictionary<string, object?>(),
            "The project has never been saved — ask the user to save it in Nota first.");
        yield return await Refusal(client, "switch_version",
            new Dictionary<string, object?> { ["versionId"] = "no-such-version" },
            "The project has no saved versions yet.");
        yield return await Refusal(client, "set_track_instrument",
            new Dictionary<string, object?> { ["trackId"] = 1, ["kind"] = 3 },
            "isn't an instrument track");

        // A tool that refuses for a reason it only knows at the call, not for a bad argument.
        yield return await Refusal(client, "move_section",
            new Dictionary<string, object?> { ["index"] = 0, ["toBoundary"] = 1 },
            "is already at boundary 1.");
    }

    private static async Task<(bool, string)> Refusal(
        McpClient client, string tool, Dictionary<string, object?> arguments, string expected)
    {
        var result = await client.CallToolAsync(tool, arguments);
        string text = string.Join(" ", result.Content.OfType<TextContentBlock>().Select(c => c.Text));
        return (result.IsError == true && text.Contains(expected),
            $"MCP errors: {tool} reports its own reason ({text})");
    }
}
