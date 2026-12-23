// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Stretching, scaling, tilting, reversing and flipping the selected points of an envelope
// (specs/146, #116; research R7). Each works on the points as they were at the start, around an
// anchor that stays put. What would pass the clip's edges or the value range is made smaller as
// a whole, so the group keeps its shape; no point is added, merged or removed.

using System;
using System.Collections.Generic;
using System.Linq;
using Nota.Engine;

namespace Nota.Application.Editing;

/// <summary>The time that stays put: an end or the middle of the selection, or a set position.</summary>
public enum TimeAnchor { First, Centre, Last, Set }

/// <summary>The value that stays put. Zero is the centre of an envelope that has one (Pan).</summary>
public enum ValueAnchor { Low, Middle, High, Zero }

public static class EnvelopeTransform
{
    /// <summary>What dB scaling takes for silence when silence is the anchor: −60 dB.</summary>
    private const double Floor = 1e-3;

    /// <summary>The least a selection is stretched to, so its points stay apart.</summary>
    public const double LeastTime = 0.02;

    public static double Beat(this EnvelopeSpan s, TimeAnchor anchor, double set) => anchor switch
    {
        TimeAnchor.First => s.First,
        TimeAnchor.Last => s.Last,
        TimeAnchor.Set => set,
        _ => (s.First + s.Last) / 2,
    };

    public static double Value(this EnvelopeSpan s, ValueAnchor anchor) => anchor switch
    {
        ValueAnchor.Low => s.Low,
        ValueAnchor.High => s.High,
        ValueAnchor.Zero => 0,
        _ => (s.Low + s.High) / 2,
    };

    /// <summary>Stretches time around a beat: 2 is twice as long.</summary>
    public static EnvelopeMove Stretch(this IReadOnlyList<EnvelopeItem> items, double anchor, double factor, EnvelopeBounds bounds)
    {
        double by = Math.Max(LeastTime, factor) - 1;
        return Fit(items, bounds, (p, share) => (anchor + (p.Beat - anchor) * (1 + by * share), p.Value));
    }

    /// <summary>Scales values around one of them, in dB or linearly. In dB silence stays silent.</summary>
    public static EnvelopeMove Scale(this IReadOnlyList<EnvelopeItem> items, double anchor, double factor, bool decibels, EnvelopeBounds bounds)
    {
        double by = Math.Max(0, factor) - 1;
        return Fit(items, bounds, (p, share) => (p.Beat, Scaled(p.Value, anchor, 1 + by * share, decibels)));
    }

    /// <summary>Tilts the values around a beat: over the selection's length they rise by
    /// <paramref name="rise"/>.</summary>
    public static EnvelopeMove Tilt(this IReadOnlyList<EnvelopeItem> items, double anchor, double rise, EnvelopeBounds bounds)
    {
        double length = items.Span() is { } s ? s.Last - s.First : 0;
        return length < 1e-9 ? new(items.ToArray(), false)
            : Fit(items, bounds, (p, share) => (p.Beat, p.Value + rise * share * (p.Beat - anchor) / length));
    }

    /// <summary>Mirrors the selected points in time between the first and the last. A bend goes with
    /// its segment and turns round; the one after the last point stays there.</summary>
    public static EnvelopeItem[] ReverseTime(this IReadOnlyList<EnvelopeItem> items)
    {
        if (items.Span() is not { } s) return items.ToArray();
        var from = items.Where(i => i.Selected).Select(i => i.Point).ToArray();
        int n = 0, last = from.Length - 1;
        return items.Select(i =>
        {
            if (!i.Selected) return i;
            int k = n++;
            var p = from[last - k];
            return i with { Point = p with { Beat = s.First + s.Last - p.Beat, Curve = k == last ? from[last].Curve : -from[last - k - 1].Curve } };
        }).OrderBy(i => i.Point.Beat).ToArray();
    }

    /// <summary>Mirrors the selected values between the lowest and the highest, or around zero.</summary>
    public static EnvelopeItem[] FlipValues(this IReadOnlyList<EnvelopeItem> items, bool aroundZero)
    {
        if (items.Span() is not { } s) return items.ToArray();
        double sum = aroundZero ? 0 : s.Low + s.High;
        return items.Select(i => i.Selected ? i with { Point = i.Point with { Value = (float)(sum - i.Point.Value) } } : i).ToArray();
    }

    /// <summary>The factor that brings <paramref name="from"/> to <paramref name="to"/> around an
    /// anchor, never past it. 1 when they are the same and nothing can change.</summary>
    public static double Factor(double anchor, double from, double to, bool decibels = false)
    {
        if (decibels) (anchor, from, to) = (Db(anchor), Db(from), Db(to));
        return Math.Abs(from - anchor) < 1e-9 ? 1 : Math.Max(0, (to - anchor) / (from - anchor));
    }

    private static double Scaled(double value, double anchor, double factor, bool decibels)
        => !decibels ? anchor + (value - anchor) * factor
         : value <= 0 ? value
         : Math.Pow(10, (Db(anchor) + (20 * Math.Log10(value) - Db(anchor)) * factor) / 20);

    private static double Db(double value) => 20 * Math.Log10(Math.Max(value, Floor));

    // The whole change, or the largest share of it that keeps every selected point inside.
    private static EnvelopeMove Fit(IReadOnlyList<EnvelopeItem> items, EnvelopeBounds bounds, Func<AutomationPoint, double, (double Beat, double Value)> at)
    {
        const double Slack = 1e-6;
        var selected = items.Where(i => i.Selected).Select(i => i.Point).ToArray();
        bool Fits(double share) => selected.All(p => at(p, share) is var (beat, value)
            && beat >= -Slack && beat <= bounds.ClipBeats + Slack && value >= bounds.Min - Slack && value <= bounds.Max + Slack);
        double part = 1;
        if (!Fits(1))
        {
            (part, double tooFar) = (0, 1);
            for (int i = 0; i < 40; i++)
            {
                double middle = (part + tooFar) / 2;
                if (Fits(middle)) part = middle; else tooFar = middle;
            }
        }
        var moved = items.Select(i =>
        {
            if (!i.Selected) return i;
            var (beat, value) = at(i.Point, part);
            return i with { Point = i.Point with { Beat = Math.Clamp(beat, 0, bounds.ClipBeats), Value = (float)Math.Clamp(value, bounds.Min, bounds.Max) } };
        });
        return new(moved.OrderBy(i => i.Point.Beat).ToArray(), part < 1) { Share = part };
    }
}
