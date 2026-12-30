// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The MCP server as the window and Preferences see it. Nota.Mcp implements it (ToolHost).

namespace Nota.Application.Tools;

public interface IToolServer
{
    bool Running { get; }
    /// <summary>The loopback address while the server runs.</summary>
    string? Url { get; }
    /// <summary>Starts or stops the server to match the settings. A failure goes to the log.</summary>
    Task ApplyAsync();
    /// <summary>Stops the server for good: a later <see cref="ApplyAsync"/> does nothing.</summary>
    Task ShutdownAsync();
}
