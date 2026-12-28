// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Custom-drawn views for the Nota Prism card (multiband dynamics, device kind 21):
//   PrismSpectrum  — the input spectrum (fill) and output spectrum (line) under the three band
//                    tints; the crossover lines are drag handles (X = frequency).
//   PrismTransfer  — the selected band's static curve (compression above + expansion / upward
//                    compression below, knee, floor) with the live detector level riding on it;
//                    drag a threshold dot ← → for the threshold, ↑ ↓ for the ratio.
// ⌥-click a crossover line or a threshold dot to type its values (the card attaches them, specs/035).
//   PrismEnvTrace  — the band's input peaks and its detector envelope against the threshold.
//   PrismGrMeter   — a gain-reduction bar that grows down from the top (boost grows up), with
//                    an optional peak-hold line.
// The bands are greys told apart by shade (Low mid grey, Mid the curve ink, High darker); the
// accent is kept for live or chosen state — a dragged handle, solo.

using System;
using System.Diagnostics;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Nota.Application;
using Nota.Presentation.Devices;

namespace Nota.App;

internal static class PrismInk
{
    // Read per use: the colours follow the theme, so they must not be captured in a static array.
    // The bands are greys told apart by shade (Low mid grey, Mid the curve ink, High darker).
    public static Color[] BandColor => new[] { NotaPalette.TextSecondary.Color, NotaPalette.VizInk.Color, NotaPalette.TextTertiary.Color };
    public static readonly IBrush[] Band = { NotaPalette.TextSecondary, NotaPalette.VizInk, NotaPalette.TextTertiary };
    // Text / handle tint for the selected band.
    public static readonly IBrush[] BandLit = { NotaPalette.TextPrimary, NotaPalette.TextPrimary, NotaPalette.TextPrimary };
    public static readonly string[] Names = { "Low", "Mid", "High" };
    public static readonly IBrush InnerBorder = NotaPalette.GraphBorder;
    public static readonly IPen InnerPen = new Pen(InnerBorder, 1);
    private static Typeface NumFace => NotaFonts.Measure;   // values role (spec 091): read live
    private static readonly Typeface Sans = NotaFonts.SansSemiBold;

    public static IBrush Alpha(Color c, byte a) => new SolidColorBrush(Color.FromArgb(a, c.R, c.G, c.B));
    public static FormattedText Text(string s, double size, IBrush b) => new NotaFormattedText(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, NumFace, size, b, NotaTextSize.InCard);
    public static FormattedText Caps(string s, double size, IBrush b) => new NotaFormattedText(NotaText.Label(s), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Sans, size, b, NotaTextSize.InCard);
    public static double Db(double lin) => lin > 1e-6 ? 20 * Math.Log10(lin) : -120;
    public static string HzShort(double hz) => hz >= 1000 ? (hz >= 10000 ? NotaNum.F($"{hz / 1000:0}k") : NotaNum.F($"{hz / 1000:0.0}k")) : NotaNum.F($"{hz:0}");
}

// ---------------------------------------------------------------------------------------------
// Spectrum + crossovers
// ---------------------------------------------------------------------------------------------
internal sealed class PrismSpectrum : Control, IValueHandles
{
    private readonly LastInputs _last = new();
    private readonly ValueGrab _grab;
    private const int FftN = 2048, Bins = FftN / 2;
    private const double TopDb = -6, BottomDb = -96;
    private static readonly IBrush InFill = PrismInk.Alpha(((ISolidColorBrush)NotaPalette.TextPrimary).Color, 0x12);
    private readonly EffectCardEditing _edit;
    private readonly float[] _buf = new float[FftN];
    private readonly double[] _re = new double[FftN], _im = new double[FftN], _hann = new double[FftN];
    private readonly double[] _inDb = new double[Bins], _outDb = new double[Bins], _bandDyn = new double[3];
    private double _sr = 48000, _xl = 0.318, _xh = 0.693, _dragStartX, _dragStartV;
    private int _bands = 3, _sel = 1, _drag = -1, _hover = -1;

    public bool Compact { get; set; }
    public double DefaultLow { get; set; } = 0.318;
    public double DefaultHigh { get; set; } = 0.693;
    public event Action<int, double>? CrossoverChanged;   // (0 low / 1 high, normalized)
    public event Action<int>? DragStarted;
    public event Action<int>? DragEnded;
    public event Action<int>? BandClicked;

