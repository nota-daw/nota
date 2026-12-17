// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The Assistant's port to Nota's tools (specs/124 US3, contracts/tools.md). A turn gets the
// tools picked for its request (R4) and runs the model's calls through them: arguments checked
// against the schema, refusals in Ask mode and while recording, the user asked before a
// destructive call (FR-016), all of the turn's edits one Undo step (R6). Nota.Mcp implements
// it over the same tool classes the MCP server publishes; nothing here knows them.

namespace Nota.Application.Assistant.Model;

public interface IAssistantTools
{
    /// <summary>The tools for one request. <paramref name="previousRequest"/> is the user's
    /// message before it (a follow-up's words are often there).</summary>
    IToolTurn Begin(string request, string? previousRequest, ChatMode mode);

    /// <summary>Whether a request reads like one for a change in the project — its best tool
    /// changes something (a model that can't call tools says it can't act then, US3 #5).</summary>
    bool WantsChange(string request);

    /// <summary>One line about what the user has open in an editor (a script, a custom device),
    /// added to the request's instructions so "fix this" has a target (specs/127 FR-005a).</summary>
    string? Focus => null;
}

/// <summary>One request's tools. Disposing it closes the request's Undo step.</summary>
public interface IToolTurn : IAsyncDisposable
{
    /// <summary>The tools offered to the model now; <c>find_tools</c> adds to them.</summary>
    IReadOnlyList<ToolSchema> Offered { get; }

    /// <summary>What a tool does to the project; an unknown one counts as Destroy.</summary>
    Safety SafetyOf(string tool);

    /// <summary>Runs one call and returns its step (its result whole: the caller clips it to
    /// store it) — a refusal or a failure is a step with an
    /// <see cref="ToolStep.Error"/>, never an exception (except cancellation).
    /// <paramref name="confirm"/> asks the user about a destructive call: the step and a
    /// plain-words line saying what it will do.</summary>
    Task<ToolStep> RunAsync(WireToolCall call, Func<ToolStep, string, Task<ConfirmationAnswer>> confirm, CancellationToken ct);
}
