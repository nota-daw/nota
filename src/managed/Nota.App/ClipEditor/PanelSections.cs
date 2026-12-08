// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// How the clip editor's side panel shows its sections (specs/125, FR-005/FR-006): every
// section stacked while they all fit the panel's height, otherwise only the section picked
// on the rail, and when even that one is too tall its secondary rows move to a "More…" menu.
// The panel never scrolls. Generate is never stacked: it always shows on its own. No
// Avalonia here, so the smoke test links it.

using System;

namespace Nota.App;

public static class PanelSections
{
    public enum Mode { Stack, Single, SingleWithOverflow }

    /// <summary>The chosen layout: how the sections show, which one is picked (focused when
    /// stacked, the only one shown otherwise) and the height the content takes.</summary>
    public readonly record struct Plan(Mode Mode, int Picked, double Height);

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
    /// <param name="secondaryHeights">Per section, the height its secondary rows take; they
    /// are the ones a "More…" menu holds when the section alone does not fit.</param>
    public static Plan Choose(ReadOnlySpan<double> heights, int picked, int generateIndex, double available, double gap,
                              ReadOnlySpan<double> secondaryHeights)
    {
        if (heights.Length == 0) return new Plan(Mode.Stack, 0, 0);
        picked = Math.Clamp(picked, 0, heights.Length - 1);
        if (picked != generateIndex)
        {
            double all = Stacked(heights, generateIndex, gap);
            if (all <= available + 1e-6) return new Plan(Mode.Stack, picked, all);
        }
        double one = heights[picked];
        if (one <= available + 1e-6) return new Plan(Mode.Single, picked, one);
        double secondary = picked < secondaryHeights.Length ? secondaryHeights[picked] : 0;
        return new Plan(Mode.SingleWithOverflow, picked, Math.Max(0, one - secondary));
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
