// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Split (specs/125, US4, FR-018): cut the note under the pointer at a time — or, with "Every
// note under the cut" (or ⇧), every note the cut crosses. A time on a note's edge or outside
// it cuts nothing.

using System.Collections.Generic;

namespace Nota.Application.Editing.EditTools;

public static class NoteSplit
{
    private const double Edge = 1e-6;

    /// <summary>Whether a note from <paramref name="start"/> lasting <paramref name="length"/> can be cut at <paramref name="at"/>.</summary>
    public static bool Cuts(double start, double length, double at) => at > start + Edge && at < start + length - Edge;

    /// <summary>The notes to cut: <paramref name="hit"/> alone (if the cut is inside it), or with
    /// <paramref name="all"/> every note the time crosses.</summary>
    public static List<int> Targets(IReadOnlyList<(double Start, double Length)> notes, int hit, double at, bool all)
    {
        var outp = new List<int>();
        if (!all)
        {
            if (hit >= 0 && hit < notes.Count && Cuts(notes[hit].Start, notes[hit].Length, at)) outp.Add(hit);
            return outp;
        }
        for (int i = 0; i < notes.Count; i++) if (Cuts(notes[i].Start, notes[i].Length, at)) outp.Add(i);
        return outp;
    }

    /// <summary>The two halves of a note cut at <paramref name="at"/>.</summary>
    public static ((double Start, double Length) Left, (double Start, double Length) Right) Halves(double start, double length, double at)
        => ((start, at - start), (at, start + length - at));
}