    public PrismSpectrum(EffectCardEditing edit)
    {
        _grab = new ValueGrab(this, Ended);
        _edit = edit;
        for (int i = 0; i < FftN; i++) _hann[i] = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (FftN - 1));
        Array.Fill(_inDb, -120); Array.Fill(_outDb, -120);
        ClipToBounds = true;
    }

    public void Set(double xl, double xh, int bands, int sel, double sr, double dyn0 = 0, double dyn1 = 0, double dyn2 = 0)
    {
        if (sr > 0) _sr = sr;
        if (_drag < 0) { _xl = xl; _xh = xh; }
        _bands = bands; _sel = sel;
        _bandDyn[0] = dyn0; _bandDyn[1] = dyn1; _bandDyn[2] = dyn2;
    }

    public void Tick()
    {
        if (!IsEffectivelyVisible) return;
        Analyze(0, _inDb); Analyze(1, _outDb);
        if (_last.Start().Add(_inDb).Add(_outDb).Add(_bandDyn).Add(_sr).Add(_xl).Add(_xh).Add(_bands).Add(_sel).Add(Compact).Changed) InvalidateVisual();
    }

    private void Analyze(int layer, double[] db)
    {
        int n = _edit.ReadLayerWave(layer, _buf, FftN);
        if (n < FftN) { for (int k = 1; k < Bins; k++) db[k] = Math.Max(-120, db[k] - 2.5); return; }
        for (int i = 0; i < FftN; i++) { _re[i] = _buf[i] * _hann[i]; _im[i] = 0; }
        Fft(_re, _im);
        const double refMag = FftN / 4.0;
        for (int k = 1; k < Bins; k++)
        {
            double mag = Math.Sqrt(_re[k] * _re[k] + _im[k] * _im[k]);
            double d = 20 * Math.Log10(mag / refMag + 1e-9);
            db[k] = d > db[k] ? d : Math.Max(Math.Max(d, -120), db[k] - 2.5);
        }
    }

    private double X(double v) => v * Bounds.Width;
    // Typed entry: handle 0 = the low crossover, 1 = the high one.
    public int HandleAt(Point p) => HitLine(p);
    public Rect HandleRect(int handle) => ValueEntry.Near(new Point((handle == 0 ? _xl : _xh) * Bounds.Width, 0), Bounds.Size);

    private int HitLine(Point p)
    {
        if (_bands >= 2 && Math.Abs(p.X - X(_xl)) <= 6) return 0;
        if (_bands >= 3 && Math.Abs(p.X - X(_xh)) <= 6) return 1;
        return -1;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var p = e.GetPosition(this);
        if (_drag >= 0)
        {
            double fine = (e.KeyModifiers & (KeyModifiers.Shift | KeyModifiers.Control | KeyModifiers.Meta)) != 0 ? 0.1 : 1.0;
            double v = _dragStartV + (p.X - _dragStartX) * fine / Math.Max(1, Bounds.Width);
            bool high = _drag == 1;
            v = PrismDynamics.LimitSplit(high, v, high ? _xl : _xh, _bands);
            if (high) _xh = v; else _xl = v;
            CrossoverChanged?.Invoke(_drag, v);
            InvalidateVisual();
            return;
        }
        int h = HitLine(p);
        if (h != _hover) { _hover = h; Cursor = h >= 0 ? new Cursor(StandardCursorType.SizeWestEast) : new Cursor(StandardCursorType.Hand); InvalidateVisual(); }
    }
    protected override void OnPointerExited(PointerEventArgs e) { base.OnPointerExited(e); if (_hover >= 0) { _hover = -1; InvalidateVisual(); } }
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        var p = e.GetPosition(this);
        int h = HitLine(p);
        if (h >= 0)
        {
            if (e.ClickCount == 2)
            {
                DragStarted?.Invoke(h);
                double v = h == 0 ? DefaultLow : DefaultHigh;
                if (h == 0) _xl = v; else _xh = v;
                CrossoverChanged?.Invoke(h, v);
                DragEnded?.Invoke(h);
            }
            else
            {
                if (!_grab.Take(e, () => { })) return;   // EffectCardEditing puts the values back
                InvalidateVisual();
                _drag = h; _dragStartX = p.X; _dragStartV = h == 0 ? _xl : _xh;
                DragStarted?.Invoke(h);
            }
            e.Handled = true; InvalidateVisual();
            return;
        }
        double f = p.X / Math.Max(1, Bounds.Width);
        int band = _bands == 1 ? 1 : f < _xl ? 0 : (_bands == 2 || f < _xh) ? 1 : 2;
        BandClicked?.Invoke(band);
        e.Handled = true;
    }
    protected override void OnPointerReleased(PointerReleasedEventArgs e) { base.OnPointerReleased(e); _grab.LetGo(); }
    private void Ended()
    {
        int d = _drag; _drag = -1; _last.Forget(); InvalidateVisual(); DragEnded?.Invoke(d);
    }

    private void DrawBandsAndGrid(DrawingContext ctx, double w, double h)
    {
        double[] edges = _bands switch { 1 => new[] { 0.0, 1.0 }, 2 => new[] { 0.0, _xl, 1.0 }, _ => new[] { 0.0, _xl, _xh, 1.0 } };
        int[] ids = _bands switch { 1 => new[] { 1 }, 2 => new[] { 0, 1 }, _ => new[] { 0, 1, 2 } };
        for (int i = 0; i < ids.Length; i++)
        {
            double x0 = X(edges[i]), bw = X(edges[i + 1]) - x0;
            ctx.FillRectangle(PrismInk.Alpha(PrismInk.BandColor[ids[i]], ids[i] == _sel ? (byte)0x22 : (byte)0x10), new Rect(x0, 0, bw, h));
            double dyn = _bandDyn[ids[i]];
            if (Math.Abs(dyn) > 0.1)
            {
                double frac = Math.Clamp(Math.Abs(dyn) / 18.0, 0, 1);
                double dh = Math.Max(2, frac * h * 0.65);
                var tint = dyn < 0 ? NotaPalette.Rose.Color : NotaPalette.Teal.Color;
                ctx.FillRectangle(PrismInk.Alpha(tint, 0x26), new Rect(x0, dyn < 0 ? 0 : h - dh, bw, dh));
            }
        }
        var grid = new Pen(NotaPalette.VizGrid, 1);
        double[] freqs = Compact ? new[] { 100.0, 1000.0, 10000.0 } : new[] { 50.0, 100.0, 200.0, 500.0, 1000.0, 2000.0, 5000.0, 10000.0 };
        foreach (double gf in freqs) { double gx = X(Math.Log(gf / 20) / Math.Log(1000)); ctx.DrawLine(grid, new Point(gx, 0), new Point(gx, h)); }
    }

    private void DrawCrossover(DrawingContext ctx, double w, double h, double v, int upper, int idx)
    {
        double x = Math.Round(X(v)) + 0.5;
        bool hot = _hover == idx || _drag == idx;
        var col = hot ? NotaPalette.Accent : NotaPalette.TextSecondary;
        ctx.DrawLine(new Pen(col, hot ? 2 : 1.2), new Point(x, 0), new Point(x, h));
        if (Compact)
        {
            ctx.DrawRectangle(hot ? NotaPalette.Accent : NotaPalette.VizInk, null, new Rect(x - 4, 0, 8, 6), 0, 2);
            return;
        }
        var t = PrismInk.Text(PrismInk.HzShort(PrismDynamics.XHz(v)), NotaGraph.AxisSize, _drag == idx ? NotaPalette.AccentBright : NotaPalette.TextPrimary);
        double tw = t.Width + 8, tx = Math.Clamp(x - tw / 2, 0, w - tw);
        var tag = new Rect(tx, 0, tw, 12);
        ctx.DrawRectangle(hot ? NotaPalette.SurfaceRaised : NotaPalette.SurfaceCard, new Pen(col, 1), tag, NotaRadius.SwitchValue, NotaRadius.SwitchValue);
        ctx.DrawText(t, new Point(tx + 4, 6 - t.Height / 2));
    }

    private void DrawSpectrumTraces(DrawingContext ctx, double w, double h)
    {
        double Y(double db) => Math.Clamp((TopDb - db) / (TopDb - BottomDb), 0, 1) * h;
        double DbAt(double[] a, double fx)
        {
            double f0 = 20 * Math.Pow(1000, fx), f1 = 20 * Math.Pow(1000, fx + 2 / w);
            double k0 = f0 * FftN / _sr, k1 = f1 * FftN / _sr;
            if (k1 - k0 < 1)
            {
                int i = Math.Clamp((int)k0, 1, Bins - 2); double t = Math.Clamp(k0 - i, 0, 1);
                return a[i] * (1 - t) + a[i + 1] * t;
            }
            double m = -120;
            for (int k = Math.Max(1, (int)k0); k <= Math.Min(Bins - 1, (int)k1); k++) m = Math.Max(m, a[k]);
            return m;
        }
        var fill = new StreamGeometry();
        using (var g = fill.Open())
        {
            g.BeginFigure(new Point(0, h), true);
            for (double x = 0; x <= w; x += 2) g.LineTo(new Point(x, Y(DbAt(_inDb, x / w))));
            g.LineTo(new Point(w, h));
            g.EndFigure(true);
        }
        ctx.DrawGeometry(InFill, new Pen(NotaPalette.BorderStrong, 1), fill);
        var line = new StreamGeometry();
        using (var g = line.Open())
        {
            g.BeginFigure(new Point(0, Y(DbAt(_outDb, 0))), false);
            for (double x = 2; x <= w; x += 2) g.LineTo(new Point(x, Y(DbAt(_outDb, x / w))));
        }
        ctx.DrawGeometry(null, new Pen(NotaPalette.VizInk, Compact ? 1.5 : 1.3), line);
    }

    public override void Render(DrawingContext ctx)
    {
        double w = Bounds.Width, h = Bounds.Height;
        if (w < 8 || h < 8) return;
        var rect = new Rect(0, 0, w, h);
        double r = NotaRadius.ValueBarValue;
        ctx.DrawRectangle(NotaPalette.BgSunken, null, rect, r, r);
        using (ctx.PushClip(new RoundedRect(rect.Deflate(1), Math.Max(0, r - 1))))
        {
            DrawBandsAndGrid(ctx, w, h);
            DrawSpectrumTraces(ctx, w, h);
            if (_bands >= 2) DrawCrossover(ctx, w, h, _xl, 1, 0);
            if (_bands >= 3) DrawCrossover(ctx, w, h, _xh, 2, 1);
            if (!Compact)
            {
                var l0 = PrismInk.Text("20", NotaGraph.AxisSize, NotaPalette.TextDisabled);
                ctx.DrawText(l0, new Point(5, h - l0.Height - 1));
                var l1 = PrismInk.Text("20k Hz", NotaGraph.AxisSize, NotaPalette.TextDisabled);
                ctx.DrawText(l1, new Point(w - l1.Width - 5, h - l1.Height - 1));
            }
        }
        ctx.DrawRectangle(null, PrismInk.InnerPen, rect.Deflate(0.5), r, r);
    }

    // In-place iterative radix-2 Cooley–Tukey FFT.
    private static void Fft(double[] re, double[] im)
    {
        int n = re.Length;
        for (int i = 1, j = 0; i < n; i++)
        {
            int bit = n >> 1;
            for (; (j & bit) != 0; bit >>= 1) j ^= bit;
            j ^= bit;
            if (i < j) { (re[i], re[j]) = (re[j], re[i]); (im[i], im[j]) = (im[j], im[i]); }
        }
        for (int len = 2; len <= n; len <<= 1)
        {
            double ang = -2 * Math.PI / len, wr = Math.Cos(ang), wi = Math.Sin(ang);
            for (int i = 0; i < n; i += len)
            {
                double cr = 1, ci = 0;
                for (int k = 0; k < len / 2; k++)
                {
                    int a = i + k, b = i + k + len / 2;
                    double tr = re[b] * cr - im[b] * ci, ti = re[b] * ci + im[b] * cr;
                    re[b] = re[a] - tr; im[b] = im[a] - ti;
                    re[a] += tr; im[a] += ti;
                    double ncr = cr * wr - ci * wi; ci = cr * wi + ci * wr; cr = ncr;
                }
            }
        }
    }
}

