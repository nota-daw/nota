// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.UI;

/// <summary>A logarithmic frequency axis from <paramref name="Lo"/> to <paramref name="Hi"/> Hz: where a
/// frequency is, 0 at the low end to 1 at the high one, and which one is there. A graph draws its curve and
/// moves its handles by the same axis, so a handle stays on the curve at any size.</summary>
/// <param name="Lo">The frequency at the low end.</param>
/// <param name="Hi">The frequency at the high end.</param>
public readonly record struct LogAxis(double Lo, double Hi)
{
    /// <summary>Where a frequency is; one past an end is past it here too.</summary>
    public double At(double hz) => Math.Log(Math.Max(hz, 1e-3) / Lo) / Math.Log(Hi / Lo);

    /// <summary>Where a frequency is, one past an end at that end.</summary>
    public double Within(double hz) => Math.Clamp(At(hz), 0, 1);

    /// <summary>The frequency there. Past an end it is the end's.</summary>
    public double Hz(double at) => Lo * Math.Pow(Hi / Lo, Math.Clamp(at, 0, 1));

    /// <summary>A frequency moved along the axis, no further than its ends.</summary>
    public double Moved(double hz, double by) => Hz(Within(hz) + by);
}
