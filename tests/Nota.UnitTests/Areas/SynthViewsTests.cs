// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Application;
using Xunit;

namespace Nota.UnitTests.Areas;

/// <summary>What tells an instrument's graphs that there is something new to draw.</summary>
public sealed class SynthViewsTests
{
    [Fact]
    public void AReadingLikeTheLastOneIsNotNews()
    {
        var snapshot = new PendulumModel.Snapshot();
        var scope = new float[PendulumModel.ScopeLength];
        PendulumModel.Parse(scope, snapshot);
        int first = snapshot.Revision;
        PendulumModel.Parse(scope, snapshot);
        Assert.Equal(first, snapshot.Revision);

        scope[4] = 0.25f;   // the place in the bar
        PendulumModel.Parse(scope, snapshot);
        Assert.Equal(first + 1, snapshot.Revision);
        Assert.Equal(0.25, snapshot.BarPos);
    }

    [Fact]
    public void AReadingAfterASimulatedOneIsTakenInFull()
    {
        var snapshot = new PendulumModel.Snapshot();
        var scope = new float[PendulumModel.ScopeLength];
        scope[4] = 0.25f;
        PendulumModel.Parse(scope, snapshot);
        PendulumModel.Parse([], snapshot);   // in a rack chain there is no telemetry: the card moves the balls itself
        Assert.False(snapshot.Live);
        snapshot.BarPos = 0.9;
        snapshot.Touch();
        int simulated = snapshot.Revision;

        PendulumModel.Parse(scope, snapshot);
        Assert.Equal(0.25, snapshot.BarPos);
        Assert.True(snapshot.Revision > simulated);
    }
}