// ---------------------------------------------------------------------------------------------
// Transfer curve
// ---------------------------------------------------------------------------------------------
internal sealed class PrismTransfer : Control, IValueHandles
{
    private readonly LastInputs _last = new();
    private readonly ValueGrab _grab;
    private const double Lo = -80;   // axes span −80 … 0 dB
    private double _thrA = -18, _slopeA = 0.5, _thrB = -40, _slopeB = 0.4, _floor = 24, _knee = 6, _level = -120;
    private bool _below;
    private int _band = 1, _drag, _hover;   // handle: 1 above, 2 below
    private Point _start;

    public event Action<int>? DragStarted;
    public event Action<int, double, double>? Dragged;   // (handle, dx fraction of width, dy px since press)
    public event Action<int>? DragEnded;
    public event Action<int>? ResetRequested;

    public PrismTransfer() { _grab = new ValueGrab(this, Ended); ClipToBounds = true; }

    public void Set(int band, double thrA, double slopeA, bool below, double thrB, double slopeB, double floor, double knee, double level)
    {
        _band = band; _thrA = thrA; _slopeA = slopeA; _below = below; _thrB = thrB; _slopeB = slopeB; _floor = floor; _knee = knee; _level = level;
        if (_last.Start().Add(band).Add(thrA).Add(slopeA).Add(below).Add(thrB).Add(slopeB).Add(floor).Add(knee).Add(level).Changed) InvalidateVisual();
    }

    private static double Knee(double u, double w)
    {
        if (w > 0.01) { if (2 * u < -w) return 0; if (2 * u <= w) { double t = u + 0.5 * w; return t * t / (2 * w); } return u; }
        return u > 0 ? u : 0;
    }
    private double Out(double x)
    {
        double y = x - _slopeA * Knee(x - _thrA, _knee);
        if (_below) y += Math.Clamp(-_slopeB * Knee(_thrB - x, _knee), -_floor, _floor);
        return y;
    }
    private Point Pt(double inDb, double outDb)
    {
        double w = Bounds.Width, h = Bounds.Height;
        return new Point((inDb - Lo) / -Lo * w, h - Math.Clamp((outDb - Lo) / -Lo, -0.2, 1.2) * h);
    }
    private int Hit(Point p)
    {
        static double D(Point a, Point b) => Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
        double da = D(p, Pt(_thrA, Out(_thrA))), db = D(p, Pt(_thrB, Out(_thrB)));
        if (da <= 8 && da <= db) return 1;
        if (db <= 8) return 2;
        return 0;
    }

