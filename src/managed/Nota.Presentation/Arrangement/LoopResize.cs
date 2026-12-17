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
