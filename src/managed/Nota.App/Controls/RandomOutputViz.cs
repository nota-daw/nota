// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Nota Random visualisers (almanac mockups 1a / 1b):
//   • RandomModel supplies a preview until the first live input.
//   • RandomOutputViz — the Output window: each input note as a dashed outline, the output as a
//     neutral fill (brightness = velocity, the Timing delay as a shift right), a thin link when the
//     pitch moved, × on a skipped note, octave lines (C) and a playhead; the note under the
//     playhead lights in accent. The full view adds the C labels in a left gutter.
//   • RandomHistViz — the Dice histogram: 1500 draws from the same generator for the current
//     distribution and seed, in 17 bins across −max … centre … +max.

using System;
using Nota.Application.Midi;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Nota.App;

internal static class RandomModel
{
    // Param indices — mirror MidiRandom.h.
    internal const int PChance = 0, PNoteRange = 1, PVelAmt = 2, PTimeAmt = 3, PSkip = 4, POctAmt = 5,
                       PDist = 6, PRate = 7, PStayInScale = 8, PLocked = 9, PSeed = 10, PView = 11, PLockBar = 12;
    internal const double BarBeats = 4.0, MaxDelayMs = 100.0;

    /// <summary>The demo phrase: C4 E4 G4 C5 B4 G4 E4 D4 on the eighths, velocity 96.</summary>
    internal static readonly (int Pitch, double T, double Len, int Vel)[] Input =
    {
        (60, 0.0, 0.4, 96), (64, 0.5, 0.4, 96), (67, 1.0, 0.4, 96), (72, 1.5, 0.4, 96),
        (71, 2.0, 0.4, 96), (67, 2.5, 0.4, 96), (64, 3.0, 0.4, 96), (62, 3.5, 0.4, 96),
    };

    /// <summary>One note as the device plays it: output pitch / start (beats, in the bar) /
    /// velocity (1..127), whether Chance hit it and whether it was skipped.</summary>
    internal readonly record struct Note(int InPitch, double InT, double Len, int InVel, int OutPitch, double OutT, int OutVel, bool Hit, bool Skip)
    {
        public bool Changed => Hit && !Skip && (OutPitch != InPitch || OutVel != InVel || OutT - InT > 1e-4);
    }

    // The first ten scope values belong to the legacy last-note and lifetime counters.
    internal const int Header = 13, Fields = 8, Capacity = 64;

    internal static Note[] ReadBar(float[] scope, int size, Note[] notes)
    {
        int count = (size - Header) / Fields;
        if (notes.Length != count) notes = new Note[count];
        for (int i = 0; i < count; i++)
        {
            int k = Header + Fields * i;
            int input = (int)scope[k + 2], output = (int)scope[k + 3];
            double beat = scope[k];
            notes[i] = new(input, beat, Math.Max(0.04, scope[k + 1]), LRound(scope[k + 4] * 127),
                output < 0 ? input : output, beat + scope[k + 6], LRound(scope[k + 5] * 127),
                scope[k + 7] > 0, output < 0);
        }
        return notes;
    }

    private static int LRound(double v) => (int)Math.Round(v, MidpointRounding.AwayFromZero);

    internal static int Dist(Func<int, float> g) => Math.Clamp(LRound(g(PDist)), 0, 2);
    internal static int Seed(Func<int, float> g) => LRound(Math.Max(0, g(PSeed)));
    internal static bool Locked(Func<int, float> g) => g(PLocked) >= 0.5f;

