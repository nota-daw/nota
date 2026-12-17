// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// What a run is asked to do and what it reports: console lines, the result, an error with its
// line, the time it took and whether it left an undo step.

using System.Text.Json;

namespace Nota.Scripting.Runtime;

public enum ConsoleKind { Log, Warn, Error, Summary }

public sealed record ConsoleLine(DateTimeOffset At, ConsoleKind Kind, string Text, int? Line = null);

/// <summary>Who started a run: what it may do and how it asks before destroying.</summary>
public sealed record RunRequest(
    string Source,
    string Label,
    Safety Ceiling = Safety.Destroy,
    JsonElement? Arguments = null,
    ScriptLimits? Limits = null,
    Func<string, Task<bool>>? ConfirmDestroy = null,
    Action<ConsoleLine>? Console = null,
    bool Undoable = true);

public sealed record RunResult(bool Ok, string? ResultJson, string? Error, int? ErrorLine, TimeSpan Elapsed, bool LeftUndoStep, bool Reverted)
{
    public string? Limit { get; init; }
}

/// <summary>An error a script can catch: a tool refused, failed or was called wrongly.</summary>
public sealed class NotaToolException(string tool, string message) : Exception(message)
{
    public string Tool { get; } = tool;
}
