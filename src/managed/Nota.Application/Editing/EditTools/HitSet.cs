// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The notes a pointer path touches (specs/125, data-model.md § HitSet): Erase, Mute and Split
// collect them along a drag. The path is in (beat, row) — rows count down the grid in row
// units, so a folded keyboard works too — and each note is a box one row tall. Every segment
// between two samples counts, so a fast swipe misses nothing; notes the gesture may not touch
// (another clip's, specs/029) are skipped through the filter.

using System;
using System.Collections.Generic;

namespace Nota.Application.Editing.EditTools;

public static class HitSet
{
    /// <summary>A note's box: start and length in beats, its row's top in row units (1 tall).</summary>
    public readonly record struct Box(double Start, double Length, double Row);

    /// <summary>Every note the path touches.</summary>
    public static HashSet<int> Touched(IReadOnlyList<(double Beat, double Row)> path, IReadOnlyList<Box> notes, Func<int, bool>? editable = null)
    {
        var hit = new HashSet<int>();
        if (path.Count == 0) return hit;
        if (path.Count == 1) AddSegment(hit, path[0], path[0], notes, editable);
        for (int i = 1; i < path.Count; i++) AddSegment(hit, path[i - 1], path[i], notes, editable);
        return hit;
    }

    /// <summary>Adds the notes the segment from <paramref name="a"/> to <paramref name="b"/>
    /// touches (a drag adds one segment per move). Returns whether any was new.</summary>
    public static bool AddSegment(HashSet<int> into, (double Beat, double Row) a, (double Beat, double Row) b,
                                  IReadOnlyList<Box> notes, Func<int, bool>? editable = null)
    {
        bool added = false;
        for (int i = 0; i < notes.Count; i++)
        {
            if (into.Contains(i) || editable?.Invoke(i) == false) continue;
            var n = notes[i];
            if (Crosses(a, b, n.Start, n.Start + Math.Max(n.Length, 1e-9), n.Row, n.Row + 1)) { into.Add(i); added = true; }
        }
        return added;
    }

    // Liang–Barsky: does the segment meet the box [x0, x1) × [y0, y1)?
    private static bool Crosses((double X, double Y) a, (double X, double Y) b, double x0, double x1, double y0, double y1)
    {
        double dx = b.X - a.X, dy = b.Y - a.Y, t0 = 0, t1 = 1;
        bool Clip(double p, double q)
        {
            if (Math.Abs(p) < 1e-12) return q >= 0;
            double r = q / p;
            if (p < 0) { if (r > t1) return false; if (r > t0) t0 = r; }
            else { if (r < t0) return false; if (r < t1) t1 = r; }
            return true;
        }
        if (!Clip(-dx, a.X - x0) || !Clip(dx, x1 - a.X - 1e-12) || !Clip(-dy, a.Y - y0) || !Clip(dy, y1 - a.Y - 1e-12)) return false;
        return t0 <= t1;
    }
}
