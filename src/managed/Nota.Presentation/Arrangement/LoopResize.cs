// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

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
