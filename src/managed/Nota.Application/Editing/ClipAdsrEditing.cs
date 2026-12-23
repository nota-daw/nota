// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Application.Editing;
using Nota.Engine;

namespace Nota.Application;

/// <summary>A stage of the clip ADSR that takes time, so its line can bend.</summary>
public enum AdsrStage { Attack, Decay, Release }

public static class ClipAdsrEditing
{
    /// <summary>Gain at clip-local beat <paramref name="t"/> of a clip <paramref name="len"/> beats
    /// long — the same shape the engine renders (see Track.h ClipAdsr::gainAt).</summary>
    public static double GainAt(this ClipAdsrSettings a, double t, double len)
    {
        return Math.Clamp(a.HeldAt(t) * a.ReleaseAt(t, len), 0, 1);
    }

    // What the release multiplies the rest by: 1 before it, then down to 0.
    private static double ReleaseAt(this ClipAdsrSettings a, double t, double len)
        => a.ReleaseBeats > 0 && t > len - a.ReleaseBeats
            ? Math.Max(0, 1 - AutomationCurve.Shape((t - (len - a.ReleaseBeats)) / a.ReleaseBeats, a.ReleaseCurve)) : 1;

    // Attack, decay and sustain, before the release multiplies them.
    private static double HeldAt(this ClipAdsrSettings a, double t)
    {
        double top = a.DecayBeats > 0 ? 1 : a.Sustain;
        if (t < a.AttackBeats) return top * AutomationCurve.Shape(Math.Max(0, t) / a.AttackBeats, a.AttackCurve);
        if (t < a.AttackBeats + a.DecayBeats)
            return AutomationCurve.Lerp(1, a.Sustain, (t - a.AttackBeats) / a.DecayBeats, a.DecayCurve);
        return a.Sustain;
    }

    /// <summary>The beats a stage runs between.</summary>
    public static (double From, double To) Span(this ClipAdsrSettings a, AdsrStage stage, double len) => stage switch
    {
        AdsrStage.Attack => (0, a.AttackBeats),
        AdsrStage.Decay => (a.AttackBeats, a.AttackBeats + a.DecayBeats),
        _ => (len - a.ReleaseBeats, len),
    };

    // A stage on its own, without the stages that overlap it: the levels it runs between.
    private static (double From, double To) Levels(this ClipAdsrSettings a, AdsrStage stage) => stage switch
    {
        AdsrStage.Attack => (0, a.DecayBeats > 0 ? 1 : a.Sustain),
        AdsrStage.Decay => (1, a.Sustain),
        _ => (1, 0),
    };

    // Where a bend is measured, as a fraction of the stage, and what the overlapping stages
    // multiply it by there. That is the middle, unless they silence it; 0 when they silence it all.
    private static (double At, double Factor) Grip(this ClipAdsrSettings a, AdsrStage stage, double len)
    {
        var (from, to) = a.Span(stage, len);
        double Factor(double f) => from + (to - from) * f is var t && stage == AdsrStage.Release ? a.HeldAt(t) : a.ReleaseAt(t, len);
        if (Factor(0.5) is > 0.01 and var middle) return (0.5, middle);
        double best = Enumerable.Range(1, 15).Select(i => i / 16.0).MaxBy(f => Factor(f) * f * (1 - f));
        return (best, Factor(best));
    }

    /// <summary>How long a stage is, in beats.</summary>
    public static double Beats(this ClipAdsrSettings a, AdsrStage stage) => stage switch
    {
        AdsrStage.Attack => a.AttackBeats,
        AdsrStage.Decay => a.DecayBeats,
        _ => a.ReleaseBeats,
    };

    public static float Curve(this ClipAdsrSettings a, AdsrStage stage) => stage switch
    {
        AdsrStage.Attack => a.AttackCurve,
        AdsrStage.Decay => a.DecayCurve,
        _ => a.ReleaseCurve,
    };

    /// <summary>The ADSR with a stage bent by <paramref name="curve"/>; a stage of no length stays straight.</summary>
    public static ClipAdsrSettings WithCurve(this ClipAdsrSettings a, AdsrStage stage, double curve)
    {
        float c = a.Beats(stage) > 0 ? (float)Math.Clamp(curve, -1, 1) : 0;
        return stage switch
        {
            AdsrStage.Attack => a with { AttackCurve = c },
            AdsrStage.Decay => a with { DecayCurve = c },
            _ => a with { ReleaseCurve = c },
        };
    }

