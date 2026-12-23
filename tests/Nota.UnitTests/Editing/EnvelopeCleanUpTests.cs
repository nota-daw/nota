// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Cleaning up a dense envelope (specs/146, US8): the tolerance, the ends, the protected points.

using Nota.Application.Editing;
using Nota.Engine;
using Xunit;

namespace Nota.UnitTests.Editing;

public sealed class EnvelopeCleanUpTests
{
    private static readonly EnvelopeBounds Volume = new(16, 0, 1), Pan = new(16, -1, 1);

    // A recorded ride: a slow wave with jitter, some segments bent.
    private static EnvelopeItem[] Ride(EnvelopeBounds bounds, int count = 200, bool bent = false, int seed = 7)
    {
        var random = new Random(seed);
        return Enumerable.Range(0, count).Select(i =>
        {
            double height = 0.5 + 0.35 * Math.Sin(i * 12.0 / count) + (random.NextDouble() - 0.5) * 0.06;
            float curve = bent && i % 5 == 0 ? (float)(random.NextDouble() * 2 - 1) : 0;
            return new EnvelopeItem(new(i * 16.0 / (count - 1), (float)(bounds.Min + height * (bounds.Max - bounds.Min)), curve));
        }).ToArray();
    }

    private static double At(EnvelopeItem[] items, double beat) => AutomationRangeShift.ValueAt(items.Points(), beat);
    private static double Apart(EnvelopeItem[] a, EnvelopeItem[] b, double from = 0, double to = 16)
        => Enumerable.Range(0, 6400).Select(i => from + (to - from) * i / 6400).Max(beat => Math.Abs(At(a, beat) - At(b, beat)));
    private static double Jitter(EnvelopeItem[] items)
        => items.Skip(2).Select((p, i) => Math.Abs(p.Point.Value - 2 * items[i + 1].Point.Value + items[i].Point.Value)).Average();
    private static EnvelopeCleanUpOptions Options(double smooth, double simplify, bool leave = true) => new(smooth, simplify, leave);
    private static EnvelopeItem[] Pick(EnvelopeItem[] items, params int[] picked) => items.Select((p, i) => p with { Selected = picked.Contains(i) }).ToArray();

    [Theory]
    [InlineData(0.05, false)]
    [InlineData(0.2, false)]
    [InlineData(0.2, true)]
    [InlineData(1, true)]
    public void Simplify_keeps_the_line_within_its_tolerance(double amount, bool bent)
    {
        foreach (var bounds in new[] { Volume, Pan })
        {
            var ride = Ride(bounds, bent: bent);
            var thin = ride.CleanUp(Options(0, amount), bounds);
            Assert.True(thin.Length < ride.Length);
            Assert.True(Apart(ride, thin) <= amount * EnvelopeCleanUp.MaxTolerance * (bounds.Max - bounds.Min) + 1e-5);
        }
    }

    [Fact]
    public void More_Simplify_leaves_fewer_points()
    {
        int[] counts = new[] { 0, 0.1, 0.3, 1 }.Select(a => Ride(Volume).CleanUp(Options(0, a), Volume).Length).ToArray();
        Assert.Equal(200, counts[0]);
        Assert.True(counts[1] > counts[2] && counts[2] >= counts[3] && counts[1] < 100, string.Join(", ", counts));
    }

    [Fact]
    public void Smooth_evens_out_jitter_and_keeps_every_point_on_its_time()
    {
        var ride = Ride(Volume);
        var half = ride.CleanUp(Options(0.5, 0), Volume);
        var full = ride.CleanUp(Options(1, 0), Volume);
        Assert.Equal(ride.Select(i => i.Point.Beat), full.Select(i => i.Point.Beat));
        Assert.True(Jitter(full) < Jitter(half) && Jitter(half) < Jitter(ride) && Jitter(full) < Jitter(ride) / 3);
        Assert.True(Apart(ride, full) < 0.08);
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(0, 1)]
    [InlineData(1, 1)]
    public void The_first_and_the_last_point_stay(double smooth, double simplify)
    {
        var ride = Ride(Pan);
        foreach (var from in new[] { ride, ride.Select(i => i with { Selected = true }).ToArray() })
            foreach (bool leave in new[] { false, true })
            {
                var clean = from.CleanUp(Options(smooth, simplify, leave), Pan);
                Assert.Equal((from[0], from[^1]), (clean[0], clean[^1]));
            }
    }

