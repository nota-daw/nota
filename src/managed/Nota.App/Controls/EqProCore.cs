// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Shared DSP curve math, Vicanek biquads (1:1 mirror of EqFilterBank.cpp), 10-shape metadata,
// 6..96 dB/oct + Brickwall slope table, Piano Ruler geometry, Tilt / Collision overlays,
// Spectrum Grab peak finder, and typed ValueEntry band fields for Nota EQ-8 and Dynamic EQ-8.

using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Nota.Application;
using Nota.Application.Localization;

namespace Nota.App;

/// <summary>Shared filter math, shapes, slopes, channel tokens, piano note snapping, and overlays
/// for Nota EQ-8 and Nota Dynamic EQ-8 (mirrors native EqFilterBank.h/.cpp).</summary>
internal static class EqMath
{
    public const int Bands = 8, MaxSections = 12;
    public const int LowCut = 0, LowShelf = 1, Bell = 2, Notch = 3, HighShelf = 4, HighCut = 5,
        BandPass = 6, TiltShelf = 7, FlatTilt = 8, AllPass = 9, NumTypes = 10;
    public const int St = 0, Mid = 1, Side = 2, Left = 3, Right = 4, NumChannels = 5;
    public const int AnaPre = 0, AnaPost = 1, AnaOff = 2;
    public const double Fmin = 20.0, Fmax = 20000.0;

    // UI display order for Slope (maps legacy 0=12, 1=24, 2=48 + extended 3=6, 4=18, 5=36, 6=72, 7=96, 8=Brickwall).
    public static readonly int[] SlopeOrder = { 3, 0, 4, 1, 5, 2, 6, 7, 8 };
    public static readonly int[] ShelfBellSlopes = { 3, 0, 4, 1, 5, 2 };
    public static readonly double[] GraphRanges = { 3.0, 6.0, 12.0, 18.0, 30.0 };
    public static readonly double[] TiltDbPerOct = { 0.0, 1.5, 3.0, 4.5, 6.0 };

    public static int[] SlopesForType(int type) => type is LowCut or HighCut
        ? SlopeOrder
        : HasSlope(type) ? ShelfBellSlopes : Array.Empty<int>();

    public static string TypeName(int type) => Math.Clamp(type, 0, NumTypes - 1) switch
    {
        LowCut => Loc.T("device.eq.shape.0"),
        LowShelf => Loc.T("device.eq.shape.1"),
        Bell => Loc.T("device.eq.shape.2"),
        Notch => Loc.T("device.eq.shape.3"),
        HighShelf => Loc.T("device.eq.shape.4"),
        HighCut => Loc.T("device.eq.shape.5"),
        BandPass => Loc.T("device.eq.shape.6"),
        TiltShelf => Loc.T("device.eq.shape.7"),
        FlatTilt => Loc.T("device.eq.shape.8"),
        _ => Loc.T("device.eq.shape.9"),
    };

    public static string ChannelName(int ch) => Math.Clamp(ch, 0, NumChannels - 1) switch
    {
        Mid => Loc.T("device.eq.ch.mid"),
        Side => Loc.T("device.eq.ch.side"),
        Left => Loc.T("device.eq.ch.left"),
        Right => Loc.T("device.eq.ch.right"),
        _ => Loc.T("device.eq.ch.stereo"),
    };

    public static string ChannelSeg(int ch) => ChannelName(ch);

    public static string ChannelBadge(int ch) => ch == St ? "" : ChannelName(ch);

    public static string[] AnalyzerSegments() => new[]
    {
        Loc.T("device.eq.ana.pre"),
        Loc.T("device.eq.ana.post"),
        Loc.T("common.off"),
    };

    public static readonly string[] RangeSeg = { "60", "90", "120" };

    public static double GraphRangeDb(int idx) => GraphRanges[Math.Clamp(idx, 0, GraphRanges.Length - 1)];
    public static string GraphRangeLabel(int idx) => $"±{GraphRangeDb(idx):0}\u2009dB";
    public static double AnalyzerFloorDb(int idx) => idx switch { 0 => 60, 2 => 120, _ => 90 };
    public static double TiltSlope(int idx) => TiltDbPerOct[Math.Clamp(idx, 0, TiltDbPerOct.Length - 1)];

    public static int SlopeDbPerOct(int slopeId) => slopeId switch
    {
        3 => 6,
        0 => 12,
        4 => 18,
        1 => 24,
        5 => 36,
        2 => 48,
        6 => 72,
        7 => 96,
        8 => 144,
        _ => 12,
    };

    public static string SlopeLabel(int slopeId) => slopeId == 8 ? Loc.T("device.eq.slope.brick") : NotaNum.F($"{SlopeDbPerOct(slopeId)}\u2009dB");
    public static bool HasGain(int type) => type is LowShelf or Bell or HighShelf or TiltShelf or FlatTilt;
    public static bool HasQ(int type) => type != FlatTilt;
    public static bool HasSlope(int type) => type is LowCut or HighCut or LowShelf or HighShelf or Bell or TiltShelf;

    public static double FreqToN(double f) => Math.Log(Math.Clamp(f, Fmin, Fmax) / Fmin) / Math.Log(Fmax / Fmin);
    public static double NToFreq(double n) => Fmin * Math.Pow(Fmax / Fmin, Math.Clamp(n, 0, 1));
    public static double GainToN(double db, double rangeDb) => 0.5 - Math.Clamp(db / rangeDb, -1.15, 1.15) * 0.45;
    public static double NToGain(double n, double rangeDb) => Math.Clamp((0.5 - n) / 0.45 * rangeDb, -30, 30);

    public static string Hz(double f) => f < 1000 ? NotaNum.F($"{f:0}\u2009Hz") : NotaNum.F($"{f / 1000:0.00}\u2009kHz");
    public static string HzShort(double f)
    {
        if (f < 999.5) return NotaNum.F($"{f:0}");
        double k = f / 1000.0;
        if (k >= 9.95 || Math.Abs(k - Math.Round(k)) < 0.025) return NotaNum.F($"{Math.Round(k):0}k");
        return NotaNum.F($"{k:0.0}k");
    }
    public static string Db(double g) => NotaNum.F($"{g:+0.0;\u22120.0;0.0}");
    public static string Ms(double v) => v < 10 ? NotaNum.F($"{v:0.0}\u2009ms") : NotaNum.F($"{v:0}\u2009ms");

    private static readonly DashStyle LrDash = new(new[] { 2.0, 1.5 }, 0);
    public static IBrush? ChannelInk(int ch, bool bright = false) => ch switch
    {
        Mid => bright ? NotaPalette.TealBright : NotaPalette.Teal,
        Side => NotaPalette.Steel,
        Left => NotaPalette.Sage,
        Right => bright ? NotaPalette.RoseBright : NotaPalette.Rose,
        _ => null,
    };
    public static DashStyle? ChannelDash(int ch) => ch is Left or Right ? LrDash : null;

