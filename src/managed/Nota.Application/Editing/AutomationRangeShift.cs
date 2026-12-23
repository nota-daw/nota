// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Moving a selected range of an automation lane up or down (specs/145, #264). The lane is cut
// at both edges without changing its drawn shape, then the points inside shift by one amount.
// Each edge is a pair of points a hair apart (ControllerStroke.Junction): two points on one
// beat would have no order after the engine sorts them. A second move finds its pairs in place.

using System;
using System.Collections.Generic;
using System.Linq;
using Nota.Engine;

namespace Nota.Application.Editing;

/// <summary>What a lane's parameter takes: its limits, its levels (0 = continuous) and the value
/// it has now, which an empty lane holds.</summary>
public readonly record struct AutomationValueSpace(double Min, double Max, int Levels, double Current);

public sealed class AutomationRangeShift
{
    private const double Gap = ControllerStroke.Junction;
    private readonly List<AutomationPoint> _cut;
    private readonly int _first, _last;   // the shifted points in _cut
    private readonly AutomationValueSpace _space;
    private readonly double _lowest, _highest;

    public double Start { get; }
    public double End { get; }

    public AutomationRangeShift(IEnumerable<AutomationPoint> points, double start, double end, AutomationValueSpace space)
    {
        _cut = points.OrderBy(p => p.Beat).ToList();
        (Start, End, _space) = (start, end, space);
        if (start - Gap >= 0) CutAt(start - Gap);
        CutAt(start);
        CutAt(end);
        CutAt(end + Gap);
        _first = _cut.FindIndex(p => p.Beat >= start - Gap / 2);
        _last = _cut.FindLastIndex(p => p.Beat <= end + Gap / 2);
        var inside = _cut.GetRange(_first, _last - _first + 1).ConvertAll(p => Level(p.Value));
        _lowest = inside.Min();
        _highest = inside.Max();
    }

    /// <summary>The nearest shift the range can take: it stops as a whole when one of its values
    /// reaches a limit, and lands on whole levels for a stepped parameter.</summary>
    public double Clamp(double shift)
    {
        double down = Math.Min(0, _space.Min - _lowest), up = Math.Max(0, _space.Max - _highest);
        shift = Math.Clamp(shift, down, up);
        return LevelSize is > 0 and var size ? Math.Round(shift / size, MidpointRounding.AwayFromZero) * size : shift;
    }

    /// <summary>The lane with the range moved by <paramref name="shift"/> (already clamped).</summary>
    public AutomationPoint[] At(double shift)
    {
        var moved = _cut.ToArray();
        for (int i = _first; i <= _last; i++)
            moved[i] = moved[i] with { Value = (float)Math.Clamp(moved[i].Value + shift, Math.Min(_space.Min, moved[i].Value), Math.Max(_space.Max, moved[i].Value)) };
        return LevelSize > 0 ? [.. WithLimitCrossings(moved, shift)] : moved;
    }

    // A stepped value sits up to half a level off its level, so the shifted line can pass a limit
    // while its levels do not. It is cut where it meets the limit and runs along it from there:
    // clipping only its points would tilt the rest and move the beats where the level changes.
    private IEnumerable<AutomationPoint> WithLimitCrossings(AutomationPoint[] moved, double shift)
    {
        double limit = shift > 0 ? _space.Max : _space.Min;
        for (int i = 0; i < moved.Length; i++)
        {
            double from = _cut[i].Value + shift, to = i < _last ? _cut[i + 1].Value + shift : from;
            bool fromOver = shift > 0 ? from > limit : from < limit, toOver = shift > 0 ? to > limit : to < limit;
            if (i < _first || i >= _last || fromOver == toOver) { yield return moved[i]; continue; }
            float curve = _cut[i].Curve;
            double span = _cut[i + 1].Beat - _cut[i].Beat, t = AutomationCurve.InverseShape((limit - from) / (to - from), curve);
            yield return moved[i] with { Curve = fromOver ? 0 : AutomationCurve.Sub(curve, t) };
            if (t * span > Gap / 2 && (1 - t) * span > Gap / 2)
                yield return new AutomationPoint(_cut[i].Beat + t * span, (float)limit, fromOver ? AutomationCurve.Sub(curve, 1 - t) : 0);
        }
    }

    /// <summary>The shift as a share of the parameter's range, or in levels for a stepped one.</summary>
    public (double Amount, bool Levels) Describe(double shift)
        => LevelSize is > 0 and var size ? (Math.Round(shift / size), true) : (shift / Math.Max(1e-9, _space.Max - _space.Min), false);

    /// <summary>The lane's value at a beat; the first and last values hold outside its points.</summary>
    public static double ValueAt(IReadOnlyList<AutomationPoint> sorted, double beat, double empty = 0)
    {
        if (sorted.Count == 0) return empty;
        if (beat <= sorted[0].Beat) return sorted[0].Value;
        for (int i = 1; i < sorted.Count; i++)
            if (beat < sorted[i].Beat)
                return AutomationCurve.Lerp(sorted[i - 1].Value, sorted[i].Value,
                    (beat - sorted[i - 1].Beat) / (sorted[i].Beat - sorted[i - 1].Beat), sorted[i - 1].Curve);
        return sorted[^1].Value;
    }

    private double LevelSize => _space.Levels >= 2 ? (_space.Max - _space.Min) / (_space.Levels - 1) : 0;

    private double Level(double value)
        => LevelSize is > 0 and var size ? _space.Min + Math.Round((value - _space.Min) / size, MidpointRounding.AwayFromZero) * size : value;

    // Adds a point at a beat, unless one is there. The segment it cuts keeps its shape: each part
    // of an exponential is one too, with the curve scaled to its length.
    private void CutAt(double beat)
    {
        if (_cut.Exists(p => Math.Abs(p.Beat - beat) < Gap / 2)) return;
        float value = (float)ValueAt(_cut, beat, _space.Current), curve = 0;
        int next = _cut.FindIndex(p => p.Beat > beat);
        if (next < 0) next = _cut.Count;
        else if (next > 0)
        {
            var left = _cut[next - 1];
            double span = _cut[next].Beat - left.Beat;
            _cut[next - 1] = left with { Curve = AutomationCurve.Sub(left.Curve, (beat - left.Beat) / span) };
            curve = AutomationCurve.Sub(left.Curve, (_cut[next].Beat - beat) / span);
        }
        _cut.Insert(next, new AutomationPoint(beat, value, curve));
    }
}
