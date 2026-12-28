// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Audio-clip ADSR handles, shared by the arrangement lane and the audio clip editor so the
// two read and behave the same. Three handles, in played time over the clip:
//   Attack  — a square at the end of the attack, on the level it reaches (drag sideways);
//   D · S   — a dot at (A+D, sustain) (drag both ways: decay time + sustain level);
//   Release — a square on the sustain line at len−R (drag sideways).
// When decay is 0 the attack ends on the sustain line, so the square and the D·S dot
// share that point (the top-left corner at the identity). The first move decides —
// sideways grabs the attack, up/down grabs the sustain.
// ⌥-drag on the line of a stage bends it, a double-click on a bent line straightens it (#319).
// Double-click on a handle resets its stage; ⌥-click types its values (specs/035).

using Nota.Engine;
using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Input;
using Avalonia.Media;
using Nota.Application;
using Nota.Application.Editing;
using Nota.Application.Localization;

namespace Nota.App;

internal enum AdsrHandle { None, Attack, DecaySustain, Release, AttackOrSustain, AttackCurve, DecayCurve, ReleaseCurve }

/// <summary>Maps the clip's played time (beats 0..Len) and level (0..1) onto a view.</summary>
internal readonly record struct AdsrFrame(double Left, double Right, double Top, double Bottom, double Len, Rect? LoopCorner = null)
{
    public double X(double beat) => Left + (Len > 0 ? beat / Len : 0) * (Right - Left);
    public double Beat(double x) => Right > Left ? (x - Left) / (Right - Left) * Len : 0;
    public double Y(double level) => Bottom - Math.Clamp(level, 0, 1) * (Bottom - Top);
    public double Level(double y) => Bottom > Top ? (Bottom - y) / (Bottom - Top) : 1;
}

internal static class ClipAdsrKit
{
    public const double HitPx = 6;
    private const double Square = 7, Dot = 4;

    public static Point AttackPt(in AdsrFrame f, ClipAdsrSettings a)
        => new(f.X(a.AttackBeats), f.Y(a.DecayBeats > 0 ? 1 : a.Sustain));
    public static Point DecayPt(in AdsrFrame f, ClipAdsrSettings a) => new(f.X(a.AttackBeats + a.DecayBeats), f.Y(a.Sustain));
    public static Point ReleasePt(in AdsrFrame f, ClipAdsrSettings a)
    {
        double x = f.X(f.Len - a.ReleaseBeats);
        double y = f.Y(a.Sustain);
        if (f.LoopCorner is { } corner && x + HitPx >= corner.Left)
            y = Math.Min(y, corner.Top - HitPx - 1);
        return new Point(x, y);
    }

    private static bool Near(Point p, Point q) => Math.Abs(p.X - q.X) <= HitPx && Math.Abs(p.Y - q.Y) <= HitPx;

    /// <summary>The handle under <paramref name="p"/>. The stages are fitted to the clip first so a
    /// clip shortened below A+D+R still shows grabbable handles.</summary>
    public static AdsrHandle Hit(Point p, in AdsrFrame f, ClipAdsrSettings a)
    {
        if (f.Right - f.Left < 12 || f.LoopCorner?.Contains(p) == true) return AdsrHandle.None;
        a = a.Fit(f.Len);
        bool att = Near(p, AttackPt(f, a)), dec = Near(p, DecayPt(f, a));
        if (att && dec) return AdsrHandle.AttackOrSustain;
        if (dec) return AdsrHandle.DecaySustain;
        if (att) return AdsrHandle.Attack;
        if (Near(p, ReleasePt(f, a))) return AdsrHandle.Release;
        return AdsrHandle.None;
    }

    /// <summary>What a press with these keys takes: a handle, else with ⌥ the line of a stage, to
    /// bend it, and on a double-click a bent line, to straighten it.</summary>
    public static AdsrHandle Hit(Point p, in AdsrFrame f, ClipAdsrSettings a, KeyModifiers keys, int clicks = 1)
    {
        var handle = Hit(p, f, a);
        if (handle != AdsrHandle.None || f.Right - f.Left < 12 || f.LoopCorner?.Contains(p) == true) return handle;
        bool bend = keys.HasFlag(KeyModifiers.Alt);
        if (!bend && clicks != 2) return AdsrHandle.None;
        a = a.Fit(f.Len);
        var frame = f;
        if (a.StageAt(p.X, p.Y, f.Len, b => frame.X(b), x => frame.Beat(x), v => frame.Y(v)) is not { } stage) return AdsrHandle.None;
        return bend || a.Curve(stage) != 0 ? CurveOf(stage) : AdsrHandle.None;
    }

