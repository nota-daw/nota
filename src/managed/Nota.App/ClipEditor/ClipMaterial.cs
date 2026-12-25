// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The material an audio clip plays, on the beats its envelopes use (specs/148). A clip looped on
// the arrangement repeats its material, and its Volume and Pan with it; the editor shows one pass.

using System;
using Nota.Engine;

namespace Nota.App;

/// <param name="Beats">How long the material is: the clip's own length unless it is looped.</param>
/// <param name="Loop">What repeats of it, and where in that the clip starts.</param>
internal readonly record struct ClipMaterial(double Beats, (double Begin, double End, double Offset)? Loop)
{
    /// <param name="sampleFrames">The whole sample.</param>
    public static ClipMaterial Of(ClipCollection clips, int index, in AudioClipInfo clip, double clipBeats, double sampleRate, double sampleFrames, double bpm)
    {
        if (clips.GetArrangementLoop(index) is not { } loop || loop.End <= loop.Begin) return new(clipBeats, null);
        double frames = clip.LengthFrames > 0 ? clip.LengthFrames : sampleFrames - clip.SourceOffsetFrames;
        double beats = clip.WarpEnabled ? (clip.WarpPlayEnd > 0 ? clip.WarpPlayEnd : clip.WarpBeats) - clip.WarpPlayStart
            : sampleRate > 0 ? frames / sampleRate / Math.Pow(2, clip.PitchSemitones / 12.0) * bpm / 60 : 0;
        return beats > 0 ? new(beats, loop) : new(clipBeats, null);
    }

    /// <summary>Where the material starts, in beats from the clip's start: before it when the first
    /// pass begins part-way.</summary>
    public double Start => Loop is { } l ? -(l.Begin + Phase(l, 0)) : 0;

    /// <summary>What part of the material (0..1) plays at a beat of the clip.</summary>
    public double ShareAt(double clipBeat)
    {
        if (Loop is not { } l) return clipBeat / Beats;
        return (l.Begin + Phase(l, clipBeat)) / Beats;
    }

    /// <summary>The beat of the clip at which a part (0..1) of the material first plays.</summary>
    public double ClipBeatAt(double share, double clipBeats)
    {
        if (Loop is not { } l) return share * clipBeats;
        double beat = share * Beats + Start;
        return Math.Max(0, beat < 0 ? beat + l.End - l.Begin : beat);
    }

    // How far into a pass a beat of the clip is. The offset may be longer than one pass.
    private static double Phase((double Begin, double End, double Offset) loop, double clipBeat)
    {
        double period = loop.End - loop.Begin, phase = (clipBeat + loop.Offset) % period;
        return phase < 0 ? phase + period : phase;
    }
}
