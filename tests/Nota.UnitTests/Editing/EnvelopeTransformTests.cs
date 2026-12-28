// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Application.Editing;
using Nota.Engine;
using Xunit;

namespace Nota.UnitTests.Editing;

public sealed class EnvelopeTransformTests
{
    private static readonly EnvelopeBounds Clip = new(8, 0, 1), Pan = new(8, -1, 1);
    private static readonly AutomationPoint[] Points = [new(0, 0.9f), new(2, 0.2f, 0.5f), new(3, 0.8f, -0.3f), new(4, 0.4f, 0.7f), new(6, 0.5f)];

    // The three middle points.
    private static EnvelopeItem[] Items(params AutomationPoint[] points)
        => (points.Length > 0 ? points : Points).Select((p, i) => new EnvelopeItem(p, i is > 0 and < 4)).ToArray();

    private static double[] Beats(IEnumerable<EnvelopeItem> items) => items.Where(i => i.Selected).Select(i => Math.Round(i.Point.Beat, 4)).ToArray();
    private static double[] Values(IEnumerable<EnvelopeItem> items) => items.Where(i => i.Selected).Select(i => Math.Round(i.Point.Value, 4)).ToArray();
    private static double Db(double v) => 20 * Math.Log10(v);

    private static void OthersStay(EnvelopeItem[] items)
        => Assert.Equal([Points[0], Points[4]], items.Where(i => !i.Selected).Select(i => i.Point));

    [Theory]
    [InlineData(2, 1.5, new[] { 2, 3.5, 5 })]
    [InlineData(4, 1.5, new[] { 1, 2.5, 4 })]
    [InlineData(3, 0.5, new[] { 2.5, 3, 3.5 })]
    public void StretchHoldsItsAnchorAndTheBends(double anchor, double factor, double[] beats)
    {
        var (items, atLimit) = Items().Stretch(anchor, factor, Clip);

        Assert.False(atLimit);
        Assert.Equal(beats, Beats(items));
        Assert.Equal([0.5f, -0.3f, 0.7f], items.Where(i => i.Selected).Select(i => i.Point.Curve));
        OthersStay(items);
    }

    [Fact]
    public void StretchStopsAsAWholeAtTheClipsEnd()
    {
        var (items, atLimit) = Items().Stretch(2, 9, Clip);

        Assert.True(atLimit);
        Assert.Equal([2, 5, 8], Beats(items));
        Assert.Equal(5, items.Length);   // the last point was passed, not removed
    }

    [Fact]
    public void StretchNeverPutsThePointsOnOneTime()
        => Assert.Equal(3, Beats(Items().Stretch(2, 0, Clip).Items).Distinct().Count());

    [Fact]
    public void LinearScaleHoldsItsAnchor()
    {
        var (items, atLimit) = Items().Scale(0.2, 0.5, decibels: false, Clip);

        Assert.False(atLimit);
        Assert.Equal([0.2, 0.5, 0.3], Values(items));
        OthersStay(items);
    }

    [Fact]
    public void DecibelScaleChangesTheDistancesInDb()
    {
        var values = Items().Scale(0.8, 0.5, decibels: true, Clip).Items.Where(i => i.Selected).Select(i => (double)i.Point.Value).ToArray();

        Assert.Equal((Db(0.2) - Db(0.8)) / 2, Db(values[0]) - Db(values[1]), 3);
        Assert.Equal((Db(0.4) - Db(0.8)) / 2, Db(values[2]) - Db(values[1]), 3);
        Assert.Equal(0.8, values[1], 4);
    }

