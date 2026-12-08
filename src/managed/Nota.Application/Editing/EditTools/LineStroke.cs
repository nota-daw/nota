// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Line (specs/125, US4, FR-017): from the press to the release. In the note grid, a note at
// each grid step along the line, both ends always placed. In a lane, a replacement for the
// stretch the line covers: a straight ramp (Line), a bent one (Curve, the AutomationCurve
// family) or a staircase of one value per step (Steps). A lane that stores no curves (MPE
// expression) gets Curve as points, one per step.

using System;
using System.Collections.Generic;

namespace Nota.Application.Editing.EditTools;

public static class LineStroke
{
    /// <summary>How far Curve bends: the curve of the ramp's one segment.</summary>
    public const float CurveAmount = 0.6f;

    /// <summary>The notes (start beat, pitch) along a line from <paramref name="a"/> to
    /// <paramref name="b"/>, in time order: one every <paramref name="step"/> from the start (so
    /// they stay on the grid the start is on), and the end. A step that would leave less than a
    /// step before the end is left out, so no note overlaps the last.</summary>
    public static List<(double Beat, int Pitch)> Notes((double Beat, int Pitch) a, (double Beat, int Pitch) b, double step)
    {
        if (b.Beat < a.Beat) (a, b) = (b, a);
        var outp = new List<(double, int)>();
        double span = b.Beat - a.Beat;
        outp.Add((a.Beat, a.Pitch));
        if (span <= 1e-9) { if (b.Pitch != a.Pitch) outp.Add((b.Beat, b.Pitch)); return outp; }
        if (step > 0)
            for (int k = 1; a.Beat + k * step <= b.Beat - step + 1e-9; k++)
            {
                double beat = a.Beat + k * step;
                outp.Add((beat, (int)Math.Round(a.Pitch + (b.Pitch - a.Pitch) * (beat - a.Beat) / span)));
            }
        outp.Add((b.Beat, b.Pitch));
        return outp;
    }

    /// <summary>The points that replace a lane's curve between the line's ends, in time order.
    /// With <paramref name="storesCurves"/> false, Curve is sampled a step apart.</summary>
    public static List<(double Beat, double Value, float Curve)> Ramp((double Beat, double Value) a, (double Beat, double Value) b,
        LineShape shape, double step, bool storesCurves = true)
    {
        if (b.Beat < a.Beat) (a, b) = (b, a);
        var outp = new List<(double, double, float)>();
        double span = b.Beat - a.Beat;
        if (span <= 1e-9) { outp.Add((b.Beat, b.Value, 0f)); return outp; }
        switch (shape)
        {
            case LineShape.Curve when storesCurves:
                outp.Add((a.Beat, a.Value, CurveAmount));
                break;
            case LineShape.Curve:
            {
                int n = Math.Max(2, (int)Math.Ceiling(span / Math.Max(step, 1e-6)));
                for (int k = 0; k < n; k++)
                {
                    double t = (double)k / n;
                    outp.Add((a.Beat + span * t, AutomationCurve.Lerp(a.Value, b.Value, t, CurveAmount), 0f));
                }
                break;
            }
            case LineShape.Steps:
            {
                // One flat value per step: the line's value at the step's start, held to the next.
                int n = Math.Max(1, (int)Math.Ceiling(span / Math.Max(step, 1e-6) - 1e-9));
                for (int k = 0; k < n; k++)
                {
                    double s = a.Beat + Math.Min(span, k * step), e = a.Beat + Math.Min(span, (k + 1) * step);
                    double v = a.Value + (b.Value - a.Value) * (s - a.Beat) / span;
                    outp.Add((s, v, 0f));
                    outp.Add((Math.Max(s, e - Math.Min(1e-3, step / 8)), v, 0f));
                }
                break;
            }
            default:
                outp.Add((a.Beat, a.Value, 0f));
                break;
        }
        outp.Add((b.Beat, b.Value, 0f));
        return outp;
    }
}
