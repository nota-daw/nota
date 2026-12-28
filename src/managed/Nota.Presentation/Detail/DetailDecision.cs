// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.Presentation.Detail;

public enum EditorAction
{
    Keep, Clip, Pattern, PrepareSlot, ShowSlot, ShowSlotThenPattern, EmptySlot, EmptyClip, BuildMidi, FocusTrack, SyncTrack
}

public readonly record struct DetailDecision(EditorAction Action, DetailTarget? Target = null,
    bool Reset = false, int? DeviceTrack = null, bool ShowDevices = false, int? SelectTrack = null)
{
    public static DetailDecision Keep => default;

    public static DetailDecision FollowTrack(TrackSelection track)
    {
        if (track.ProtectSelection) return Keep;

        bool tab = IsEditorTab(track.Surface);
        var result = new DetailDecision(EditorAction.Keep, Reset: !track.OwnsEditor,
            DeviceTrack: track.TrackId, ShowDevices: !tab);
        if (!tab) return result;
        if (track.Selected is { } target)
            return result with { Action = Open(track.Surface, target), Target = target };
        if (track.Session) return result with { Action = EditorAction.EmptySlot };
        if (track.EditorOnScreen) return result;
        return track.FirstMidi is { } first
            ? result with { Action = EditorAction.BuildMidi, Target = first }
            : result with { Action = EditorAction.EmptyClip };
    }

    public static DetailDecision FollowSessionSlot(SlotSelection selection)
    {
        int? select = selection.TrackSelected ? null : selection.TrackId;
        if (selection.Slot is not { } slot)
            return IsEditorTab(selection.Surface)
                ? new(EditorAction.EmptySlot, Reset: true, SelectTrack: select)
                : new(EditorAction.Keep, SelectTrack: select);

        var action = selection.Surface switch
        {
            DetailSurface.Devices => EditorAction.PrepareSlot,
            DetailSurface.Pattern when slot.Midi => EditorAction.ShowSlotThenPattern,
            _ => EditorAction.ShowSlot
        };
        return new(action, slot, SelectTrack: select);
    }

    public static DetailDecision FollowClips(ClipSelection clips)
    {
        if (clips.Surface == DetailSurface.Empty)
            return clips.Selected is { } target ? new(EditorAction.Clip, target) : Keep;
        if (!clips.MidiVisible || clips.Multiple) return Keep;
        if (clips.TrackMode)
            return clips.Selected is { Midi: true } midi
                ? new(EditorAction.FocusTrack, midi) : new(EditorAction.SyncTrack);
        return clips.MultiEditor && clips.SingleMidi is { } single
            ? new(EditorAction.BuildMidi, single) : Keep;
    }

    static bool IsEditorTab(DetailSurface surface) =>
        surface is DetailSurface.Clip or DetailSurface.Pattern or DetailSurface.Empty;

    static EditorAction Open(DetailSurface surface, DetailTarget target) =>
        surface == DetailSurface.Pattern && target.Midi ? EditorAction.Pattern : EditorAction.Clip;
}