    /// <summary>The demo bar as rolled for <paramref name="bar"/> (Locked: the held Lock Bar); the
    /// Timing delay is converted to beats at <paramref name="bpm"/>.</summary>
    internal static Note[] Compute(Func<int, float> g, int bar, double bpm)
    {
        float chance = Math.Clamp(g(PChance), 0f, 1f), velAmt = Math.Clamp(g(PVelAmt), 0f, 1f), timeAmt = Math.Clamp(g(PTimeAmt), 0f, 1f);
        float skipAmt = Math.Clamp(g(PSkip), 0f, 1f), octAmt = Math.Clamp(g(POctAmt), 0f, 1f);
        int nr = Math.Clamp(LRound(g(PNoteRange)), 0, 12), dist = Dist(g);
        bool perBar = g(PRate) >= 0.5f, stay = g(PStayInScale) >= 0.5f;
        int barKey = Locked(g) ? LRound(Math.Max(0, g(PLockBar))) : Math.Max(0, bar);
        var roll = new RandomRoll(Seed(g), barKey, dist);
        var notes = new Note[Input.Length];
        for (int i = 0; i < Input.Length; i++)
        {
            var n = Input[i];
            var r = roll.Next(n.Pitch, n.T, n.Vel / 127f, perBar, chance, skipAmt, nr,
                velAmt * 64, timeAmt * (float)MaxDelayMs, octAmt * 2);
            int pitch = stay && r.Hit ? MidiScales.Snap(MidiScales.MaskAt(0), 0, r.Pitch, -1) : r.Pitch;
            notes[i] = new(n.Pitch, n.T, n.Len, n.Vel, pitch, n.T + Math.Abs(r.Milliseconds) * bpm / 60000,
                LRound(r.Velocity * 127), r.Hit, r.Drop);
        }
        return notes;
    }
}

internal sealed class RandomOutputViz : Control
{
    private static readonly IBrush Well = NotaPalette.Groove;
    private static readonly IBrush Edge = NotaPalette.GraphBorder;
    private static readonly IBrush Quarter = NotaPalette.GraphBorder;
    private static readonly IBrush Eighth = NotaPalette.SurfaceCard;
    private static readonly IBrush Link = NotaPalette.BorderStrong;
    private static readonly IBrush Fill = NotaPalette.VizInk;
    private static readonly IBrush FillLit = NotaPalette.AccentBright;   // the note under the playhead
    private static readonly IBrush OutlineHit = NotaPalette.TextMuted;
    private static readonly IBrush OutlineMiss = NotaPalette.TextDisabled;
    private static readonly IBrush Mark = NotaPalette.TextMuted;
    private static readonly IBrush Head = NotaPalette.Wash(NotaPalette.AccentBright, 0xB3);
    private static readonly IBrush Axis = NotaPalette.TextTertiary;

    /// <summary>Full view: the C labels in a left gutter, larger marks.</summary>
    public bool Full { get; init; } = true;

    private RandomModel.Note[] _notes = Array.Empty<RandomModel.Note>();
    private double _now;
    private bool _off;

    public RandomOutputViz() { MinHeight = 40; ClipToBounds = true; }

    public void Set(RandomModel.Note[] notes, double nowBeats, bool bypassed)
    {
        if ((nowBeats, bypassed) == (_now, _off) && notes.AsSpan().SequenceEqual(_notes)) return;
        (_notes, _now, _off) = ([.. notes], nowBeats, bypassed);   // a copy: the card reads the next bar into its array
        InvalidateVisual();
    }

    private static FormattedText Text(string s, double size, IBrush ink)
        => new NotaFormattedText(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, NotaFonts.Measure, size, ink, NotaTextSize.InCard);

