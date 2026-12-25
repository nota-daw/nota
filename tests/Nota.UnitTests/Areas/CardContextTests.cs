// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Presentation.Devices;
using Xunit;

namespace Nota.UnitTests.Areas;

public class CardContextTests
{
    [Fact]
    public void OneTickReachesEachCardOnceInPhaseOrder()
    {
        var host = new CardRefreshHost();
        var ran = new List<string>();
        foreach (string name in new[] { "a", "b" })
        {
            var card = host.Open();
            card.AddFollower(() => ran.Add(name + ".follower"));
            card.SetVisual(() => ran.Add(name + ".replaced"));
            card.SetVisual(() => ran.Add(name + ".visual"));
            card.AddParameter(() => ran.Add(name + ".parameter"));
            card.Add(() => ran.Add(name + ".device"));
        }
        host.Tick();
        Assert.Equal(["a.device", "b.device", "a.parameter", "b.parameter", "a.visual", "b.visual", "a.follower", "b.follower"], ran);

        ran.Clear();
        host.SyncParameters();
        Assert.Equal(["a.parameter", "b.parameter"], ran);
    }

    [Fact]
    public void ReplacedCardsReceiveNothingAndCannotJoinTheNewOnes()
    {
        var host = new CardRefreshHost();
        int old = 0, late = 0, current = 0;
        var shown = host.Open();
        var silent = host.Open();   // registered nothing before it was replaced
        shown.Add(() => old++);
        host.Tick();
        host.Clear();
        host.Open().Add(() => current++);
        foreach (var card in new[] { shown, silent })
        {
            card.Add(() => late++);
            card.AddParameter(() => late++);
            card.AddFollower(() => late++);
            card.SetVisual(() => late++);
        }
        host.Tick();
        host.SyncParameters();
        Assert.Equal((1, 0, 1), (old, late, current));
        Assert.True(shown.IsRetired);
        Assert.True(silent.IsRetired);
        silent.Tick();
        Assert.Equal(0, late);
    }

    [Fact]
    public void ReplacingTheCardsInsideATickStopsTheOldOnesAndStartsTheNewNextTime()
    {
        var host = new CardRefreshHost();
        int after = 0, fresh = 0;
        var first = host.Open();
        first.Add(() => { host.Clear(); host.Open().Add(() => fresh++); });
        first.Add(() => after++);
        host.Open().SetVisual(() => after++);
        host.Tick();
        Assert.Equal((0, 0), (after, fresh));
        host.Tick();
        Assert.Equal((0, 1), (after, fresh));
    }

    [Fact]
    public void RepeatedRebuildsKeepOneCallbackPerCard()
    {
        var host = new CardRefreshHost();
        int ran = 0;
        for (int i = 0; i < 100; i++)
        {
            host.Clear();
            host.Open().Add(() => ran++);
        }
        host.Tick();
        Assert.Equal(1, ran);
    }

    [Fact]
    public void APageBuiltDuringATickRefreshesWithItsCard()
    {
        var card = new CardRefresh();
        int page = 0;
        bool built = false;
        card.Add(() => { if (built) return; built = true; card.Add(() => page++); });
        card.Tick();
        card.Tick();
        Assert.Equal(2, page);
        card.Retire();
        card.Tick();
        Assert.Equal(2, page);
    }
}