    // ---- Piano note mapping (A4 = 440 Hz, MIDI 69) ----
    private static readonly string[] NoteNames = { "C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B" };
    public static double FreqToMidi(double f) => 69.0 + 12.0 * Math.Log2(Math.Max(f, 1.0) / 440.0);
    public static double MidiToFreq(double m) => 440.0 * Math.Pow(2.0, (m - 69.0) / 12.0);
    public static double SnapToSemitone(double f) => Math.Clamp(MidiToFreq(Math.Round(FreqToMidi(f))), Fmin, Fmax);
    public static string NoteLabel(double f)
    {
        int m = (int)Math.Round(FreqToMidi(f));
        int note = ((m % 12) + 12) % 12;
        int oct = m / 12 - 1;
        return $"{NoteNames[note]}{oct}";
    }

    // ---- Vicanek analog-matched filter model (1:1 mirror of EqFilterBank.cpp) ----
    public record struct Bq(double B0, double B1, double B2, double A1, double A2);

    private static double ClampW0(double sr, double f0)
    {
        double safeSr = sr > 1 ? sr : 44100;
        double r = Math.Clamp(f0 / safeSr, 1e-5, 0.49);
        return Math.Max(1e-4, 2 * Math.PI * r);
    }

    private static void VicanekDen(double w0, double q, out double a1, out double a2)
    {
        double qq = Math.Max(q, 0.025);
        double inv2Q = 0.5 / qq;
        double e1 = Math.Exp(-inv2Q * w0);
        a1 = inv2Q <= 1.0
            ? -2.0 * e1 * Math.Cos(Math.Sqrt(1.0 - inv2Q * inv2Q) * w0)
            : -2.0 * e1 * Math.Cosh(Math.Sqrt(inv2Q * inv2Q - 1.0) * w0);
        a2 = e1 * e1;
    }

    private static Bq FinalizeB012(double a1, double a2, double B0, double B1, double B2)
    {
        double s0 = Math.Sqrt(Math.Max(B0, 1e-30));
        double s1 = Math.Sqrt(Math.Max(B1, 1e-30));
        double W = 0.5 * (s0 + s1);
        double D = 0.5 * (s0 - s1);
        double cB2 = Math.Max(B2, -0.999999 * W * W);
        double b0 = 0.5 * (W + Math.Sqrt(Math.Max(0, W * W + cB2)));
        return new(b0, D, W - b0, a1, a2);
    }

    private static Bq FirstOrderLP(double sr, double f0)
    {
        double k = Math.Tan(0.5 * ClampW0(sr, f0)), a0 = 1 + k;
        return new(k / a0, k / a0, 0, (k - 1) / a0, 0);
    }

    private static Bq FirstOrderHP(double sr, double f0)
    {
        double k = Math.Tan(0.5 * ClampW0(sr, f0)), a0 = 1 + k;
        return new(1 / a0, -1 / a0, 0, (k - 1) / a0, 0);
    }

    private static Bq FirstOrderLowShelf(double sr, double f0, double gainDb)
    {
        if (Math.Abs(gainDb) < 1e-6) return new(1, 0, 0, 0, 0);
        double G = Math.Pow(10, gainDb / 20), sg = Math.Sqrt(G), k = Math.Tan(0.5 * ClampW0(sr, f0));
        double a0 = 1 + k / sg;
        return new((1 + k * sg) / a0, (k * sg - 1) / a0, 0, (k / sg - 1) / a0, 0);
    }

    private static Bq VicanekLP(double sr, double f0, double q)
    {
        double w0 = ClampW0(sr, f0);
        VicanekDen(w0, q, out double a1, out double a2);
        double A0 = (1 + a1 + a2) * (1 + a1 + a2), A1 = (1 - a1 + a2) * (1 - a1 + a2), A2 = -4 * a2;
        double qq = Math.Max(q, 0.025);
        double resT = Math.Clamp((qq - 1.8) / 2.5, 0.0, 1.0);
        double wFit = Math.Min(w0, 0.5 * Math.PI + resT * (w0 - 0.5 * Math.PI));
        double h = Math.Sin(0.5 * wFit), s1 = h * h, s0 = 1 - s1, s2 = Math.Max(4 * s0 * s1, 1e-18);
        double uFit = wFit / w0, uFit2 = uFit * uFit;
        double haFit2 = 1.0 / ((1 - uFit2) * (1 - uFit2) + uFit2 / (qq * qq));
        double uNyq = Math.PI / w0, uNyq2 = uNyq * uNyq;
        double haNyq2 = 1.0 / ((1 - uNyq2) * (1 - uNyq2) + uNyq2 / (qq * qq));
        double B0 = A0, B1 = A1 * haNyq2;
        double B2 = (haFit2 * (A0 * s0 + A1 * s1 + A2 * s2) - B0 * s0 - B1 * s1) / s2;
        return FinalizeB012(a1, a2, B0, B1, B2);
    }

    private static Bq VicanekHP(double sr, double f0, double q)
    {
        double w0 = ClampW0(sr, f0);
        VicanekDen(w0, q, out double a1, out double a2);
        double A0 = (1 + a1 + a2) * (1 + a1 + a2), A1 = (1 - a1 + a2) * (1 - a1 + a2), A2 = -4 * a2;
        double h = Math.Sin(0.5 * w0), s1 = Math.Max(h * h, 1e-12), s0 = 1 - s1, s2 = 4 * s0 * s1;
        double denW0 = Math.Max(A0 * s0 + A1 * s1 + A2 * s2, 1e-24);
        double b0 = Math.Max(q, 0.025) * Math.Sqrt(denW0) / (4 * s1);
        return new(b0, -2 * b0, b0, a1, a2);
    }

    private static Bq VicanekBP(double sr, double f0, double q)
    {
        double w0 = ClampW0(sr, f0);
        VicanekDen(w0, q, out double a1, out double a2);
        double A0 = (1 + a1 + a2) * (1 + a1 + a2), A1 = (1 - a1 + a2) * (1 - a1 + a2), A2 = -4 * a2;
        double h = Math.Sin(0.5 * w0), s1 = h * h, s0 = 1 - s1, s2 = 4 * s0 * s1;
        double denW0 = Math.Max(A0 * s0 + A1 * s1 + A2 * s2, 1e-24);
        double b0 = Math.Sqrt(denW0) / (2 * Math.Max(Math.Sin(w0), 1e-6));
        return new(b0, 0, -b0, a1, a2);
    }

    private static Bq VicanekBell(double sr, double f0, double gainDb, double q)
    {
        if (Math.Abs(gainDb) < 1e-6) return new(1, 0, 0, 0, 0);
        bool cut = gainDb < 0;
        double G = Math.Pow(10, Math.Abs(gainDb) / 20), qq = Math.Max(q, 0.025), w0 = ClampW0(sr, f0);
        VicanekDen(w0, qq, out double a1, out double a2);
        double A0 = (1 + a1 + a2) * (1 + a1 + a2), A1 = (1 - a1 + a2) * (1 - a1 + a2), A2 = -4 * a2;
        double h = Math.Sin(0.5 * w0), s1 = h * h, s0 = 1 - s1, s2 = Math.Max(4 * s0 * s1, 1e-18);
        double u = Math.PI / Math.Max(w0, 1e-6), u2 = u * u, bBase = (1 - u2) * (1 - u2);
        double B0 = A0, B1 = A1 * (bBase + (G * u / qq) * (G * u / qq)) / Math.Max(bBase + (u / qq) * (u / qq), 1e-18);
        double B2 = (G * G * (A0 * s0 + A1 * s1 + A2 * s2) - B0 * s0 - B1 * s1) / s2;
        var c = FinalizeB012(a1, a2, B0, B1, B2);
        return cut ? new(1 / c.B0, c.A1 / c.B0, c.A2 / c.B0, c.B1 / c.B0, c.B2 / c.B0) : c;
    }