    private static AdsrHandle CurveOf(AdsrStage stage) => stage switch
    {
        AdsrStage.Attack => AdsrHandle.AttackCurve,
        AdsrStage.Decay => AdsrHandle.DecayCurve,
        _ => AdsrHandle.ReleaseCurve,
    };

    /// <summary>The stage whose line a handle bends; null for the handles that move.</summary>
    public static AdsrStage? StageOf(AdsrHandle h) => h switch
    {
        AdsrHandle.AttackCurve => AdsrStage.Attack,
        AdsrHandle.DecayCurve => AdsrStage.Decay,
        AdsrHandle.ReleaseCurve => AdsrStage.Release,
        _ => null,
    };

    /// <summary>Settles a shared-corner grab by the first move: sideways = attack, up/down = sustain.</summary>
    public static AdsrHandle Resolve(AdsrHandle h, double dx, double dy)
        => h != AdsrHandle.AttackOrSustain ? h : Math.Abs(dy) > Math.Abs(dx) ? AdsrHandle.DecaySustain : AdsrHandle.Attack;

    /// <summary>Where a handle sits (clip-local beat, level) — the drag reference at press.</summary>
    public static (double beat, double level) Anchor(AdsrHandle h, ClipAdsrSettings a, double len)
    {
        a = a.Fit(len);
        if (StageOf(h) is { } stage) return (0, a.MiddleLevel(stage, len));
        return h switch
        {
            AdsrHandle.DecaySustain => (a.AttackBeats + a.DecayBeats, a.Sustain),
            AdsrHandle.Release => (len - a.ReleaseBeats, a.Sustain),
            _ => (a.AttackBeats, 1.0),
        };
    }

    /// <summary>Moves handle <paramref name="h"/> to (beat, level); the other stages stay put and
    /// the moved one stops where it would cross them or leave the clip.</summary>
    public static ClipAdsrSettings Drag(AdsrHandle h, ClipAdsrSettings start, double beat, double level, double len)
    {
        var a = start.Fit(len);
        if (StageOf(h) is { } stage) return a.Bend(stage, level, len);
        switch (h)
        {
            case AdsrHandle.Attack:
                a = a with { AttackBeats = Math.Clamp(beat, 0, Math.Max(0, len - a.DecayBeats - a.ReleaseBeats)) };
                break;
            case AdsrHandle.DecaySustain:
                a = a with { DecayBeats = Math.Clamp(beat - a.AttackBeats, 0, Math.Max(0, len - a.ReleaseBeats - a.AttackBeats)) };
                a = a with { Sustain = (float)Math.Clamp(level, 0, 1) };
                break;
            case AdsrHandle.Release:
                a = a with { ReleaseBeats = Math.Clamp(len - beat, 0, Math.Max(0, len - a.AttackBeats - a.DecayBeats)) };
                break;
        }
        return a;
    }

    /// <summary>Resets one stage to its identity value (double-click on a handle).</summary>
    public static ClipAdsrSettings Reset(AdsrHandle h, ClipAdsrSettings a)
    {
        if (StageOf(h) is { } stage) return a.WithCurve(stage, 0);
        switch (h)
        {
            case AdsrHandle.Attack: a = a with { AttackBeats = 0, AttackCurve = 0 }; break;
            case AdsrHandle.DecaySustain: a = a with { DecayBeats = 0, DecayCurve = 0, Sustain = 1f }; break;
            case AdsrHandle.Release: a = a with { ReleaseBeats = 0, ReleaseCurve = 0 }; break;
            case AdsrHandle.AttackOrSustain: a = a with { AttackBeats = 0, AttackCurve = 0, DecayBeats = 0, DecayCurve = 0, Sustain = 1f }; break;
        }
        return a;
    }

    /// <summary>The rendered gain curve (engine semantics, so overlapping stages draw as they sound).</summary>
    public static void DrawCurve(DrawingContext ctx, in AdsrFrame f, ClipAdsrSettings a, IPen pen)
    {
        double len = f.Len;
        if (len <= 0) return;
        var geo = new StreamGeometry();
        using (var g = geo.Open())
        {
            g.BeginFigure(new Point(f.X(0), f.Y(a.GainAt(0, len))), false);
            foreach (double t in DrawnBeats(f, a, 0, len))
                g.LineTo(new Point(f.X(t), f.Y(a.GainAt(t, len))));
            g.LineTo(new Point(f.X(len), f.Bottom));
            g.EndFigure(false);
        }
        ctx.DrawGeometry(null, pen, geo);
    }

