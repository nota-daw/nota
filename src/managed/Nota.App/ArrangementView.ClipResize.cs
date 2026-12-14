// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Collections.Generic;
using Nota.Engine;
using Nota.Presentation.Arrangement;

namespace Nota.App;

public sealed partial class ArrangementView
{
    private sealed partial class LaneControl
    {
        // Capture the final edges before applying edits. A linked trim changes all
        // partners under a single undo entry, including clips on hidden tracks.
        private readonly record struct ClipResize(int Track, int Clip, bool Midi,
            double Start, double Length, double OriginalLength)
        {
            public static void CommitLoop(ArrangementView view, ClipCollection clips, int index,
                ClipVM clip, double originalLength)
            {
                var region = clip.ArrangementLoop ?? (Begin: 0.0, End: originalLength, Offset: 0.0);
                bool hasTiming = !clip.IsMidi && clips.GetAudioLoopTiming(index) is not null;
                if (!LoopResize.ShouldClear(region, hasTiming, originalLength, clip.LengthBeats))
                {
                    clips.SetArrangementLoop(index, region.Begin, region.End, region.Offset,
                        clip.LengthBeats, checkpoint: true);
                    return;
                }

                view.ClipSourcesChanging?.Invoke();
                view.OneUndoStep(() =>
                {
                    if (clip.ArrangementLoop is not null) clips.ClearArrangementLoop(index, checkpoint: true);
                    Resize(clips, index, clip.IsMidi, clip.StartBeat, clip.LengthBeats);
                });
            }

            public void CommitTrim(ArrangementView view, TrackCollection tracks,
                List<TrimTarget> partners, bool rightEdge)
            {
                var targets = new List<ClipResize>(partners.Count + 1) { this };
                foreach (var p in partners)
                    targets.Add(new(p.Track, p.Clip, p.Midi, p.Start, p.Len, p.OrigLen));

                // Resize the leading edge first so a growing clip cannot carve into
                // a neighbouring selected clip before that clip has moved.
                targets.Sort((a, b) => rightEdge ? b.Start.CompareTo(a.Start) : a.Start.CompareTo(b.Start));
                view.ClipSourcesChanging?.Invoke();
                view.OneUndoStep(() =>
                {
                    foreach (var target in targets)
                        if (tracks.FindById(target.Track) is { } track)
                            target.Trim(track.Clips, rightEdge);
                });
                foreach (var target in targets) view.RaiseClipGeometryChanged(target.Track, target.Clip);
            }

            private void Trim(ClipCollection clips, bool rightEdge)
            {
                bool hasTiming = !Midi && clips.GetAudioLoopTiming(Clip) is not null;
                if (rightEdge && LoopResize.ShouldClear(clips.GetArrangementLoop(Clip), hasTiming, OriginalLength, Length))
                    clips.ClearArrangementLoop(Clip, checkpoint: true);
                Resize(clips, Clip, Midi, Start, Length);
            }

            private static void Resize(ClipCollection clips, int index, bool midi, double start, double length)
            {
                if (midi) clips.Trim(index, start, length);
                else clips.ResizeAudio(index, start, length);
            }
        }
    }
}
