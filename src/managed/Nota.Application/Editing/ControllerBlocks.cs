// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// A switch controller (sustain, sostenuto…) as blocks: stretches where the pedal is down. The
// curve holds each value until the next point.

using System;
using System.Collections.Generic;
using System.Linq;
using Nota.Engine;

namespace Nota.Application.Editing;

/// <summary>One block: the points <c>[First, Off)</c> are down, and Off is the point that ends it, or
/// −1 when it lasts to the clip's end.</summary>
public readonly record struct ControllerBlock(double Start, double End, int First, int Off);

public static class ControllerBlocks
{
    public static List<ControllerBlock> Of(IReadOnlyList<AutomationPoint> p, double clipLength)
    {
        var list = new List<ControllerBlock>();
        int i = 0;
        while (i < p.Count)
        {
            if (p[i].Value < 0.5f) { i++; continue; }
            int first = i;
            while (i < p.Count && p[i].Value >= 0.5f) i++;
            bool ended = i < p.Count;
            list.Add(new ControllerBlock(p[first].Beat, ended ? p[i].Beat : Math.Max(clipLength, p[first].Beat), first, ended ? i : -1));
        }
        return list;
    }

    /// <summary>The curve without a block's own points.</summary>
    public static List<AutomationPoint> Without(IReadOnlyList<AutomationPoint> p, ControllerBlock b)
        => p.Where((_, i) => i < b.First || i >= EndOf(p, b)).ToList();

    /// <summary>A block's own points.</summary>
    public static List<AutomationPoint> PointsOf(IReadOnlyList<AutomationPoint> p, ControllerBlock b)
        => p.Where((_, i) => i >= b.First && i < EndOf(p, b)).ToList();

    private static int EndOf(IReadOnlyList<AutomationPoint> p, ControllerBlock b) => b.Off < 0 ? p.Count : b.Off;

    /// <summary>A switch's value at a beat: held from the point before it, and outside the ends.</summary>
    public static float ValueAt(IReadOnlyList<AutomationPoint> p, double beat)
    {
        if (p.Count == 0) return 0;
        if (beat <= p[0].Beat) return p[0].Value;
        if (beat >= p[^1].Beat) return p[^1].Value;
        int i = 1;
        while (p[i].Beat <= beat) i++;
        return p[i - 1].Value;
    }

    /// <summary>Replaces <c>[from, to)</c> of <paramref name="rest"/> with <paramref name="seg"/>. The
    /// value that held at <paramref name="to"/> resumes there.</summary>
    public static List<AutomationPoint> Overwrite(IReadOnlyList<AutomationPoint> rest, double from, double to,
        IReadOnlyList<AutomationPoint> seg, double clipLength)
    {
        float tail = 0;
        foreach (var q in rest) if (q.Beat <= to) tail = q.Value;
        var outp = rest.Where(q => q.Beat < from).ToList();
        outp.AddRange(seg.Where(q => q.Beat >= from && q.Beat < to));
        if (to < clipLength - 1e-9 || rest.Any(q => q.Beat > to)) outp.Add(new AutomationPoint(to, tail));
        outp.AddRange(rest.Where(q => q.Beat > to));
        return Normalize(outp, isSwitch: true);
    }

    /// <summary>A controller curve as it is stored: in beat order, one point per beat (the last one
    /// wins), and for a switch without repeats and with its lead-in.</summary>
    public static List<AutomationPoint> Normalize(IEnumerable<AutomationPoint> pts, bool isSwitch)
    {
        var outp = new List<AutomationPoint>();
        foreach (var p in pts.OrderBy(p => p.Beat))   // stable
        {
            if (outp.Count > 0 && Math.Abs(outp[^1].Beat - p.Beat) < 1e-9) { outp[^1] = p; continue; }
            if (isSwitch && outp.Count > 0 && outp[^1].Value == p.Value) continue;
            outp.Add(p);
        }
        return isSwitch ? ControllerStroke.SwitchLeadIn(outp) : outp;
    }
}