    private static Bq VicanekLS(double sr, double f0, double gainDb, double q)
    {
        if (Math.Abs(gainDb) < 1e-6) return new(1, 0, 0, 0, 0);
        bool cut = gainDb < 0;
        double G = Math.Pow(10, Math.Abs(gainDb) / 20), g4 = Math.Pow(G, 0.25), qq = Math.Clamp(q, 0.1, 20);
        double w0 = ClampW0(sr, f0), wp = w0 / g4;
        VicanekDen(wp, qq, out double a1, out double a2);
        double A0 = (1 + a1 + a2) * (1 + a1 + a2), A1 = (1 - a1 + a2) * (1 - a1 + a2), A2 = -4 * a2;
        double Ha2(double w)
        {
            double rz = w / (w0 * g4), rp = w / wp;
            double num = (1 - rz * rz) * (1 - rz * rz) + (rz / qq) * (rz / qq);
            double den = (1 - rp * rp) * (1 - rp * rp) + (rp / qq) * (rp / qq);
            return (G * G) * num / Math.Max(den, 1e-24);
        }
        double B0 = A0 * G * G, B1 = A1 * Ha2(Math.PI);
        double h = Math.Sin(0.5 * w0), s1 = h * h, s0 = 1 - s1, s2 = Math.Max(4 * s0 * s1, 1e-18);
        double B2 = (Ha2(w0) * (A0 * s0 + A1 * s1 + A2 * s2) - B0 * s0 - B1 * s1) / s2;
        var c = FinalizeB012(a1, a2, B0, B1, B2);
        return cut ? new(1 / c.B0, c.A1 / c.B0, c.A2 / c.B0, c.B1 / c.B0, c.B2 / c.B0) : c;
    }

    private static Bq VicanekHS(double sr, double f0, double gainDb, double q)
    {
        if (Math.Abs(gainDb) < 1e-6) return new(1, 0, 0, 0, 0);
        var c = VicanekLS(sr, f0, -gainDb, q);
        double G = Math.Pow(10, gainDb / 20);
        return new(c.B0 * G, c.B1 * G, c.B2 * G, c.A1, c.A2);
    }

    private static Bq VicanekTilt(double sr, double f0, double gainDb, double q)
    {
        if (Math.Abs(gainDb) < 1e-6) return new(1, 0, 0, 0, 0);
        var c = VicanekHS(sr, f0, gainDb, q);
        double m = Math.Pow(10, -gainDb / 40);
        return new(c.B0 * m, c.B1 * m, c.B2 * m, c.A1, c.A2);
    }

    private static int SlopeToOrder(int slope) => slope switch
    {
        3 => 1,
        0 => 2,
        4 => 3,
        1 => 4,
        5 => 6,
        2 => 8,
        6 => 12,
        7 => 16,
        8 => 24,
        _ => 2,
    };

    private static int ButterworthQs(int order, Span<double> qOut, out bool hasFirst)
    {
        hasFirst = (order & 1) != 0;
        int pairs = order / 2;
        for (int k = 0; k < pairs; k++)
        {
            double ang = Math.PI * (2 * k + 1 + (hasFirst ? 1 : 0)) / (2.0 * order);
            qOut[k] = 0.5 / Math.Cos(ang);
        }
        return pairs;
    }

    public static int Cascade(Span<Bq> into, int type, int slope, double sr, double f0, double gDb, double q, bool adaptiveQ = false)
    {
        double safeSr = sr > 1 ? sr : 44100;
        double safeF0 = Math.Clamp(f0, 10, 0.49 * safeSr);
        double safeQ = Math.Clamp(q, 0.025, 40);
        if (adaptiveQ && type == Bell) safeQ = Math.Clamp(safeQ * (1.0 + 0.045 * Math.Abs(gDb)), 0.025, 40);

        if (type is LowCut or HighCut)
        {
            bool hp = type == LowCut;
            int order = SlopeToOrder(slope);
            Span<double> bq = stackalloc double[MaxSections];
            int pairs = ButterworthQs(order, bq, out bool hasFirst), idx = 0;
            if (hasFirst) into[idx++] = hp ? FirstOrderHP(safeSr, safeF0) : FirstOrderLP(safeSr, safeF0);
            double res = safeQ / 0.70710678;
            bool brick = slope == 8;
            for (int k = 0; k < pairs && idx < MaxSections; k++)
            {
                double qk = k == pairs - 1
                    ? Math.Clamp(bq[k] * res * (brick ? 1.25 : 1.0), 0.025, 40)
                    : brick && k == pairs - 2 ? Math.Clamp(bq[k] * 1.15, 0.025, 40) : bq[k];
                into[idx++] = hp ? VicanekHP(safeSr, safeF0, qk) : VicanekLP(safeSr, safeF0, qk);
            }
            return idx;
        }
        if (type is LowShelf or HighShelf or TiltShelf)
        {
            int order = Math.Min(SlopeToOrder(slope), 8);
            if (order == 1)
            {
                if (type == LowShelf) into[0] = FirstOrderLowShelf(safeSr, safeF0, gDb);
                else
                {
                    var c = FirstOrderLowShelf(safeSr, safeF0, -gDb);
                    double m = Math.Pow(10, type == TiltShelf ? gDb / 40 : gDb / 20);
                    into[0] = new(c.B0 * m, c.B1 * m, 0, c.A1, 0);
                }
                return 1;
            }
            Span<double> bq = stackalloc double[MaxSections];
            int pairs = Math.Max(1, ButterworthQs(order, bq, out bool hasFirst)), idx = 0;
            double gPer = gDb / (pairs + (hasFirst ? 1 : 0)), res = Math.Clamp(safeQ, 0.1, 20) / 0.70710678;
            if (hasFirst)
            {
                var c = FirstOrderLowShelf(safeSr, safeF0, type == LowShelf ? gPer : -gPer);
                if (type != LowShelf) { double m = Math.Pow(10, type == TiltShelf ? gPer / 40 : gPer / 20); c = new(c.B0 * m, c.B1 * m, 0, c.A1, 0); }
                into[idx++] = c;
            }
            for (int k = 0; k < pairs && idx < MaxSections; k++)
            {
                double qk = pairs == 1 ? safeQ : Math.Clamp(bq[k] * (k == pairs - 1 ? res : 1.0), 0.1, 20);
                into[idx++] = type == LowShelf ? VicanekLS(safeSr, safeF0, gPer, qk)
                    : type == HighShelf ? VicanekHS(safeSr, safeF0, gPer, qk)
                    : VicanekTilt(safeSr, safeF0, gPer, qk);
            }
            return idx;
        }
        if (type == Bell)
        {
            int order = SlopeToOrder(slope);
            int n = order <= 2 ? 1 : Math.Clamp(order / 2, 2, 4);
            if (n == 1) { into[0] = VicanekBell(safeSr, safeF0, gDb, slope == 3 ? Math.Max(0.025, safeQ * 0.65) : safeQ); return 1; }
            if (Math.Abs(gDb) < 1e-6) { into[0] = new(1, 0, 0, 0, 0); return 1; }
            double bwOct = Math.Asinh(0.5 / Math.Max(safeQ, 0.05)) * 2.0 / Math.Log(2) * 0.45;
            double qStage = Math.Clamp(safeQ * Math.Sqrt(n), 0.025, 40), gTry = gDb / n, w0 = ClampW0(safeSr, safeF0);
            for (int it = 0; it < 2; it++)
            {
                for (int k = 0; k < n; k++)
                {
                    double t = (k / (double)(n - 1) - 0.5) * 2.0;
                    into[k] = VicanekBell(safeSr, Math.Clamp(safeF0 * Math.Pow(2, t * bwOct * 0.5), 10, 0.48 * safeSr), gTry, qStage);
                }
                double m0 = BandMagDb(into, n, w0);
                if (Math.Abs(m0) > 1e-4) gTry *= gDb / m0;
            }
            for (int k = 0; k < n; k++)
            {
                double t = (k / (double)(n - 1) - 0.5) * 2.0;
                into[k] = VicanekBell(safeSr, Math.Clamp(safeF0 * Math.Pow(2, t * bwOct * 0.5), 10, 0.48 * safeSr), gTry, qStage);
            }
            return n;
        }
        if (type == FlatTilt)
        {
            if (Math.Abs(gDb) < 1e-6) { into[0] = new(1, 0, 0, 0, 0); return 1; }
            ReadOnlySpan<double> anchors = stackalloc double[] { 25, 100, 400, 1600, 6400, 20000 };
            for (int k = 0; k < 6; k++) into[k] = FirstOrderLowShelf(safeSr, Math.Clamp(anchors[k], 15, 0.48 * safeSr), -gDb / 6.0);
            double w0 = ClampW0(safeSr, safeF0), m = Math.Pow(10, BandMagDb(into, 6, w0) / 20);
            if (m > 1e-12) into[0] = new(into[0].B0 / m, into[0].B1 / m, 0, into[0].A1, 0);
            return 6;
        }
        if (type == BandPass) { into[0] = VicanekBP(safeSr, safeF0, safeQ); return 1; }
        double wn = ClampW0(safeSr, safeF0), cw = Math.Cos(wn), sw = Math.Sin(wn), al = sw / (2 * Math.Max(safeQ, 0.025));
        double a0n = 1 + al;
        if (type == Notch) { into[0] = new(1 / a0n, -2 * cw / a0n, 1 / a0n, -2 * cw / a0n, (1 - al) / a0n); return 1; }
        if (type == AllPass) { into[0] = new((1 - al) / a0n, -2 * cw / a0n, (1 + al) / a0n, -2 * cw / a0n, (1 - al) / a0n); return 1; }
        into[0] = new(1, 0, 0, 0, 0);
        return 1;
    }

