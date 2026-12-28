// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Presentation.Detail;
using Xunit;

namespace Nota.UnitTests.Detail;

public class DetailSelectionTests
{
    static readonly ArrangementClip Midi = new(4, 2, true);

    [Fact]
    public void D1_DevicesPreparesSlotWithoutSwitching()
    {
        var slot = new SessionSlot(4, 2, true);
        var result = DetailDecision.FollowSessionSlot(new(DetailSurface.Devices, 4, slot, false));
        Assert.Equal(EditorAction.PrepareSlot, result.Action);
        Assert.Equal(slot, result.Target);
        Assert.Equal(4, result.SelectTrack);
        Assert.NotEqual<DetailTarget>(Midi, result.Target);
    }

    [Theory]
    [InlineData(DetailSurface.Clip)]
    [InlineData(DetailSurface.Pattern)]
    [InlineData(DetailSurface.Empty)]
    public void D2_EmptySlotClearsEditorAndPattern(DetailSurface surface)
    {
        var result = DetailDecision.FollowSessionSlot(new(surface, 4, null, true));
        Assert.True(result.Reset);
        Assert.Equal(EditorAction.EmptySlot, result.Action);
        Assert.Null(result.SelectTrack);
        Assert.Null(result.Target);
    }

    [Theory]
    [InlineData(false, EditorAction.Clip)]
    [InlineData(true, EditorAction.Pattern)]
    public void D3_PatternRequiresMidi(bool midi, EditorAction action)
    {
        var clip = Midi with { Midi = midi };
        var result = DetailDecision.FollowTrack(new(4, DetailSurface.Pattern, Selected: clip));
        Assert.Equal(action, result.Action);
        Assert.Equal(clip, result.Target);
        Assert.Equal(midi ? EditorAction.ShowSlotThenPattern : EditorAction.ShowSlot, DetailDecision.FollowSessionSlot(
            new(DetailSurface.Pattern, 4, new SessionSlot(4, 2, midi), true)).Action);
    }

    [Fact]
    public void D4_ActiveMidiSetKeepsEditor()
    {
        Assert.Equal(DetailDecision.Keep, DetailDecision.FollowTrack(
            new(4, DetailSurface.Clip, ProtectSelection: true)));
    }

    [Fact]
    public void D5_FloatingPaneClearsAndDevicesFollow()
    {
        var result = DetailDecision.FollowTrack(new(4, DetailSurface.Floating));
        Assert.True(result.Reset);
        Assert.Equal(4, result.DeviceTrack);
        Assert.Equal(EditorAction.Keep, result.Action);
    }

    [Fact]
    public void D6_FirstMidiIsOnlyAFallback()
    {
        var track = new TrackSelection(4, DetailSurface.Clip, FirstMidi: Midi);
        Assert.Equal(Midi, DetailDecision.FollowTrack(track).Target);
        Assert.Equal(EditorAction.Keep, DetailDecision.FollowTrack(track with { EditorOnScreen = true }).Action);
        var selected = Midi with { Index = 8 };
        Assert.Equal(selected, DetailDecision.FollowTrack(track with { Selected = selected }).Target);
        Assert.Equal(EditorAction.EmptyClip, DetailDecision.FollowTrack(track with { FirstMidi = null }).Action);
    }

    [Fact]
    public void SessionDoesNotFallBackToArrangement()
    {
        var result = DetailDecision.FollowTrack(new(4, DetailSurface.Clip, Session: true, FirstMidi: Midi));
        Assert.Equal(EditorAction.EmptySlot, result.Action);
    }

    [Fact]
    public void TrackModeReconcilesAfterSplitAndFollowsNewIndex()
    {
        var clips = new ClipSelection(DetailSurface.Clip, MidiVisible: true, TrackMode: true);
        Assert.Equal(EditorAction.SyncTrack, DetailDecision.FollowClips(clips).Action);
        Assert.Equal(EditorAction.FocusTrack, DetailDecision.FollowClips(clips with { Selected = Midi }).Action);
        Assert.Equal(EditorAction.SyncTrack, DetailDecision.FollowClips(clips with { Selected = Midi with { Midi = false } }).Action);
    }

    [Fact]
    public void MultiEditorNarrowsOnlyToOneMidiClip()
    {
        var clips = new ClipSelection(DetailSurface.Clip, MidiVisible: true, MultiEditor: true, SingleMidi: Midi);
        Assert.Equal(Midi, DetailDecision.FollowClips(clips).Target);
        Assert.Equal(DetailDecision.Keep, DetailDecision.FollowClips(clips with { Multiple = true, SingleMidi = null }));
    }
}
