// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// What the audio clip editor and the arrangement show each other (specs/148): the editor's
// playhead moves the transport, and the clip on the timeline follows a drag of its Volume or ADSR
// before it lands.

using System;
using Nota.Application.Editing;
using Nota.Engine;

namespace Nota.App;

internal static class ClipEditorLink
{
    public static void Connect(AudioClipEditorView editor, ArrangementView timeline, Transport transport, int trackId, int clipIndex)
    {
        editor.Seek = beat =>
        {
            transport.Seek(Math.Max(0, beat));
            timeline.SetPlayhead(Math.Max(0, beat));
        };
        editor.ShapeShown = (volume, adsr) => ShowShape(timeline, trackId, clipIndex, volume, adsr);
    }

    /// <summary>Draws an audio clip with this shape until the clips are read again.</summary>
    public static void ShowShape(ArrangementView timeline, int trackId, int clipIndex, AutomationPoint[] volume, ClipAdsrSettings adsr)
    {
        if (timeline.FindClipVM(trackId, clipIndex) is { IsMidi: false } clip && clip.SetShape(volume, adsr)) timeline.RepaintLanes();
    }
}
