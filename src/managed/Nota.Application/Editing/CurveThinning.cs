// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.Collections.Generic;

namespace Nota.Application.Editing;

/// <summary>Drops the samples of a freehand stroke that a straight line already passes through
/// (Douglas–Peucker, by value). The first and last sample stay.</summary>
public static class CurveThinning
{
    public static List<T> Thin<T>(IReadOnlyList<T> p, float tolerance, Func<T, (double Beat, double Value)> at)
    {
        if (p.Count <= 2) return new List<T>(p);
        var keep = new bool[p.Count];
        keep[0] = keep[^1] = true;
        var stack = new Stack<(int, int)>();
        stack.Push((0, p.Count - 1));
        while (stack.Count > 0)
        {
            var (a, b) = stack.Pop();
            if (b <= a + 1) continue;
            var (from, first) = at(p[a]);
            var (to, last) = at(p[b]);
            double worst = -1, span = to - from;
            int cut = a;
            for (int i = a + 1; i < b; i++)
            {
                var (beat, value) = at(p[i]);
                double t = span > 0 ? (beat - from) / span : 0;
                double dev = Math.Abs(value - (first + (last - first) * t));
                if (dev > worst) { worst = dev; cut = i; }
            }
            if (worst > tolerance) { keep[cut] = true; stack.Push((a, cut)); stack.Push((cut, b)); }
        }
        var kept = new List<T>();
        for (int i = 0; i < p.Count; i++) if (keep[i]) kept.Add(p[i]);
        return kept;
    }
}
