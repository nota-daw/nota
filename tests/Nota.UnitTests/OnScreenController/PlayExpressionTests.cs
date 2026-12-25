// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Presentation.OnScreenController;
using Xunit;

namespace Nota.UnitTests.OnScreenController;

public sealed class PlayExpressionTests
{
    private readonly List<(int Track, int Controller, float Value)> _sent = [];
    private readonly PlayExpression _play;

    public PlayExpressionTests() => _play = new((track, controller, value) => _sent.Add((track, controller, value)));

    [Fact]
    public void EachControlPlaysTheShownTrack()
    {
        _play.SetTrack(3);
        _play.SetBend(-0.5);
        _play.SetMod(0.25);
        _play.SetSustain(true);
        Assert.Equal([(3, 128, -0.5f), (3, 1, 0.25f), (3, 64, 1f)], _sent);
    }

    [Fact]
    public void LeavingATrackCentresTheWheelAndLiftsThePedalThere()
    {
        _play.SetTrack(3);
        _play.SetBend(1);
        _play.SetSustain(true);
        _sent.Clear();
        _play.SetTrack(4);
        Assert.Equal([(3, 128, 0f), (3, 64, 0f)], _sent);
        Assert.Equal((0.0, false), (_play.Bend, _play.Sustain));
    }

    [Fact]
    public void LeavingATrackOrAProjectEndsWhatTheHandsHold()
    {
        int left = 0;
        _play.Left += () => left++;
        _play.SetTrack(3);
        _play.SetTrack(3);
        _play.SetTrack(4);
        _play.Forget();
        Assert.Equal(3, left);
    }

    [Fact]
    public void ModulationStaysWithItsTrack()
    {
        _play.SetTrack(3);
        _play.SetMod(0.7);
        _play.SetTrack(4);
        Assert.Equal(0, _play.Mod);
        _sent.Clear();
        _play.SetTrack(3);
        Assert.Equal(0.7, _play.Mod);
        Assert.Empty(_sent);
    }

    [Fact]
    public void AHeldWheelRepeatsItsValueUntilItIsLetGo()
    {
        _play.SetTrack(3);
        _play.Touch(PlayExpression.PitchWheel, true);
        _play.SetBend(1);
        _play.Hold();
        _play.SetBend(0);
        _play.Touch(PlayExpression.PitchWheel, false);
        _play.Hold();
        Assert.Equal([(3, 128, 0f), (3, 128, 1f), (3, 128, 1f), (3, 128, 0f)], _sent);
    }

    [Fact]
    public void NothingIsSentWithoutATrackOrAChange()
    {
        _play.SetBend(1);
        _play.SetMod(1);
        _play.SetSustain(true);
        _play.SetTrack(3);
        _play.SetBend(0);
        _play.SetMod(0);
        _play.SetSustain(false);
        Assert.Empty(_sent);
    }

    [Fact]
    public void AnotherProjectStartsAtRest()
    {
        _play.SetTrack(3);
        _play.SetMod(0.7);
        _play.SetBend(0.5);
        _play.SetSustain(true);
        _sent.Clear();
        _play.Forget();
        Assert.Equal((0.0, 0.0, false), (_play.Bend, _play.Mod, _play.Sustain));
        Assert.Empty(_sent);
    }
}
