// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The lengths a Session slot's loop may take, and the arithmetic of the slot menu's Double /
// Halve length (specs/144, #315). The inspector's Length well, the clip editor's ruler handle
// and the slot menu all ask here, so they agree on what is in range: a quarter beat (the clip
// editor's smallest length) up to 256 bars of the project's meter.

using System;
using System.Collections.Generic;

namespace Nota.Application.Editing;

public static class SessionClipLength
{
    /// <summary>The shortest loop: a sixteenth.</summary>
    public const double MinBeats = 0.25;

    /// <summary>The longest loop, in bars of the project's meter.</summary>
    public const int MaxBars = 256;

    private const double Epsilon = 1e-9;

    /// <summary>The preset lengths in bars, after the 1 and 2 beat presets.</summary>
    public static IReadOnlyList<int> PresetBars { get; } = new[] { 1, 2, 4, 8, 16, 32, 64 };

    public static double MaxBeats(int beatsPerBar) => MaxBars * (double)Math.Max(1, beatsPerBar);

    /// <summary>Whether a slot may loop this many beats.</summary>
    public static bool InRange(double beats, int beatsPerBar)
        => double.IsFinite(beats) && beats >= MinBeats - Epsilon && beats <= MaxBeats(beatsPerBar) + Epsilon;

    /// <summary>The nearest length a slot may loop (a drag past either end stops there).</summary>
    public static double Clamp(double beats, int beatsPerBar) => Math.Clamp(beats, MinBeats, MaxBeats(beatsPerBar));

    /// <summary>Twice the length, or null when that is past the longest loop.</summary>
    public static double? Doubled(double beats, int beatsPerBar)
        => InRange(beats, beatsPerBar) && InRange(beats * 2, beatsPerBar) ? beats * 2 : null;

    /// <summary>Half the length, or null when that is under the shortest loop.</summary>
    public static double? Halved(double beats, int beatsPerBar)
        => InRange(beats, beatsPerBar) && InRange(beats / 2, beatsPerBar) ? beats / 2 : null;

    /// <summary>The inspector's preset lengths in beats: 1 beat, 2 beats, then
    /// <see cref="PresetBars"/> bars of the meter.</summary>
    public static IReadOnlyList<double> Presets(int beatsPerBar)
    {
        int bpb = Math.Max(1, beatsPerBar);
        var beats = new List<double> { 1, 2 };
        foreach (int bars in PresetBars) beats.Add(bars * (double)bpb);
        return beats;
    }
}
