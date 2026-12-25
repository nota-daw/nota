// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.Application.Editing.EditTools;

/// <summary>Which boxes a hand-drawn selection loop takes. The loop closes from its last point to its first.</summary>
public static class LassoLoop
{
    /// <summary>True when the middle of the box is inside the loop, or a point of the loop lies on the box.</summary>
    public static bool Takes(IReadOnlyList<(double X, double Y)> loop, double x, double y, double width, double height)
    {
        if (loop.Count < 3) return false;
        if (Inside(loop, x + width / 2, y + height / 2)) return true;
        foreach (var q in loop)
            if (q.X >= x && q.X <= x + width && q.Y >= y && q.Y <= y + height) return true;
        return false;
    }

    private static bool Inside(IReadOnlyList<(double X, double Y)> loop, double x, double y)
    {
        bool inside = false;
        for (int i = 0, j = loop.Count - 1; i < loop.Count; j = i++)
        {
            var (a, b) = (loop[i], loop[j]);
            if ((a.Y > y) != (b.Y > y) && x < (b.X - a.X) * (y - a.Y) / (b.Y - a.Y) + a.X) inside = !inside;
        }
        return inside;
    }
}