    // The beats the line is drawn through: every corner, and steps where it curves.
    private static List<double> DrawnBeats(in AdsrFrame f, ClipAdsrSettings a, double from, double to)
    {
        double len = f.Len;
        var ts = new List<double> { from, a.AttackBeats, a.AttackBeats + a.DecayBeats, len - a.ReleaseBeats, to };
        if (a.ReleaseBeats > 0)   // the release multiplies the ADS stage: sample it where it may curve
            for (int i = 1; i < 16; i++) ts.Add(len - a.ReleaseBeats * i / 16.0);
        foreach (var stage in Stages)   // a bent line, in steps
            if (a.Curve(stage) != 0 && a.Beats(stage) > 0)
            {
                var s = a.Span(stage, len);
                int steps = AutomationCurve.DrawSteps(f.X(s.To) - f.X(s.From));
                for (int i = 1; i < steps; i++) ts.Add(s.From + (s.To - s.From) * i / steps);
            }
        ts.RemoveAll(t => t < from || t > to);
        ts.Sort();
        return ts;
    }

    private static readonly AdsrStage[] Stages = [AdsrStage.Attack, AdsrStage.Decay, AdsrStage.Release];
    private static readonly IPen StageHot = new Pen(NotaPalette.Accent, 2.6);

    /// <summary>The stage being bent, or about to be, over the curve in the accent.</summary>
    public static void DrawStage(DrawingContext ctx, in AdsrFrame f, ClipAdsrSettings a, AdsrHandle hot)
    {
        if (StageOf(hot) is not { } stage) return;
        var (start, end) = a.Span(stage, f.Len);
        var from = new Point(f.X(start), f.Y(a.GainAt(start, f.Len)));
        foreach (double t in DrawnBeats(f, a, start, end))
        {
            var to = new Point(f.X(t), f.Y(a.GainAt(t, f.Len)));
            ctx.DrawLine(StageHot, from, to);
            from = to;
        }
    }

    /// <summary>The three handles; <paramref name="hot"/> takes the brass fill.</summary>
    public static void DrawHandles(DrawingContext ctx, in AdsrFrame f, ClipAdsrSettings a, AdsrHandle hot, IBrush fill, IBrush hotFill, IPen? ring)
    {
        if (f.Right - f.Left < 12) return;
        a = a.Fit(f.Len);
        bool hotA = hot is AdsrHandle.Attack or AdsrHandle.AttackOrSustain;
        bool hotD = hot is AdsrHandle.DecaySustain or AdsrHandle.AttackOrSustain;
        var r = ReleasePt(f, a);
        ctx.DrawRectangle(hot == AdsrHandle.Release ? hotFill : fill, ring, new Rect(r.X - Square / 2, r.Y - Square / 2, Square, Square));
        ctx.DrawEllipse(hotD ? hotFill : fill, ring, DecayPt(f, a), Dot, Dot);
        var p = AttackPt(f, a);
        ctx.DrawRectangle(hotA ? hotFill : fill, ring, new Rect(p.X - Square / 2, p.Y - Square / 2, Square, Square));
    }

    private static readonly IPen NodeRing = new Pen(NotaPalette.BgSunken, 2);

    /// <summary>The shape under edit in the clip editor: its line and handles, and what the held
    /// stage is set to.</summary>
    public static void DrawEdited(DrawingContext ctx, in AdsrFrame f, ClipAdsrSettings a, IPen line, AdsrHandle hot, string readout, Rect area)
    {
        DrawCurve(ctx, f, a, line);
        DrawStage(ctx, f, a, hot);
        DrawHandles(ctx, f, a, hot, NotaPalette.TextSecondary, NotaPalette.Accent, NodeRing);
        if (readout.Length == 0) return;
        var text = WaveChip.Text(readout);
        WaveChip.Draw(ctx, text, Math.Clamp(f.Left + 8, 2, Math.Max(2, area.Right - WaveChip.Width(text) - 2)), area.Top + 6);
    }

