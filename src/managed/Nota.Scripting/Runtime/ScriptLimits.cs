// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// How far one run may go (specs/127 research R6, FR-006). Time counts only the script's own
// work: time spent inside a catalogue operation (waiting for the UI thread) is not charged.

namespace Nota.Scripting.Runtime;

public sealed record ScriptLimits(TimeSpan Time, int Statements, long MemoryBytes, int Recursion)
{
    /// <summary>A run from the panel, a palette, key or MIDI trigger, MCP or the Assistant.</summary>
    public static readonly ScriptLimits OneShot = new(TimeSpan.FromSeconds(2), 10_000_000, 64L << 20, 256);

    /// <summary>One listener handler (step 2).</summary>
    public static readonly ScriptLimits Listener = new(TimeSpan.FromMilliseconds(50), 500_000, 16L << 20, 256);

    /// <summary>User tools calling user tools: at most this deep (FR-011).</summary>
    public const int MaxToolDepth = 8;
}

/// <summary>A limit was reached: the run stops and is reverted. Scripts cannot catch it.</summary>
public sealed class ScriptLimitException(string limit) : Exception($"Stopped: the script went over its {limit} limit")
{
    public string Limit { get; } = limit;
}
