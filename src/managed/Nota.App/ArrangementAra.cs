// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// ARA plug-ins on the arrangement's audio clips (specs/155): the clip menu's items, and the marks
// that follow what the plug-ins report.

using System;
using System.Collections.Generic;
using Avalonia.Controls;
using Nota.Application.Localization;

namespace Nota.App;

internal sealed class ArrangementAra
{
    private int _revision;

    /// <summary>The installed ARA plug-ins, each opening the clip's track in it (track id, clip index).</summary>
    public Func<int, int, IReadOnlyList<Control>>? EditInItems;
    /// <summary>The notes the track's plug-in found, or null.</summary>
    public Func<int, int, Control?>? PluginNotesItem;

    public void AddEditIn(List<Control> menu, int trackId, int clipIndex)
    {
        if (EditInItems?.Invoke(trackId, clipIndex) is not { Count: > 0 } editors) return;
        var editIn = MenuKit.Item(Loc.T("device.ara.edit_in"), GlyphKind.Ara);
        foreach (var editor in editors) editIn.Items.Add(editor);
        menu.Add(editIn);
    }

    public void AddPluginNotes(MenuItem convert, int trackId, int clipIndex)
    {
        if (PluginNotesItem?.Invoke(trackId, clipIndex) is not { } notes) return;
        convert.Items.Add(notes);
        convert.Items.Add(new Separator());
    }

    /// <summary>On the UI tick: reads the clips' state again if a plug-in reported something, and redraws the
    /// lanes when one looks different.</summary>
    public void Follow(int revision, Nota.Engine.TrackCollection tracks, IEnumerable<ArrangementView.TrackVM> rows, Control lanes)
    {
        if (revision == _revision) return;
        _revision = revision;
        bool changed = false;
        foreach (var row in rows)
        {
            if (tracks.FindById(row.Id) is not { } track) continue;
            foreach (var clip in row.Clips)
            {
                if (clip.IsMidi || clip.ClipIndex < 0) continue;
                var info = track.GetAraClipInfo(clip.ClipIndex);
                changed |= info != clip.Ara;
                clip.Ara = info;
            }
        }
        if (changed) lanes.InvalidateVisual();
    }
}