    // Typed entry: handle 0 = the above dot, 1 = the below dot.
    public int HandleAt(Point p) => Hit(p) - 1;
    public Rect HandleRect(int handle)
        => ValueEntry.Near(handle == 0 ? Pt(_thrA, Out(_thrA)) : Pt(_thrB, Out(_thrB)), Bounds.Size);

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        int hdl = Hit(e.GetPosition(this));
        if (hdl == 0) return;
        if ((e.ClickCount == 2 || (e.KeyModifiers & KeyModifiers.Alt) != 0)) { ResetRequested?.Invoke(hdl); e.Handled = true; return; }
        if (!_grab.Take(e, () => { })) return;   // EffectCardEditing puts the values back
        InvalidateVisual();
        _drag = hdl; _start = e.GetPosition(this);
        DragStarted?.Invoke(hdl);
    }
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var p = e.GetPosition(this);
        if (_drag > 0) { Dragged?.Invoke(_drag, (p.X - _start.X) / Math.Max(1, Bounds.Width), p.Y - _start.Y); return; }
        int h = Hit(p);
        if (h != _hover) { _hover = h; Cursor = h > 0 ? new Cursor(StandardCursorType.SizeAll) : Cursor.Default; InvalidateVisual(); }
    }
    protected override void OnPointerReleased(PointerReleasedEventArgs e) { base.OnPointerReleased(e); _grab.LetGo(); }
    private void Ended()
    {
        int d = _drag; _drag = 0; InvalidateVisual(); DragEnded?.Invoke(d);
    }

    public override void Render(DrawingContext ctx)
    {
        double w = Bounds.Width, h = Bounds.Height;
        if (w < 8 || h < 8) return;
        var rect = new Rect(0, 0, w, h);
        double r = NotaRadius.ValueBarValue;
        ctx.DrawRectangle(NotaPalette.BgSunken, null, rect, r, r);
        using (ctx.PushClip(new RoundedRect(rect.Deflate(1), Math.Max(0, r - 1))))
        {
            var grid = new Pen(NotaPalette.SurfaceCard, 1);
            ctx.DrawLine(grid, new Point(0, h / 2), new Point(w, h / 2));
            ctx.DrawLine(grid, new Point(w / 2, 0), new Point(w / 2, h));
            ctx.DrawLine(new Pen(NotaPalette.SurfaceRaised, 1, new DashStyle(new double[] { 3, 3 }, 0)), new Point(0, h), new Point(w, 0));

            var col = PrismInk.Band[_band];
            var curve = new StreamGeometry();
            using (var g = curve.Open())
            {
                g.BeginFigure(Pt(Lo, Out(Lo)), false);
                for (double x = Lo + 0.5; x <= 0; x += 0.5) g.LineTo(Pt(x, Out(x)));
            }
            ctx.DrawGeometry(null, new Pen(col, 2), curve);

            // Live detector level riding the curve.
            if (_level > Lo) ctx.DrawEllipse(NotaPalette.TextPrimary, new Pen(NotaPalette.BgSunken, 1), Pt(_level, Out(_level)), 2.8, 2.8);
            // Threshold handles: Teal = Below, Rose = Above, Accent while dragged.
            var below = Pt(_thrB, Out(_thrB));
            var above = Pt(_thrA, Out(_thrA));
            if (_below || _hover == 2)
            {
                var bFill = _drag == 2 ? NotaPalette.Accent : _below ? NotaPalette.Teal : NotaPalette.TextDisabled;
                ctx.DrawEllipse(bFill, new Pen(_hover == 2 ? NotaPalette.TextPrimary : NotaPalette.BgSunken, 1.4), below, 4.2, 4.2);
            }
            var aFill = _drag == 1 ? NotaPalette.Accent : NotaPalette.Rose;
            ctx.DrawEllipse(aFill, new Pen(_hover == 1 ? NotaPalette.TextPrimary : NotaPalette.BgSunken, 1.4), above, 4.5, 4.5);

            var ta = PrismInk.Text(NotaNum.F($"above {_thrA:0}\u2009dB"), NotaGraph.AxisSize, NotaPalette.RoseBright);
            ctx.DrawText(ta, new Point(5, 3));
            var tb = PrismInk.Text(_below ? NotaNum.F($"below {_thrB:0}\u2009dB") : "below off", NotaGraph.AxisSize, _below ? NotaPalette.TealBright : NotaPalette.TextDisabled);
            ctx.DrawText(tb, new Point(w - tb.Width - 5, h - tb.Height - 3));   // bottom right: the curve never comes down there
        }
        ctx.DrawRectangle(null, PrismInk.InnerPen, rect.Deflate(0.5), r, r);
    }
}

// ---------------------------------------------------------------------------------------------
// Detector envelope trace
// ---------------------------------------------------------------------------------------------
internal sealed class PrismEnvTrace : Control
{
    private readonly LastInputs _last = new();
    private float[] _in = Array.Empty<float>(), _det = Array.Empty<float>();
    private int _n, _band = 1;
    private double _thrA = -18, _thrB = -40;
    private bool _below;

    public PrismEnvTrace() { ClipToBounds = true; }

    public void Set(float[] input, float[] det, int n, int band, double thrA, bool below, double thrB)
    {
        _in = input; _det = det; _n = n; _band = band; _thrA = thrA; _below = below; _thrB = thrB;
        if (_last.Start().Add(_in.AsSpan(0, Math.Min(n, _in.Length))).Add(_det.AsSpan(0, Math.Min(n, _det.Length))).Add(n)
            .Add(band).Add(thrA).Add(below).Add(thrB).Changed) InvalidateVisual();
    }

