// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Shapes put into an envelope (specs/146, US7): what each looks like, how it repeats, and that the
// line outside the time stays.

using Nota.Application.Editing;
using Nota.Engine;
using Xunit;

namespace Nota.UnitTests.Editing;

public sealed class EnvelopeShapesTests
{
    private static readonly EnvelopeBounds Volume = new(16, 0, 1), Pan = new(16, -1, 1);
    private static readonly EnvelopeRange Bars = new(4, 12);

    private static EnvelopeItem[] Items(params (double Beat, double Value, double Curve)[] points)
        => points.Select(p => new EnvelopeItem(new(p.Beat, (float)p.Value, (float)p.Curve))).ToArray();
    private static double At(EnvelopeItem[] items, double beat, double empty = 1) => AutomationRangeShift.ValueAt(items.Points(), beat, empty);
    private static EnvelopeShapeOptions Shape(EnvelopeShape shape, int repeats = 2, double low = 0.2, double high = 0.8, bool combine = false)
        => new(shape, repeats, low, high, combine);

    [Theory]
    [InlineData(EnvelopeShape.Ramp, 0.2, 0.35, 0.5, 0.65)]
    [InlineData(EnvelopeShape.Triangle, 0.2, 0.5, 0.8, 0.5)]
    [InlineData(EnvelopeShape.Sine, 0.2, 0.5, 0.8, 0.5)]
    [InlineData(EnvelopeShape.Square, 0.8, 0.8, 0.2, 0.2)]
    public void Every_pass_has_the_shape(EnvelopeShape shape, double start, double quarter, double half, double threeQuarters)
    {
        var items = Items().Insert(Shape(shape), Bars, 1, Volume);
        foreach (double pass in new[] { 4.0, 8.0 })
            foreach (var (part, value) in new[] { (0.0, start), (0.25, quarter), (0.5, half), (0.75, threeQuarters) })
                Assert.Equal(value, At(items, pass + part * 4), 3);
    }

    [Fact]
    public void A_sine_is_round_between_its_points()
    {
        var items = Items().Insert(Shape(EnvelopeShape.Sine, 1, 0, 1), Bars, 1, Volume);
        for (double t = 0; t <= 1; t += 0.01)
            Assert.Equal((1 - Math.Cos(t * 2 * Math.PI)) / 2, At(items, 4 + t * 8), 0.01);
    }

    [Fact]
    public void An_adsr_rises_falls_holds_and_lets_go()
    {
        var items = Items().Insert(Shape(EnvelopeShape.Adsr, 1, 0, 1), Bars, 1, Volume);
        Assert.Equal([0, 1, 0.55, 0.55, 0], new[] { 0, 0.12, 0.35, 0.7, 1 }.Select(t => Math.Round(At(items, 4 + t * 8), 3)));
    }

    [Theory]
    [MemberData(nameof(AllShapes))]
    public void The_line_outside_stays(EnvelopeShape shape, bool combine)
    {
        var before = Items((0, 0.3, 0.4), (6, 0.9, -0.5), (10, 0.1, 0), (15, 0.7, 0));
        var after = before.Insert(Shape(shape, 3, combine: combine), Bars, 1, Volume);
        for (double beat = 0; beat <= 16; beat += 0.05)
            if (beat < 4 - 0.002 || beat > 12 + 0.002) Assert.Equal(At(before, beat), At(after, beat), 0.001);
        Assert.True(after.Zip(after.Skip(1)).All(p => p.First.Point.Beat < p.Second.Point.Beat));
        Assert.All(after, i => Assert.Equal(i.Selected, i.Point.Beat is >= 4 and <= 12));
    }

    [Fact]
    public void An_empty_envelope_keeps_its_level_outside()
    {
        var items = Items().Insert(Shape(EnvelopeShape.Triangle), Bars, 1, Volume);
        Assert.Equal([1, 1, 1, 1], new[] { 0, 3.99, 12.01, 16 }.Select(b => At(items, b)));
    }

    [Fact]
    public void The_whole_clip_needs_no_edges()
        => Assert.Equal([0, 8, 16], Items((3, 1, 0)).Insert(Shape(EnvelopeShape.Triangle, 1), new(0, 16), 1, Volume).Select(i => i.Point.Beat));

    [Theory]
    [MemberData(nameof(AllShapes))]
    public void Combine_multiplies_a_volume(EnvelopeShape shape, bool _)
    {
        var before = Items((0, 0.2, 0), (5, 1, 0.6), (9, 0.4, 0), (9, 0.8, 0), (16, 0, 0));
        var alone = Items().Insert(Shape(shape, low: 0, high: 1), Bars, 1, Volume);
        var after = before.Insert(Shape(shape, low: 0, high: 1, combine: true), Bars, 1, Volume);
        foreach (double beat in Between(after, before, alone))
            Assert.Equal(At(before, beat) * At(alone, beat), At(after, beat), 0.01);
    }

    [Theory]
    [MemberData(nameof(AllShapes))]
    public void Combine_adds_to_a_pan(EnvelopeShape shape, bool _)
    {
        var before = Items((0, -0.5, 0), (7, 0.6, -0.4), (16, 0, 0));
        var alone = Items().Insert(Shape(shape), Bars, 0, Pan);
        var after = before.Insert(Shape(shape, combine: true), Bars, 0, Pan);
        foreach (double beat in Between(after, before, alone))
            Assert.Equal(Math.Clamp(At(before, beat, 0) + At(alone, beat, 0), -1, 1), At(after, beat, 0), 0.02);
    }

    [Fact]
    public void Many_repeats_fit_a_very_short_time()
    {
        var items = Items((0, 1, 0), (16, 0, 0)).Insert(Shape(EnvelopeShape.Square, 16), new(4, 4.01), 1, Volume);
        Assert.True(items.Zip(items.Skip(1)).All(p => p.First.Point.Beat < p.Second.Point.Beat));
        Assert.Equal(At(Items((0, 1, 0), (16, 0, 0)), 5), At(items, 5), 0.001);
    }

    public static TheoryData<EnvelopeShape, bool> AllShapes()
    {
        var all = new TheoryData<EnvelopeShape, bool>();
        foreach (var shape in Enum.GetValues<EnvelopeShape>()) { all.Add(shape, false); all.Add(shape, true); }
        return all;
    }

    // Beats in the range away from jumps, where a hair decides the value.
    private static IEnumerable<double> Between(params EnvelopeItem[][] lines)
        => Enumerable.Range(1, 799).Select(i => 4 + i / 100.0)
            .Where(b => !lines.Any(l => l.Zip(l.Skip(1)).Any(p => p.Second.Point.Beat - p.First.Point.Beat < 0.002 && Math.Abs(p.First.Point.Beat - b) < 0.003)));
}