    /// <summary>"Attack 120 ms" / "Sustain −6.0 dB" — the drag readout for a handle.</summary>
    public static string Readout(AdsrHandle h, ClipAdsrSettings a, double bpm)
    {
        string T(double beats) => NotaNum.Time(beats * 60.0 / Math.Max(1, bpm));
        return h switch
        {
            AdsrHandle.Attack => Loc.F("clip_adsr.attack", T(a.AttackBeats)),
            AdsrHandle.DecaySustain => Loc.F("clip_adsr.decay_sustain", T(a.DecayBeats), SustainText(a.Sustain)),
            AdsrHandle.Release => Loc.F("clip_adsr.release", T(a.ReleaseBeats)),
            AdsrHandle.AttackCurve => Loc.F("clip_adsr.attack_curve", CurveCell.Text(a.AttackCurve)),
            AdsrHandle.DecayCurve => Loc.F("clip_adsr.decay_curve", CurveCell.Text(a.DecayCurve)),
            AdsrHandle.ReleaseCurve => Loc.F("clip_adsr.release_curve", CurveCell.Text(a.ReleaseCurve)),
            _ => "",
        };
    }

    /// <summary>The typeable values of handle <paramref name="h"/> (decay then sustain on the D·S dot).
    /// Positions run over the room the other stages leave, so any typed time fits the clip.
    /// <paramref name="commit"/> writes one ADSR (one undo step); a double-click's reset is one
    /// commit too, carried by the handle's first field.</summary>
    public static IReadOnlyList<ValueField> Fields(AdsrHandle h, Func<ClipAdsrSettings> get, Action<ClipAdsrSettings> commit, double len, Func<double> bpm)
    {
        string T(double beats) => NotaNum.Time(beats * 60.0 / Math.Max(1, bpm()));
        ClipAdsrSettings A() => get().Fit(len);
        double Room(Func<ClipAdsrSettings, double> others) => Math.Max(0, len - others(A()));
        ValueField Time(string name, Func<ClipAdsrSettings, double> others, Func<ClipAdsrSettings, double> read, Func<ClipAdsrSettings, double, ClipAdsrSettings> write, AdsrHandle stage)
            => new(name,
                () => Room(others) is var r && r > 0 ? Math.Clamp(read(A()) / r, 0, 1) : 0,
                n => T(n * Room(others)),
                n => commit(write(A(), n * Room(others))))
            { Reset = () => commit(Reset(stage, A())) };
        var list = new List<ValueField>(2);
        switch (h)
        {
            case AdsrHandle.Attack:
                list.Add(Time(Loc.T("common.attack"), a => a.DecayBeats + a.ReleaseBeats, a => a.AttackBeats, (a, b) => { a = a with { AttackBeats = b }; return a; }, AdsrHandle.Attack));
                break;
            case AdsrHandle.DecaySustain:
                list.Add(Time(Loc.T("common.decay"), a => a.AttackBeats + a.ReleaseBeats, a => a.DecayBeats, (a, b) => { a = a with { DecayBeats = b }; return a; }, AdsrHandle.DecaySustain));
                list.Add(new ValueField(Loc.T("common.sustain"), () => A().Sustain, SustainText, n => { var a = A(); a = a with { Sustain = (float)n }; commit(a); }));
                break;
            case AdsrHandle.AttackOrSustain:   // the shared corner: attack, decay and sustain; one combined reset
                list.Add(Time(Loc.T("common.attack"), a => a.DecayBeats + a.ReleaseBeats, a => a.AttackBeats, (a, b) => { a = a with { AttackBeats = b }; return a; }, AdsrHandle.AttackOrSustain));
                list.Add(Time(Loc.T("common.decay"), a => a.AttackBeats + a.ReleaseBeats, a => a.DecayBeats, (a, b) => { a = a with { DecayBeats = b }; return a; }, AdsrHandle.DecaySustain)
                    with { Reset = null });
                list.Add(new ValueField(Loc.T("common.sustain"), () => A().Sustain, SustainText, n => { var a = A(); a = a with { Sustain = (float)n }; commit(a); }));
                break;
            case AdsrHandle.Release:
                list.Add(Time(Loc.T("common.release"), a => a.AttackBeats + a.DecayBeats, a => a.ReleaseBeats, (a, b) => { a = a with { ReleaseBeats = b }; return a; }, AdsrHandle.Release));
                break;
        }
        return list;
    }

    public static string SustainText(double s) => NotaNum.Db(s <= 0.0011 ? double.NegativeInfinity : AudioMath.LinToDb(s));
}
