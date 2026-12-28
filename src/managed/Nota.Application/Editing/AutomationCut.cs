// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Cutting a line of automation points without changing its drawn shape, for the edits of a
// range: of an automation lane (AutomationRangeShift) and of a clip envelope (EnvelopeRange).

using System;
using System.Collections.Generic;
using Nota.Engine;

namespace Nota.Application.Editing;

public static class AutomationCut
{
    /// <summary>Adds a point at a beat of a sorted line, unless one is there; a line without points
    /// holds <paramref name="empty"/>. The segment it cuts keeps its shape: each part of an
    /// exponential is one too, with the curve scaled to its length.</summary>
    public static void At(List<AutomationPoint> line, double beat, double empty)
    {
        if (line.Exists(p => Math.Abs(p.Beat - beat) < ControllerStroke.Junction / 2)) return;
        float value = (float)AutomationRangeShift.ValueAt(line, beat, empty), curve = 0;
        int next = line.FindIndex(p => p.Beat > beat);
        if (next < 0) next = line.Count;
        else if (next > 0)
        {
            var left = line[next - 1];
            double span = line[next].Beat - left.Beat;
            line[next - 1] = left with { Curve = AutomationCurve.Sub(left.Curve, (beat - left.Beat) / span) };
            curve = AutomationCurve.Sub(left.Curve, (line[next].Beat - beat) / span);
        }
        line.Insert(next, new AutomationPoint(beat, value, curve));
    }
}
