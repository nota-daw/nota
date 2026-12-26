// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Presentation.Devices;
using Xunit;

namespace Nota.UnitTests.Areas;

/// <summary>What tells an effect's graphs that there is something new to draw.</summary>
public sealed class EffectViewsTests
{
    [Fact]
    public void TheFirstInputsAreNewAndTheSameAgainAreNot()
    {
        var last = new LastInputs();
        Assert.True(last.Start().Add(0.0).Add(false).Add((string?)null).Changed);
        Assert.False(last.Start().Add(0.0).Add(false).Add((string?)null).Changed);
        Assert.True(last.Start().Add(0.0).Add(true).Add((string?)null).Changed);
        Assert.True(last.Start().Add(0.0).Add(true).Add("1/8").Changed);
        Assert.False(last.Start().Add(0.0).Add(true).Add("1/8").Changed);
    }

    [Fact]
    public void AChangeIsSeenOnce()
    {
        var last = new LastInputs();
        _ = last.Start().Add(1.0).Changed;
        Assert.True(last.Start().Add(2.0).Changed);
        Assert.False(last.Start().Add(2.0).Changed);
        Assert.True(last.Start().Add(1.0).Changed);
    }

    [Fact]
    public void AReadingThatIsNoNumberIsNotNewForEver()
    {
        var last = new LastInputs();
        _ = last.Start().Add(double.NaN).Changed;
        Assert.False(last.Start().Add(double.NaN).Changed);
    }

    [Fact]
    public void FewerInputsAreAChange()
    {
        var last = new LastInputs();
        _ = last.Start().Add(1.0).Add(2.0).Add("a").Changed;
        Assert.True(last.Start().Add(1.0).Changed);
        Assert.False(last.Start().Add(1.0).Changed);
        Assert.True(last.Start().Add(1.0).Add(2.0).Changed);
    }

    [Fact]
    public void TheSameValuesInOtherRowsAreAChange()
    {
        var last = new LastInputs();
        _ = last.Start().Add([1f, 2f]).Add([3f]).Changed;
        Assert.False(last.Start().Add([1f, 2f]).Add([3f]).Changed);
        Assert.True(last.Start().Add([1f]).Add([2f, 3f]).Changed);
    }
}
