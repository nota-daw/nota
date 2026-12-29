// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The tools users make (specs/127 research R7). Nota.Scripting implements it; the MCP server and
// the Assistant's catalogue list these beside the built-in [McpServerTool]s and call them through
// it. Only allowed, enabled tools are in Tools — a draft or an untrusted tool is never here.

using System.Text.Json;
using Nota.Application.Assistant;

namespace Nota.Application.Tools;

/// <summary>One user tool as MCP lists it: user_&lt;slug&gt;, its description (ending
/// "(User tool)"), input schema and declared safety.</summary>
public sealed record UserToolInfo(Guid Id, string Name, string Title, string Description, string SchemaJson, Safety Safety);

public interface IUserToolSource
{
    IReadOnlyList<UserToolInfo> Tools { get; }

    /// <summary>Run the tool with these arguments (an object). The result is the run's return
    /// value as JSON text; a failed run throws with the console error and leaves nothing changed.</summary>
    Task<string> InvokeAsync(string name, JsonElement arguments, CancellationToken ct);

    /// <summary>A tool was added, removed, renamed, disabled or its allowed version changed.</summary>
    event Action? Changed;
}

/// <summary>Where the authoring operations (ScriptTools) put AI drafts (FR-011a). Nothing here
/// can allow a draft, delete an item or touch trust.</summary>
public interface IScriptDrafts
{
    IReadOnlyList<UserToolSummary> List();
    UserToolSource? Read(Guid id);
    /// <summary>Create or replace the draft of item <paramref name="id"/> (a new item when null).
    /// Throws with line and column when the source does not parse or its declaration is invalid.</summary>
    Guid Draft(Guid? id, string source, string by, string request);
    /// <summary>The same for a tool patch (a "nota.patch" document of kind "tool").</summary>
    Guid DraftPatch(Guid? id, string patch, string by, string request) => throw new NotSupportedException("Tool patches are not available");
    /// <summary>The item open in the app's editor that the user is working on, if any
    /// (specs/127 FR-005a): <c>read_user_tool</c> without an id reads it.</summary>
    Guid? Focused => null;
}

public sealed record UserToolSummary(Guid Id, string Name, string? Slug, string Kind, string? Can, bool Enabled, string Trust, bool HasDraft);

public sealed record UserToolSource(Guid Id, string Name, string Source, string? DraftSource, string? DraftRequest, string? DeclarationJson);
