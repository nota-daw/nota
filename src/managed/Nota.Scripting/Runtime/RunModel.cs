// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// What a run is asked to do. What it reports is in Nota.Application (RunOutput.cs).

using System.Text.Json;

namespace Nota.Scripting.Runtime;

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

/// <summary>An error a script can catch: a tool refused, failed or was called wrongly.</summary>
public sealed class NotaToolException(string tool, string message) : Exception(message)
{
    public string Tool { get; } = tool;
}