    public override void Render(DrawingContext ctx)
    {
        double w = Bounds.Width, h = Bounds.Height;
        if (w <= 0 || h <= 0 || _notes.Length == 0) return;
        double gutter = Full ? 22 : 0;
        var win = new Rect(gutter, 0, Math.Max(10, w - gutter), h);

        // Pitch span: every in / out pitch ±2, at least two octaves.
        int lo = int.MaxValue, hi = int.MinValue;
        foreach (var n in _notes) { lo = Math.Min(lo, Math.Min(n.InPitch, n.OutPitch)); hi = Math.Max(hi, Math.Max(n.InPitch, n.OutPitch)); }
        lo -= 2; hi += 2;
        if (hi - lo < 24) { double c = (hi + lo) / 2.0; lo = (int)Math.Round(c - 12, MidpointRounding.AwayFromZero); hi = lo + 24; }
        double row = win.Height / (hi - lo);
        double Y(int p) => win.Y + (hi - p - 0.5) * row;
        double X(double beat) => win.X + beat / RandomModel.BarBeats * win.Width;

        ctx.DrawRectangle(Well, null, new RoundedRect(win, NotaRadius.FieldValue));
        using (ctx.PushClip(new RoundedRect(win.Deflate(1), NotaRadius.SwitchValue)))
        {
            for (int p = (int)Math.Ceiling(lo / 12.0) * 12; p <= hi; p += 12)
                ctx.FillRectangle(Edge, new Rect(win.X, Math.Round(win.Y + (hi - p) * row), win.Width, 1));
            for (int i = 1; i < 8; i++)
                ctx.FillRectangle(i % 2 == 0 ? Quarter : Eighth, new Rect(Math.Round(X(i * 0.5)), win.Y, 1, win.Height));

            double radius = Full ? 2 : 1, nh = row + 2;
            var dash = new Pen(OutlineHit, 1, new DashStyle(new double[] { 2, 2 }, 0));
            var dashMiss = new Pen(OutlineMiss, 1, new DashStyle(new double[] { 2, 2 }, 0));
            foreach (var n in _notes)
            {
                double gx = X(n.InT), gy = Y(n.InPitch) - 1, nw = X(n.Len) - X(0);
                double ox = X(n.OutT), oy = Y(n.OutPitch) - 1;
                if (!n.Skip && n.OutPitch != n.InPitch)
                {
                    double y0 = Math.Min(gy, oy) + row / 2 + 1, y1 = Math.Max(gy, oy) + row / 2 + 1;
                    ctx.FillRectangle(Link, new Rect(Math.Round(ox + nw / 2), y0, 1, y1 - y0));
                }
                ctx.DrawRectangle(null, n.Hit ? dash : dashMiss, new RoundedRect(new Rect(gx + 0.5, gy + 0.5, Math.Max(1, nw - 1), Math.Max(1, nh - 1)), radius));
                if (!n.Skip && !_off)
                {
                    bool lit = _now >= n.OutT && _now < n.OutT + n.Len;
                    using (ctx.PushOpacity(0.35 + 0.65 * n.OutVel / 127.0))
                        ctx.DrawRectangle(lit ? FillLit : Fill, null, new RoundedRect(new Rect(ox, oy, nw, nh), radius));
                }
                if (n.Skip)
                {
                    var x = Text("×", Full ? 8 : 7, Mark);
                    ctx.DrawText(x, new Point(gx + nw / 2 - x.Width / 2, gy + nh / 2 - x.Height / 2));
                }
            }
            if (!_off) ctx.FillRectangle(Head, new Rect(Math.Round(X(_now)), win.Y, 1, win.Height));
        }

        if (!Full) return;
        for (int p = (int)Math.Ceiling(lo / 12.0) * 12; p <= hi; p += 12)
        {
            var ft = Text(DeviceCardKit.NoteName(p), NotaType.RowLabel, Axis);
            double y = Math.Clamp(win.Y + (hi - p) * row - ft.Height / 2, 0, h - ft.Height);
            ctx.DrawText(ft, new Point(gutter - 4 - ft.Width, y));
        }
    }
}

internal sealed class RandomHistViz : Control
{
    private static readonly IBrush Well = NotaPalette.Groove;
    private static readonly IBrush Edge = NotaPalette.GraphBorder;
    private static readonly IBrush Bar = NotaPalette.Wash(NotaPalette.VizInk, 0xA0);
    private static readonly IBrush Centre = NotaPalette.VizInk;

    private double[] _bins = Array.Empty<double>();
    private int _dist = -1, _seed = -1;

    public RandomHistViz() { MinHeight = 20; }

    public void Set(int dist, int seed)
    {
        if (dist == _dist && seed == _seed) return;
        _dist = dist; _seed = seed; _bins = RandomRoll.Histogram(dist, seed);
        InvalidateVisual();
    }

    public override void Render(DrawingContext ctx)
    {
        double w = Bounds.Width, h = Bounds.Height;
        if (w <= 0 || h <= 0) return;
        ctx.DrawRectangle(Well, null, new RoundedRect(new Rect(0, 0, w, h), NotaRadius.FieldValue));
        int n = _bins.Length;
        if (n == 0) return;
        double x0 = 3, x1 = w - 3, top = 3, bot = h - 1, gap = 1;
        double bw = (x1 - x0 - gap * (n - 1)) / n;
        for (int i = 0; i < n; i++)
        {
            double bh = Math.Max(2, _bins[i] * (bot - top));
            ctx.DrawRectangle(i == n / 2 ? Centre : Bar, null,
                new RoundedRect(new Rect(x0 + i * (bw + gap), bot - bh, Math.Max(1, bw), bh), 1, 1, 0, 0));
        }
    }
}