    public static double MagSq(in Bq k, double w)
    {
        double cw = Math.Cos(w), c2 = 2 * cw * cw - 1;
        double num = k.B0 * k.B0 + k.B1 * k.B1 + k.B2 * k.B2 + 2 * (k.B0 * k.B1 + k.B1 * k.B2) * cw + 2 * k.B0 * k.B2 * c2;
        double den = 1 + k.A1 * k.A1 + k.A2 * k.A2 + 2 * (k.A1 + k.A1 * k.A2) * cw + 2 * k.A2 * c2;
        return num / Math.Max(den, 1e-24);
    }

    public static double BandMagDb(ReadOnlySpan<Bq> secs, int n, double w)
    {
        double m2 = 1;
        for (int s = 0; s < n; s++) m2 *= MagSq(secs[s], w);
        return 10 * Math.Log10(Math.Max(m2, 1e-24));
    }

    public static double LinearPhaseBrickwallDb(bool isLowCut, double fc, double sr, double freqHz)
    {
        double binStep = sr / 2048.0;
        double trans = Math.Max(binStep * 1.5, fc * 0.015);
        double h;
        if (isLowCut)
        {
            if (freqHz <= fc - trans) h = 0.0;
            else if (freqHz >= fc + trans) h = 1.0;
            else h = 0.5 - 0.5 * Math.Cos(Math.PI * (freqHz - (fc - trans)) / (2.0 * trans));
        }
        else
        {
            if (freqHz >= fc + trans) h = 0.0;
            else if (freqHz <= fc - trans) h = 1.0;
            else h = 0.5 + 0.5 * Math.Cos(Math.PI * (freqHz - (fc - trans)) / (2.0 * trans));
        }
        return 20.0 * Math.Log10(Math.Max(h, 1e-12));
    }

    public static ValueField[] BandFields(IAudioEngine e, int track, int device, int band, int freqP, int gainP, int qP,
        bool hasGain, Action after)
    {
        ValueField F(string name, int p, Func<double, double> toN, Func<double, double> fromN, Func<double, string> text) => new(
            Loc.F("device.eq.band_heading", band + 1) + NotaNum.F($" · {name}"), () => toN(e.DeviceGetParam(track, device, p)), n => text(fromN(n)),
            n => e.DeviceSetParam(track, device, p, (float)fromN(Math.Clamp(n, 0, 1))),
            () => e.BeginAutomationWrite(track, AutomationTarget.DeviceParam, device, p, ""),
            () => e.EndAutomationWrite(track, AutomationTarget.DeviceParam, device, p, "")) { After = after };
        var freq = F(Loc.T("common.frequency"), freqP, FreqToN, NToFreq, Hz);
        var q = F("Q", qP, v => Math.Log(Math.Clamp(v, 0.025, 40) / 0.025) / Math.Log(1600),
            n => 0.025 * Math.Pow(1600, n), v => NotaNum.F($"{v:0.00}"));
        return hasGain
            ? new[] { freq, F(Loc.T("common.gain"), gainP, g => (Math.Clamp(g, -30, 30) + 30) / 60, n => n * 60 - 30, g => Db(g) + "\u2009dB"), q }
            : new[] { freq, q };
    }
}

/// <summary>Shared visual overlays and interactive helpers for EQ-8 and Dynamic EQ-8 graphs.</summary>
internal static class EqGraphOverlay
{
    public const double PianoH = 19;
    private const double BlackHalfSt = 0.39;
    private static readonly (int Note, double LeftOff, double RightOff)[] WhiteLayout =
    {
        (0, -0.5, 1.0),   // C
        (2,  1.0, 3.0),   // D
        (4,  3.0, 4.5),   // E
        (5,  4.5, 6.0),   // F
        (7,  6.0, 8.0),   // G
        (9,  8.0, 10.0),  // A
        (11, 10.0, 11.5), // B
    };
    private static readonly int[] BlackOffsets = { 1, 3, 6, 8, 10 };
    private static readonly IBrush CollisionFill = NotaPalette.Wash(NotaPalette.Rose, 0x3A);
    private static readonly IBrush GrabFill = NotaPalette.AccentSubtle;
    private static readonly IPen PianoBorder = new Pen(NotaPalette.GraphBorder, 1.0);
    private static readonly IPen PianoSeam = new Pen(NotaPalette.BgSunken, 1.0);
    private static readonly IPen GrabPen = new Pen(NotaPalette.AccentBright, 1.2);
    private static readonly IPen AxisZeroPen = new Pen(NotaPalette.TextTertiary, 0.8);

