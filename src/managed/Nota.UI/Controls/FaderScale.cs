// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;

namespace Nota.UI;

/// <summary>Where a volume stands on the travel of a fader (specs/152): the cube root of its gain, so the
/// quiet levels have room. Every volume fader and the Stereo Map share it, so one level always stands
/// at the same point.</summary>
internal static class FaderScale
{
    /// <summary>The gain at the top of the travel, +3.5 dB.</summary>
    public const double Max = 1.5;

    public static double Frac(double gain, double max = Max) => Math.Cbrt(Math.Clamp(gain / max, 0, 1));

    public static double Gain(double frac, double max = Max)
    {
        double f = Math.Clamp(frac, 0, 1);
        return f * f * f * max;
    }

    /// <summary>Whether two gains stand visibly apart, or only one of them is silence. A fixed step in gain
    /// would leave a fader standing well above the bottom at the end of a fade.</summary>
    public static bool Moved(double a, double b)
        => Math.Abs(Frac(a) - Frac(b)) > 1e-3 || (a <= 0) != (b <= 0);
}