    public override void Render(DrawingContext ctx)
    {
        double w = Bounds.Width, h = Bounds.Height;
        if (w < 8 || h < 8) return;
        var rect = new Rect(0, 0, w, h);
        double r = NotaRadius.ValueBarValue;
        ctx.DrawRectangle(NotaPalette.BgSunken, null, rect, r, r);
        using (ctx.PushClip(new RoundedRect(rect.Deflate(1), Math.Max(0, r - 1))))
        {
            const double top = 14, range = 60;   // 0 dB at `top`, −60 dB at the bottom
            double Y(double db) => top + Math.Clamp(-db / range, 0, 1) * (h - top - 2);
            var grid = new Pen(NotaPalette.SurfaceCard, 1);
            foreach (int g in new[] { -12, -24, -36, -48 }) ctx.DrawLine(grid, new Point(0, Y(g)), new Point(w, Y(g)));
            var col = PrismInk.Band[_band];
            var dash = new DashStyle(new double[] { 3, 3 }, 0);
            double yA = Y(_thrA);
            ctx.DrawLine(new Pen(PrismInk.Alpha(NotaPalette.Rose.Color, 0xCC), 1, dash), new Point(0, yA), new Point(w, yA));
            if (_below && _thrB > -range)
                ctx.DrawLine(new Pen(PrismInk.Alpha(NotaPalette.Teal.Color, 0xCC), 1, dash), new Point(0, Y(_thrB)), new Point(w, Y(_thrB)));

            // Shade regions where the detector exceeds Above threshold (Rose).
            if (_n >= 2 && _det.Length >= _n)
            {
                var over = new StreamGeometry();
                using (var g = over.Open())
                {
                    g.BeginFigure(new Point(0, yA), true);
                    for (int i = 0; i < _n; i++)
                        g.LineTo(new Point(w * i / (_n - 1), Math.Min(yA, Y(PrismInk.Db(_det[i])))));
                    g.LineTo(new Point(w, yA));
                    g.EndFigure(true);
                }
                ctx.DrawGeometry(PrismInk.Alpha(NotaPalette.Rose.Color, 0x26), null, over);
            }

            void Trace(float[] a, IPen pen)
            {
                if (_n < 2 || a.Length < _n) return;
                var geo = new StreamGeometry();
                using (var g = geo.Open())
                {
                    for (int i = 0; i < _n; i++)
                    {
                        var p = new Point(w * i / (_n - 1), Y(PrismInk.Db(a[i])));
                        if (i == 0) g.BeginFigure(p, false); else g.LineTo(p);
                    }
                }
                ctx.DrawGeometry(null, pen, geo);
            }
            Trace(_in, new Pen(NotaPalette.BorderStrong, 1.2));
            Trace(_det, new Pen(col, 1.7));

            var title = PrismInk.Caps("Detector envelope · " + PrismInk.Names[_band].ToLowerInvariant(), NotaGraph.AxisSize, NotaPalette.TextTertiary);
            ctx.DrawText(title, new Point(5, 3));
            var l2 = PrismInk.Text("detector", NotaGraph.AxisSize, PrismInk.BandLit[_band]);
            var l1 = PrismInk.Text("input", NotaGraph.AxisSize, NotaPalette.TextTertiary);
            double x2 = w - l2.Width - 5, x1 = x2 - 14 - l1.Width - 12;
            ctx.FillRectangle(NotaPalette.BorderStrong, new Rect(x1, 9, 8, 2)); ctx.DrawText(l1, new Point(x1 + 11, 3));
            ctx.FillRectangle(col, new Rect(x2 - 11, 9, 8, 2)); ctx.DrawText(l2, new Point(x2, 3));
        }
        ctx.DrawRectangle(null, PrismInk.InnerPen, rect.Deflate(0.5), r, r);
    }
}

// ---------------------------------------------------------------------------------------------
// Gain-reduction meter
// ---------------------------------------------------------------------------------------------
internal sealed class PrismGrMeter : Control
{
    private readonly LastInputs _last = new();
    private const double Scale = 12;   // full height = 12 dB
    private static readonly Stopwatch Clock = Stopwatch.StartNew();
    private double _gr, _boost, _hold, _holdT;
    private bool _peakHold;
    public int Band { get; init; }
    public bool Soloed { get; set; }

    public PrismGrMeter() { Width = 14; }

    public void Set(double grDb, double boostDb, bool peakHold)
    {
        _gr = Math.Max(0, grDb); _boost = Math.Max(0, boostDb); _peakHold = peakHold;
        double now = Clock.Elapsed.TotalSeconds;
        if (_gr >= _hold) { _hold = _gr; _holdT = now; }
        else if (now - _holdT > 1.5) _hold = Math.Max(_gr, _hold - 0.2);
        if (_last.Start().Add(_gr).Add(_boost).Add(_hold).Add(_peakHold).Add(Soloed).Add(Band).Changed) InvalidateVisual();
    }

    public override void Render(DrawingContext ctx)
    {
        double w = Bounds.Width, h = Bounds.Height;
        if (w < 4 || h < 4) return;
        var rect = new Rect(0.5, 0.5, w - 1, h - 1);
        ctx.DrawRectangle(NotaPalette.Groove, Soloed ? new Pen(NotaPalette.Accent, 1) : null, rect, NotaRadius.ValueBarValue, NotaRadius.ValueBarValue);
        double ih = h - 3;
        var col = PrismInk.BandColor[Band];
        if (_gr > 0.01) ctx.DrawRectangle(PrismInk.Band[Band], null, new Rect(1.5, 1.5, w - 3, ih * Math.Min(1, _gr / Scale)), NotaRadius.FineValue, NotaRadius.FineValue);
        if (_boost > 0.01) { double bh = ih * Math.Min(1, _boost / Scale); ctx.FillRectangle(PrismInk.Alpha(col, 0x70), new Rect(1.5, h - 1.5 - bh, w - 3, bh)); }
        if (_peakHold && _hold > 0.05)
        {
            double y = 1.5 + ih * Math.Min(1, _hold / Scale);
            ctx.FillRectangle(NotaPalette.TextPrimary, new Rect(1.5, Math.Min(h - 2.5, y), w - 3, 1));
        }
    }
}

