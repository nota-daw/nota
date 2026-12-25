// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.Presentation.Piano;

/// <summary>One stretched note when the gesture starts, in editor beats. Floor and ceiling are
/// the earliest start and latest end its clip allows; the ceiling is infinite when the clip
/// grows to fit.</summary>
public readonly record struct StretchNote(double Start, double Length, double Floor, double Ceiling);

/// <summary>The snap grid a stretch reads on each move. Null means a free stretch.</summary>
public interface IStretchGrid
{
    double Snap(double beat);

    /// <summary>The widest grid step anywhere in the project, across meter changes.</summary>
    double Step { get; }

    IEnumerable<double> Lines(double from, double to);
}

/// <summary>
/// Piano Roll note stretch (#1247, 010): one scale for every selected note, anchored at a
/// note-on and bounded so that no note gets shorter than the minimum or leaves its clip. Each
/// preview is computed from the notes as they were when the gesture started.
/// </summary>
public sealed class StretchPolicy
{
    private const double Eps = 1e-9;

    private StretchPolicy(double anchor, double edge, int direction, double pressBeat, double min, double max)
    {
        Anchor = anchor;
        Edge = edge;
        Direction = direction;
        PressBeat = pressBeat;
        Min = min;
        Max = max;
    }

    /// <summary>The beat that stays put.</summary>
    public double Anchor { get; }

    /// <summary>The beat the pointer moves.</summary>
    public double Edge { get; }

    /// <summary>1 when the edge follows the pointer, −1 when it moves against it.</summary>
    public int Direction { get; }

    public double PressBeat { get; }

    public double Min { get; }

    public double Max { get; }

    /// <summary>Starts a stretch from the grabbed note's edge (−1 left, 1 right), or returns
    /// null when the notes span no time.</summary>
    public static StretchPolicy? Begin(IReadOnlyCollection<StretchNote> notes, double grabbedStart, int edge,
        double pressBeat, double minLength)
    {
        if (notes.Count == 0) return null;
        double start = double.PositiveInfinity, end = double.NegativeInfinity, lastStart = double.NegativeInfinity;
        foreach (var n in notes)
        {
            start = Math.Min(start, n.Start);
            end = Math.Max(end, n.Start + n.Length);
            lastStart = Math.Max(lastStart, n.Start);
        }
        if (end <= start) return null;
        bool distinctStarts = lastStart - start > Eps;
        bool fromFirst = distinctStarts && grabbedStart - start <= Eps;
        bool fromLast = distinctStarts && lastStart - grabbedStart <= Eps;
        // Use note-ons as anchors. A shared start has no note-on span,
        // so its longest note supplies the duration reference instead.
        double anchor = fromFirst ? lastStart : start;
        double edgeBeat = distinctStarts ? (fromFirst ? start : lastStart) : end;
        int direction = edge < 0 && !fromFirst && !fromLast ? -1 : 1;
        double min = Eps, max = double.PositiveInfinity;
        foreach (var n in notes)
        {
            min = Math.Max(min, Math.Min(1, minLength / Math.Max(Eps, n.Length)));
            double startOffset = n.Start - anchor;
            if (startOffset < 0) max = Math.Min(max, Math.Max(1, (n.Floor - anchor) / startOffset));
            else if (startOffset > 0) min = Math.Max(min, Math.Min(1, (n.Floor - anchor) / startOffset));

            double endOffset = n.Start + n.Length - anchor;
            if (endOffset > 0) max = Math.Min(max, Math.Max(1, (n.Ceiling - anchor) / endOffset));
            else if (endOffset < 0) min = Math.Max(min, Math.Min(1, (n.Ceiling - anchor) / endOffset));
        }
        return new StretchPolicy(anchor, edgeBeat, direction, pressBeat, min, max);
    }

    /// <summary>The scale for a pointer at <paramref name="pointerBeat"/>. A snapped edge
    /// beyond the limits moves to the nearest grid line inside them; when none fits, the edge
    /// stays where it started.</summary>
    public double Scale(double pointerBeat, IStretchGrid? grid)
    {
        double delta = pointerBeat - PressBeat;
        double edge = Edge + delta * Direction;
        double span = Edge - Anchor;
        if (grid is not null && Math.Abs(delta) > Eps)
        {
            edge = grid.Snap(edge);
            double a = Anchor + span * Min, b = Anchor + span * Max;
            double lo = Math.Min(a, b), hi = Math.Max(a, b);
            if (edge < lo || edge > hi)
            {
                double limit = Math.Clamp(edge, lo, hi);
                double step = grid.Step, best = double.PositiveInfinity;
                edge = Edge;
                foreach (double beat in grid.Lines(Math.Max(lo, limit - step), Math.Min(hi, limit + step)))
                {
                    double gap = Math.Abs(beat - limit);
                    if (beat < lo || beat > hi || gap >= best) continue;
                    edge = beat;
                    best = gap;
                }
            }
        }
        return Math.Clamp((edge - Anchor) / span, Min, Max);
    }

    public double StartOf(double originalStart, double scale) => Anchor + (originalStart - Anchor) * scale;

    public static double LengthOf(double originalLength, double scale) => originalLength * scale;
}
