// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Paint (specs/125, US4, FR-016): one note — or, in a lane, one value — per grid step along
// the pointer's path. Repeat takes the pitch under the pointer at each step; Up and Down start
// there and walk the scale a degree per step (chromatic with the scale off); Random picks an
// in-scale pitch near the pointer from a seeded generator, so the same stroke repeats.

using System;
using System.Collections.Generic;
using System.Linq;

namespace Nota.Application.Editing.EditTools;

public static class PaintStroke
{
    /// <summary>The steps the path covers: the index of each step whose span the path's beats reach.</summary>
    public static IEnumerable<int> Slots(IEnumerable<double> beats, double step)
    {
        var list = beats.ToList();
        if (list.Count == 0 || step <= 0) yield break;
        int a = (int)Math.Floor(list.Min() / step + 1e-9), b = (int)Math.Floor(list.Max() / step + 1e-9);
        for (int k = a; k <= b; k++) yield return k;
    }

    /// <summary>The painted notes (start beat, pitch), one per step, in time order.</summary>
    public static List<(double Beat, int Pitch)> Notes(IReadOnlyList<(double Beat, int Pitch)> path, double step,
        PaintPattern pattern, ushort mask, int root, int seed)
    {
        var outp = new List<(double, int)>();
        if (path.Count == 0) return outp;
        var rng = new Random(seed);
        int walk = -1;
        foreach (int k in Slots(path.Select(p => p.Beat), step))
        {
            double at = k * step;
            int under = Under(path, p => p.Beat, at, step).Pitch;
            int pitch = pattern switch
            {
                PaintPattern.Up => walk < 0 ? ScaleSnap.Nearest(under, mask, root) : ScaleSnap.Step(walk, +1, mask, root),
                PaintPattern.Down => walk < 0 ? ScaleSnap.Nearest(under, mask, root) : ScaleSnap.Step(walk, -1, mask, root),
                PaintPattern.Random => ScaleSnap.Nearest(Math.Clamp(under + rng.Next(-5, 6), 0, 127), mask, root),
                _ => under,
            };
            walk = pitch;
            outp.Add((at, pitch));
        }
        return outp;
    }

    /// <summary>The painted values of a lane: each step's span and the value under the pointer there.</summary>
    public static List<(double Start, double End, double Value)> Values(IReadOnlyList<(double Beat, double Value)> path, double step)
    {
        var outp = new List<(double, double, double)>();
        if (path.Count == 0) return outp;
        foreach (int k in Slots(path.Select(p => p.Beat), step))
        {
            double at = k * step;
            outp.Add((at, at + step, Under(path, p => p.Beat, at, step).Value));
        }
        return outp;
    }

    // What a step takes: the latest point of the path inside its span, so painting over a step
    // again replaces it; a step the path skipped (a fast stroke) takes the point nearest its
    // middle, the later one on a tie.
    private static T Under<T>(IReadOnlyList<T> path, Func<T, double> beatOf, double at, double step)
    {
        for (int i = path.Count - 1; i >= 0; i--)
        {
            double b = beatOf(path[i]);
            if (b >= at - 1e-9 && b < at + step - 1e-9) return path[i];
        }
        double mid = at + step / 2;
        var best = path[0];
        foreach (var p in path) if (Math.Abs(beatOf(p) - mid) <= Math.Abs(beatOf(best) - mid)) best = p;
        return best;
    }
}
