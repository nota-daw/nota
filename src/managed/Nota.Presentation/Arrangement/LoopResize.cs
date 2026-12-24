// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Application.Editing;

namespace Nota.Presentation.Arrangement;

public static class LoopResize
{
    public const double FreeMinTrimBeats = 1e-4;

    public static double MinTrimLength(double origLen, double gridStepBeats, bool snapOn, bool free = false)
    {
        if (!(origLen > 0)) return 0;
        double floor = snapOn && !free && gridStepBeats > 0 ? Math.Max(FreeMinTrimBeats, gridStepBeats) : FreeMinTrimBeats;
        return Math.Min(floor, origLen);
    }

    /// <summary>The shortest length the stepper reaches with no fixed grid, and the engine's floor
    /// for a warped clip's length.</summary>
    public const double StepperFloorBeats = 0.25;

    /// <summary>A clip's length after one Length − / + step. It stops at a fixed grid's step,
    /// at most the one beat a step moves, so a coarse grid doesn't block it. An adaptive step
    /// shrinks with the clip on screen, so it is no floor. A clip already shorter than
    /// that never grows on −; null when the step changes nothing (#1295).</summary>
    public static double? StepLength(double length, double deltaBeats, GridSetting grid, double beatsPerBar, bool warped)
    {
        double floor = grid.SnapOn && !grid.Adaptive
            ? Math.Min(GridStep.Of(grid.FixedIndex, grid.Triplets, grid.Dotted).Beats(beatsPerBar), 1) : StepperFloorBeats;
        if (warped) floor = Math.Max(floor, StepperFloorBeats);
        double next = Math.Max(Math.Min(floor, length), length + deltaBeats);
        return next == length ? null : next;
    }

    public static double MaxAudioTrimRight(double origLen, double mTotal, double s0, double s1, bool reversed)
    {
        if (!(origLen > 0) || !(mTotal > 0) || !(s1 > s0)) return double.PositiveInfinity;
        double rate = (s1 - s0) / origLen;
        double extra = reversed ? Math.Max(0, s0) : Math.Max(0, mTotal - s1);
        return origLen + extra / rate;
    }

    public static double MinAudioTrimLeft(double origStart, double origLen, double mTotal, double s0, double s1, bool reversed)
    {
        if (!(origLen > 0) || !(mTotal > 0) || !(s1 > s0)) return 0;
        double rate = (s1 - s0) / origLen;
        double extra = reversed ? Math.Max(0, mTotal - s1) : Math.Max(0, s0);
        return Math.Max(0, origStart - extra / rate);
    }

    public static double MaxUnwarpedAudioTrimRight(double origStart, double origLen, double mTotal, double s0, double s1,
        double framesPerSec, bool reversed, Func<double, double> beatToSec, Func<double, double> secToBeat)
    {
        if (!(origLen > 0) || !(mTotal > 0) || !(s1 > s0) || !(framesPerSec > 0)) return double.PositiveInfinity;
        double extraSec = (reversed ? Math.Max(0, s0) : Math.Max(0, mTotal - s1)) / framesPerSec;
        double maxEnd = secToBeat(beatToSec(origStart + origLen) + extraSec);
        return Math.Max(origLen, maxEnd - origStart);
    }

    public static double MinUnwarpedAudioTrimLeft(double origStart, double origLen, double mTotal, double s0, double s1,
        double framesPerSec, bool reversed, Func<double, double> beatToSec, Func<double, double> secToBeat)
    {
        if (!(origLen > 0) || !(mTotal > 0) || !(s1 > s0) || !(framesPerSec > 0)) return 0;
        double extraSec = (reversed ? Math.Max(0, mTotal - s1) : Math.Max(0, s0)) / framesPerSec;
        return Math.Max(0, secToBeat(Math.Max(0, beatToSec(origStart) - extraSec)));
    }

    public static bool ShouldClear(
        (double Begin, double End, double Offset)? loop, bool hasSavedTiming, double origLen, double newLen)
    {
        if (hasSavedTiming || loop is not { } r || newLen >= origLen - 1e-9) return false;
        double period = r.End - r.Begin;
        if (period <= 0) return false;
        double phase = ((r.Offset % period) + period) % period;
        bool zeroPhase = phase <= 1e-9 || Math.Abs(phase - period) <= 1e-9;
        return Math.Abs(r.Begin) <= 1e-9
            && zeroPhase
            && newLen <= period + 1e-9;
    }
}
