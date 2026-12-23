// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.Collections.Generic;
using Nota.Application.Localization;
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

            public static string? StretchBlockedMessage(ClipVM clip)
            {
                if (clip.ArrangementLoop is not null)
                    return clip.IsMidi
                        ? Loc.T("arrangement.lane_control.stretch_looped_midi")
                        : Loc.T("arrangement.lane_control.stretch_looped_audio");
                if (clip.SharesSource)
                    return clip.IsMidi
                        ? Loc.T("arrangement.lane_control.stretch_linked_midi")
                        : Loc.T("arrangement.lane_control.stretch_linked_audio");
                return null;
            }

            public static void CommitStretch(ArrangementView view, ClipCollection clips, int trackId, int index, ClipVM clip)
            {
                view.ClipSourcesChanging?.Invoke();
                bool ok = clip.IsMidi
                    ? clips.TryStretchMidi(index, clip.StartBeat, clip.LengthBeats)
                    : clips.TryStretchAudio(index, clip.StartBeat, clip.LengthBeats);
                if (ok) view.RaiseClipGeometryChanged(trackId, index);
                else view.StatusMessage?.Invoke(clip.IsMidi
                    ? Loc.T("arrangement.lane_control.stretch_midi_failed")
                    : Loc.T("arrangement.lane_control.stretch_audio_failed"));
            }

            public static double ClampTrimRight(ArrangementView view, ClipVM clip, Drag mode, double len,
                double origStart, double origLen, double mTotal, double s0, double s1,
                bool warped, bool reversed, double framesPerSec)
            {
                if (mode != Drag.TrimR || clip.IsMidi || clip.ArrangementLoop is not null) return len;
                double maxLen = warped
                    ? LoopResize.MaxAudioTrimRight(origLen, mTotal, s0, s1, reversed)
                    : LoopResize.MaxUnwarpedAudioTrimRight(origStart, origLen, mTotal, s0, s1, framesPerSec, reversed,
                        view.AudioPeakSeconds, view.AudioPeakBeat);
                return Math.Min(len, maxLen);
            }

            public static double MinTrimStart(ArrangementView view, ClipVM clip, Drag mode,
                double origStart, double origLen, double mTotal, double s0, double s1,
                bool warped, bool reversed, double framesPerSec)
            {
                if (mode != Drag.TrimL || clip.IsMidi || clip.ArrangementLoop is not null) return 0;
                return warped
                    ? LoopResize.MinAudioTrimLeft(origStart, origLen, mTotal, s0, s1, reversed)
                    : LoopResize.MinUnwarpedAudioTrimLeft(origStart, origLen, mTotal, s0, s1, framesPerSec, reversed,
                        view.AudioPeakSeconds, view.AudioPeakBeat);
            }
        }
    }
}