// ---------------------------------------------------------------------------------------------
// Dynamics lane plot (two threshold bookend handles + intensity regions + live peak bars on −80..0 dB)
// ---------------------------------------------------------------------------------------------
internal sealed class PrismDynamicsPlot : Control, IValueHandles
{
    private readonly LastInputs _last = new();
    private readonly ValueGrab _grab;
    private double _loPos = 0.5, _hiPos = 0.775, _loSlope, _hiSlope;
    private double _inLDb = -120, _inRDb = -120, _wetLDb = -120, _wetRDb = -120;
    private bool _belowOn, _active = true, _bypassed, _audible = true, _dragLocked;
    private int _dragField = -1, _hoverField = -1;
    private Point _start;
    private double _startVal, _startLoNorm, _startHiNorm;

    public Func<int, double>? ReadParam { get; init; }
    public event Action<int>? DragStarted;
    public event Action<int, double>? Dragged;
    public event Action<double, double>? BothThresholdsDragged;
    public event Action<int>? DragEnded;
    public event Action<int>? ResetRequested;

    public PrismDynamicsPlot() { _grab = new ValueGrab(this, Ended); ClipToBounds = true; }

    public void Set(double loPos, double hiPos, bool belowOn, double loEffSlope, double hiEffSlope,
        double inLDb, double inRDb, double wetLDb, double wetRDb, bool active, bool audible, bool bypassed = false)
    {
        _loPos = Math.Clamp(loPos, 0, 1);
        _hiPos = Math.Clamp(hiPos, 0, 1);
        _belowOn = belowOn;
        _loSlope = loEffSlope;
        _hiSlope = hiEffSlope;
        _inLDb = inLDb;
        _inRDb = inRDb;
        _wetLDb = wetLDb;
        _wetRDb = wetRDb;
        _active = active;
        _bypassed = bypassed;
        _audible = audible;
        IsHitTestVisible = active;
        if (_last.Start().Add(_loPos).Add(_hiPos).Add(belowOn).Add(loEffSlope).Add(hiEffSlope).Add(inLDb).Add(inRDb).Add(wetLDb)
            .Add(wetRDb).Add(active).Add(audible).Add(bypassed).Changed) InvalidateVisual();
    }

    private double X(double frac) => frac * Bounds.Width;
    private static double DbFrac(double db) => Math.Clamp((db + 80.0) / 80.0, 0, 1);

    private static int FieldToHandle(int field) => field switch
    {
        PrismDynamics.BelowThresh => 0,
        PrismDynamics.BelowRatio => 1,
        PrismDynamics.AboveThresh => 2,
        PrismDynamics.AboveRatio => 3,
        _ => -1,
    };

    public int HandleAt(Point p) => _active ? FieldToHandle(PrismDynamics.Hit(p.X, X(_loPos), X(_hiPos), Bounds.Width)) : -1;

    public Rect HandleRect(int handle)
    {
        var (loC, hiC) = PrismDynamics.HandleCenters(X(_loPos), X(_hiPos), Bounds.Width);
        double x = handle switch
        {
            0 => loC,
            1 => X(_loPos) * 0.5,
            2 => hiC,
            3 => (X(_hiPos) + Bounds.Width) * 0.5,
            _ => Bounds.Width * 0.5,
        };
        return ValueEntry.Near(new Point(x, Bounds.Height * 0.35), Bounds.Size);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!_active || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        int field = PrismDynamics.Hit(e.GetPosition(this).X, X(_loPos), X(_hiPos), Bounds.Width);
        if (field < 0) return;
        if (field != PrismDynamics.BothThresh && (e.ClickCount == 2 || (e.KeyModifiers & KeyModifiers.Alt) != 0))
        {
            ResetRequested?.Invoke(field);
            e.Handled = true;
            return;
        }
        if (!_grab.Take(e, () => { })) return;   // EffectCardEditing puts the values back
        InvalidateVisual();
        _dragField = field;
        _dragLocked = field is not (PrismDynamics.BelowThresh or PrismDynamics.AboveThresh);
        _start = e.GetPosition(this);
        _startLoNorm = ReadParam?.Invoke(PrismDynamics.BelowThresh) ?? _loPos;
        _startHiNorm = ReadParam?.Invoke(PrismDynamics.AboveThresh) ?? Math.Clamp((_hiPos - 0.25) / 0.75, 0, 1);
        _startVal = field == PrismDynamics.BothThresh ? 0.5 : (ReadParam?.Invoke(field) ?? 0.5);
        if (field is PrismDynamics.BothThresh or PrismDynamics.BelowThresh or PrismDynamics.AboveThresh)
        {
            DragStarted?.Invoke(PrismDynamics.BelowThresh);
            DragStarted?.Invoke(PrismDynamics.AboveThresh);
        }
        else
        {
            DragStarted?.Invoke(field);
        }
        e.Handled = true;
        InvalidateVisual();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var p = e.GetPosition(this);
        if (_dragField >= 0)
        {
            double rawDx = p.X - _start.X;
            double fine = (e.KeyModifiers & (KeyModifiers.Shift | KeyModifiers.Control | KeyModifiers.Meta)) != 0 ? 0.1 : 1.0;
            double dx = rawDx * fine / Math.Max(1, Bounds.Width);
            if (_dragField == PrismDynamics.BothThresh)
            {
                var (lo, hi) = PrismDynamics.DragBothThresholds(_startLoNorm, _startHiNorm, dx);
                BothThresholdsDragged?.Invoke(lo, hi);
                return;
            }
            if (!_dragLocked && Math.Abs(rawDx) > 2)
            {
                int resolved = PrismDynamics.ResolveThresholdTarget(_dragField, rawDx, _startLoNorm, _startHiNorm);
                if (resolved != _dragField)
                {
                    _dragField = resolved;
                    _startVal = ReadParam?.Invoke(_dragField) ?? 0.5;
                    InvalidateVisual();
                }
                _dragLocked = true;
            }
            if (_dragField is PrismDynamics.BelowThresh or PrismDynamics.AboveThresh)
            {
                double rawNext = PrismDynamics.Drag(_dragField, _startVal, dx, 0);
                double other = _dragField == PrismDynamics.BelowThresh ? _startHiNorm : _startLoNorm;
                var (lo, hi) = PrismDynamics.PushThreshold(_dragField, rawNext, other);
                BothThresholdsDragged?.Invoke(lo, hi);
                return;
            }
            double dy = (p.Y - _start.Y) * fine;
            Dragged?.Invoke(_dragField, PrismDynamics.Drag(_dragField, _startVal, dx, dy));
            return;
        }
        int h = _active ? PrismDynamics.Hit(p.X, X(_loPos), X(_hiPos), Bounds.Width) : -1;
        if (h != _hoverField)
        {
            _hoverField = h;
            Cursor = h is PrismDynamics.BelowThresh or PrismDynamics.AboveThresh or PrismDynamics.BothThresh
                ? new Cursor(StandardCursorType.SizeWestEast)
                : h is PrismDynamics.BelowRatio or PrismDynamics.AboveRatio
                    ? new Cursor(StandardCursorType.SizeNorthSouth)
                    : Cursor.Default;
            InvalidateVisual();
        }
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (_hoverField >= 0) { _hoverField = -1; InvalidateVisual(); }
    }

