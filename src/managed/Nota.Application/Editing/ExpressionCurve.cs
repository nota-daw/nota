// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// A note's expression as the editor changes it: one curve per dimension (Bend, Pressure, Slide,
// the LILT takes) in beats from the note's start. An edit of one dimension leaves the others.

using System;
using System.Collections.Generic;
using System.Linq;
using Nota.Engine;

namespace Nota.Application.Editing;

public static class ExpressionCurve
{
    private const float Junction = 1e-3f;   // beats between a drawn stretch and the curve it meets

    /// <summary>What a dimension reads as with no curve.</summary>
    public static float Neutral(ExpressionDimension d) => d == ExpressionDimension.Slide ? 0.5f : 0f;

    /// <summary>Data that describes the pitch as a whole and is not placed in time.</summary>
    public static bool IsPitchMetadata(ExpressionDimension dim) =>
        dim is ExpressionDimension.BendRoute or ExpressionDimension.LiltSettings;

    /// <summary>Everything that belongs to a drawn or generated pitch.</summary>
    public static bool IsPitchData(ExpressionDimension dim) => IsPitchMetadata(dim) || dim is
        ExpressionDimension.Bend or ExpressionDimension.LiltVibrato or ExpressionDimension.LiltExpression
        or ExpressionDimension.LiltRelease or ExpressionDimension.LiltDrift;

    /// <summary>The curve of one dimension.</summary>
    public static List<(float Beat, float Value)> Of(IEnumerable<ExpressionPoint> points, ExpressionDimension d)
    {
        var list = new List<(float, float)>();
        foreach (var p in points) if (p.Dimension == (int)d) list.Add((p.Beat, p.Value));
        return list;
    }

    /// <summary>The points with the curve of <paramref name="d"/> replaced. Clearing the bend takes its
    /// route and its takes with it.</summary>
    public static ExpressionPoint[] With(IEnumerable<ExpressionPoint> points, ExpressionDimension d,
        IReadOnlyList<(float Beat, float Value)>? curve)
    {
        bool clearPitch = d == ExpressionDimension.Bend && (curve is null || curve.Count == 0);
        var pts = points.Where(p => p.Dimension != (int)d && !(clearPitch && IsPitchData((ExpressionDimension)p.Dimension))).ToList();
        BendRouting.AddCurve(pts, d, curve);
        return pts.ToArray();
    }

    /// <summary>The points of a note whose length changed by <paramref name="factor"/>: a drawn pitch
    /// stretches with the note, everything else stays. Null when it has no drawn pitch.</summary>
    public static ExpressionPoint[]? StretchPitch(IReadOnlyCollection<ExpressionPoint> points, double factor)
    {
        if (!points.Any(p => p.Dimension == (int)ExpressionDimension.Bend)) return null;
        return points.Select(p => IsPitchData((ExpressionDimension)p.Dimension) && !IsPitchMetadata((ExpressionDimension)p.Dimension)
            ? p with { Beat = (float)(p.Beat * factor) } : p).ToArray();
    }

    /// <summary>The curve's value at a beat, held outside its ends.</summary>
    public static float ValueAt(IReadOnlyList<(float Beat, float Value)> c, float beat, float neutral)
    {
        if (c.Count == 0) return neutral;
        if (beat <= c[0].Beat) return c[0].Value;
        if (beat >= c[^1].Beat) return c[^1].Value;
        for (int i = 1; i < c.Count; i++)
            if (beat <= c[i].Beat)
            {
                var (b0, v0) = c[i - 1]; var (b1, v1) = c[i];
                return b1 > b0 ? v0 + (v1 - v0) * (beat - b0) / (b1 - b0) : v1;
            }
        return c[^1].Value;
    }

    /// <summary>Cuts a note's points at <paramref name="cut"/>: each half keeps the value every curve
    /// had there, and both keep the pitch's route and settings.</summary>
    public static (ExpressionPoint[] Before, ExpressionPoint[] After) Split(IReadOnlyCollection<ExpressionPoint> points, float cut)
    {
        var before = new List<ExpressionPoint>();
        var after = new List<ExpressionPoint>();
        foreach (var dim in points.Select(point => (ExpressionDimension)point.Dimension).Distinct())
        {
            if (IsPitchMetadata(dim))
            {
                foreach (var point in points)
                {
                    if (point.Dimension != (int)dim) continue;
                    before.Add(point);
                    after.Add(point);
                }
                continue;
            }
            var curve = Of(points, dim);
            float atCut = ValueAt(curve, cut, Neutral(dim));
            foreach (var (beat, value) in curve)
            {
                if (beat < cut) before.Add(new ExpressionPoint((int)dim, beat, value));
                if (beat > cut) after.Add(new ExpressionPoint((int)dim, beat - cut, value));
            }
            before.Add(new ExpressionPoint((int)dim, cut, atCut));
            after.Add(new ExpressionPoint((int)dim, 0, atCut));
        }
        return (before.ToArray(), after.ToArray());
    }

    /// <summary>Lays a stroke (Arrangement beats, in order) over a note's curve. Only the stretch the
    /// stroke covers changes; with nothing after it, the drawn value holds to the note's end.</summary>
    public static List<(float Beat, float Value)> Draw(IReadOnlyList<(float Beat, float Value)> orig,
        IReadOnlyList<(double Beat, float Value)> stroke, double start, double length, float neutral)
    {
        float Rel(double beat) => (float)Math.Clamp(beat - start, 0, length);
        float a = Rel(stroke[0].Beat), b = Rel(stroke[^1].Beat);
        var outp = new List<(float Beat, float Value)>();
        foreach (var q in orig) if (q.Beat < a - Junction) outp.Add(q);
        // Hold the old value right up to where the stroke starts, so the part before it keeps
        // its shape instead of ramping into the stroke.
        if (a > Junction) outp.Add((a - Junction, ValueAt(orig, a - Junction, neutral)));
        float last = float.NegativeInfinity;
        foreach (var (sb, sv) in stroke)
        {
            float r = Rel(sb);
            if (r <= last) { outp[^1] = (outp[^1].Beat, sv); continue; }
            outp.Add((r, sv)); last = r;
        }
        // Past the stroke: the old curve resumes if there is one.
        if (b < length - Junction && orig.Any(q => q.Beat > b + Junction))
        {
            outp.Add((b + Junction, ValueAt(orig, b + Junction, neutral)));
            foreach (var q in orig) if (q.Beat > b + Junction) outp.Add(q);
        }
        return outp;
    }
}
