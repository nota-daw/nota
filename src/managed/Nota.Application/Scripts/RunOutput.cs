// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// What a script's run reports: console lines, the result, an error with its line, the time it
// took and whether it left an undo step.

namespace Nota.Application.Scripts;

public enum ConsoleKind { Log, Warn, Error, Summary }

public sealed record ConsoleLine(DateTimeOffset At, ConsoleKind Kind, string Text, int? Line = null);

public sealed record RunResult(bool Ok, string? ResultJson, string? Error, int? ErrorLine, TimeSpan Elapsed, bool LeftUndoStep, bool Reverted)
{
    public string? Limit { get; init; }
}
