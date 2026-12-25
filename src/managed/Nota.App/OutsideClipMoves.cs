// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.Collections.Generic;
using System.Linq;
using Nota.Application.Editing;

namespace Nota.App;

/// <summary>An edit from outside the window can shift clip indices without saying so. The Arrangement's rows
/// still show the clips as they were, so the open editors can follow theirs, or close with it.</summary>
internal static class OutsideClipMoves
{
    /// <summary>Refresh the Arrangement and pass on where the clips of <paramref name="tracks"/> went, as a
    /// block move, so an undo of the edit takes the editors back too.</summary>
    public static void Refresh(ArrangementView timeline, IEnumerable<int> tracks)
    {
        var before = tracks.Where(t => t > 0).Distinct().ToDictionary(t => t, timeline.ClipFacesOf);
        timeline.Refresh();
        var moved = new Dictionary<(int Track, int Clip), (int Track, int Clip)?>();
        var starts = new Dictionary<int, IReadOnlyList<double>>();
        foreach (var (track, faces) in before)
        {
            var to = ClipFollow.Map(faces, timeline.ClipFacesOf(track));
            if (ClipFollow.IsIdentity(to)) continue;
            for (int c = 0; c < to.Length; c++) moved[(track, c)] = to[c] is { } i ? (track, i) : null;
            starts[track] = faces.Select(f => f.Start).ToList();
        }
        if (moved.Count > 0) timeline.RaiseClipsMoved(new ClipBlockMove(moved, starts, timeline.ClipStartsOf(starts.Keys)));
    }
}
