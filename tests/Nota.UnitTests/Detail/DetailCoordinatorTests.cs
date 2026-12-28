// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Presentation.Detail;
using Xunit;

namespace Nota.UnitTests.Detail;

public class DetailCoordinatorTests
{
    [Fact]
    public void ArmsBeforeCapturingProtectedSelection()
    {
        var coordinator = new DetailCoordinator();
        var order = new List<string>();
        coordinator.FollowTrack(7, _ => order.Add("arm"), id =>
        {
            order.Add("capture");
            return new(id, DetailSurface.Clip, ProtectSelection: true);
        }, _ => order.Add("apply"));
        Assert.Equal(["arm", "capture"], order);
        Assert.False(coordinator.Following);
    }

    [Fact]
    public void NestedTrackNotificationKeepsOuterGuardAndAppliesOnce()
    {
        var coordinator = new DetailCoordinator();
        int calls = 0;
        coordinator.Follow(() => new(EditorAction.EmptySlot), _ =>
        {
            coordinator.FollowTrack(3, _ => { }, id => new(id, DetailSurface.Floating), _ => calls++);
            Assert.True(coordinator.Following);
            calls++;
        });
        Assert.Equal(2, calls);
        Assert.False(coordinator.Following);
    }

    [Fact]
    public void FailedHostDoesNotKeepGuardOrStaleTarget()
    {
        var coordinator = new DetailCoordinator();
        var clip = new ArrangementClip(2, 8, true);
        DetailDecision Capture() => DetailDecision.FollowClips(new(DetailSurface.Empty, Selected: clip));
        Assert.Throws<InvalidOperationException>(() => coordinator.Follow(Capture, _ => throw new InvalidOperationException()));
        Assert.False(coordinator.Following);
        clip = new(5, 0, true);
        coordinator.Follow(Capture, result => Assert.Equal(clip, result.Target));
    }

    [Fact]
    public void DockingRoundTripUsesOnlyTheCurrentHost()
    {
        var coordinator = new DetailCoordinator();
        var docked = new List<EditorAction>();
        var floating = new List<EditorAction>();
        void Select(DetailSurface surface, List<EditorAction> host) =>
            coordinator.FollowTrack(4, _ => { }, id => new(id, surface), result => host.Add(result.Action));

        Select(DetailSurface.Clip, docked);
        Select(DetailSurface.Floating, floating);
        Select(DetailSurface.Clip, docked);

        Assert.Equal([EditorAction.EmptyClip, EditorAction.EmptyClip], docked);
        Assert.Equal([EditorAction.Keep], floating);
    }
}