    /// <summary>Render a recessed EQ graph window with its plot strictly clipped inside the 1px border
    /// (and above any active Piano Ruler) before stroking the perimeter frame cleanly on top.</summary>
    public static void RenderWindow(DrawingContext ctx, Rect frame, double h, bool piano, Point? hoverPos, double? activeHz, Action drawPlot)
    {
        NotaGraph.Window(ctx, frame, () =>
        {
            if (piano)
            {
                using (ctx.PushClip(new Rect(1, 1, Math.Max(0, frame.Width - 2), Math.Max(0, h - 1))))
                    drawPlot();
                DrawPiano(ctx, frame.Width, h, hoverPos, activeHz);
            }
            else
            {
                drawPlot();
            }
        });
    }

    /// <summary>Draw decade lines, dB grid lines, and the 0 dB reference line inset inside the 1px frame.</summary>
    public static double[] DrawGrid(DrawingContext ctx, double w, double h, double gRange, bool piano,
        Func<double, double> xOf, Func<double, double> yOf, IPen gridPen)
    {
        double top = 1, bot = piano ? h : Math.Max(1, h - 1);
        double left = 1, right = Math.Max(1, w - 1);
        foreach (double f in new[] { 50.0, 100, 200, 500, 1000, 2000, 5000, 10000 })
            ctx.DrawLine(gridPen, new Point(xOf(f), top), new Point(xOf(f), bot));
        double[] gridDb = gRange <= 3 ? new[] { -2.0, 2.0 }
            : gRange <= 6 ? new[] { -4.0, 4.0 }
            : gRange <= 12 ? new[] { -6.0, 6.0 }
            : gRange <= 18 ? new[] { -12.0, -6.0, 6.0, 12.0 }
            : new[] { -24.0, -12.0, 12.0, 24.0 };
        foreach (double gd in gridDb) ctx.DrawLine(gridPen, new Point(left, yOf(gd)), new Point(right, yOf(gd)));
        ctx.DrawLine(AxisZeroPen, new Point(left, yOf(0)), new Point(right, yOf(0)));
        return gridDb;
    }

    /// <summary>Apply visual spectral tilt (dB/oct pivoted around 1 kHz) without mutating raw data.</summary>
    public static void ApplyTilt(float[] src, float[] dst, double tiltDbPerOct)
    {
        int n = Math.Min(src.Length, dst.Length);
        if (Math.Abs(tiltDbPerOct) < 0.05) { Array.Copy(src, dst, n); return; }
        for (int i = 0; i < n; i++)
        {
            double f = EqMath.Fmin * Math.Pow(EqMath.Fmax / EqMath.Fmin, i / (double)Math.Max(1, n - 1));
            dst[i] = src[i] + (float)(tiltDbPerOct * Math.Log2(f / 1000.0));
        }
    }

    /// <summary>Draw rose sidechain collision wash where external key masks the main spectrum.</summary>
    public static void DrawCollision(DrawingContext ctx, float[] main, float[] sc, double w, double h, double anaFloorDb)
    {
        int n = Math.Min(main.Length, sc.Length);
        if (n < 4) return;
        double thresh = -anaFloorDb + 6.0;
        for (int i = 1; i < n - 1; i++)
        {
            if (sc[i] < thresh || sc[i] < main[i] - 3.0f) continue;
            double x0 = (i - 0.5) / (n - 1) * w, x1 = (i + 0.5) / (n - 1) * w;
            ctx.FillRectangle(CollisionFill, new Rect(x0, 0, Math.Max(1.0, x1 - x0), h));
        }
    }

    private static (double MinM, double SpanM) MidiAxisSpan()
    {
        double minM = EqMath.FreqToMidi(EqMath.Fmin), maxM = EqMath.FreqToMidi(EqMath.Fmax);
        return (minM, maxM - minM);
    }

    private static double BlackRowHeight() => Math.Round((PianoH - 1) * 0.54);

    /// <summary>Resolve the visual piano key at pointer <paramref name="p"/> to its exact semitone MIDI note.</summary>
    public static int PianoMidiAt(Point p, double w, double yTop)
    {
        var (minM, spanM) = MidiAxisSpan();
        double safeW = Math.Max(1, w);
        double MidiOfX(double x) => minM + Math.Clamp(x / safeW, 0, 1) * spanM;
        double XOfMidi(double m) => (m - minM) / spanM * safeW;

        double mCur = MidiOfX(p.X);
        int octCenter = (int)Math.Floor(mCur / 12.0);
        if (p.Y - (yTop + 1) <= BlackRowHeight())
        {
            for (int oct = octCenter - 1; oct <= octCenter + 1; oct++)
            {
                int baseM = oct * 12;
                foreach (int bOff in BlackOffsets)
                {
                    int bm = baseM + bOff;
                    if (p.X >= XOfMidi(bm - BlackHalfSt) && p.X <= XOfMidi(bm + BlackHalfSt)) return bm;
                }
            }
        }
        for (int oct = octCenter - 1; oct <= octCenter + 1; oct++)
        {
            int baseM = oct * 12;
            foreach (var (note, lOff, rOff) in WhiteLayout)
                if (mCur >= baseM + lOff && mCur < baseM + rOff) return baseM + note;
        }
        return (int)Math.Round(mCur);
    }

    /// <summary>Snap pointer <paramref name="p"/> inside the Piano Ruler to its exact semitone frequency.</summary>
    public static double PianoHzAt(Point p, double w, double yTop)
        => Math.Clamp(EqMath.MidiToFreq(PianoMidiAt(p, w, yTop)), EqMath.Fmin, EqMath.Fmax);

