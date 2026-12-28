// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Application.Editing;
using Nota.Engine;
using Xunit;

namespace Nota.UnitTests.Editing;

public sealed class EnvelopeSegmentsTests
{
    private const double Gap = ControllerStroke.Junction;
    private static readonly EnvelopeBounds Clip = new(8, 0, 1);
    private static readonly AutomationPoint[] Points = [new(0, 0.5f), new(2, 0.8f, 0.6f), new(4, 0.2f, -0.5f), new(6, 0.6f)];

    private static EnvelopeItem[] Items(params int[] selected) => Points.Select((p, i) => new EnvelopeItem(p, selected.Contains(i))).ToArray();
    private static double At(IEnumerable<EnvelopeItem> items, double beat) => AutomationRangeShift.ValueAt(items.Points(), beat, 1);
    private static (int, int, SegmentLine)[] Lines(EnvelopeItem[] items) => items.Segments().Select(s => (s.From, s.To, s.Line)).ToArray();

    [Fact]
    public void SegmentsLieBetweenSelectedNeighbours()
    {
        Assert.Equal([(0, 1, SegmentLine.Straight), (1, 2, SegmentLine.Curve)], Lines(Items(0, 1, 2)));
        Assert.Empty(Items(0, 2).Segments());
        Assert.Empty(Items().Segments());
    }

    [Fact]
    public void OnePointHasTheSegmentAfterIt()
    {
        Assert.Equal([(1, 2, SegmentLine.Curve)], Lines(Items(1)));
        Assert.Empty(Items(3).Segments());
    }

    [Fact]
    public void AStepHoldsItsValueUntilTheNextPoint()
    {
        var step = Items(1, 2).SetLine(SegmentLine.Step);
        Assert.Equal([Points[0], Points[1] with { Curve = 0 }, new(4 - Gap, 0.8f), Points[2], Points[3]], step.Points());
        Assert.Equal(0.8, At(step, 3.99), 1e-6);
        Assert.Equal([(1, 3, SegmentLine.Step)], Lines(step));
        Assert.Equal(3, step.Count(i => i.Selected));
        Assert.Equal(step, step.SetLine(SegmentLine.Step));
    }

    [Fact]
    public void AStepTurnsBackIntoOneSegment()
    {
        var step = Items(0, 1, 2, 3).SetLine(SegmentLine.Step);
        Assert.Equal(7, step.Length);
        Assert.Equal(3, step.Segments().Count);
        Assert.Equal(Points.Select(p => p with { Curve = 0 }), step.SetLine(SegmentLine.Straight).Points());
        Assert.All(step.SetLine(SegmentLine.Curve).Segments(), s => Assert.Equal(EnvelopeSegments.FirstBend, s.Curve));
    }

    [Fact]
    public void AStepAfterOnePointLeavesOnlyThatPointSelected()
    {
        var step = Items(1).SetLine(SegmentLine.Step);
        Assert.Equal(1, step.Count(i => i.Selected));
        Assert.Equal([(1, 3, SegmentLine.Step)], Lines(step));
        Assert.Equal(4, step.SetLine(SegmentLine.Straight).Length);
    }

    [Fact]
    public void ALevelSegmentCanBeAStep()
    {
        EnvelopeItem[] level = [new(new(0, 0.5f), true), new(new(1, 0.5f), true)];
        Assert.Equal([(0, 2, SegmentLine.Step)], Lines(level.SetLine(SegmentLine.Step)));
    }

    [Fact]
    public void AJumpIsNotASegment()
    {
        EnvelopeItem[] jump = [new(new(1, 0.2f), true), new(new(1 + Gap, 0.9f), true)];
        Assert.Empty(jump.Segments());
        Assert.Equal(jump, jump.SetLine(SegmentLine.Step));
    }

    [Fact]
    public void ACurveKeepsTheBendItHas()
        => Assert.Equal([EnvelopeSegments.FirstBend, 0.6f, -0.5f, 0], Items(0, 1, 2, 3).SetLine(SegmentLine.Curve).Points().Select(p => p.Curve));

    [Fact]
    public void BendsShiftTogetherOrTakeOneValue()
    {
        var items = Items(0, 1, 2, 3);
        Assert.Equal([0.2f, 0.8f, -0.3f, 0], items.Bend(c => c + 0.2).Points().Select(p => MathF.Round(p.Curve, 4)));
        Assert.Equal([1f, 1f, 1f, 0], items.Bend(_ => 3).Points().Select(p => p.Curve));
        var step = items.SetLine(SegmentLine.Step);
        Assert.Equal(step, step.Bend(_ => 0.7));
    }

    [Fact]
    public void ATypedValueIsTakenByAllAndHeldToTheLimit()
    {
        Assert.Equal([0.5f, 0.3f, 0.3f, 0.6f], Items(1, 2).SetValue(0.3, Clip).Points().Select(p => p.Value));
        Assert.Equal([0.5f, 1, 1, 0.6f], Items(1, 2).SetValue(4, Clip).Points().Select(p => p.Value));
    }

    [Fact]
    public void AGainShiftsInDecibelsAndStopsForTheWholeGroup()
    {
        var down = Items(1, 2).Gain(-6, Clip);
        Assert.False(down.AtLimit);
        Assert.Equal(-6, 20 * Math.Log10(down.Items[1].Point.Value / 0.8), 0.001);
        Assert.Equal(-6, 20 * Math.Log10(down.Items[2].Point.Value / 0.2), 0.001);
        var up = Items(1, 2).Gain(12, Clip);
        Assert.True(up.AtLimit);
        Assert.Equal((1, 0.25), (Math.Round(up.Items[1].Point.Value, 4), Math.Round(up.Items[2].Point.Value, 4)));
        EnvelopeItem[] silent = [new(new(0, 0), true)];
        Assert.Equal(silent, silent.Gain(6, Clip).Items);
    }
}
