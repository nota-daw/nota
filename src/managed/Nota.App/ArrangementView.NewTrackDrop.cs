// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Dropping clips below the last track (#301): each source track gets a new track like it
// (same kind, instrument and devices; no clips), inserted after the last regular track,
// and its clips move there at the beats they were dropped at. One undo step.

using System.Collections.Generic;
using System.Linq;
using Nota.Application.Localization;

namespace Nota.App;

public partial class ArrangementView
{
    internal void MoveClipsToNewTracks(IReadOnlyList<int> sourceTracks, IReadOnlyList<(int track, int clip, double start)> clips)
    {
        if (_liveEngine is not { } engine || sourceTracks.Count == 0 || clips.Count == 0) { Refresh(); return; }
        var newIds = new Dictionary<int, int>();
        Nota.Application.Editing.ClipBlockMove? move = null;
        bool ok = true;
        engine.History.BeginGroup();
        try
        {
            foreach (var src in sourceTracks)
            {
                if (engine.Tracks.FindById(src) is not { } source || engine.Tracks.AddLike(source) is not { } copy)
                {
                    ok = false;
                    break;
                }
                newIds[src] = copy.Id;
            }
            ok = ok && (move = MoveBlock(clips.Select(c => (c.track, c.clip, newIds[c.track], c.start)).ToArray())) is not null;
        }
        finally { engine.History.EndGroup(); }
        // Half-done (a source the engine wouldn't copy, or a refused move): take the tracks back.
        if (!ok && newIds.Count > 0) engine.History.Undo();
        Refresh();
        if (!ok) { StatusMessage?.Invoke(Loc.T("arrangement.new_track_drop.couldnt_move_the_clips_to")); return; }
        if (engine.Tracks.LastMoveKeptDeviceAutomation)
            StatusMessage?.Invoke(Loc.T("arrangement.new_track_drop.moved_to_new_tracks_device"));
        ReselectPlaced();
        ClipsMoved?.Invoke(move!);
        RevealTrack(newIds[sourceTracks[^1]]);
        AfterTrackEdit();
    }
}