    /// <summary>Draw the interactive Piano Ruler along the bottom of the graph.</summary>
    public static void DrawPiano(DrawingContext ctx, double w, double yTop, Point? hoverPos, double? activeHz)
    {
        if (w < 8) return;
        var (minM, spanM) = MidiAxisSpan();
        double XOfMidi(double m) => (m - minM) / spanM * w;
        double MidiOfX(double x) => minM + Math.Clamp(x / Math.Max(1, w), 0, 1) * spanM;

        double innerTop = yTop + 1, innerH = PianoH - 1, blackH = BlackRowHeight();
        int octLo = (int)Math.Floor(minM / 12.0) - 1, octHi = (int)Math.Ceiling((minM + spanM) / 12.0);

        int? litMidi = null;
        bool pointerInPiano = hoverPos is { } hp0 && hp0.Y >= yTop && hp0.Y <= yTop + PianoH;
        double? hoverExactX = null;
        if (hoverPos is { } hp)
        {
            if (pointerInPiano) litMidi = PianoMidiAt(hp, w, yTop);
            else if (hp.Y >= 0 && hp.Y < yTop)
            {
                hoverExactX = Math.Clamp(hp.X, 1, w - 1);
                litMidi = (int)Math.Round(MidiOfX(hp.X));
            }
        }

        using (ctx.PushClip(new Rect(0, innerTop, w, innerH + 2)))
        {
            // White key bed + hovered white key tint
            ctx.FillRectangle(NotaPalette.MiniKeyWhite, new Rect(0, innerTop, w, innerH + 2));
            if (litMidi is { } lm)
            {
                int oct = (int)Math.Floor(lm / 12.0), baseM = oct * 12;
                foreach (var (note, lOff, rOff) in WhiteLayout)
                {
                    if (baseM + note != lm) continue;
                    double wx0 = XOfMidi(baseM + lOff), wx1 = XOfMidi(baseM + rOff);
                    ctx.FillRectangle(NotaPalette.AccentSoft, new Rect(wx0, innerTop, Math.Max(1, wx1 - wx0), innerH + 2));
                    break;
                }
            }

            // Crisp 1px white-key dividers aligned to pixel grid
            for (int oct = octLo; oct <= octHi; oct++)
            {
                int baseM = oct * 12;
                foreach (var (_, _, rOff) in WhiteLayout)
                {
                    double xr = XOfMidi(baseM + rOff);
                    if (xr < 1.5 || xr > w - 1.5) continue;
                    double xs = Math.Round(xr) + 0.5;
                    ctx.DrawLine(PianoSeam, new Point(xs, innerTop), new Point(xs, innerTop + innerH + 1));
                }
            }

            // Clear C-octave labels in the unobstructed lower apron
            double apronTop = innerTop + blackH, apronH = innerH - blackH, lastRight = -4;
            for (int oct = octLo; oct <= octHi; oct++)
            {
                int cMidi = oct * 12, octNum = oct - 1;
                if (octNum < 0) continue;
                var ft = new NotaFormattedText($"C{octNum}", System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                    NotaFonts.SansMedium, NotaType.Axis, NotaPalette.TextSecondary, NotaTextSize.InCard);
                double tx = Math.Round(XOfMidi(cMidi - 0.5)) + 2.0;
                if (tx < 3 || tx + ft.Width > w - 3 || tx <= lastRight + 4) continue;
                IBrush plate = litMidi == cMidi ? NotaPalette.AccentSoft : NotaPalette.MiniKeyWhite;
                ctx.FillRectangle(plate, new Rect(tx - 0.5, apronTop, ft.Width + 1.0, apronH + 1));
                ctx.DrawText(ft, new Point(tx, Math.Round(apronTop + (apronH - ft.Height) / 2.0 - 0.5)));
                lastRight = tx + ft.Width;
            }

            // Black keys (C#, D#, F#, G#, A#) centered symmetrically over sharp frequencies
            for (int oct = octLo; oct <= octHi; oct++)
            {
                int baseM = oct * 12;
                foreach (int bOff in BlackOffsets)
                {
                    int bm = baseM + bOff;
                    double bx0 = XOfMidi(bm - BlackHalfSt), bx1 = XOfMidi(bm + BlackHalfSt);
                    if (bx1 < 0 || bx0 > w) continue;
                    double bw = Math.Max(1.5, bx1 - bx0), kr = Math.Min(1.5, bw * 0.28);
                    IBrush fill = litMidi == bm ? NotaPalette.Accent : NotaPalette.MiniKeyBlack;
                    ctx.DrawRectangle(fill, null, new Rect(bx0, innerTop - kr, bw, blackH + kr), kr, kr);
                }
            }

            // Selected band pitch tick + plot cursor hairline
            if (activeHz is { } ahz && ahz >= EqMath.Fmin && ahz <= EqMath.Fmax)
            {
                double ax = XOfMidi(EqMath.FreqToMidi(ahz));
                if (ax >= 1 && ax <= w - 1)
                    ctx.FillRectangle(NotaPalette.Accent, new Rect(ax - 1.0, innerTop, 2.0, 4.0));
            }
            if (hoverExactX is { } hx)
                ctx.DrawLine(GrabPen, new Point(hx, innerTop), new Point(hx, innerTop + innerH));
        }

        ctx.DrawLine(PianoBorder, new Point(1, yTop + 0.5), new Point(Math.Max(1, w - 1), yTop + 0.5));
    }

    /// <summary>Find strongest spectral peak near cursor X for Spectrum Grab.</summary>
    public static (bool Found, double Hz, double Db) FindPeak(float[] spec, double xNorm, double anaFloorDb)
    {
        int n = spec.Length;
        if (n < 8) return (false, 0, -120);
        int center = Math.Clamp((int)Math.Round(xNorm * (n - 1)), 2, n - 3);
        int win = Math.Max(4, n / 24), best = -1;
        float bestVal = (float)(-anaFloorDb + 12.0);
        for (int i = Math.Max(2, center - win); i <= Math.Min(n - 3, center + win); i++)
        {
            if (spec[i] > bestVal && spec[i] >= spec[i - 1] && spec[i] >= spec[i + 1])
            {
                bestVal = spec[i];
                best = i;
            }
        }
        if (best < 0) return (false, 0, -120);
        double hz = EqMath.Fmin * Math.Pow(EqMath.Fmax / EqMath.Fmin, best / (double)(n - 1));
        return (true, hz, bestVal);
    }

    private static readonly IPen[] ChannelCurvePens =
    {
        new Pen(NotaPalette.AccentBright, NotaGraph.PrimaryWidth, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round),
        new Pen(NotaPalette.TealBright, NotaGraph.SecondaryWidth, lineJoin: PenLineJoin.Round),
        new Pen(NotaPalette.Steel, NotaGraph.SecondaryWidth, lineJoin: PenLineJoin.Round),
        new Pen(NotaPalette.Sage, NotaGraph.SecondaryWidth, lineJoin: PenLineJoin.Round) { DashStyle = new DashStyle(new[] { 3.0, 2.0 }, 0) },
        new Pen(NotaPalette.RoseBright, NotaGraph.SecondaryWidth, lineJoin: PenLineJoin.Round) { DashStyle = new DashStyle(new[] { 3.0, 2.0 }, 0) },
    };

    public static IPen ChannelCurvePen(int ch) => ChannelCurvePens[Math.Clamp(ch, 0, ChannelCurvePens.Length - 1)];

    public static void DrawChannelLegend(
        DrawingContext ctx,
        double right,
        bool hasStereo,
        bool hasMid,
        bool hasSide,
        bool hasLeft,
        bool hasRight,
        bool hasMatch = false)
    {
        var items = new List<(string Label, IBrush Ink, NotaGraph.Mark Mark)>();
        if (hasMid || hasSide || hasLeft || hasRight)
        {
            if (hasStereo) items.Add((EqMath.ChannelName(EqMath.St), NotaPalette.AccentBright, NotaGraph.Mark.Line));
            if (hasMid) items.Add((EqMath.ChannelName(EqMath.Mid), NotaPalette.TealBright, NotaGraph.Mark.Line));
            if (hasSide) items.Add((EqMath.ChannelName(EqMath.Side), NotaPalette.Steel, NotaGraph.Mark.Line));
            if (hasLeft) items.Add((EqMath.ChannelName(EqMath.Left), NotaPalette.Sage, NotaGraph.Mark.Dashed));
            if (hasRight) items.Add((EqMath.ChannelName(EqMath.Right), NotaPalette.RoseBright, NotaGraph.Mark.Dashed));
        }
        if (hasMatch)
            items.Add((Loc.T("device.eq.target_lower"), NotaPalette.TextSecondary, NotaGraph.Mark.Line));
        if (items.Count > 0)
            NotaGraph.Legend(ctx, right, 4, items.ToArray());
    }

