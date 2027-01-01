// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Application.Controllers;
using Nota.Presentation.OnScreenController;
using Xunit;

namespace Nota.UnitTests.OnScreenController;

public sealed class ControllerFocusModelTests
{
    private readonly ControllerFocusModel _model = new();
    private readonly List<int> _left = [];
    private int _changed, _stepped;

    public ControllerFocusModelTests()
    {
        _model.Leaving += _left.Add;
        _model.Changed += () => _changed++;
        _model.Stepped += () => _stepped++;
        // 1: an arpeggiator, a synth with three pages, a reverb. 2: audio with a reverb. 3: nothing.
        _model.Update([Synth(1), new(2, [Fx(2, 0, 22)]), new(3, [])]);
    }

    private static DeviceAddress Audio(int track, int index) => new(track, FocusSection.Audio, index);
    private static FocusDevice Fx(int track, int index, ulong identity) => new(Audio(track, index), 2, identity);
    private static FocusTrack Synth(int id) => new(id,
        [new(new(id, FocusSection.Midi, 0), 1, 10), new(DeviceAddress.Instrument(id), 3, 11), Fx(id, 0, 12)]);

    private (int, DeviceAddress?, int) Shown => (_model.TrackId, _model.Device, _model.Page);

    [Fact]
    public void StartsOnTheFirstTracksInstrument() => Assert.Equal((1, DeviceAddress.Instrument(1), 0), Shown);

    [Fact]
    public void StepsStopAtTheEnds()
    {
        Assert.False(_model.CanStepTrack(-1));
        _model.StepTrack(-1);
        Assert.Equal(1, _model.TrackId);
        _model.StepPage(1);
        _model.StepPage(1);
        Assert.False(_model.CanStepPage(1));
        _model.StepPage(1);
        Assert.Equal(2, _model.Page);
        _model.StepDevice(1);
        Assert.Equal((1, Audio(1, 0), 0), Shown);   // a new device opens on its first page
        Assert.False(_model.CanStepDevice(1));
        _model.StepTrack(1);
        Assert.Equal((2, Audio(2, 0), 0), Shown);   // no instrument: the first device
        _model.StepTrack(1);
        Assert.Equal((3, null, 0), Shown);
        Assert.False(_model.CanStepTrack(1) || _model.CanStepDevice(1) || _model.CanStepPage(1));
        Assert.Equal([1, 2], _left);
    }

    [Fact]
    public void WithFollowOnBothSidesMoveTogether()
    {
        _model.StepPage(1);
        _model.StepPage(9);   // nowhere to go: nothing to follow
        Assert.Equal(1, _stepped);
        _model.Take(2, null, null);
        Assert.Equal((2, Audio(2, 0), 0), Shown);
        _model.Take(1, Audio(1, 0), 1);   // the page comes from a hardware controller
        Assert.Equal((1, Audio(1, 0), 1), Shown);
        Assert.Equal(1, _stepped);        // what comes from Nota is not sent back
    }

    [Fact]
    public void WithoutHardwareThePageIsKept()
    {
        _model.StepPage(2);
        _model.Take(1, DeviceAddress.Instrument(1), null);
        _model.Take(1, null, null);   // Nota has the track selected and no device
        Assert.Equal((1, DeviceAddress.Instrument(1), 2), Shown);
        _model.Take(1, Audio(1, 0), null);
        Assert.Equal(0, _model.Page);
    }

    [Fact]
    public void WithFollowOffItKeepsItsOwn()
    {
        _model.SetFollow(false);
        _model.Take(2, Audio(2, 0), 1);
        Assert.Equal(1, _model.TrackId);
        _model.StepDevice(1);
        Assert.Equal(0, _stepped);
        _model.SetFollow(true);
        Assert.Equal((2, Audio(2, 0), 1), Shown);
    }

    [Fact]
    public void ADeviceInARackIsShownAsItsRack()
    {
        _model.Take(1, new(1, FocusSection.Audio, 0, new RackPath(1, 2)), null);
        Assert.Equal(Audio(1, 0), _model.Device);
    }

    [Fact]
    public void ARemovedTrackGivesWayToItsNeighbour()
    {
        _model.StepTrack(1);
        _model.Update([Synth(1), new(3, [])]);
        Assert.Equal(3, _model.TrackId);
        _model.Update([Synth(1)]);
        Assert.Equal(1, _model.TrackId);
        _model.Update([]);
        Assert.Equal((0, null, 0), Shown);
        Assert.Equal([1, 2, 3, 1], _left);
        _model.Update([Synth(8)]);   // another project
        Assert.Equal((8, DeviceAddress.Instrument(8), 0), Shown);
    }

    [Fact]
    public void AMovedDeviceIsFollowedAndARemovedOneIsLeft()
    {
        _model.Update([new(1, [new(DeviceAddress.Instrument(1), 3, 11), Fx(1, 0, 12), Fx(1, 1, 13)])]);
        _model.StepDevice(2);
        _model.StepPage(1);
        Assert.Equal((1, Audio(1, 1), 1), Shown);
        _model.Update([new(1, [new(DeviceAddress.Instrument(1), 3, 11), Fx(1, 0, 13)])]);
        Assert.Equal((1, Audio(1, 0), 1), Shown);
        _model.Update([new(1, [new(DeviceAddress.Instrument(1), 3, 11)])]);
        Assert.Equal((1, DeviceAddress.Instrument(1), 0), Shown);
    }

    [Fact]
    public void FewerPagesClampThePage()
    {
        _model.StepPage(2);
        _model.Update([new(1, [new(DeviceAddress.Instrument(1), 2, 11)])]);
        Assert.Equal(1, _model.Page);
    }

    [Fact]
    public void NothingIsRaisedWhenNothingChanged()
    {
        int before = _changed;
        _model.Update([Synth(1), new(2, [Fx(2, 0, 22)]), new(3, [])]);
        _model.Take(1, DeviceAddress.Instrument(1), 0);
        Assert.Equal(before, _changed);
        Assert.Empty(_left);
    }

    private static FocusDevice Mix(int track) => new(new(track, FocusSection.Track, 0), 1, ulong.MaxValue);

    // specs/163: every track has an entry of its own before its devices.
    [Fact]
    public void ATrackWithoutAnInstrumentOpensOnItself()
    {
        _model.Update([Synth(1) with { Devices = [Mix(1), .. Synth(1).Devices] }, new(2, [Mix(2), Fx(2, 0, 22)]), new(3, [Mix(3)])]);
        Assert.Equal((1, DeviceAddress.Instrument(1), 0), Shown);
        _model.StepTrack(1);
        Assert.Equal((2, Mix(2).Address, 0), Shown);
        _model.Take(2, Audio(2, 0), null);   // the device Nota selects by itself there
        Assert.Equal(Mix(2).Address, _model.Device);
        _model.StepDevice(1);
        Assert.Equal(Audio(2, 0), _model.Device);
        _model.StepTrack(1);
        Assert.Equal((3, Mix(3).Address, 0), Shown);
    }

    [Fact]
    public void TheTrackEntryGivesWayToADevicePickedInNota()
    {
        _model.Update([new(2, [Mix(2), Fx(2, 0, 22), Fx(2, 1, 23)])]);
        Assert.Equal(Mix(2).Address, _model.Device);
        _model.Take(2, Audio(2, 0), null);
        _model.Take(2, Audio(2, 1), null);
        Assert.Equal(Audio(2, 1), _model.Device);
    }
}
