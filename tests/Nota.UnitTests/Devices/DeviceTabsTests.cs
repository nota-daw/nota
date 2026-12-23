// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Presentation.Devices;
using Xunit;

namespace Nota.UnitTests.Devices;

public class DeviceTabsTests
{
    private static readonly string[] Ceiling = ["Level", "Reduction", "Loudness"];
    private static readonly string[] AutoFilter = ["Filter", "Envelope", "LFO"];

    [Fact]
    public void T1_OpensOnTheFirstPageUnlessGivenAnother()
    {
        Assert.Equal(0, new DeviceTabs(Ceiling).Selected);
        Assert.Equal(2, new DeviceTabs(AutoFilter, 2).Selected);
        Assert.Equal(Ceiling, new DeviceTabs(Ceiling).Tabs);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(3)]
    public void T1_RefusesAPageItDoesNotHave(int index)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new DeviceTabs(Ceiling, index));
        var tabs = new DeviceTabs(Ceiling, 1);
        int raised = 0;
        tabs.Changed += _ => raised++;
        Assert.Throws<ArgumentOutOfRangeException>(() => tabs.Select(index));
        Assert.Equal(1, tabs.Selected);
        Assert.Equal(0, raised);
        Assert.Throws<ArgumentException>(() => new DeviceTabs([]));
    }

    [Fact]
    public void T1_EachPickRaisesOnceAfterTheSelectionMoved()
    {
        var tabs = new DeviceTabs(Ceiling);
        var seen = new List<(int Raised, int Selected)>();
        tabs.Changed += i => seen.Add((i, tabs.Selected));
        tabs.Select(1);
        tabs.Select(2);
        tabs.Select(0);
        Assert.Equal([(1, 1), (2, 2), (0, 0)], seen);
    }

    [Fact]
    public void T1_PickingTheOpenPageShowsItAgain()
    {
        var tabs = new DeviceTabs(AutoFilter);
        tabs.Select(2);
        int raised = 0;
        tabs.Changed += _ => raised++;
        tabs.Select(2);
        Assert.Equal(1, raised);
        Assert.Equal(2, tabs.Selected);
    }

    [Fact]
    public void T1_SubscribersRunInTheOrderTheyJoined()
    {
        var tabs = new DeviceTabs(Ceiling);
        var order = new List<string>();
        tabs.Changed += _ => order.Add("frame");
        tabs.Changed += _ => order.Add("device");
        tabs.Select(1);
        Assert.Equal(["frame", "device"], order);
    }

    [Fact]
    public void T1_TwoCardsKeepTheirOwnPage()
    {
        var ceiling = new DeviceTabs(Ceiling);
        var filter = new DeviceTabs(AutoFilter);
        int filterRaised = 0;
        filter.Changed += _ => filterRaised++;
        ceiling.Select(2);
        Assert.Equal(2, ceiling.Selected);
        Assert.Equal(0, filter.Selected);
        Assert.Equal(0, filterRaised);
    }
}
