// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// How the clip editor's side panel shows its sections (specs/125, FR-005/FR-006): the section
// picked on the rail, with as many of its neighbours stacked around it as fit the panel's
// height (the ones after it first, then the ones before), and when even the picked one is too
// tall its secondary rows move to a "More…" menu, the least important first and only as many as
// the height needs. The panel never scrolls. Generate is never
// stacked: it always shows on its own. No Avalonia here, so the smoke test links it.

using System;

namespace Nota.App;

public static class PanelSections
{
    public enum Mode { Stack, Single, SingleWithOverflow }

    /// <summary>The chosen layout: how the sections show, which one is picked (focused when
    /// stacked, the only one shown otherwise), the height the content takes, and the run of
    /// sections on screen (<paramref name="First"/> to <paramref name="Last"/> in rail order,
    /// Generate left out of a stack).</summary>
    public readonly record struct Plan(Mode Mode, int Picked, double Height, int First, int Last, int Hidden = 0)
    {
        // Hidden: in SingleWithOverflow, how many of the picked section's secondary rows (counted
        // from the last, the least important) wait behind "More…".

        /// <summary>Whether section <paramref name="index"/> is on screen.</summary>
        public bool Shows(int index, int generateIndex) =>
            Mode == Mode.Stack ? index >= First && index <= Last && index != generateIndex : index == Picked;
    }

    /// <summary>Height of every section but <paramref name="generateIndex"/> stacked with
    /// <paramref name="gap"/> between neighbours.</summary>
    public static double Stacked(ReadOnlySpan<double> heights, int generateIndex, double gap)
    {
        double h = 0;
        int n = 0;
        for (int i = 0; i < heights.Length; i++)
        {
            if (i == generateIndex) continue;
            h += heights[i] + (n > 0 ? gap : 0);
            n++;
        }
        return h;
    }

    /// <param name="heights">Each section's full height at the panel's width.</param>
    /// <param name="picked">The section picked on the rail.</param>
    /// <param name="generateIndex">The section that never stacks (Generate), or −1.</param>
    /// <param name="available">The content height the panel has.</param>
    /// <param name="gap">Space between two stacked sections, rule included.</param>
    /// <param name="rowHeights">Per section, the heights of its secondary rows, most important
    /// first (spacing included); a "More…" menu takes them from the end when the section alone
    /// does not fit. Null or empty: the section has none.</param>
    /// <param name="moreRow">The height the "More…" button adds once it shows.</param>
    public static Plan Choose(ReadOnlySpan<double> heights, int picked, int generateIndex, double available, double gap,
                              ReadOnlySpan<double[]?> rowHeights, double moreRow)
    {
        if (heights.Length == 0) return new Plan(Mode.Stack, 0, 0, 0, -1);
        picked = Math.Clamp(picked, 0, heights.Length - 1);
        double one = heights[picked];
        var rows = picked < rowHeights.Length ? rowHeights[picked] : null;
        if (one > available + 1e-6 && rows is { Length: > 0 })
        {
            // Least important first, one row at a time, until the rest and the button fit.
            double h = one + moreRow;
            int hidden = 0;
            while (hidden < rows.Length && h > available + 1e-6) h -= rows[rows.Length - 1 - hidden++];
            return new Plan(Mode.SingleWithOverflow, picked, Math.Max(0, h), picked, picked, hidden);
        }
        if (one > available + 1e-6) return new Plan(Mode.Single, picked, one, picked, picked);
        if (picked == generateIndex) return new Plan(Mode.Single, picked, one, picked, picked);

        // Grow the run around the pick: the sections after it while they fit, then the ones
        // before. A section of no height (not available here) costs nothing, gap included.
        double used = one;
        int first = picked, last = picked, shown = one > 0 ? 1 : 0;
        while (Take(heights, last + 1, generateIndex, available, gap, ref used, ref shown)) last++;
        while (Take(heights, first - 1, generateIndex, available, gap, ref used, ref shown)) first--;
        return new Plan(shown > 1 ? Mode.Stack : Mode.Single, picked, used, first, last);
    }

    // Adds section i to the run when it fits; false at the ends, at Generate and when it is too tall.
    private static bool Take(ReadOnlySpan<double> heights, int i, int generateIndex, double available, double gap,
                             ref double used, ref int shown)
    {
        if (i < 0 || i >= heights.Length || i == generateIndex) return false;
        if (heights[i] <= 0) return true;
        double add = heights[i] + (shown > 0 ? gap : 0);
        if (used + add > available + 1e-6) return false;
        used += add;
        shown++;
        return true;
    }

    /// <summary>The section to show after <paramref name="name"/> was remembered, or the
    /// default when the name is unknown (settings from another version).</summary>
    public static int IndexOf(ReadOnlySpan<string> names, string? name, int fallback)
    {
        for (int i = 0; i < names.Length; i++)
            if (string.Equals(names[i], name, StringComparison.Ordinal)) return i;
        return fallback;
    }
}
