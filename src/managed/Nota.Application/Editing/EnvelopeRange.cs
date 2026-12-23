// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// A stretch of time in a clip envelope (specs/146, #116, research R8). An edit of it first cuts
// the line at both edges into pairs of points a hair apart, as a range of an automation lane is
// cut: the inner points belong to the range, the outer ones hold the line outside. Cutting
// changes nothing that is drawn or heard, and a range that is cut already is left as it is.

using System;
using System.Collections.Generic;
using System.Linq;
using Nota.Engine;

namespace Nota.Application.Editing;

public readonly record struct EnvelopeRange(double Start, double End)
{
    private const double Gap = ControllerStroke.Junction;

    /// <summary>The time between two beats, in either order and inside the clip; null when there is none.</summary>
    public static EnvelopeRange? Between(double a, double b, EnvelopeBounds bounds)
    {
        double start = Math.Clamp(Math.Min(a, b), 0, bounds.ClipBeats), end = Math.Clamp(Math.Max(a, b), 0, bounds.ClipBeats);
        return end - start > 2 * Gap ? new(start, end) : null;
    }

    public bool Holds(double beat) => beat >= Start - Gap / 2 && beat <= End + Gap / 2;

    /// <summary>The same points, those in the range selected.</summary>
    public EnvelopeItem[] Pick(IEnumerable<EnvelopeItem> items)
    {
        var range = this;
        return items.Select(i => i with { Selected = range.Holds(i.Point.Beat) }).ToArray();
    }

    /// <summary>The envelope ready for an edit of the range: cut at its edges, its points selected.
    /// An empty envelope holds <paramref name="empty"/>.</summary>
    public EnvelopeItem[] Cut(IEnumerable<EnvelopeItem> items, double empty, EnvelopeBounds bounds)
    {
        var points = items.Select(i => i.Point).OrderBy(p => p.Beat).ToList();
        if (Start - Gap >= 0) AutomationCut.At(points, Start - Gap, empty);
        AutomationCut.At(points, Start, empty);
        AutomationCut.At(points, End, empty);
        // Points a shortened clip left behind its end keep their line too.
        if (End + Gap <= bounds.ClipBeats || points[^1].Beat > End + Gap / 2) AutomationCut.At(points, End + Gap, empty);
        return Pick(points.Select(p => new EnvelopeItem(p)));
    }

    /// <summary>The envelope at <paramref name="value"/> all through the range, unchanged outside.
    /// Without points outside none are needed.</summary>
    public EnvelopeItem[] Level(IReadOnlyList<EnvelopeItem> items, double value, EnvelopeBounds bounds)
    {
        var cut = Cut(items, value, bounds);
        if (cut.All(i => !i.Selected || Math.Abs(i.Point.Value - value) < 1e-6)) return items.ToArray();
        var outside = cut.Where(i => !i.Selected).ToList();
        if (outside.Count == 0) return [];
        EnvelopeItem[] level = [new(new(Start, (float)value), true), new(new(End, (float)value), true)];
        return outside.Concat(level).OrderBy(i => i.Point.Beat).ToArray();
    }

    /// <summary>The envelope without the points in the range, unchanged outside.</summary>
    public EnvelopeItem[] Without(IReadOnlyList<EnvelopeItem> items, double empty, EnvelopeBounds bounds)
        => Pick(items).Any(i => i.Selected) ? Cut(items, empty, bounds).Where(i => !i.Selected).ToArray() : items.ToArray();
}
