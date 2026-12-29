// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The tools for the Assistant (specs/124 R3): the catalogue over the same service registrations as
// the MCP server (ToolHost) — no port, no server needed. Built on the first request that offers
// tools, off the UI thread (reflecting ~400 tools takes a moment); calls are marshalled to the UI
// thread by the same dispatch the MCP server uses.

using Nota.Application.Assistant;
using Nota.Application.Assistant.Model;
using Nota.Engine;

namespace Nota.Mcp.Assistant;

/// <param name="catalog">Shared with scripts; carries the user tools (specs/127).</param>
/// <param name="pinnedTools">The tools offered with every request while an editor is open.</param>
/// <param name="focus">One line about what the user has open in an editor, or null.</param>
public sealed class AssistantTools(
    Func<ToolCatalog> catalog, TrackCollection tracks, EditHistory history, Recorder recorder,
    IEngineDispatch dispatch, IArrangementRefresh refresh,
    Func<IReadOnlyList<string>?> pinnedTools, Func<string?> focus) : IAssistantTools
{
    private readonly Lazy<ToolExecutor> _executor = new(() =>
        new ToolExecutor(new ToolSelector(catalog()), tracks, history, dispatch, refresh, () => recorder.IsRecording));

    public IToolTurn Begin(string request, string? previousRequest, ChatMode mode) =>
        _executor.Value.Begin(request, previousRequest, mode, pinnedTools());

    public string? Focus => focus();

    public IReadOnlyList<SkillNote> SkillsFor(string request) => _executor.Value.SkillsFor(request);

    public bool WantsChange(string request) => _executor.Value.WantsChange(request);
}