    public static void DrawHoverReadout(DrawingContext ctx, double w, double h, double freqHz, double? gainDb, bool piano)
    {
        if (w < 60 || h < 24) return;
        string text = EqMath.Hz(freqHz) + (piano ? $" ({EqMath.NoteLabel(freqHz)})" : "")
            + (gainDb is { } gdb ? " · " + EqMath.Db(gdb) + "\u2009dB" : "");
        var ft = NotaGraph.AxisText(text, NotaPalette.TextSecondary);
        double x = Math.Max(4, w - ft.Width - 6);
        double y = Math.Max(4, h - ft.Height - 4);
        NotaGraph.PlateText(ctx, ft, new Point(x, y));
    }

    public static void DrawSpectrumGrabHandle(DrawingContext ctx, double x, double y, string text)
    {
        ctx.DrawEllipse(GrabFill, GrabPen, new Point(x, y), 4.5, 4.5);
        var ft = NotaGraph.AxisText(text, NotaPalette.TextStrong);
        var box = new Rect(x + 8, Math.Max(2, y - ft.Height / 2 - 2), ft.Width + 8, ft.Height + 4);
        ctx.FillRectangle(DeviceCardKit.Card2, box, 3);
        ctx.DrawRectangle(GrabPen, box, 3);
        ctx.DrawText(ft, new Point(box.X + 4, box.Y + 2));
    }

    /// <summary>Choose smart filter shape when double-clicking empty canvas space (Pro-Q behavior).</summary>
    public static int SmartTypeAt(double xNorm, double gainDb) => (xNorm, gainDb) switch
    {
        ( < 0.14, < -6.0) => EqMath.LowCut,
        ( < 0.22, _) => EqMath.LowShelf,
        ( > 0.86, < -6.0) => EqMath.HighCut,
        ( > 0.78, _) => EqMath.HighShelf,
        _ => EqMath.Bell,
    };

    private const double LabelH = 13;
    private static readonly double[] LabelWidths = { 112, 64, 36, 22 };
    private static readonly IBrush LabelFill = NotaPalette.Wash(NotaPalette.SurfaceCard, 0xE8);
    private static readonly IPen LabelEdge = new Pen(NotaPalette.BorderStrong, 1);
    private static readonly IPen LeaderPen = new Pen(NotaPalette.Wash(NotaPalette.TextTertiary, 0xA0), 1);

    private static NotaFormattedText LabelText(string s, IBrush ink, double size, bool bold)
        => new NotaFormattedText(s, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
            bold ? NotaFonts.SansSemiBold : NotaFonts.Sans, size, ink);

    private static NotaFormattedText FitLabel(string s, IBrush ink, double maxW)
    {
        var ft = LabelText(s, ink, 7.5, bold: true);
        if (ft.Width <= maxW) return ft;
        for (int n = s.Length - 1; n > 0; n--)
        {
            ft = LabelText(s[..n].TrimEnd() + "…", ink, 7.5, bold: true);
            if (ft.Width <= maxW) return ft;
        }
        return ft;
    }

    public static void DrawBandLabels(
        DrawingContext ctx,
        double w,
        double h,
        double nodeDiameter,
        Rect reserved,
        int selected,
        Rect[] labelBoxesOut,
        Func<int, bool> bandOn,
        Func<int, Point> nodeAt,
        Func<int, string> getLabel)
    {
        Array.Clear(labelBoxesOut);
        var order = new List<(int B, double X)>();
        for (int b = 0; b < EqMath.Bands; b++)
            if (getLabel(b).Length > 0) order.Add((b, nodeAt(b).X));
        order.Sort((a, c) => a.X.CompareTo(c.X));
        var placed = new List<Rect> { reserved };
        var chips = new List<(int B, Rect Box, NotaFormattedText Ft, Point N, double R)>();
        foreach (var (b, _) in order)
        {
            bool on = bandOn(b);
            string text = getLabel(b);
            IBrush ink = on ? NotaPalette.TextPrimary : NotaPalette.TextDisabled;
            var n = nodeAt(b);
            double r = nodeDiameter / 2 + 3;
            bool below = n.Y < h * 0.34;
            NotaFormattedText? ft = null;
            Rect box = default;
            bool found = false;
            foreach (double maxW in LabelWidths)
            {
                ft = FitLabel(text, ink, maxW - 10);
                double bw = ft.Width + 10;
                double x = Math.Clamp(n.X - bw / 2, 2, Math.Max(2, w - bw - 2));
                Rect At(bool under, int step)
                {
                    double y = under ? n.Y + r + step * (LabelH + 2) : n.Y - r - LabelH - step * (LabelH + 2);
                    return new Rect(x, Math.Clamp(y, 2, Math.Max(2, h - LabelH - 2)), bw, LabelH);
                }
                int maxTries = 2 * ((int)(h / (LabelH + 2)) + 1);
                for (int step = 0, tries = 0; tries < maxTries && !found; tries++)
                {
                    var cand = At(tries % 2 == 0 ? below : !below, step);
                    if (!placed.Exists(q => q.Intersects(cand))) { box = cand; found = true; }
                    if (tries % 2 == 1) step++;
                }
                if (found) break;
            }
            if (!found || ft is null) continue;
            placed.Add(box);
            labelBoxesOut[b] = box;
            chips.Add((b, box, ft, n, r));
        }
        foreach (var (_, box, _, n, r) in chips)
        {
            if (Math.Abs(box.Center.Y - n.Y) > r + LabelH)
            {
                var end = new Point(Math.Clamp(n.X, box.Left + 3, box.Right - 3), box.Center.Y < n.Y ? box.Bottom : box.Top);
                ctx.DrawLine(LeaderPen, new Point(n.X, n.Y + (box.Center.Y < n.Y ? -r + 2 : r - 2)), end);
            }
        }
        foreach (var (b, box, ft, _, _) in chips)
        {
            ctx.DrawRectangle(LabelFill, b == selected ? new Pen(NotaPalette.Wash(NotaPalette.AccentBright, 0xB0), 1) : LabelEdge,
                new RoundedRect(box.Deflate(0.5), LabelH / 2));
            ctx.DrawText(ft, new Point(box.X + 5, box.Y + (LabelH - ft.Height) / 2));
        }
    }
}

/// <summary>Shared atomic editing helpers (Split M/S, Split L/R, Reset, Delete, Sidechain picker) for EQ-8 and Dynamic EQ-8.</summary>
internal static class EqActions
{
    public static void WriteParam(IAudioEngine e, int track, int device, int param, double value)
    {
        if (param < 0 || param >= e.DeviceParamCount(track, device)) return;
        float clamped = (float)Math.Clamp(value, e.DeviceParamMin(track, device, param), e.DeviceParamMax(track, device, param));
        e.BeginAutomationWrite(track, AutomationTarget.DeviceParam, device, param, "");
        e.DeviceSetParam(track, device, param, clamped);
        e.EndAutomationWrite(track, AutomationTarget.DeviceParam, device, param, "");
    }

    public static int FindFreeBand(IAudioEngine e, int track, int device, bool isDynamic)
    {
        for (int b = 0; b < EqMath.Bands; b++)
        {
            int onP = isDynamic ? b * DynEq.PerBand + DynEq.On : b * Eq8.PerBand + Eq8.On;
            if (e.DeviceGetParam(track, device, onP) <= 0.5f) return b;
        }
        return -1;
    }

