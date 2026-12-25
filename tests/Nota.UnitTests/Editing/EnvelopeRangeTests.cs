// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Application.Editing;
using Nota.Engine;
using Xunit;

namespace Nota.UnitTests.Editing;

public sealed class EnvelopeRangeTests
{
    private const double Gap = ControllerStroke.Junction;
    private static readonly EnvelopeBounds Clip = new(8, 0, 1);
    private static readonly AutomationPoint[] Points = [new(0, 0.9f, 0.6f), new(4, 0.2f, -0.5f), new(6, 0.7f, 0.3f), new(8, 0.4f)];

    private static EnvelopeItem[] Items(params AutomationPoint[] points) => points.Select(p => new EnvelopeItem(p)).ToArray();
    private static double At(IEnumerable<EnvelopeItem> items, double beat, double empty = 1) => AutomationRangeShift.ValueAt(items.Points(), beat, empty);

    private static void SameOutside(EnvelopeItem[] was, EnvelopeItem[] now, EnvelopeRange range)
    {
        for (double beat = 0; beat <= 8; beat += 0.01)
            if (beat < range.Start - Gap || beat > range.End + Gap) Assert.Equal(At(was, beat), At(now, beat), 0.001);
    }

    [Fact]
    public void ARangeLiesInsideTheClipInEitherDirection()
    {
        Assert.Equal(new EnvelopeRange(2, 5), EnvelopeRange.Between(5, 2, Clip));
        Assert.Equal(new EnvelopeRange(0, 8), EnvelopeRange.Between(-3, 20, Clip));
        Assert.Null(EnvelopeRange.Between(3, 3, Clip));
        Assert.Null(EnvelopeRange.Between(9, 12, Clip));
    }

    [Theory]
    [InlineData(1, 3)]     // a bend with no point of its own
    [InlineData(3, 7)]
    [InlineData(4, 6)]     // edges on points
    [InlineData(0, 2)]
    [InlineData(5, 8)]
    [InlineData(0, 8)]
    public void CuttingAndMovingLeavesTheLineOutside(double start, double end)
    {
        var (items, range) = (Items(Points), new EnvelopeRange(start, end));
        var cut = range.Cut(items, 1, Clip);
        for (double beat = 0; beat <= 8; beat += 0.01) Assert.Equal(At(items, beat), At(cut, beat), 0.001);
        Assert.All(cut, i => Assert.InRange(i.Point.Beat, 0, 8));

        var moved = cut.Move(0, 0.05, Clip).Items;
        SameOutside(items, moved, range);
        for (double beat = start; beat <= end; beat += 0.01) Assert.Equal(At(items, beat) + 0.05, At(moved, beat), 0.001);
    }

    [Fact]
    public void MovingAgainAddsNoPoints()
    {
        var range = new EnvelopeRange(1, 5);
        var once = range.Cut(Items(Points), 1, Clip).Move(0, 0.1, Clip).Items;
        var twice = range.Cut(once, 1, Clip);

        Assert.Equal(Points.Length + 4, once.Length);
        Assert.Equal(once, twice);
    }

    [Fact]
    public void AMoveStopsAsAWhole()
    {
        var range = new EnvelopeRange(4, 6);
        var (items, atLimit) = range.Cut(Items(Points), 1, Clip).Move(0, 1, Clip);

        Assert.True(atLimit);
        Assert.Equal(0.5, At(items, 4), 0.001);
        Assert.Equal(1, At(items, 6), 0.001);
    }

    [Fact]
    public void AnEmptyEnvelopeHoldsItsDefaultOutside()
    {
        var range = new EnvelopeRange(2, 4);
        var moved = range.Cut([], 1, Clip).Move(0, -0.5, Clip).Items;

        Assert.Equal(4, moved.Length);
        Assert.Equal([1, 0.5, 0.5, 1], moved.Select(i => (double)i.Point.Value));
    }

    [Fact]
    public void PointsBehindAShortenedClipKeepTheirLine()
    {
        var (shorter, range) = (new EnvelopeBounds(5, 0, 1), new EnvelopeRange(2, 5));
        var moved = range.Cut(Items(Points), 1, shorter).Move(0, 0.1, shorter).Items;

        SameOutside(Items(Points), moved, range);
    }

    [Theory]
    [InlineData(1, 5)]
    [InlineData(0, 4)]
    [InlineData(6, 8)]
    public void ResetHoldsTheDefaultInsideOnly(double start, double end)
    {
        var (items, range) = (Items(Points), new EnvelopeRange(start, end));
        var reset = range.Level(items, 1, Clip);

        SameOutside(items, reset, range);
        for (double beat = start; beat <= end; beat += 0.01) Assert.Equal(1, At(reset, beat), 0.001);
        Assert.Equal(reset, range.Level(reset, 1, Clip));
    }

    [Fact]
    public void ResetOfTheWholeClipLeavesNoPoints()
    {
        Assert.Empty(new EnvelopeRange(0, 8).Level(Items(Points), 1, Clip));
        Assert.Empty(new EnvelopeRange(2, 4).Level([], 1, Clip));
    }

    [Fact]
    public void DeletingItsPointsLeavesTheLineOutside()
    {
        var (items, range) = (Items(Points), new EnvelopeRange(3, 7));
        var left = range.Without(items, 1, Clip);

        Assert.DoesNotContain(left, i => range.Holds(i.Point.Beat));
        SameOutside(items, left, range);
        Assert.Equal(items, new EnvelopeRange(1, 3).Without(items, 1, Clip));   // none in it: nothing to do
    }

    [Fact]
    public void TransformingTheValuesLeavesTheLineOutside()
    {
        var (items, range) = (Items(Points), new EnvelopeRange(1, 5));
        var cut = range.Cut(items, 1, Clip);

        foreach (var now in new[] { cut.Scale(0.5, 0.5, false, Clip).Items, cut.Tilt(3, 0.2, Clip).Items, cut.FlipValues(false), cut.ReverseTime() })
        {
            Assert.NotEqual(cut, now);
            SameOutside(items, now, range);
        }
    }
}
