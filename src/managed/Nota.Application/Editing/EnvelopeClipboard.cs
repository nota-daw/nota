// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Copied envelope points and how they go into another place, clip or kind of envelope
// (specs/146, #116, research R8). A copy keeps heights on the scale, 0 to 1, so it fits every
// kind. A replacing paste takes the time it covers and leaves the line outside (EnvelopeRange).

using System;
using System.Collections.Generic;
using System.Linq;
using Nota.Engine;

namespace Nota.Application.Editing;

/// <summary>A copied point: its time from the start of the copy, and its height on the scale.</summary>
public readonly record struct CopiedPoint(double Beat, double Height, float Curve);

/// <summary>Points as they were copied. <paramref name="Kind"/> names the envelope they came from;
/// <paramref name="IsRange"/> says a stretch of time was copied, its edges included.</summary>
public sealed record CopiedEnvelope(IReadOnlyList<CopiedPoint> Points, double Length, string Kind, bool IsRange)
{
    /// <summary>The selected points, or null without any. A range comes cut at its edges.</summary>
    public static CopiedEnvelope? Of(IReadOnlyList<EnvelopeItem> items, EnvelopeRange? range, EnvelopeBounds bounds, string kind)
    {
        if (items.Span() is not { } s) return null;
        double start = range?.Start ?? s.First, end = range?.End ?? s.Last;
        var points = items.Where(i => i.Selected).Select(i => i.Point)
            .Select(p => new CopiedPoint(Math.Max(0, p.Beat - start), (p.Value - bounds.Min) / (bounds.Max - bounds.Min), p.Curve)).ToArray();
        points[^1] = points[^1] with { Curve = 0 };   // it bent a segment that was not copied
        return new(points, end - start, kind, range is not null);
    }
}

/// <summary>An envelope after a paste: the pasted points are selected, as a range when one was copied.</summary>
/// <param name="Replaced">How many points were taken out.</param>
/// <param name="LeftOut">How many copied points lay past the clip's end.</param>
public sealed record EnvelopePaste(EnvelopeItem[] Items, EnvelopeRange? Range, int Pasted, int Replaced, int LeftOut);

public static class EnvelopeClipboard
{
    /// <summary>The last copy, for every clip. It lasts until the next one.</summary>
    public static CopiedEnvelope? Current { get; set; }

    /// <summary>Puts a copy at a beat inside the clip.</summary>
    /// <param name="empty">What an envelope without points holds.</param>
    /// <param name="between">Keeps the points that are there.</param>
    public static EnvelopePaste Paste(this IReadOnlyList<EnvelopeItem> items, CopiedEnvelope copy, double at, bool between, double empty, EnvelopeBounds bounds)
    {
        at = Math.Clamp(at, 0, bounds.ClipBeats);
        var line = copy.Points.Select(p => new AutomationPoint(at + p.Beat, (float)(bounds.Min + p.Height * (bounds.Max - bounds.Min)), p.Curve)).ToList();
        int leftOut = line.Count(p => !bounds.Shows(p));
        if (leftOut > 0)
        {
            AutomationCut.At(line, bounds.ClipBeats, empty);   // the line ends where the clip does
            line.RemoveAll(p => !bounds.Shows(p));
        }
        int pasted = copy.Points.Count - leftOut;
        var added = line.Select(p => new EnvelopeItem(p with { Beat = Math.Min(p.Beat, bounds.ClipBeats) }, true)).ToList();
        // One point, or several on one time, cover no time: they go in as a click would put them.
        var range = between ? null : EnvelopeRange.Between(at, at + copy.Length, bounds);
        var stay = range is { } r ? r.Cut(items, empty, bounds).Where(i => !i.Selected) : items.Select(i => i with { Selected = false });
        int replaced = range?.Pick(items).Count(i => i.Selected) ?? 0;
        return new(stay.Concat(added).OrderBy(i => i.Point.Beat).ToArray(), copy.IsRange ? range : null, pasted, replaced, leftOut);
    }
}
