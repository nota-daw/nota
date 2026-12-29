// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Owns what runs the tools: the loopback MCP server, matched to the settings, and the in-process
// catalogue the Assistant and scripts share. Both are built from the same registrations
// (specs/124 R3), which the app supplies.

using Microsoft.Extensions.DependencyInjection;
using Nota.Application;
using Nota.Mcp.Assistant;

namespace Nota.Mcp;

/// <param name="registerToolServices">Everything the tool classes are built from.</param>
public sealed class ToolHost(ISettingsService settings, ILogSink log, Action<IServiceCollection> registerToolServices) : IToolServer
{
    private readonly NotaMcpServer _server = new();
    private readonly SemaphoreSlim _serverChanges = new(1, 1);
    private bool _shuttingDown;
    private readonly object _catalogGate = new();
    private ToolCatalog? _catalog;
    private IUserToolSource? _userTools;

    /// <summary>The user tools (specs/127): published by the server and offered by the Assistant.
    /// Set once at startup, before the server starts.</summary>
    public IUserToolSource? UserTools
    {
        get => _userTools;
        set
        {
            _userTools = value;
            lock (_catalogGate)
                if (_catalog is not null) _catalog.UserTools = value;
        }
    }

    /// <summary>The built-in operations, shared by the Assistant and scripts. Built on first use
    /// (reflecting ~400 tools takes a moment).</summary>
    public ToolCatalog Catalog
    {
        get
        {
            lock (_catalogGate)
            {
                if (_catalog is not null) return _catalog;
                var services = new ServiceCollection();
                registerToolServices(services);
                var catalog = ToolCatalog.Build(services.BuildServiceProvider());
                catalog.UserTools = _userTools;
                return _catalog = catalog;
            }
        }
    }

    public bool Running => _server.Running;
    public string? Url => _server.Url;

    /// <summary>Reconcile the server with <see cref="Settings.McpEnabled"/> / <see cref="Settings.McpPort"/>.</summary>
    public async Task ApplyAsync()
    {
        await _serverChanges.WaitAsync();
        try
        {
            if (_shuttingDown) return;
            var s = settings.Current;
            if (s.McpEnabled && !_server.Running)
            {
                await _server.StartAsync(s.McpPort, registerToolServices, _userTools);
                log.Info($"MCP server listening on {_server.Url} (loopback)");
            }
            else if (!s.McpEnabled && _server.Running)
            {
                await _server.StopAsync();
                log.Info("MCP server stopped");
            }
        }
        catch (Exception e)
        {
            log.Error($"MCP server: {e.Message}");
        }
        finally { _serverChanges.Release(); }
    }

    public async Task ShutdownAsync()
    {
        await _serverChanges.WaitAsync();
        try
        {
            _shuttingDown = true;
            await _server.StopAsync();
        }
        catch (Exception e) { log.Error("Couldn't shut down the MCP server", e); }
        finally { _serverChanges.Release(); }
    }
}
