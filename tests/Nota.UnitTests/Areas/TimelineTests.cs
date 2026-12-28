// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Presentation.Arrangement;
using Xunit;

namespace Nota.UnitTests.Areas;

public sealed class TimelineTests
{
    private sealed class Axis(bool mapped) : ITimelineAxis
    {
        public bool IsMapped => mapped;
        // 60 BPM up to beat 8, 120 BPM after it.
        public double Seconds(double beat) => beat <= 8 ? beat : 8 + (beat - 8) / 2;
        public double Beat(double seconds) => seconds <= 8 ? seconds : 8 + (seconds - 8) * 2;
    }

    private readonly record struct Track(int Id, int Parent = -1, bool Group = false);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ZoomKeepsTheAnchorWhereItIs(bool mapped)
    {
        var axis = new Axis(mapped);
        var view = new TimelineViewport(axis);
        view.Show(28, 6);
        double X(double beat) => mapped ? (axis.Seconds(beat) - axis.Seconds(view.ScrollBeats)) * view.PixelsPerSecond : (beat - view.ScrollBeats) * view.PixelsPerBeat;
        double before = X(12);
        foreach (double factor in new[] { 1.25, 1.25, 0.8, 0.5 })
        {
            Assert.True(view.ZoomAt(factor, 12));
            Assert.Equal(before, X(12), 6);
        }
        Assert.Equal(view.ScrollBeats, view.ScrollFor(12, before), 6);
    }

    [Fact]
    public void ZoomStopsAtItsLimits()
    {
        var view = new TimelineViewport(new Axis(false));
        view.Show(1e9, 3);
        Assert.Equal(TimelineViewport.MaxPixelsPerBeat, view.PixelsPerBeat);
        Assert.False(view.ZoomAt(2, 10));
        Assert.Equal(3, view.ScrollBeats);
    }

    [Theory]
    [InlineData(false, 64 - 280 / 28.0)]
    [InlineData(true, 54)]   // 280 px are 5 seconds, 10 beats at the project's end
    public void ScrollStopsAtTheEndOfTheProject(bool mapped, double last)
    {
        var view = new TimelineViewport(new Axis(mapped));
        view.Show(28, 100);
        Assert.True(view.Fit(64, 280));
        Assert.Equal(last, view.ScrollBeats, 6);
        Assert.False(view.ScrollTo(200));
        view.ScrollBy(-1e-7);
        Assert.NotEqual(last, view.ScrollBeats);
        view.ScrollBy(-100);
        Assert.Equal(0, view.ScrollBeats);
        Assert.False(view.Fit(64, 280));
    }

    [Fact]
    public void ATakenOverScaleMayLieOutsideTheZoomLimits()
    {
        var view = new TimelineViewport(new Axis(true));
        view.KeepScale(4, 5);
        Assert.Equal((2, 5), (view.PixelsPerBeat, view.ScrollBeats));
    }

    [Fact]
    public void RowsAreFoundByTheirOwnHeights()
    {
        var rows = new RowLayout(54);
        rows.Rebuild(3, i => new[] { 26.0, 54, 100 }[i]);
        Assert.Equal((0, 26, 80, 180, 234), (rows.Top(0), rows.Top(1), rows.Top(2), rows.Total, rows.Top(4)));
        Assert.Equal((-1, 0, 1, 2, -1), (rows.At(-1), rows.At(25.9), rows.At(26), rows.At(179), rows.At(180)));
        Assert.Equal((0, 2), (rows.AtClamped(-5), rows.AtClamped(500)));
        Assert.Equal((0, 1, 1, 3), (rows.GapAt(5), rows.GapAt(20), rows.GapAt(30), rows.GapAt(500)));
        Assert.Equal((0, 2, -1), (rows.SeamAt(28, 3), rows.SeamAt(179, 3), rows.SeamAt(40, 3)));
    }

    [Fact]
    public void ARemovedRowIsNoLongerFound()
    {
        var rows = new RowLayout(54);
        rows.Rebuild(3, _ => 50);
        rows.Rebuild(2, _ => 50);
        Assert.Equal((2, 100, -1, 1), (rows.Count, rows.Total, rows.At(120), rows.AtClamped(120)));
        rows.Rebuild(0, _ => 50);
        Assert.Equal((-1, -1, 0), (rows.At(0), rows.AtClamped(0), rows.GapAt(10)));
    }

    [Fact]
    public void GroupsComeRightBeforeTheirTracks()
    {
        Track[] tracks = [new(1, 4), new(2), new(3, 9), new(4, -1, true), new(5, 4, true), new(6, 5), new(7, 2)];
        var outline = new TrackOutline<Track>(tracks, t => t.Id, t => t.Parent, t => t.Group);
        // 3 names a missing parent and 7 a track that is no group: both are top level.
        Assert.Equal([(2, 0, -1), (3, 0, -1), (4, 0, -1), (1, 1, 4), (5, 1, 4), (6, 2, 5), (7, 0, -1)],
            outline.Rows().Select(r => (r.Item.Id, r.Depth, r.ParentId)));
        Assert.Equal([2, 3, 4, 7], outline.Rows(id => id == 4).Select(r => r.Item.Id));
        Assert.Equal([1, 6], outline.TracksIn(4).Select(t => t.Id));
    }

    [Fact]
    public void OnlyTheFirstOfTouchingClipsHeadsTheRun()
        => Assert.Equal([false, true, true, false], ClipRuns.Heads([(4, 4), (0, 4), (9, 2), (10, 4)]));
}