    [Theory]
    [InlineData(0.5)]
    [InlineData(3)]
    public void SilenceStaysSilentInDb(double factor)
    {
        AutomationPoint[] points = [new(0, 1), new(1, 0), new(2, 0.5f), new(3, 0), new(4, 1)];

        Assert.Equal([0, 0], Values(Items(points).Scale(0.5, factor, decibels: true, Clip).Items).Where((_, i) => i != 1));
        Assert.All(Values(Items(points).Scale(0, factor, decibels: true, Clip).Items), v => Assert.InRange(v, 0, 1));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ScaleStopsAsAWholeAtTheTop(bool decibels)
    {
        var (items, atLimit) = Items().Scale(0.2, 5, decibels, Clip);

        Assert.True(atLimit);
        Assert.Equal(1, Values(items).Max(), 3);
        Assert.Equal(0.2, Values(items)[0], 4);
        Assert.InRange(Values(items)[2], 0.41, 0.99);
    }

    [Fact]
    public void PanScalesAroundItsCentre()
    {
        AutomationPoint[] points = [new(0, 0), new(1, -0.4f), new(2, 0.2f), new(3, 0.4f), new(4, 0)];

        Assert.Equal([-0.8, 0.4, 0.8], Values(Items(points).Scale(0, 2, decibels: false, Pan).Items));
    }

    [Fact]
    public void TiltMovesTheFarSideMost()
    {
        var (items, atLimit) = Items().Tilt(2, 0.2, Clip);

        Assert.False(atLimit);
        Assert.Equal([0.2, 0.9, 0.6], Values(items));
        Assert.Equal([2, 3, 4], Beats(items));
        Assert.True(Items().Tilt(2, 2, Clip).AtLimit);
    }

    [Fact]
    public void PointsOnOneTimeCannotTilt()
    {
        AutomationPoint[] step = [new(0, 0), new(1, 0.2f), new(1, 0.4f), new(1, 0.8f), new(4, 0)];

        Assert.Equal(step, Items(step).Tilt(1, 0.5, Clip).Items.Points());
    }

    [Fact]
    public void ReverseMirrorsTheLine()
    {
        AutomationPoint[] uneven = [new(0, 0.9f), new(2, 0.2f, 0.5f), new(2.5, 0.8f, -0.3f), new(4, 0.4f, 0.7f), new(6, 0.5f)];
        var before = Items(uneven);
        var after = before.ReverseTime();

        Assert.Equal([2, 3.5, 4], Beats(after));
        Assert.Equal([0.4, 0.8, 0.2], Values(after));
        for (double at = 2.05; at < 4; at += 0.1) Assert.Equal(Line(before, at), Line(after, 6 - at), 4);
        Assert.Equal(0.7f, after[3].Point.Curve);   // the segment after the selection keeps its bend
        Assert.Equal(uneven, after.ReverseTime().Points());
    }

    [Fact]
    public void ReverseTurnsAStepRound()
    {
        AutomationPoint[] step = [new(0, 0), new(1, 0.2f), new(2, 0.2f), new(2, 0.8f), new(4, 0)];
        var after = Items(step).ReverseTime();

        Assert.Equal([1, 1, 2], Beats(after));
        Assert.Equal([0.8, 0.2, 0.2], Values(after));
    }

    [Fact]
    public void FlipMirrorsBetweenLowestAndHighestOrAroundZero()
    {
        Assert.Equal([0.8, 0.2, 0.6], Values(Items().FlipValues(aroundZero: false)));
        Assert.Equal([-0.2, -0.8, -0.4], Values(Items().FlipValues(aroundZero: true)));
        Assert.Equal(Values(Items()), Values(Items().FlipValues(false).FlipValues(false)));
        OthersStay(Items().FlipValues(false));
    }

    [Theory]
    [InlineData(1, 2, 4, 3)]
    [InlineData(4, 2, 3, 0.5)]
    [InlineData(1, 2, 0, 0)]     // not past the anchor
    [InlineData(2, 2, 5, 1)]
    public void AFactorBringsAnEdgeToAPlace(double anchor, double from, double to, double factor)
        => Assert.Equal(factor, EnvelopeTransform.Factor(anchor, from, to), 6);

    [Fact]
    public void AnchorsReadTheSelection()
    {
        var s = Items().Span()!.Value;

        Assert.Equal([2, 3, 4, 7], new[] { TimeAnchor.First, TimeAnchor.Centre, TimeAnchor.Last, TimeAnchor.Set }.Select(a => s.Beat(a, 7)));
        Assert.Equal([0.2, 0.5, 0.8, 0], new[] { ValueAnchor.Low, ValueAnchor.Middle, ValueAnchor.High, ValueAnchor.Zero }.Select(a => Math.Round(s.Value(a), 4)));
    }

    private static double Line(EnvelopeItem[] items, double beat)
    {
        int i = Array.FindLastIndex(items, p => p.Point.Beat <= beat);
        var (a, b) = (items[i].Point, items[i + 1].Point);
        return AutomationCurve.Lerp(a.Value, b.Value, (beat - a.Beat) / (b.Beat - a.Beat), a.Curve);
    }
}
