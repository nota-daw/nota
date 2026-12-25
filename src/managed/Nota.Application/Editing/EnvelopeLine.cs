// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The Line tool on a clip envelope (specs/125): a ramp replaces what lies under it. Outside the
// ramp the envelope keeps its values and shapes, as a drawn controller stroke does: the segments
// it cuts end (or start) on a point at their old value.

using System;
using System.Collections.Generic;
using System.Linq;
using Nota.Engine;

namespace Nota.Application.Editing;

public static class EnvelopeLine
{
    /// <summary>The envelope with <paramref name="ramp"/> (in time order) laid over it, its values
    /// held to <paramref name="min"/>…<paramref name="max"/>.</summary>
    public static List<AutomationPoint> Replace(IEnumerable<AutomationPoint> envelope,
        IReadOnlyList<(double Beat, double Value, float Curve)> ramp, double min, double max)
    {
        const double gap = ControllerStroke.Junction;
        var orig = envelope.OrderBy(p => p.Beat).ToList();
        double from = ramp[0].Beat - gap, to = ramp[^1].Beat + gap;
        var result = orig.TakeWhile(p => p.Beat < from).ToList();
        int before = result.Count;
        if (before > 0)
        {
            if (before < orig.Count && orig[before].Beat - result[^1].Beat is > 0 and var span)
                result[^1] = result[^1] with { Curve = AutomationCurve.Sub(result[^1].Curve, (from - result[^1].Beat) / span) };
            result.Add(new AutomationPoint(from, (float)AutomationRangeShift.ValueAt(orig, from)));
        }
        result.AddRange(ramp.Select(p => new AutomationPoint(p.Beat, (float)Math.Clamp(p.Value, min, max), p.Curve)));
        int next = orig.FindIndex(p => p.Beat >= to);
        if (next < 0) return result;
        if (next == 0) result.Add(new AutomationPoint(to, orig[0].Value));
        else if (to > orig[next - 1].Beat + 1e-9)
        {
            var left = orig[next - 1];
            float curve = AutomationCurve.Sub(left.Curve, (orig[next].Beat - to) / (orig[next].Beat - left.Beat));
            result.Add(new AutomationPoint(to, (float)AutomationRangeShift.ValueAt(orig, to), curve));
        }
        result.AddRange(orig.Skip(next));
        return result;
    }
}
