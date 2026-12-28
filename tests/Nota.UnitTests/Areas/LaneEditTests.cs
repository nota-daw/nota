// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Application.Editing;
using Nota.Presentation.Arrangement;
using Xunit;

namespace Nota.UnitTests.Areas;

/// <summary>Trim edges, take swipes and linked clip selection (#1247, 039).</summary>
public class LaneEditTests
{
    [Theory]
    [InlineData(1, 5, 3)]       // the right edge stays at 8
    [InlineData(-10, 0, 8)]     // never before the song
    [InlineData(10, 7.5, 0.5)]  // keeps the minimum length
    public void LeftTrimKeepsTheRightEdge(double delta, double start, double length)
    {
        var trim = new ClipTrim(1, 0, true, 4, 4);
        trim.Left(delta, 0.5);
        Assert.Equal((start, length), (trim.Start, trim.Length));
        Assert.Equal((4.0, 4.0), (trim.OriginalStart, trim.OriginalLength));
    }

    [Fact]
    public void TrimsAreMeasuredFromTheOriginalEdges()
    {
        var trim = new ClipTrim(1, 0, false, 4, 4);
        trim.Right(3, 0.25);
        trim.Right(-1, 0.25);
        Assert.Equal((4.0, 3.0), (trim.Start, trim.Length));
        trim.Right(-9, 0.25);
        Assert.Equal((4.0, 0.25), (trim.Start, trim.Length));
        trim.Left(2, 0.25);
        trim.Right(0, 0.25);
        Assert.Equal((4.0, 4.0), (trim.Start, trim.Length));
    }

    [Fact]
    public void TheLeadingEdgeCommitsFirst()
    {
        ClipTrim[] trims = [new(1, 0, true, 0, 4), new(1, 1, true, 4, 4), new(2, 0, true, 2, 4)];
        Assert.Equal([4.0, 2.0, 0.0], ClipTrim.InCommitOrder(trims, rightEdge: true).Select(t => t.Start));
        Assert.Equal([0.0, 2.0, 4.0], ClipTrim.InCommitOrder(trims, rightEdge: false).Select(t => t.Start));
    }

    [Fact]
    public void ATakeSwipeCompsItsOwnTakeInBeatOrder()
    {
        var swipe = new TakeSwipe(4);
        swipe.Press(7, 3, 100, 8);
        Assert.True(swipe.IsActive);
        Assert.False(swipe.Travels(103));
        Assert.False(swipe.ExtendTo(7));
        Assert.Null(swipe.RangeOn(7, 3));
        Assert.True(swipe.Travels(90));
        Assert.True(swipe.ExtendTo(5));
        Assert.False(swipe.ExtendTo(5));
        Assert.True(swipe.Travels(100));   // back over the press is still a swipe
        Assert.Equal((5.0, 8.0), swipe.RangeOn(7, 3));
        Assert.Null(swipe.RangeOn(7, 4));
        Assert.Null(swipe.RangeOn(8, 3));
        Assert.Equal((5.0, 8.0), swipe.Release());
        Assert.False(swipe.IsActive);
    }

    [Fact]
    public void AClickAnEmptyRangeAndACancelledSwipeCompNothing()
    {
        var swipe = new TakeSwipe(4);
        swipe.Press(1, 1, 0, 2);
        Assert.Null(swipe.Release());

        swipe.Press(1, 1, 0, -3);
        swipe.Travels(20);
        Assert.False(swipe.ExtendTo(-1));   // both ends clamp to the song start
        Assert.Null(swipe.Release());

        swipe.Press(1, 1, 0, 2);
        swipe.Travels(20);
        swipe.ExtendTo(6);
        swipe.Cancel();
        Assert.Null(swipe.RangeOn(1, 1));
        Assert.False(swipe.ExtendTo(8));
        Assert.Null(swipe.Release());
    }

    // Tracks 2 and 3 are linked; each clip pairs with the one of the same index.
    private static readonly GroupLink Linked = GroupLink.Build(
        [new(1, -1, true, false, true), new(2, 1, false, false, false), new(3, 1, false, false, false), new(4, -1, false, false, false)]);

    private static IEnumerable<(int track, int clip)> Pair((int track, int clip) c)
        => Linked.Members(c.track).Select(t => (t, c.clip));

    [Fact]
    public void TogglingAClipOffTakesOnlyItsOwnPartners()
    {
        var picks = new ClipSelection();
        Assert.True(picks.Toggle((2, 0), Pair((2, 0))));
        Assert.True(picks.Toggle((2, 1), Pair((2, 1))));
        Assert.True(picks.IsPartner((3, 0)) && picks.IsPartner((3, 1)) && !picks.IsPartner((2, 0)));
        Assert.False(picks.Toggle((2, 0), Pair((2, 0))));
        Assert.Equal([(2, 1), (3, 1)], picks.Order());
    }

    [Fact]
    public void AClipPickedByHandIsNotAPartnerAndStays()
    {
        var picks = new ClipSelection();
        picks.Replace([(2, 0), (3, 0)]);
        picks.AddPartners(Pair((2, 0)));
        Assert.False(picks.IsPartner((3, 0)));
        picks.Toggle((2, 0), Pair((2, 0)));
        Assert.Equal([(3, 0)], picks);
    }

    [Fact]
    public void ChangedLinksDropStalePartnersAndLeaveLonePicksAlone()
    {
        var picks = new ClipSelection();
        picks.Replace([(2, 0), (2, 1)]);
        picks.KeepAlone((2, 1));
        picks.KeepAlone((9, 9));   // not selected
        picks.Reconcile(Pair);
        Assert.Equal([(2, 0), (2, 1), (3, 0)], picks.Order());
        Assert.True(picks.IsPartner((3, 0)) && picks.IsAlone((2, 1)) && !picks.IsAlone((9, 9)));
        picks.Reconcile(_ => []);
        Assert.Equal([(2, 0), (2, 1)], picks.Order());
        picks.Clear();
        Assert.True(picks.Count == 0 && !picks.IsAlone((2, 1)));
    }

    [Fact]
    public void PlacedClipsRelinkFromThePrimaryTrack()
    {
        var picks = new ClipSelection();
        picks.Replace([(2, 0), (3, 0), (3, 5), (4, 0)]);
        picks.Relink(Linked, 3, Pair);
        Assert.Equal([(2, 0)], picks.Where(picks.IsPartner));
        picks.Relink(Linked, 4, Pair);   // no primary in the set: its first selected track leads
        Assert.Equal([(3, 0)], picks.Where(picks.IsPartner));
        picks.Relink(GroupLink.None, 2, Pair);
        Assert.DoesNotContain(picks, picks.IsPartner);
    }

    [Fact]
    public void ASelectionCanBeReplacedFromItself()
    {
        var picks = new ClipSelection();
        picks.Replace([(2, 0), (4, 1)]);
        picks.Replace(picks.Where(c => c.track == 4));
        Assert.Equal([(4, 1)], picks);
    }
}