    private void EndCurrentDrag()
    {
        int d = _dragField; _dragField = -1; _dragLocked = false;
        if (d is PrismDynamics.BothThresh or PrismDynamics.BelowThresh or PrismDynamics.AboveThresh)
        {
            DragEnded?.Invoke(PrismDynamics.BelowThresh);
            DragEnded?.Invoke(PrismDynamics.AboveThresh);
        }
        else if (d >= 0)
        {
            DragEnded?.Invoke(d);
        }
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e) { base.OnPointerReleased(e); _grab.LetGo(); }
    private void Ended()
    {
        EndCurrentDrag();
    }

    private void DrawRegion(DrawingContext ctx, double w, double h, bool left, double tFrac)
    {
        double t = X(tFrac), blockW = left ? t : w - t;
        double bx = left ? 0 : t;
        bool off = !_active || _bypassed || (left && !_belowOn);
        int edgeF = left ? PrismDynamics.BelowThresh : PrismDynamics.AboveThresh;
        int ratioF = left ? PrismDynamics.BelowRatio : PrismDynamics.AboveRatio;
        bool ratioHot = _hoverField == ratioF || _dragField == ratioF;
        bool lit = ratioHot || _hoverField == edgeF || _dragField == edgeF;
        var baseCol = off ? NotaPalette.TextDisabled : left ? NotaPalette.Teal : NotaPalette.Rose;
        var brightCol = off ? NotaPalette.TextDisabled : left ? NotaPalette.TealBright : NotaPalette.RoseBright;
        byte fillAlpha = off ? (byte)0x0A : lit ? (byte)0x30 : (byte)0x18;
        if (blockW > 0.5)
            ctx.FillRectangle(PrismInk.Alpha(baseCol.Color, fillAlpha), new Rect(bx, 1, blockW, Math.Max(10, h - 2)));
        if (!off && blockW > 3)
            DrawRatioStrip(ctx, w, bx, blockW, h, left, tFrac, baseCol, brightCol, lit, ratioHot);
    }

    // Physical dB-mapped compression stripes (every 5 dB mapped through the band's static ratio):
    //   • At 1:1 stripes sit evenly on the dB grid.
    //   • Above compression squeezes stripes leftward into a dense brickwall against AboveThresh.
    //   • Below lift squeezes stripes rightward toward BelowThresh; Below expansion stretches them left.
    private void DrawRatioStrip(DrawingContext ctx, double w, double bx, double blockW, double h, bool left, double tFrac,
        ISolidColorBrush baseCol, ISolidColorBrush brightCol, bool lit, bool ratioHot)
    {
        const double stepDb = 5.0;
        double thrDb = -80.0 + 80.0 * tFrac;
        double slope = left ? _loSlope : _hiSlope;
        if (Math.Abs(slope) < 0.005) return;

        double xMin = bx + 1, xMax = bx + blockW - 1;
        var inkCol = ratioHot ? NotaPalette.Accent.Color : brightCol.Color;
        double baseAlpha = ratioHot ? 0.92 : lit ? 0.78 : 0.62;
        int idx0 = left ? (int)Math.Floor(thrDb / stepDb) : (int)Math.Ceiling(thrDb / stepDb);
        double delta = left ? -stepDb : stepDb;
        double inDb = idx0 * stepDb;

        for (int i = 0; i < 16; i++, inDb += delta)
        {
            double mappedDb = left
                ? inDb - slope * (thrDb - inDb)
                : inDb - slope * (inDb - thrDb);
            double x = Math.Clamp((mappedDb + 80.0) / 80.0 * w, xMin, xMax);
            if (left ? x > xMax - 0.5 : x < xMin + 0.5) continue;
            byte a = (byte)Math.Clamp((16 - i) / 16.0 * baseAlpha * 255.0, 28, 255);
            ctx.DrawLine(new Pen(PrismInk.Alpha(inkCol, a), 1.3), new Point(x, 2), new Point(x, h - 2));
        }

        // Crisp 2 px top/bottom accent edge conveys ratio strength even when a zone is narrow.
        double strength = left
            ? Math.Clamp(slope < 0 ? -slope / 0.75 : slope / 3.0, 0, 1)
            : Math.Clamp(slope, 0, 1);
        double capW = Math.Max(2, (xMax - xMin) * strength);
        double capX = left ? xMax - capW : xMin;
        var capBrush = ratioHot ? NotaPalette.Accent : PrismInk.Alpha(baseCol.Color, 0xCC);
        bool topBar = !left || slope < 0;
        bool botBar = !left || slope > 0;
        if (topBar) ctx.FillRectangle(capBrush, new Rect(capX, 1, capW, 2));
        if (botBar) ctx.FillRectangle(capBrush, new Rect(capX, h - 3, capW, 2));
    }

    private void DrawHandle(DrawingContext ctx, double w, double h, bool left, double tFrac, double gripCenter)
    {
        double t = X(tFrac);
        bool off = !_active || _bypassed || (left && !_belowOn);
        int edgeF = left ? PrismDynamics.BelowThresh : PrismDynamics.AboveThresh;
        bool edgeHot = _hoverField == edgeF || _dragField == edgeF || _dragField == PrismDynamics.BothThresh;
        var baseCol = off ? NotaPalette.TextDisabled : left ? NotaPalette.Teal : NotaPalette.Rose;
        var brush = edgeHot ? NotaPalette.Accent : baseCol;
        ctx.DrawLine(new Pen(brush, 1.5), new Point(t, 1), new Point(t, h - 1));
        const double gripW = 5, gripH = 12;
        double gx = Math.Clamp(gripCenter - gripW * 0.5, 1, Math.Max(1, w - gripW - 1));
        ctx.DrawRectangle(brush, new Pen(NotaPalette.BgSunken, 1), new Rect(gx, Math.Max(1, (h - gripH) * 0.5), gripW, gripH), 2, 2);
    }

