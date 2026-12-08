// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Bending a curved segment by dragging it (specs/125, US9, FR-028b): one hit test and one law
// for the audio envelope, the clip envelopes, arrangement automation and the piano roll's
// controller lanes. The segment belongs to its left point, whose Curve is set so the curve's
// midpoint reaches the pointer's value (AutomationCurve.FromMidpoint).

using System;
using System.Collections.Generic;

namespace Nota.Application.Editing;

/// <summary>One point of a curve as the bend sees it: where, what value, and the bend of the
/// segment that starts here.</summary>
public readonly record struct BendPoint(double Beat, double Value, float Curve);

public static class SegmentBend
{
    /// <summary>How close, in pixels, the pointer must come to a segment's line.</summary>
    public const double Tolerance = 6;

    /// <summary>The index of the left point of the segment whose curved line is under
    /// (<paramref name="x"/>, <paramref name="y"/>), or −1. <paramref name="sorted"/> is in beat
    /// order. A pointer within the tolerance of either end point is on the point, not the segment.</summary>
    public static int Hit(IReadOnlyList<BendPoint> sorted, double x, double y,
        Func<double, double> beatToX, Func<double, double> xToBeat, Func<double, double> valueToY,
        double tolerance = Tolerance)
    {
        double beat = xToBeat(x);
        for (int k = 1; k < sorted.Count; k++)
        {
            var a = sorted[k - 1]; var b = sorted[k];
            if (beat < a.Beat || beat > b.Beat) continue;
            double span = b.Beat - a.Beat;
            if (span <= 0) return -1;
            // A flat segment has no curve to bend: a press on it stays the lane's own gesture
            // (Draw, or a freehand redraw over the curve).
            if (Math.Abs(b.Value - a.Value) < 1e-4) return -1;
            if (Near(a, x, y, beatToX, valueToY, tolerance) || Near(b, x, y, beatToX, valueToY, tolerance)) return -1;
            double v = AutomationCurve.Lerp(a.Value, b.Value, (beat - a.Beat) / span, a.Curve);
            return Math.Abs(valueToY(v) - y) <= tolerance ? k - 1 : -1;
        }
        return -1;
    }

    /// <summary>The curve for the segment from <paramref name="v0"/> to <paramref name="v1"/>
    /// whose midpoint reaches <paramref name="pointerValue"/>: the fraction of the way is held to
    /// 0.01–0.99, and a flat segment (equal ends) stays straight.</summary>
    public static float Bend(double v0, double v1, double pointerValue)
    {
        if (Math.Abs(v1 - v0) < 1e-4) return 0f;
        double frac = Math.Clamp((pointerValue - v0) / (v1 - v0), 0.01, 0.99);
        return AutomationCurve.FromMidpoint(frac);
    }

    private static bool Near(BendPoint p, double x, double y, Func<double, double> beatToX, Func<double, double> valueToY, double tol)
        => Math.Abs(beatToX(p.Beat) - x) <= tol && Math.Abs(valueToY(p.Value) - y) <= tol;
}
