// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The app's tools for the Assistant (specs/124 R3): Nota.Mcp's catalog over the same service
// registrations as the MCP server (McpService.RegisterToolServices) — no port, no server needed.
// Built on the first request that offers tools, off the UI thread (reflecting ~400 tools takes a
// moment); calls are marshalled to the UI thread by the same dispatch the MCP server uses.

using System;
using System.Collections.Generic;
using Nota.Application.Assistant;
using Nota.Application.Assistant.Model;
using Nota.Mcp;
using Nota.Mcp.Assistant;

namespace Nota.App;

internal sealed class AssistantTools(
    McpService mcp, Nota.Engine.TrackCollection tracks, Nota.Engine.EditHistory history, Nota.Engine.Recorder recorder,
    IEngineDispatch dispatch, IArrangementRefresh refresh) : IAssistantTools
{
    private readonly Lazy<ToolExecutor> _executor = new(() =>
    {
        var catalog = mcp.Catalog;   // shared with scripts; carries the user tools (specs/127)
        return new ToolExecutor(new ToolSelector(catalog), tracks, history, dispatch, refresh, () => recorder.IsRecording);
    });

    public IToolTurn Begin(string request, string? previousRequest, ChatMode mode) =>
        _executor.Value.Begin(request, previousRequest, mode, AssistantFocus.PinnedTools);

    public string? Focus => AssistantFocus.Describe();

    public IReadOnlyList<SkillNote> SkillsFor(string request) => ((IAssistantTools)_executor.Value).SkillsFor(request);

    public bool WantsChange(string request) => _executor.Value.WantsChange(request);
}
