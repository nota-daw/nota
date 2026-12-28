// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Application.Editing;
using Nota.Engine;
using Xunit;

namespace Nota.UnitTests.Editing;

public sealed class EnvelopeSelectionTests
{
    private static readonly EnvelopeBounds Clip = new(8, 0, 1);
    private static readonly AutomationPoint[] Points = [new(1, 0.2f, 0.5f), new(2, 0.6f), new(3, 0.4f, -0.3f), new(5, 0.9f)];

    private static EnvelopeItem[] Items(params int[] selected)
        => Points.Select((p, i) => new EnvelopeItem(p, selected.Contains(i))).ToArray();

    [Fact]
    public void SelectedPointsMoveTogetherAndKeepTheirBends()
    {
        var (items, atLimit) = Items(0, 1).Move(0.5, 0.1, Clip);

        Assert.False(atLimit);
        Assert.Equal([1.5, 2.5, 3, 5], items.Select(i => i.Point.Beat));
        Assert.Equal([0.3, 0.7, 0.4, 0.9], items.Select(i => Math.Round(i.Point.Value, 5)));
        Assert.Equal(Points.Select(p => p.Curve), items.Select(i => i.Point.Curve));
        Assert.Equal([true, true, false, false], items.Select(i => i.Selected));
    }

    [Theory]
    [InlineData(-3, 0, -1, 0)]        // the first point meets the start of the clip
    [InlineData(9, 0, 5, 0)]          // the last one meets its end
    [InlineData(0, 0.9, 0, 0.4)]      // the highest meets the top
    [InlineData(0, -0.9, 0, -0.2)]    // the lowest meets the bottom
    [InlineData(1, 0.9, 1, 0.4)]      // a limit in value does not hold the time
    public void TheGroupStopsAsAWhole(double beats, double value, double movedBeats, double movedValue)
    {
        var (items, atLimit) = Items(0, 1, 2).Move(beats, value, Clip);
        var moved = items.Where(i => i.Selected).Select(i => i.Point).ToArray();

        Assert.True(atLimit);
        for (int i = 0; i < 3; i++)
        {
            Assert.Equal(Points[i].Beat + movedBeats, moved[i].Beat, 6);
            Assert.Equal(Points[i].Value + movedValue, moved[i].Value, 5);
        }
    }

    [Fact]
    public void PassingAnotherPointRemovesNothing()
    {
        var past = Items(1).Move(1.5, 0, Clip).Items;
        Assert.Equal([1, 3, 3.5, 5], past.Select(i => i.Point.Beat));
        Assert.True(past[2].Selected);

        var onto = Items(1).Move(1, 0, Clip).Items;   // onto the next point's time: it stays before it
        Assert.Equal([1, 3, 3, 5], onto.Select(i => i.Point.Beat));
        Assert.True(onto[1].Selected);
    }

    [Fact]
    public void ReadingTheClipAgainKeepsWhatIsStillThere()
    {
        var again = Items(0, 2).Carry([Points[3], Points[2], new(1, 0.25f)]);

        Assert.Equal([1, 3, 5], again.Select(i => i.Point.Beat));
        Assert.Equal([false, true, false], again.Select(i => i.Selected));
    }

    [Fact]
    public void OnlyAsManyEqualPointsStaySelectedAsBefore()
    {
        AutomationPoint twin = new(2, 0.5f);
        var again = new EnvelopeItem[] { new(twin, true), new(twin) }.Carry([twin, twin]);

        Assert.Single(again, i => i.Selected);
    }

    [Fact]
    public void PointsPastTheClipAreNeverSelected()
    {
        var all = Items().Select(new EnvelopeBounds(3, 0, 1), _ => true);

        Assert.Equal([true, true, true, false], all.Select(i => i.Selected));
        Assert.Equal(new EnvelopeSpan(3, 1, 3, 0.2f, 0.6f), all.Span());
        Assert.Null(Items().Span());
    }

    [Fact]
    public void AThousandPointsKeepTheirSpacing()
    {
        var many = Enumerable.Range(0, 1000).Select(i => new EnvelopeItem(new(i * 0.007, (float)(0.5 + 0.4 * Math.Sin(i))), true)).ToArray();
        var moved = many.Move(5, 5, Clip).Items;

        for (int i = 1; i < many.Length; i++)
        {
            Assert.Equal(many[i].Point.Beat - many[i - 1].Point.Beat, moved[i].Point.Beat - moved[i - 1].Point.Beat, 9);
            Assert.InRange(moved[i].Point.Value - moved[i - 1].Point.Value - (many[i].Point.Value - many[i - 1].Point.Value), -0.001, 0.001);
        }
    }
}
