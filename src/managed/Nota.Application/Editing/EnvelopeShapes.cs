// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Ready shapes for a clip envelope (specs/146, US7, #116): a ramp, sine, triangle, square or ADSR
// repeated through a stretch of time, in place of the line there or laid over it. A jump is two
// points a hair apart (ControllerStroke.Junction), like the edges of a range.

using System;
using System.Collections.Generic;
using System.Linq;
using Nota.Engine;

namespace Nota.Application.Editing;

public enum EnvelopeShape { Ramp, Sine, Triangle, Square, Adsr }

/// <param name="Repeats">How many times it runs through the time.</param>
/// <param name="Low">Its lowest height, 0…1 of the value range.</param>
/// <param name="High">Its highest height.</param>
/// <param name="Combine">Multiplies the line that is there, or adds to it on an envelope around
/// zero (Pan); otherwise takes its place.</param>
public readonly record struct EnvelopeShapeOptions(EnvelopeShape Shape, int Repeats, double Low, double High, bool Combine);

public static class EnvelopeShapes
{
    public const int MaxRepeats = 16;
    private const double Gap = ControllerStroke.Junction;
    private const int SineSteps = 8;
    // How far the drawn line may be off a combined one, as a share of the value range.
    private const double Close = 0.002;

    /// <summary>The envelope with the shape in the range, its points selected, unchanged outside.</summary>
    /// <param name="empty">What an envelope without points holds.</param>
    public static EnvelopeItem[] Insert(this IReadOnlyList<EnvelopeItem> items, EnvelopeShapeOptions options, EnvelopeRange range,
        double empty, EnvelopeBounds bounds)
    {
        var shape = Line(options, range, bounds);
        if (options.Combine) shape = Combined(shape, items.Points().OrderBy(p => p.Beat).ToList(), range, empty, bounds);
        return range.Cut(items, empty, bounds).Where(i => !i.Selected)
            .Concat(shape.Select(p => new EnvelopeItem(p, true))).OrderBy(i => i.Point.Beat).ToArray();
    }

    /// <summary>The shape alone.</summary>
    public static List<AutomationPoint> Line(EnvelopeShapeOptions o, EnvelopeRange range, EnvelopeBounds bounds)
    {
        int repeats = Math.Clamp(o.Repeats, 1, MaxRepeats);
        double length = (range.End - range.Start) / repeats;
        double hair = Math.Min(Gap, length / 32);   // jumps stay in order in a very short range
        var line = new List<AutomationPoint>();
        for (int n = 0; n < repeats; n++)
        {
            double start = range.Start + n * length;
            // A pass that ends elsewhere than the next one starts ends a hair before it.
            void Add(double part, double height, double curve = 0, bool jumps = false)
                => line.Add(new(Math.Min(range.End, start + part * length) - (jumps ? hair : 0),
                    (float)(bounds.Min + (o.Low + height * (o.High - o.Low)) * (bounds.Max - bounds.Min)), (float)curve));
            bool last = n == repeats - 1;
            switch (o.Shape)
            {
                case EnvelopeShape.Ramp:
                    Add(0, 0);
                    Add(1, 1, jumps: !last);
                    break;
                case EnvelopeShape.Sine:
                    for (int i = 0; i < SineSteps; i++) Add(i / (double)SineSteps, Sine(i), SineBend(i));
                    if (last) Add(1, 0);
                    break;
                case EnvelopeShape.Triangle:
                    Add(0, 0);
                    Add(0.5, 1);
                    if (last) Add(1, 0);
                    break;
                case EnvelopeShape.Square:
                    Add(0, 1);
                    Add(0.5, 1, jumps: true);
                    Add(0.5, 0);
                    Add(1, 0, jumps: !last);
                    break;
                default:
                    const double sustain = 0.55;
                    Add(0, 0, 0.3);
                    Add(0.12, 1, 0.35);
                    Add(0.35, sustain);
                    Add(0.7, sustain, 0.35);
                    if (last) Add(1, 0);
                    break;
            }
        }
        return line;
    }

    // From its lowest point up and back.
    private static double Sine(double step) => (1 - Math.Cos(step / SineSteps * 2 * Math.PI)) / 2;
    private static double SineBend(int i) => SegmentBend.Bend(Sine(i), Sine(i + 1), Sine(i + 0.5));

    // Both lines together have a point wherever either has one, and more where one bend cannot
    // follow them.
    private static List<AutomationPoint> Combined(List<AutomationPoint> shape, List<AutomationPoint> there, EnvelopeRange range, double empty, EnvelopeBounds bounds)
    {
        double At(double beat)
        {
            double a = AutomationRangeShift.ValueAt(shape, beat), b = AutomationRangeShift.ValueAt(there, beat, empty);
            return Math.Clamp(bounds.Min < 0 ? a + b : a * b, bounds.Min, bounds.Max);
        }
        var beats = shape.Select(p => p.Beat).ToList();
        for (int i = 0; i < there.Count; i++)
        {
            double beat = there[i].Beat;
            if (beat <= range.Start || beat >= range.End) continue;
            // Two points on one time are a jump: the line before it ends a hair earlier.
            if (i > 0 && beat - there[i - 1].Beat < 1e-9) beats.Add(Math.Max(range.Start, beat - Gap));
            beats.Add(beat);
        }
        beats.Sort();
        var line = new List<AutomationPoint>();
        for (int i = 0; i < beats.Count; i++)
        {
            if (i + 1 < beats.Count && beats[i + 1] - beats[i] < 1e-9) continue;
            if (i + 1 < beats.Count) Follow(line, At, beats[i], beats[i + 1], Close * (bounds.Max - bounds.Min), 4);
            else line.Add(new(beats[i], (float)At(beats[i]), 0));
        }
        return line;
    }

    // Adds the start of a segment that follows the values between two beats, in halves while one
    // bend is not close enough.
    private static void Follow(List<AutomationPoint> line, Func<double, double> at, double from, double to, double close, int halves)
    {
        double a = at(from), b = at(to - 1e-9), middle = (from + to) / 2;
        float curve = SegmentBend.Bend(a, b, at(middle));
        bool fits = to - from <= 4 * Gap || Enumerable.Range(1, 7).All(k =>
            Math.Abs(AutomationCurve.Lerp(a, b, k / 8.0, curve) - at(from + (to - from) * k / 8)) <= close);
        if (fits || halves == 0) line.Add(new(from, (float)a, curve));
        else
        {
            Follow(line, at, from, middle, close, halves - 1);
            Follow(line, at, middle, to, close, halves - 1);
        }
    }
}
