// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Presentation.Arrangement;
using Xunit;

namespace Nota.UnitTests.Areas;

public sealed class AutomationTests
{
    private readonly record struct Lane(int Track, string Parameter);

    [Fact]
    public void AGestureHoldsOnlyTheLaneItWasPressedOn()
    {
        var hold = new LaneHold<Lane>();
        Assert.False(hold.Holds(default));
        hold.Press(new(1, "pan"));
        Assert.True(hold.Holds(new(1, "pan")));
        Assert.False(hold.Holds(new(1, "volume")));
        Assert.False(hold.Holds(new(2, "pan")));
        hold.Release();
        Assert.False(hold.Holds(new(1, "pan")));
    }

    [Fact]
    public void OnlyTheFirstWriteOfAGestureTakesAnUndoStep()
    {
        var hold = new LaneHold<Lane>();
        hold.Press(new(1, "pan"));
        Assert.False(hold.HasWritten);
        Assert.True(hold.FirstWrite());
        Assert.False(hold.FirstWrite());
        Assert.True(hold.HasWritten);
        hold.Release();
        hold.Press(new(1, "pan"));
        Assert.True(hold.FirstWrite());
    }
}
