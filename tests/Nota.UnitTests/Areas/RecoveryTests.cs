// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Application;
using Nota.Presentation;
using Nota.Presentation.Shell;
using Xunit;

namespace Nota.UnitTests.Areas;

/// <summary>Version restore and crash recovery decisions (#1247, 016).</summary>
public class RecoveryTests
{
    private static HistoryRow Row(bool isHead, bool canOpen) => new(
        new ProjectVersion("v1", null, DateTimeOffset.UnixEpoch, null, null, false, "1.0", 1, 0, canOpen),
        isHead, 0, [], [], false, false, 1);

    [Fact]
    public void R1_AnOlderVersionThisBuildOpensCanBeSwitchedTo()
        => Assert.True(Row(isHead: false, canOpen: true).CanSwitch);

    [Fact]
    public void R1_TheCurrentVersionIsNotSwitchedToAgain()
        => Assert.False(Row(isHead: true, canOpen: true).CanSwitch);

    [Fact]
    public void R1_AVersionSavedByANewerNotaIsNotSwitchedTo()
        => Assert.False(Row(isHead: false, canOpen: false).CanSwitch);

    [Fact]
    public void R1_ASecondRunWhileOneHoldsThePassIsTurnedAway()
    {
        var gate = new OneAtATime();
        using var first = gate.TryEnter();
        Assert.NotNull(first);
        Assert.Null(gate.TryEnter());
        Assert.True(gate.Running);
    }

    [Fact]
    public void R1_TheNextRunGoesThroughOnceTheFirstEnds()
    {
        var gate = new OneAtATime();
        var first = gate.TryEnter()!;
        first.Dispose();
        first.Dispose();   // ending twice doesn't free a pass someone else holds
        using var second = gate.TryEnter();
        Assert.NotNull(second);
        first.Dispose();
        Assert.True(gate.Running);
        Assert.Null(gate.TryEnter());
    }

    [Theory]
    [InlineData(true, true, RecoveryOffer.Welcome)]
    [InlineData(true, false, RecoveryOffer.Welcome)]
    [InlineData(false, true, RecoveryOffer.Dialog)]
    [InlineData(false, false, RecoveryOffer.None)]
    public void R2_ALaunchOffersRecoveryInTheLauncherOrElseItsOwnDialog(bool welcome, bool pending, RecoveryOffer expected)
        => Assert.Equal(expected, Recoveries.AtLaunch(welcome, pending));
}