    /// <summary>The level a bend takes hold of: the drawn line at the middle of a stage.</summary>
    public static double MiddleLevel(this ClipAdsrSettings a, AdsrStage stage, double len)
    {
        var (from, to) = a.Span(stage, len);
        return a.GainAt(from + (to - from) * a.Grip(stage, len).At, len);
    }

    /// <summary>Bends a stage so that the drawn line at its middle comes to <paramref name="level"/>.</summary>
    public static ClipAdsrSettings Bend(this ClipAdsrSettings a, AdsrStage stage, double level, double len)
    {
        var (at, factor) = a.Grip(stage, len);
        if (factor < 1e-4) return a;
        var (from, to) = a.Levels(stage);
        if (at == 0.5) return a.WithCurve(stage, SegmentBend.Bend(from, to, level / factor));
        if (Math.Abs(to - from) < 1e-4) return a.WithCurve(stage, 0);
        double way = (level / factor - from) / (to - from), low = -1, high = 1;
        for (int i = 0; i < 24; i++)   // Shape grows with the curve
        {
            double c = (low + high) / 2;
            if (AutomationCurve.Shape(at, (float)c) < way) low = c; else high = c;
        }
        return a.WithCurve(stage, (low + high) / 2);
    }

    /// <summary>The stage whose drawn line passes within <paramref name="tolerance"/> pixels of a
    /// point, or null. A flat line cannot be bent, and near its ends the handles are meant.</summary>
    public static AdsrStage? StageAt(this ClipAdsrSettings a, double x, double y, double len,
        Func<double, double> beatToX, Func<double, double> xToBeat, Func<double, double> levelToY, double tolerance = SegmentBend.Tolerance)
    {
        double beat = xToBeat(x);
        if (beat < 0 || beat > len) return null;
        AdsrStage stage;
        if (beat > len - a.ReleaseBeats) stage = AdsrStage.Release;
        else if (beat < a.AttackBeats) stage = AdsrStage.Attack;
        else if (beat < a.AttackBeats + a.DecayBeats) stage = AdsrStage.Decay;
        else return null;
        var (from, to) = a.Span(stage, len);
        var levels = a.Levels(stage);
        if (Math.Abs(levels.To - levels.From) * a.Grip(stage, len).Factor < 1e-4) return null;
        bool Near(double b, double level) => Math.Abs(beatToX(b) - x) <= tolerance && Math.Abs(levelToY(level) - y) <= tolerance;
        if (Near(from, a.GainAt(from, len)) || Near(to, a.GainAt(to, len))) return null;
        // Measured to the line itself, not straight up or down: a strong bend is almost vertical.
        const int steps = 12;
        double px = 0, py = 0;
        for (int i = 0; i <= steps; i++)
        {
            double b = Math.Clamp(xToBeat(x + tolerance * (2.0 * i / steps - 1)), from, to);
            double cx = beatToX(b), cy = levelToY(a.GainAt(b, len));
            if (i > 0 && Distance(x, y, px, py, cx, cy) <= tolerance) return stage;
            (px, py) = (cx, cy);
        }
        return null;
    }

    private static double Distance(double x, double y, double ax, double ay, double bx, double by)
    {
        double dx = bx - ax, dy = by - ay, squared = dx * dx + dy * dy;
        double t = squared <= 1e-12 ? 0 : Math.Clamp(((x - ax) * dx + (y - ay) * dy) / squared, 0, 1);
        return Math.Sqrt(Math.Pow(ax + t * dx - x, 2) + Math.Pow(ay + t * dy - y, 2));
    }

    /// <summary>Fits attack, decay and release into the clip's played length.</summary>
    public static ClipAdsrSettings Fit(this ClipAdsrSettings a, double length)
    {
        length = Math.Max(0, length);
        double attack = Math.Clamp(a.AttackBeats, 0, length);
        return a with
        {
            Sustain = Math.Clamp(a.Sustain, 0f, 1f),
            AttackBeats = attack,
            DecayBeats = Math.Clamp(a.DecayBeats, 0, length - attack),
            ReleaseBeats = Math.Clamp(a.ReleaseBeats, 0, length),
        };
    }
}
