// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The tool host (specs/128, package 064): the server follows the settings until the app shuts it
// down, and the Assistant and scripts share one catalogue that carries the user tools.

using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Nota.Application;
using Nota.Application.Assistant;
using Nota.Application.Tools;
using Nota.Mcp;

namespace Nota.SmokeTest;

internal static class ToolHostTests
{
    public static IEnumerable<(bool, string)> Run()
    {
        using var engine = new Nota.Engine.Engine();
        var settings = new AssistantChatTests.MemorySettings();
        var log = new Log();
        int registered = 0;
        var host = new ToolHost(settings, log, services =>
        {
            registered++;
            AssistantToolTests.AddCapabilities(services, engine);
            services.AddSingleton<IEngineDispatch>(new SyncDispatch());
            services.AddSingleton<IArrangementRefresh>(new NoRefresh());
        });
        IToolServer server = host;
        void Apply() => server.ApplyAsync().GetAwaiter().GetResult();

        settings.Current.McpEnabled = false;
        Apply();
        yield return (!server.Running && server.Url is null && registered == 0, "tool host: off in the settings, nothing is built or started");

        // A port someone else has: the reason is logged and the next try works.
        using (var taken = new TcpListener(IPAddress.Loopback, 0))
        {
            taken.Start();
            settings.Current.McpEnabled = true;
            settings.Current.McpPort = ((IPEndPoint)taken.LocalEndpoint).Port;
            Apply();
            yield return (!server.Running && log.Errors == 1, $"tool host: a taken port is logged, not thrown ({log.Errors} logged)");
        }
        settings.Current.McpPort = AssistantToolTests.FreePort();
        Apply();
        yield return (server.Running && server.Url == $"http://127.0.0.1:{settings.Current.McpPort}", $"tool host: on in the settings, it listens ({server.Url})");
        settings.Current.McpEnabled = false;
        Apply();
        yield return (!server.Running && server.Url is null, "tool host: switched off, it stops");

        int before = registered;
        var catalog = host.Catalog;
        yield return (ReferenceEquals(catalog, host.Catalog) && registered == before + 1, "tool host: one catalogue for the Assistant and scripts");
        host.UserTools = new OneTool();
        yield return (catalog.Find("user_one") is not null, "tool host: user tools set later reach the catalogue already built");

        settings.Current.McpEnabled = true;
        Apply();
        server.ShutdownAsync().GetAwaiter().GetResult();
        bool stopped = !server.Running;
        Apply();
        yield return (stopped && !server.Running, "tool host: after the shutdown it stays stopped");
    }

    private sealed class OneTool : IUserToolSource
    {
        public IReadOnlyList<UserToolInfo> Tools { get; } =
            [new(Guid.NewGuid(), "user_one", "One", "One", """{"type":"object"}""", Safety.Read)];
        public event Action? Changed { add { } remove { } }
        public Task<string> InvokeAsync(string name, JsonElement arguments, CancellationToken ct) => Task.FromResult("true");
    }

    private sealed class Log : ILogSink
    {
        public int Errors { get; private set; }
        public void Write(LogLevel level, string message) { if (level == LogLevel.Error) Errors++; }
        public IReadOnlyList<string> Recent() => [];
        public string Snapshot() => "";
    }
}
