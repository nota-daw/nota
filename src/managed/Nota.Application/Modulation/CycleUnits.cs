// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The units of LFO, Random and Steps (specs/170): note lengths, and how a rate, a phase or a slide reads in
// each of them. The engine keeps a rate in Hz or in beats, and spreads both over 0..1 by their logarithm.

using System;
using System.Collections.Generic;
using System.Linq;

namespace Nota.Application;

public enum RateUnit { Note, Hz, Milliseconds, Seconds, Pitch }

/// <summary>A phase or a slide: its own unit (degrees, or % of the step), or a time.</summary>
public enum TimeUnit { Own, Note, Milliseconds, Seconds }

public readonly record struct NoteLength(string Label, double Beats);

public static class CycleUnits
{
    public const double SlowestHz = 0.01, FastestHz = 20, LongestBeats = 48, ShortestBeats = 1.0 / 24;
    public const double LongestSlideBeats = 4, LongestSlideMs = 2000;

    /// <summary>From 8 bars dotted to a 1/64 triplet.</summary>
    public static IReadOnlyList<NoteLength> Notes { get; } =
    [
        .. new (string Name, double Beats)[]
            {
                ("8/1", 32), ("4/1", 16), ("2/1", 8), ("1/1", 4), ("1/2", 2), ("1/4", 1), ("1/8", 0.5), ("1/16", 0.25),
                ("1/32", 0.125), ("1/64", 0.0625),
            }
            .SelectMany(n => new NoteLength[] { new(n.Name + ".", n.Beats * 1.5), new(n.Name, n.Beats), new(n.Name + "T", n.Beats * 2 / 3) })
            .OrderByDescending(n => n.Beats),
    ];

    public static NoteLength Nearest(double beats) =>
        Notes.MinBy(n => Math.Abs(Math.Log(n.Beats / Math.Max(beats, 1e-6))));

    /// <summary>A rate's place on its bar, faster to the right.</summary>
    public static double RateShare(bool synced, double rate)
    {
        rate = Math.Max(rate, 1e-6);
        return Math.Clamp(synced ? Math.Log(LongestBeats / rate) / Math.Log(LongestBeats / ShortestBeats)
            : Math.Log(rate / SlowestHz) / Math.Log(FastestHz / SlowestHz), 0, 1);
    }

    public static double RateAt(bool synced, double share) => synced
        ? LongestBeats * Math.Pow(LongestBeats / ShortestBeats, -share)
        : SlowestHz * Math.Pow(FastestHz / SlowestHz, share);

    /// <summary>The rate a bar sets: a note length or a semitone where the unit has steps.</summary>
    public static double Snap(RateUnit unit, double rate) => unit switch
    {
        RateUnit.Note => Nearest(rate).Beats,
        RateUnit.Pitch => Math.Clamp(PitchHz(Math.Round(Pitch(rate))), SlowestHz, FastestHz),
        _ => rate,
    };

    /// <summary>The MIDI note of a frequency, and back. Rates lie far below the audible ones.</summary>
    public static double Pitch(double hz) => 69 + 12 * Math.Log2(Math.Max(hz, 1e-6) / 440);

    public static double PitchHz(double note) => 440 * Math.Pow(2, (note - 69) / 12);

    public static string PitchName(double hz)
    {
        string[] names = ["C", "C♯", "D", "D♯", "E", "F", "F♯", "G", "G♯", "A", "A♯", "B"];
        int note = (int)Math.Round(Pitch(hz)), octave = (int)Math.Floor(note / 12.0) - 1;
        return names[note - (octave + 1) * 12] + (octave < 0 ? "−" : "") + Math.Abs(octave).ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>A time in beats, in steps of a note length or none at all.</summary>
    public static NoteLength NearestTime(double beats, double longest)
    {
        var best = new NoteLength("0", 0);
        foreach (var n in Notes)
            if (n.Beats <= longest * 1.0001 && Math.Abs(n.Beats - beats) < Math.Abs(best.Beats - beats)) best = n;
        return best;
    }
}
