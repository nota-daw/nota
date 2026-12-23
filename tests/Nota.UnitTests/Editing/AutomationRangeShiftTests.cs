// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Application.Editing;
using Nota.Engine;
using Xunit;

namespace Nota.UnitTests.Editing;

public sealed class AutomationRangeShiftTests
{
    private static readonly AutomationValueSpace Unit = new(0, 1, 0, 0.5);
    private static readonly AutomationPoint[] Bent = [new(0, 0.2f, 0.6f), new(8, 0.6f), new(12, 0.4f)];

    [Theory]
    [InlineData(2, 5)]    // both edges cut the bent segment
    [InlineData(4, 10)]
    [InlineData(0, 8)]    // on points, from the start of the lane
    [InlineData(10, 20)]  // past the last point
    public void ValuesMoveInsideTheRangeAndStayOutside(double start, double end)
    {
        var after = new AutomationRangeShift(Bent, start, end, Unit).At(0.2);

        for (double beat = 0; beat <= 24; beat += 0.05)
        {
            if (Math.Abs(beat - start) < 0.01 || Math.Abs(beat - end) < 0.01) continue;
            double moved = AutomationRangeShift.ValueAt(after, beat) - AutomationRangeShift.ValueAt(Bent, beat);
            Assert.Equal(beat > start && beat < end ? 0.2 : 0, moved, 3);
        }
    }

    [Fact]
    public void MovingTheSameRangeAgainAddsNoPoints()
    {
        var once = new AutomationRangeShift(Bent, 2, 5, Unit).At(0.1);
        var twice = new AutomationRangeShift(once, 2, 5, Unit).At(0.1);

        Assert.Equal(Bent.Length + 4, once.Length);
        Assert.Equal(once.Length, twice.Length);
        Assert.Equal(once.Select(p => p.Beat), twice.Select(p => p.Beat));
    }

    [Fact]
    public void TheRangeStopsAsAWholeAtALimit()
    {
        var range = new AutomationRangeShift([new(0, 0.2f), new(4, 0.9f)], 0, 4, Unit);

        Assert.Equal(0.1, range.Clamp(0.5), 5);
        Assert.Equal(-0.2, range.Clamp(-0.5), 5);
        var top = range.At(range.Clamp(0.5));
        Assert.Equal(1.0, top.Max(p => p.Value), 5);
        Assert.Equal(0.3, top[0].Value, 5);
    }

    [Fact]
    public void ASteppedParameterMovesByWholeLevels()
    {
        var range = new AutomationRangeShift([new(0, 1 / 3f), new(4, 2 / 3f)], 0, 4, new(0, 1, 4, 0));

        Assert.Equal(0, range.Clamp(0.1), 6);
        Assert.Equal(1 / 3.0, range.Clamp(0.2), 6);
        Assert.Equal(1 / 3.0, range.Clamp(0.9), 5);
        Assert.Equal((-1, true), range.Describe(range.Clamp(-0.4)));
    }

    [Theory]
    [InlineData(0.2f, 0.8f, 0f, 1)]
    [InlineData(0.2f, 0.8f, 0.6f, 1)]
    [InlineData(0.8f, 0.2f, -0.5f, 1)]
    [InlineData(0.2f, 0.8f, 0.6f, -1)]
    public void ASteppedParameterKeepsTheBeatsWhereItsLevelChanges(float from, float to, float curve, int by)
    {
        AutomationPoint[] ramp = [new(0, from, curve), new(4, to)];
        var range = new AutomationRangeShift(ramp, 0, 4, new(0, 1, 4, 0));
        var after = range.At(range.Clamp(by / 3.0));
        static double Raw(IReadOnlyList<AutomationPoint> points, double beat) => AutomationRangeShift.ValueAt(points, beat) * 3;

        Assert.All(after, p => Assert.InRange(p.Value, 0f, 1f));
        for (double beat = 0.005; beat < 4; beat += 0.01)
        {
            double before = Raw(ramp, beat);
            if (Math.Abs(before - Math.Floor(before) - 0.5) < 1e-3) continue;   // on the change itself
            Assert.Equal(Math.Round(before) + by, Math.Round(Raw(after, beat)));
        }
        var again = new AutomationRangeShift(after, 0, 4, new(0, 1, 4, 0));
        Assert.Equal(0, again.Clamp(by / 3.0), 6);
    }

    [Fact]
    public void AnEmptyLaneStartsFromTheCurrentValue()
    {
        var after = new AutomationRangeShift([], 4, 8, Unit).At(0.25);

        Assert.Equal([0.5f, 0.75f, 0.75f, 0.5f], after.Select(p => p.Value));
    }

    [Fact]
    public void ALineReplacesOnlyWhatLiesUnderIt()
    {
        var after = EnvelopeLine.Replace(Bent, [(3, 0.9, 0), (6, 0.1, 0)], 0, 1);

        foreach (double beat in new[] { 0.5, 1.5, 2.9, 6.1, 7.5, 11 })
            Assert.Equal(AutomationRangeShift.ValueAt(Bent, beat), AutomationRangeShift.ValueAt(after, beat), 3);
        Assert.Equal(0.5, AutomationRangeShift.ValueAt(after, 4.5), 3);
    }
}