    /// <summary>Splits an active band into two identical bands routed to `chFirst` and `chSecond` (e.g. Mid/Side or Left/Right)
    /// using an inactive band slot in a single atomic Undo group.</summary>
    public static int SplitBand(IAudioEngine e, int track, int device, int srcBand, int chFirst, int chSecond, bool isDynamic)
    {
        int dst = FindFreeBand(e, track, device, isDynamic);
        if (dst < 0 || srcBand == dst) return -1;
        e.BeginUndoGroup();
        try
        {
            if (isDynamic)
            {
                int srcBase = srcBand * DynEq.PerBand, dstBase = dst * DynEq.PerBand;
                for (int f = 0; f < DynEq.PerBand; f++)
                    WriteParam(e, track, device, dstBase + f, e.DeviceGetParam(track, device, srcBase + f));
                WriteParam(e, track, device, dstBase + DynEq.On, 1f);
                WriteParam(e, track, device, DynEq.KeyBase + dst, e.DeviceGetParam(track, device, DynEq.KeyBase + srcBand));
                WriteParam(e, track, device, DynEq.SlopeBase + dst, e.DeviceGetParam(track, device, DynEq.SlopeBase + srcBand));
                WriteParam(e, track, device, DynEq.AutoThreshBase + dst, e.DeviceGetParam(track, device, DynEq.AutoThreshBase + srcBand));
                WriteParam(e, track, device, DynEq.KneeBase + dst, e.DeviceGetParam(track, device, DynEq.KneeBase + srcBand));
                WriteParam(e, track, device, DynEq.ChannelBase + srcBand, chFirst);
                WriteParam(e, track, device, DynEq.ChannelBase + dst, chSecond);
            }
            else
            {
                int srcBase = srcBand * Eq8.PerBand, dstBase = dst * Eq8.PerBand;
                for (int f = 0; f < Eq8.PerBand; f++)
                    WriteParam(e, track, device, dstBase + f, e.DeviceGetParam(track, device, srcBase + f));
                WriteParam(e, track, device, dstBase + Eq8.On, 1f);
                WriteParam(e, track, device, Eq8.SlopeBase + dst, e.DeviceGetParam(track, device, Eq8.SlopeBase + srcBand));
                WriteParam(e, track, device, Eq8.ChannelBase + srcBand, chFirst);
                WriteParam(e, track, device, Eq8.ChannelBase + dst, chSecond);
            }
            return dst;
        }
        finally { e.EndUndoGroup(); }
    }

    public static void ResetBand(IAudioEngine e, int track, int device, int band, bool isDynamic)
    {
        e.BeginUndoGroup();
        try
        {
            if (isDynamic)
            {
                int o = band * DynEq.PerBand;
                WriteParam(e, track, device, o + DynEq.GainF, 0f);
                WriteParam(e, track, device, o + DynEq.QF, e.DeviceParamDefault(track, device, o + DynEq.QF));
                WriteParam(e, track, device, o + DynEq.ModeF, DynEq.Static);
                WriteParam(e, track, device, o + DynEq.ThrF, -24f);
                WriteParam(e, track, device, o + DynEq.RangeF, -6f);
                WriteParam(e, track, device, o + DynEq.AtkF, 10f);
                WriteParam(e, track, device, o + DynEq.RelF, 120f);
                WriteParam(e, track, device, DynEq.SlopeBase + band, 0f);
                WriteParam(e, track, device, DynEq.ChannelBase + band, EqMath.St);
                WriteParam(e, track, device, DynEq.KeyBase + band, 0f);
                WriteParam(e, track, device, DynEq.AutoThreshBase + band, 0f);
                WriteParam(e, track, device, DynEq.KneeBase + band, 6f);
            }
            else
            {
                int o = band * Eq8.PerBand;
                WriteParam(e, track, device, o + Eq8.GainF, 0f);
                WriteParam(e, track, device, o + Eq8.QF, e.DeviceParamDefault(track, device, o + Eq8.QF));
                WriteParam(e, track, device, Eq8.SlopeBase + band, 0f);
                WriteParam(e, track, device, Eq8.ChannelBase + band, EqMath.St);
            }
        }
        finally { e.EndUndoGroup(); }
    }

    public static void DisableBands(IAudioEngine e, int track, int device, IEnumerable<int> bands, bool isDynamic)
    {
        e.BeginUndoGroup();
        try
        {
            foreach (int b in bands)
            {
                int p = isDynamic ? b * DynEq.PerBand + DynEq.On : b * Eq8.PerBand + Eq8.On;
                WriteParam(e, track, device, p, 0f);
            }
        }
        finally { e.EndUndoGroup(); }
    }

    public static string SidechainShortLabel(IAudioEngine e, int track, int device)
    {
        if (e.DeviceSidechainSource(track, device) < 0) return Loc.T("device.eq.sidechain_button");
        var key = e.DeviceSidechainKey(track, device);
        return key.Source >= 0 ? SidechainSourcePicker.Name(e, key) : Loc.T("device.eq.sidechain_button");
    }

    public static void ShowSidechainMenu(Control anchor, IAudioEngine engine, int track, int device, Action notifyAndRefresh)
    {
        var fly = new MenuFlyout();
        var none = new Avalonia.Controls.MenuItem
        {
            Header = Loc.T("device.eq.no_sidechain"),
            ToggleType = Avalonia.Controls.MenuItemToggleType.Radio,
            IsChecked = engine.DeviceSidechainSource(track, device) < 0,
        };
        none.Click += (_, _) => { engine.SetDeviceSidechainSource(track, device, -1); notifyAndRefresh(); };
        fly.Items.Add(none);
        fly.Items.Add(new Avalonia.Controls.Separator());
        foreach (var row in SidechainSourcePicker.MenuRows(engine, track, device, notifyAndRefresh))
            fly.Items.Add(SidechainSourcePicker.MenuItemFor(row));
        fly.ShowAt(anchor);
    }

    public static Control BuildSidechainDropdown(IAudioEngine engine, int track, int device, Action notifyAndRefresh, out Action sync)
    {
        var txt = new TextBlock { FontSize = 8.5, Foreground = DeviceCardKit.TextPrimary, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center };
        var chev = new Glyph(GlyphKind.ChevronDown, 7) { Foreground = DeviceCardKit.TextSecondary, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center };
        DockPanel.SetDock(chev, Avalonia.Controls.Dock.Right);
        var btn = new Avalonia.Controls.Border
        {
            Height = 18, Padding = new Thickness(6, 0), CornerRadius = NotaRadius.Cell, BorderThickness = new Thickness(1),
            Background = DeviceCardKit.Sunken, BorderBrush = DeviceCardKit.BorderDef, Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand),
            Child = new Avalonia.Controls.DockPanel { Children = { chev, txt } },
        };
        void RefreshText()
        {
            txt.Text = engine.DeviceSidechainSource(track, device) >= 0
                ? SidechainSourcePicker.Name(engine, engine.DeviceSidechainKey(track, device))
                : Loc.T("device.eq.no_sidechain");
        }
        RefreshText();
        sync = RefreshText;
        Avalonia.Controls.ToolTip.SetTip(btn, Loc.T("device.eq.sidechain_tip"));
        btn.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(btn).Properties.IsLeftButtonPressed) return;
            ShowSidechainMenu(btn, engine, track, device, () => { RefreshText(); notifyAndRefresh(); });
            e.Handled = true;
        };
        return btn;
    }
}
