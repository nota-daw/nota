// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Evens out and thins a dense clip envelope (specs/146, US8, #116, research R8). Smooth draws every
// point towards the line around it. Simplify leaves out points while the drawn line, bends
// included, stays within its tolerance (Ramer-Douglas-Peucker).

using System;
using System.Collections.Generic;
using System.Linq;
using Nota.Engine;

namespace Nota.Application.Editing;

/// <param name="Smooth">0…1: how far each point goes to the average around it.</param>
/// <param name="Simplify">0…1 of <see cref="EnvelopeCleanUp.MaxTolerance"/>.</param>
/// <param name="LeaveSelected">Treats the whole envelope but the selected points; otherwise only
/// the selected ones, when there are any.</param>
public readonly record struct EnvelopeCleanUpOptions(double Smooth, double Simplify, bool LeaveSelected)
{
    public bool IsOff => Smooth <= 0 && Simplify <= 0;
}

public static class EnvelopeCleanUp
{
    /// <summary>How far Simplify may move the line at most, as a share of the value range.</summary>
    public const double MaxTolerance = 0.3;
    // Points closer than this are a jump, which stays one.
    private const double Jump = 2 * ControllerStroke.Junction;
    private const int Reach = 3;   // neighbours the average takes on each side

    /// <summary>The envelope cleaned up. Its first and last point stay, and so does the line outside
    /// a selected time.</summary>
    public static EnvelopeItem[] CleanUp(this IReadOnlyList<EnvelopeItem> items, EnvelopeCleanUpOptions options, EnvelopeBounds bounds, bool isRange = false)
    {
        var result = items.OrderBy(i => i.Point.Beat).ToArray();
        if (options.IsOff || result.Length < 3) return result;
        var alone = LeftAlone(result, options.LeaveSelected, bounds);
        var stays = Staying(result, alone, !options.LeaveSelected && isRange);
        if (options.Smooth > 0) Smooth(result, stays, Math.Min(1, options.Smooth));
        if (options.Simplify <= 0) return result;
        // A point left alone keeps its bend, which needs the point it bends towards.
        for (int i = 0; i + 1 < result.Length; i++) stays[i + 1] |= alone[i] && result[i].Point.Curve != 0;
        return Simplify(result, stays, Math.Min(1, options.Simplify) * MaxTolerance * (bounds.Max - bounds.Min));
    }

    private static bool[] LeftAlone(EnvelopeItem[] items, bool leaveSelected, EnvelopeBounds bounds)
    {
        bool only = !leaveSelected && items.Any(i => i.Selected);
        return items.Select(i => !bounds.Shows(i.Point) || (only ? !i.Selected : leaveSelected && i.Selected)).ToArray();
    }

    private static bool[] Staying(EnvelopeItem[] items, bool[] alone, bool isRange)
    {
        var stays = alone.ToArray();
        stays[0] = stays[^1] = true;
        if (isRange && items.Any(i => i.Selected)) stays[Array.FindIndex(items, i => i.Selected)] = stays[Array.FindLastIndex(items, i => i.Selected)] = true;
        return stays;
    }

    // A Gaussian over the line, read at even steps around each point and never across a jump.
    private static void Smooth(EnvelopeItem[] items, bool[] stays, double amount)
    {
        var points = items.Points();
        var gaps = points.Zip(points.Skip(1), (a, b) => b.Beat - a.Beat).Where(g => g > Jump).Order().ToArray();
        if (gaps.Length == 0) return;
        double step = gaps[gaps.Length / 2];
        for (int first = 0, last; first < points.Length; first = last + 1)
        {
            for (last = first; last + 1 < points.Length && points[last + 1].Beat - points[last].Beat > Jump; last++) { }
            for (int i = first; i <= last; i++)
            {
                if (stays[i]) continue;
                double sum = 0, weights = 0;
                for (int k = -Reach; k <= Reach; k++)
                {
                    double weight = Math.Exp(-k * k / 4.0);
                    sum += weight * At(points, first, last, i, points[i].Beat + k * step);
                    weights += weight;
                }
                float value = (float)(points[i].Value + (sum / weights - points[i].Value) * amount);
                items[i] = items[i] with { Point = points[i] with { Value = value } };
            }
        }
    }

    // The line between two points of one stretch, looked up from a point near by.
    private static double At(AutomationPoint[] points, int first, int last, int near, double beat)
    {
        if (beat <= points[first].Beat) return points[first].Value;
        if (beat >= points[last].Beat) return points[last].Value;
        int i = near;
        while (points[i].Beat > beat) i--;
        while (points[i + 1].Beat <= beat) i++;
        var (a, b) = (points[i], points[i + 1]);
        return AutomationCurve.Lerp(a.Value, b.Value, (beat - a.Beat) / (b.Beat - a.Beat), a.Curve);
    }

    private static EnvelopeItem[] Simplify(EnvelopeItem[] items, bool[] stays, double tolerance)
    {
        var points = items.Points();
        var open = new Stack<(int From, int To)>();
        for (int from = 0, to = 1; to < points.Length; to++)
            if (stays[to]) { open.Push((from, to)); from = to; }
        while (open.TryPop(out var span))
        {
            if (span.To - span.From < 2 || Furthest(points, span.From, span.To, tolerance) is not { } split) continue;
            stays[split] = true;
            open.Push((span.From, split));
            open.Push((split, span.To));
        }
        var result = new List<EnvelopeItem>();
        for (int i = 0; i < items.Length; i++)
        {
            if (!stays[i]) continue;
            // A straight line takes the place of what was left out.
            bool bends = i + 1 >= items.Length || stays[i + 1];
            result.Add(bends ? items[i] : items[i] with { Point = points[i] with { Curve = 0 } });
        }
        return result.ToArray();
    }

    // The point to keep where the line is furthest from the straight one; null when all of it is
    // close enough.
    private static int? Furthest(AutomationPoint[] points, int from, int to, double tolerance)
    {
        var (a, z) = (points[from], points[to]);
        double length = z.Beat - a.Beat, slope = length > 1e-9 ? (z.Value - a.Value) / length : 0;
        double Off(double beat, double value) => Math.Abs(value - (a.Value + (beat - a.Beat) * slope));
        double most = tolerance + 1e-7;
        int? at = null;
        for (int i = from + 1; i < to; i++)
            if (Off(points[i].Beat, points[i].Value) is var off && off > most) (most, at) = (off, i);
        for (int i = from; i < to; i++)
        {
            if (points[i].Curve == 0 || Bulge(points[i], points[i + 1], slope) is not { } t) continue;
            var (p, q) = (points[i], points[i + 1]);
            double off = Off(p.Beat + (q.Beat - p.Beat) * t, AutomationCurve.Lerp(p.Value, q.Value, t, p.Curve));
            if (off <= most) continue;
            // Its end that is further off splits it, but never an end of the whole span.
            bool second = i == from || (i + 1 < to && Off(q.Beat, q.Value) > Off(p.Beat, p.Value));
            (most, at) = (off, second ? i + 1 : i);
        }
        return at;
    }

    // Where a bent segment is furthest from a straight line: there it runs along with it.
    private static double? Bulge(AutomationPoint p, AutomationPoint q, double slope)
    {
        double k = -p.Curve * AutomationCurve.Steepness, rise = q.Value - p.Value;
        if (Math.Abs(k) < 1e-6 || Math.Abs(rise) < 1e-9) return null;
        double grows = slope * (q.Beat - p.Beat) * double.ExpM1(k) / (rise * k);
        double t = grows > 0 ? Math.Log(grows) / k : double.NaN;
        return t is > 0 and < 1 ? t : null;
    }
}