    [Fact]
    public void Selected_points_are_left_alone()
    {
        var ride = Pick(Ride(Volume), 40, 41, 90);
        var clean = ride.CleanUp(Options(1, 1), Volume);
        Assert.Equal(ride.Where(i => i.Selected), clean.Where(i => i.Selected));
        Assert.True(clean.Length < 20);
    }

    [Fact]
    public void A_point_left_alone_keeps_its_bend()
    {
        EnvelopeItem[] items = [new(new(0, 0, 0.05f), true), new(new(4, 0.25f)), new(new(8, 0.5f, 0.05f), true), new(new(10, 0.6f)), new(new(12, 0.75f)), new(new(16, 1))];
        var clean = items.CleanUp(Options(0, 0.5), Volume);
        Assert.Equal([0, 4, 8, 10, 16], clean.Select(i => i.Point.Beat));
        Assert.Equal([items[0], items[2]], clean.Where(i => i.Selected));

        var rest = Pick(items, 3, 4).CleanUp(Options(0, 0.5, leave: false), Volume);
        Assert.Equal([0, 4, 8, 10, 16], rest.Select(i => i.Point.Beat));
        Assert.Equal(0.05f, rest[2].Point.Curve);
    }

    [Fact]
    public void Otherwise_only_they_are_treated()
    {
        var ride = Pick(Ride(Volume), Enumerable.Range(50, 40).ToArray());
        var clean = ride.CleanUp(Options(1, 0.5, leave: false), Volume);
        Assert.Equal(ride.Where(i => !i.Selected), clean.Where(i => !i.Selected));
        Assert.True(clean.Count(i => i.Selected) < 20);
        // Nothing selected: all of it.
        Assert.True(Ride(Volume).CleanUp(Options(0, 0.5, leave: false), Volume).Length < 40);
    }

    [Fact]
    public void The_line_outside_a_selected_time_stays()
    {
        var range = new EnvelopeRange(4.01, 9.03);
        var ride = range.Pick(Ride(Volume));
        var clean = ride.CleanUp(Options(1, 1, leave: false), Volume, isRange: true);
        Assert.True(clean.Length < ride.Length);
        Assert.True(Apart(ride, clean, 0, range.Start) < 1e-6 && Apart(ride, clean, range.End, 16) < 1e-6);
    }

    [Fact]
    public void A_jump_stays_a_jump()
    {
        double before = 8 - ControllerStroke.Junction;
        var steps = new[] { (0, 0.2), (4, 0.2), (before, 0.2), (8, 0.9), (12, 0.9), (16, 0.9) }
            .Select(p => new EnvelopeItem(new(p.Item1, (float)p.Item2))).ToArray();
        var clean = steps.CleanUp(Options(1, 0.1), Volume);
        Assert.Equal([0, before, 8, 16], clean.Select(i => i.Point.Beat));
        Assert.Equal(0.2, At(clean, 7.9), 5);
        Assert.Equal(0.9, At(clean, 8), 5);
    }

    [Fact]
    public void Untouched_bends_stay_and_a_replaced_part_is_straight()
    {
        EnvelopeItem[] items = [new(new(0, 0, 0.6f)), new(new(4, 1)), new(new(8, 0.5f, 0.01f)), new(new(12, 0.25f)), new(new(16, 0))];
        var clean = items.CleanUp(Options(0, 0.1), Volume);
        Assert.Equal([0.6f, 0, 0, 0], clean.Select(i => i.Point.Curve).Concat(new float[4 - clean.Length]));
        Assert.Equal([0, 4, 8, 16], clean.Select(i => i.Point.Beat));
    }

    [Fact]
    public void Points_behind_the_end_of_the_clip_and_short_envelopes_stay()
    {
        var bounds = new EnvelopeBounds(8, 0, 1);
        var ride = Ride(Volume);
        var clean = ride.CleanUp(Options(1, 1), bounds);
        Assert.Equal(ride.Where(i => !bounds.Shows(i.Point)), clean.Where(i => !bounds.Shows(i.Point)));
        Assert.Equal(ride[..2], ride[..2].CleanUp(Options(1, 1), Volume));
        Assert.Equal(ride, ride.CleanUp(Options(0, 0), Volume));
    }

    [Fact]
    public void Five_thousand_points_are_quick()
    {
        var ride = Ride(Volume, 5000, bent: true);
        ride.CleanUp(Options(1, 0.1), Volume);
        var clock = System.Diagnostics.Stopwatch.StartNew();
        ride.CleanUp(Options(1, 0.02), Volume);
        Assert.True(clock.ElapsedMilliseconds < 500, $"{clock.ElapsedMilliseconds} ms");
    }
}