    private void DrawStereoMeters(DrawingContext ctx, double w, double h)
    {
        double innerW = Math.Max(0, w - 2);
        double cy = h * 0.5;
        const double barH = 4.0, gap = 1.0;
        double topY = cy - gap * 0.5 - barH;
        double botY = cy + gap * 0.5;
        double clipW = Math.Max(3, innerW * 0.02);

        // Tight recessed backing band keeps L/R bars crisp without hiding the top/bottom ratio strips.
        ctx.FillRectangle(PrismInk.Alpha(NotaPalette.BgSunken.Color, 0x99), new Rect(1, topY - 0.7, innerW, barH * 2 + gap + 1.4));

        void ChannelBar(double wetDb, double inDb, double y)
        {
            double outW = _audible ? DbFrac(wetDb) * innerW : 0;
            if (outW > 0.5)
                ctx.DrawRectangle(NotaPalette.VizInk, null, new Rect(1, y, outW, barH), 1, 1);
            if (outW > 0.5 && wetDb >= 0)
                ctx.FillRectangle(NotaPalette.MeterOver, new Rect(w - 1 - clipW, y, clipW, barH));

            if (inDb > -79.5)
            {
                double mx = Math.Clamp(1 + DbFrac(inDb) * innerW, 2, Math.Max(2, w - 2));
                var ink = inDb >= 0 ? NotaPalette.MeterOver : NotaPalette.TextPrimary;
                ctx.DrawLine(new Pen(NotaPalette.BgSunken, 3), new Point(mx, y - 0.5), new Point(mx, y + barH + 0.5));
                ctx.DrawLine(new Pen(ink, 1.5), new Point(mx, y - 0.5), new Point(mx, y + barH + 0.5));
            }
        }

        ChannelBar(_wetLDb, _inLDb, topY);
        ChannelBar(_wetRDb, _inRDb, botY);
    }

    public override void Render(DrawingContext ctx)
    {
        double w = Bounds.Width, h = Bounds.Height;
        if (w < 8 || h < 8) return;
        var rect = new Rect(0, 0, w, h);
        double r = NotaRadius.ValueBarValue;
        ctx.DrawRectangle(NotaPalette.BgSunken, null, rect, r, r);
        using (ctx.PushClip(new RoundedRect(rect.Deflate(1), Math.Max(0, r - 1))))
        {
            var grid = new Pen(NotaPalette.VizGrid, 1);
            for (int j = 1; j < 8; j++)
            {
                double gx = w * j / 8.0;
                ctx.DrawLine(grid, new Point(gx, 1), new Point(gx, h - 1));
            }

            DrawRegion(ctx, w, h, true, _loPos);
            DrawRegion(ctx, w, h, false, _hiPos);
            if (_active) DrawStereoMeters(ctx, w, h);

            var (loC, hiC) = PrismDynamics.HandleCenters(X(_loPos), X(_hiPos), w);
            DrawHandle(ctx, w, h, true, _loPos, loC);
            DrawHandle(ctx, w, h, false, _hiPos, hiC);
        }
        ctx.DrawRectangle(null, PrismInk.InnerPen, rect.Deflate(0.5), r, r);
    }
}

// ---------------------------------------------------------------------------------------------
// Signed gain-change bar (±36 dB from centre, teal right for lift, rose left for reduction)
// ---------------------------------------------------------------------------------------------
internal sealed class PrismGainChangeBar : Control
{
    private readonly LastInputs _last = new();
    private const double ScaleDb = 36.0;
    private static readonly Stopwatch Clock = Stopwatch.StartNew();
    private double _dynDb, _holdDb, _holdT;
    private bool _peakHold, _active = true;

    public PrismGainChangeBar() { Height = 7; ClipToBounds = true; }

    public void Set(double dynDb, bool peakHold, bool active)
    {
        _dynDb = active ? dynDb : 0;
        _peakHold = peakHold;
        _active = active;
        if (!peakHold || !active) { _holdDb = 0; }
        else
        {
            double now = Clock.Elapsed.TotalSeconds;
            if (Math.Abs(_dynDb) >= Math.Abs(_holdDb)) { _holdDb = _dynDb; _holdT = now; }
            else if (now - _holdT > 1.5) _holdDb = Math.Abs(_dynDb) > Math.Abs(_holdDb) * 0.9 ? _dynDb : _holdDb * 0.9;
        }
        if (_last.Start().Add(_dynDb).Add(_holdDb).Add(_peakHold).Add(_active).Changed) InvalidateVisual();
    }

    public override void Render(DrawingContext ctx)
    {
        double w = Bounds.Width, h = Bounds.Height;
        if (w < 4 || h < 2) return;
        double barY = Math.Floor((h - 4) * 0.5);
        ctx.DrawRectangle(NotaPalette.Groove, null, new Rect(0, barY, w, 4), 2, 2);
        double mid = w * 0.5;
        if (_active && Math.Abs(_dynDb) > 0.05)
        {
            double frac = Math.Clamp(Math.Abs(_dynDb) / ScaleDb, 0, 1) * mid;
            double x = _dynDb < 0 ? mid - frac : mid;
            var col = _dynDb < 0 ? NotaPalette.Rose : NotaPalette.Teal;
            ctx.DrawRectangle(col, null, new Rect(x, barY, frac, 4), 1, 1);
            if (Math.Abs(_dynDb) >= ScaleDb)
                ctx.FillRectangle(NotaPalette.MeterOver, new Rect(_dynDb < 0 ? 0 : w - 2, barY, 2, 4));
        }
        ctx.DrawLine(new Pen(NotaPalette.TextTertiary, 1), new Point(mid, 0), new Point(mid, h));
        if (_peakHold && _active && Math.Abs(_holdDb) > 0.05)
        {
            double off = Math.Clamp(_holdDb / ScaleDb, -1, 1) * (mid - 1);
            ctx.DrawLine(new Pen(NotaPalette.VizInk, 1), new Point(mid + off, 0), new Point(mid + off, h));
        }
    }
}
