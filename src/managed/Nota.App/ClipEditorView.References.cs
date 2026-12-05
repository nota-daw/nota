// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Linq;

namespace Nota.App;

public sealed partial class ClipEditorView
{
    internal void ConfigureReferences(ArrangementView timeline)
    {
        void Refresh()
        {
            var selection = timeline.SelectedMidiClips().ToHashSet();
            var references = timeline.Tracks.SelectMany(track => track.Clips
                .Where(clip => selection.Contains((track.Id, clip.ClipIndex)) &&
                    Roll.Clips.IndexOf(track.Id, clip.ClipIndex) < 0)
                .Select(clip => (Track: track, Clip: clip))).ToArray();
            Roll.ReferenceTimelineEnd = references.Length == 0 ? 0 :
                references.Max(reference => reference.Clip.StartBeat + reference.Clip.LengthBeats);
            Roll.SetReferenceClips(references);
            RefreshClipName();
        }

        AttachedToVisualTree += (_, _) =>
        {
            timeline.ClipContentChanged += Refresh;
            timeline.ClipSelectionChanged += Refresh;
            Roll.ActiveClipChanged += Refresh;
            Refresh();
        };
        DetachedFromVisualTree += (_, _) =>
        {
            timeline.ClipContentChanged -= Refresh;
            timeline.ClipSelectionChanged -= Refresh;
            Roll.ActiveClipChanged -= Refresh;
        };
    }
}
