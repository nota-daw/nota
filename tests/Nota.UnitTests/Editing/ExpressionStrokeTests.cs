// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Application.Editing;
using Xunit;

namespace Nota.UnitTests.Editing;

public sealed class ExpressionStrokeTests
{
    private static List<(double Beat, float Value)> Draw(params (double Beat, float Value)[] samples)
    {
        var stroke = new ExpressionStroke();
        foreach (var s in samples) stroke.Add(s);
        return stroke.Samples();
    }

    [Fact]
    public void RetraceReplacesTheSamplesItPasses()
    {
        var stroke = new ExpressionStroke();
        foreach (var s in new (double, float)[] { (0.5, 0f), (1, 1f), (1.5f, 1f), (2, 1f), (2.5, 1f) }) stroke.Add(s);
        foreach (var s in new (double, float)[] { (2, -1f), (1.5f, -1f), (1, -1f), (0.5, -1f) }) stroke.Add(s);

        Assert.Equal(
            new (double Beat, float Value)[] { (0.5, -1f), (1, -1f), (1.5f, -1f), (2, -1f), (2.5, 1f) },
            stroke.Samples());
    }

    [Fact]
    public void RetraceSweepsEverySampleBetweenTheCursorAndTheNewPoint()
    {
        var stroke = new ExpressionStroke();
        foreach (var s in new (double, float)[] { (0, 0f), (1, 1f), (2, 1f), (3, 1f), (4, 1f) }) stroke.Add(s);
        stroke.Add((1.5, -2f));

        Assert.Equal(
            new (double Beat, float Value)[] { (0, 0f), (1, 1f), (1.5f, -2f), (4, 1f) },
            stroke.Samples());
    }

    [Theory]
    [InlineData(0.5)]   // sample at the cursor's own beat is replaced
    [InlineData(1.0)]   // a swept sample at the target beat is replaced, not duplicated
    [InlineData(2.0)]
    public void OneBeatHoldsOneValue(double beat)
    {
        var stroke = new ExpressionStroke();
        foreach (var s in new (double, float)[] { (0, 0f), (1, 1f), (2, 2f) }) stroke.Add(s);
        stroke.Add((beat, -1f));

        var samples = stroke.Samples();
        Assert.Equal(samples.Count, samples.Select(s => s.Beat).Distinct().Count());
        Assert.All(samples.Where(s => s.Beat == beat), s => Assert.Equal(-1f, s.Value));
        Assert.Contains(samples, s => s.Beat == beat && s.Value == -1f);
    }

    [Fact]
    public void LeftwardStrokeStaysInBeatOrder()
    {
        Assert.Equal(
            new (double Beat, float Value)[] { (0.5, 1f), (1, 1f), (2, 0f) },
            Draw((2, 0f), (1, 1f), (0.5, 1f)));
    }

    [Fact]
    public void ClearStartsAFreshStroke()
    {
        var stroke = new ExpressionStroke();
        stroke.Add((5, 1f));
        stroke.Clear();
        Assert.True(stroke.IsEmpty);
        Assert.Equal(0, stroke.Count);

        stroke.Add((1, 0.25f));
        stroke.Straighten((3, -0.5f));
        Assert.Equal(new (double Beat, float Value)[] { (1, 0.25f), (3, -0.5f) }, stroke.Samples());
    }

    [Theory]
    [InlineData(4.0, 2f, 3.0, 1f, 4.0, 2f)]    // end to the right of the press
    [InlineData(2.0, 0f, 2.0, 0f, 3.0, 1f)]    // end to the left of the press
    public void StraightenKeepsThePressedEnd(double end, float value,
        double b0, float v0, double b1, float v1)
    {
        var stroke = new ExpressionStroke();
        stroke.Add((3, 1f));
        stroke.Straighten((end, value));

        Assert.Equal(new (double Beat, float Value)[] { (b0, v0), (b1, v1) }, stroke.Samples());
    }

    [Fact]
    public void StraightenOnThePressedBeatCollapsesToOneSample()
    {
        var stroke = new ExpressionStroke();
        stroke.Add((3, 1f));
        stroke.Straighten((3, 5f));

        Assert.Equal(new (double Beat, float Value)[] { (3, 5f) }, stroke.Samples());
    }

    [Fact]
    public void StraightenKeepsThePressedEndWhenThePointerCrossesIt()
    {
        var stroke = new ExpressionStroke();
        stroke.Add((3, 1f));
        stroke.Straighten((4, 2f));
        stroke.Straighten((1, -1f));   // crossed left over the pressed beat

        Assert.Equal(new (double Beat, float Value)[] { (1, -1f), (3, 1f) }, stroke.Samples());
        Assert.Equal((1, -1f), stroke.Current);
    }

    [Fact]
    public void ShiftedStrokeGoesOnFromItsNewPlace()
    {
        var stroke = new ExpressionStroke();
        stroke.Add((1, 0f)); stroke.Add((2, 1f));
        stroke.Shift(4);
        Assert.Equal([(5, 0f), (6, 1f)], stroke.Samples());
        stroke.Add((7, 0f));
        Assert.Equal([(5, 0f), (6, 1f), (7, 0f)], stroke.Samples());
        stroke.Straighten((8, 1f));
        Assert.Equal([(5, 0f), (8, 1f)], stroke.Samples());
    }
}
