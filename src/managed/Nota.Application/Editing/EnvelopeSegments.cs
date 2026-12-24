// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The lines between selected envelope points (specs/146, #116, US6): straight, bent, or a step
// that holds its value and jumps at the next point. A step is stored as the Line tool stores
// one: a point with the held value a hair before the next (ControllerStroke.Junction). That
// point belongs to the step, so a step still counts as one segment.

using System;
using System.Collections.Generic;
using System.Linq;
using Nota.Engine;

namespace Nota.Application.Editing;

public enum SegmentLine { Straight, Curve, Step }

/// <summary>A segment between two points, by their indexes. A step's holding point is in between.</summary>
public readonly record struct EnvelopeSegment(int From, int To, SegmentLine Line, float Curve);

public static class EnvelopeSegments
{
    /// <summary>The bend a straight segment or a step gets when it becomes a curve.</summary>
    public const float FirstBend = 0.4f;

    // Points this close are one jump, with no line between them to set.
    private const double Jump = ControllerStroke.Junction * 1.5;

    /// <summary>The segments an edit acts on: those between selected neighbours, or the one after
    /// a single selected point.</summary>
    public static IReadOnlyList<EnvelopeSegment> Segments(this IReadOnlyList<EnvelopeItem> items)
    {
        bool single = items.Count(i => i.Selected) == 1;
        var segments = new List<EnvelopeSegment>();
        for (int i = 0; i + 1 < items.Count; i++)
        {
            bool step = Holds(items, i);
            int to = step ? i + 2 : i + 1;
            var start = items[i].Point;
            if (!items[i].Selected || !(single || items[i + 1].Selected || items[to].Selected) || items[to].Point.Beat - start.Beat <= Jump) continue;
            segments.Add(new(i, to, step ? SegmentLine.Step : start.Curve != 0 ? SegmentLine.Curve : SegmentLine.Straight, start.Curve));
        }
        return segments;
    }

    /// <summary>Gives these segments a line. A curve keeps the bend it has.</summary>
    public static EnvelopeItem[] SetLine(this IReadOnlyList<EnvelopeItem> items, SegmentLine line)
    {
        var edited = items.Segments().Where(s => s.Line != line).ToDictionary(s => s.From);
        var result = new List<EnvelopeItem>();
        for (int i = 0; i < items.Count; i++)
        {
            if (!edited.TryGetValue(i, out var s)) { result.Add(items[i]); continue; }
            var (start, end) = (items[i].Point, items[s.To]);
            result.Add(items[i] with { Point = start with { Curve = line == SegmentLine.Curve ? FirstBend : 0 } });
            if (line == SegmentLine.Step) result.Add(new(new(end.Point.Beat - ControllerStroke.Junction, start.Value), end.Selected));
            i = s.To - 1;   // past the point that held a step
        }
        return result.ToArray();
    }

    /// <summary>Bends these segments, each from the bend it has. A step has none.</summary>
    public static EnvelopeItem[] Bend(this IReadOnlyList<EnvelopeItem> items, Func<float, double> bend)
    {
        var result = items.ToArray();
        foreach (var s in items.Segments().Where(s => s.Line != SegmentLine.Step))
            result[s.From] = items[s.From] with { Point = items[s.From].Point with { Curve = (float)Math.Clamp(bend(s.Curve), -1, 1) } };
        return result;
    }

    // The next point only holds this one's value until the jump.
    private static bool Holds(IReadOnlyList<EnvelopeItem> items, int i)
        => i + 2 < items.Count && Math.Abs(items[i + 1].Point.Value - items[i].Point.Value) < 1e-6
            && items[i + 1].Point.Beat - items[i].Point.Beat > ControllerStroke.Junction / 4 && items[i + 2].Point.Beat - items[i + 1].Point.Beat <= Jump;
}
