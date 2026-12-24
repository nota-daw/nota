// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The points of an envelope with the ones that are selected (specs/146, #116). A selected point
// carries its flag, so sorting, inserting and reading the clip again need no bookkeeping
// (research R1). A group moves as a whole: it stops where its first point meets a limit.

using System;
using System.Collections.Generic;
using System.Linq;
using Nota.Engine;

namespace Nota.Application.Editing;

/// <summary>One envelope point and whether it is selected.</summary>
public readonly record struct EnvelopeItem(AutomationPoint Point, bool Selected = false);

/// <summary>What an envelope's points may reach: the clip's length and the value range.</summary>
public readonly record struct EnvelopeBounds(double ClipBeats, double Min, double Max)
{
    /// <summary>Points left behind when a clip was shortened are neither shown nor selected.</summary>
    public bool Shows(AutomationPoint p) => p.Beat <= ClipBeats + 1e-9;
}

/// <summary>The times and values the selected points cover.</summary>
public readonly record struct EnvelopeSpan(int Count, double First, double Last, double Low, double High);

/// <summary>A group that moved; <paramref name="AtLimit"/> when it could not go all the way.</summary>
public readonly record struct EnvelopeMove(EnvelopeItem[] Items, bool AtLimit)
{
    /// <summary>How much of a transformation was possible.</summary>
    public double Share { get; init; } = 1;
}

public static class EnvelopeSelection
{
    /// <summary>The same points in time order, those the test takes selected.</summary>
    public static EnvelopeItem[] Select(this IEnumerable<EnvelopeItem> items, EnvelopeBounds bounds, Func<EnvelopeItem, bool> test)
        => items.Select(i => i with { Selected = bounds.Shows(i.Point) && test(i) }).ToArray();

    /// <summary>The points of an edited envelope. A selected point that is still there stays selected.</summary>
    public static EnvelopeItem[] Carry(this IEnumerable<EnvelopeItem> items, IEnumerable<AutomationPoint> points)
    {
        var selected = items.Where(i => i.Selected).GroupBy(i => i.Point).ToDictionary(g => g.Key, g => g.Count());
        return points.OrderBy(p => p.Beat).Select(p =>
        {
            if (!selected.TryGetValue(p, out int left) || left == 0) return new EnvelopeItem(p);
            selected[p] = left - 1;
            return new EnvelopeItem(p, true);
        }).ToArray();
    }

    public static AutomationPoint[] Points(this IEnumerable<EnvelopeItem> items) => items.Select(i => i.Point).ToArray();

    /// <summary>What the selected points span, or null without a selection.</summary>
    public static EnvelopeSpan? Span(this IReadOnlyList<EnvelopeItem> items)
    {
        EnvelopeSpan? span = null;
        foreach (var (p, on) in items)
        {
            if (!on) continue;
            span = span is { } s
                ? new(s.Count + 1, Math.Min(s.First, p.Beat), Math.Max(s.Last, p.Beat), Math.Min(s.Low, p.Value), Math.Max(s.High, p.Value))
                : new(1, p.Beat, p.Beat, p.Value, p.Value);
        }
        return span;
    }

    /// <summary>Moves the selected points by the same time and value. Each stops for the whole
    /// group, on its own, where the first point meets the clip's edge or the value range. Points
    /// that come to one time keep the order they had.</summary>
    public static EnvelopeMove Move(this IReadOnlyList<EnvelopeItem> items, double beats, double value, EnvelopeBounds bounds)
    {
        if (items.Span() is not { } s) return new(items.ToArray(), false);
        double time = Math.Clamp(beats, Math.Min(0, -s.First), Math.Max(0, bounds.ClipBeats - s.Last));
        double level = Math.Clamp(value, Math.Min(0, bounds.Min - s.Low), Math.Max(0, bounds.Max - s.High));
        var moved = items.Select(i => !i.Selected ? i : i with
        {
            Point = i.Point with { Beat = i.Point.Beat + time, Value = (float)(i.Point.Value + level) },
        });
        return new(moved.OrderBy(i => i.Point.Beat).ToArray(), Math.Abs(time - beats) > 1e-9 || Math.Abs(level - value) > 1e-9);
    }

    /// <summary>Puts every selected point at this value, or at the limit nearest to it.</summary>
    public static EnvelopeItem[] SetValue(this IReadOnlyList<EnvelopeItem> items, double value, EnvelopeBounds bounds)
        => items.Select(i => i.Selected ? i with { Point = i.Point with { Value = (float)Math.Clamp(value, bounds.Min, bounds.Max) } } : i).ToArray();

    /// <summary>Shifts the selected values by decibels, as far as the loudest can go. Silence stays silent.</summary>
    public static EnvelopeMove Gain(this IReadOnlyList<EnvelopeItem> items, double decibels, EnvelopeBounds bounds)
    {
        double by = Math.Pow(10, decibels / 20), most = items.Span() is { High: > 0 } s ? bounds.Max / s.High : by, gain = Math.Min(by, most);
        return new(items.Select(i => i.Selected ? i with { Point = i.Point with { Value = (float)(i.Point.Value * gain) } } : i).ToArray(), gain < by);
    }
}
