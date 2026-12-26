// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The custom-drawn views of the Nota Transient card (specs/151): the Shape graph (the input
// with the gain change drawn over it; drag it to set Attack or Sustain) and the Key graph (the
// key's spectrum under its high-pass; drag the point). They draw what the card hands them and
// own no engine state — every edit goes out through events; ⌥-click types a value (specs/035).

using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Nota.Application.Localization;
using Nota.Presentation.Devices;

namespace Nota.App;

// The input over the last two seconds (min / max per millisecond, scaled to its own peak) and
// the gain the shaper applies on a ±12 dB scale. A vertical drag sets Attack where the gain
// there is mostly attack (an onset), Sustain where it is mostly sustain (a tail) — and Attack
// where there is nothing to tell. Double-click restores the one under the pointer.
internal sealed class TransientShapeView : Control, IValueHandles
{
    public const int Attack = 0, Sustain = 1;
    private const double Range = 12, Pad = 6, Edge = 8, PxForFull = 140;

    private float[] _max = [], _min = [], _atk = [], _sus = [];
    private int _count;
    private readonly double[] _value = new double[2];
    private readonly LastInputs _last = new();
    private readonly ValueGrab _grab;
    private int _drag = -1, _hover = -1;
    private double _startY, _startValue, _pointerX = -1;
    private bool _fine; // the drag is in fine steps; switching re-anchors so the value does not jump

    public event Action<int>? GestureBegin;
    public event Action<int>? GestureEnd;
    public event Action<int, double>? Changed;   // param (Attack / Sustain), value in %
    public event Action<int>? Reset;
    public bool Dragging => _drag >= 0;

    /// <summary>The S card's narrower scale: +12 · 0 · −12 only.</summary>
    public bool Compact { get; init; }

    public TransientShapeView()
    {
        _grab = new ValueGrab(this, EndDrag);
        ClipToBounds = true;
        Cursor = new Cursor(StandardCursorType.SizeNorthSouth);
    }

    public void SetParams(double attack, double sustain)
    {
        _value[Attack] = attack;
        _value[Sustain] = sustain;
    }

    /// <summary>Feed the rings (oldest → newest, one point per ms): input max and min, the attack
    /// and sustain parts of the gain in dB.</summary>
    public void SetRings(float[] max, float[] min, float[] atk, float[] sus, int count)
    {
        _max = max; _min = min; _atk = atk; _sus = sus; _count = count;
        if (_last.Start().Add(max.AsSpan(0, count)).Add(min.AsSpan(0, count)).Add(atk.AsSpan(0, count)).Add(sus.AsSpan(0, count)).Changed) InvalidateVisual();
    }

    private double AxisWidth => Compact ? 18 : 26;
    private double PlotRight(double w) => w - AxisWidth;

    private int IndexAt(double x)
    {
        if (_count <= 0) return -1;
        double t = Math.Clamp((x - Pad) / Math.Max(1, PlotRight(Bounds.Width) - Pad), 0, 1);
        return Math.Clamp((int)Math.Round(t * (_count - 1)), 0, _count - 1);
    }

    /// <summary>Which knob a drag at <paramref name="x"/> moves: the bigger part of the gain
    /// nearby (contracts/telemetry.md), Attack when there is none.</summary>
    public int RouteAt(double x)
    {
        int i = IndexAt(x);
        if (i < 0 || _atk.Length < _count || _sus.Length < _count) return Attack;
        double a = 0, s = 0;
        for (int k = Math.Max(0, i - 4); k <= Math.Min(_count - 1, i + 4); k++)
        {
            a = Math.Max(a, Math.Abs(_atk[k]));
            s = Math.Max(s, Math.Abs(_sus[k]));
        }
        return a >= s ? Attack : Sustain;
    }

    public int HandleAt(Point p) => RouteAt(p.X);
    public Rect HandleRect(int handle) => ValueEntry.Near(new Point(_pointerX >= 0 ? _pointerX : Bounds.Width / 2, 14), Bounds.Size);

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var pt = e.GetCurrentPoint(this);
        if (!pt.Properties.IsLeftButtonPressed) return;
        _pointerX = pt.Position.X;
        int which = RouteAt(pt.Position.X);
        if (e.ClickCount == 2) { Reset?.Invoke(which); e.Handled = true; return; }
        double was = _value[which];
        if (!_grab.Take(e, () => _value[which] = was)) return;   // EffectCardEditing puts the parameter back
        _drag = which;
        _startY = pt.Position.Y;
        _startValue = _value[which];
        _fine = (e.KeyModifiers & (KeyModifiers.Shift | KeyModifiers.Control | KeyModifiers.Meta)) != 0;
        GestureBegin?.Invoke(which);
        InvalidateVisual();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var p = e.GetPosition(this);
        _pointerX = p.X;
        if (_drag < 0)
        {
            int h = RouteAt(p.X);
            if (h != _hover) { _hover = h; InvalidateVisual(); }
            return;
        }
        bool fine = (e.KeyModifiers & (KeyModifiers.Shift | KeyModifiers.Control | KeyModifiers.Meta)) != 0;
        double perPx = 200 / PxForFull * (fine ? 0.1 : 1);
        if (fine != _fine) { _startValue = _value[_drag]; _startY = p.Y; _fine = fine; }
        double v = Math.Clamp(_startValue + (_startY - p.Y) * perPx, -100, 100);
        if (Math.Abs(v - _value[_drag]) < 1e-6) return;
        _value[_drag] = v;
        Changed?.Invoke(_drag, v);
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _grab.LetGo();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (_hover >= 0) { _hover = -1; InvalidateVisual(); }
    }

    private void EndDrag()
    {
        int was = _drag;
        _drag = -1;
        GestureEnd?.Invoke(was);
        InvalidateVisual();
    }

    public override void Render(DrawingContext ctx)
    {
        double w = Bounds.Width, h = Bounds.Height;
        if (w < 30 || h < 30) return;
        var rect = new Rect(0, 0, w, h);
        NotaGraph.Window(ctx, rect);
        double x0 = Pad, x1 = PlotRight(w), top = Edge, bot = h - Edge, mid = (top + bot) / 2;
        double Y(double db) => mid - Math.Clamp(db, -Range, Range) / Range * (mid - top);

        foreach (double d in new[] { 6.0, -6.0 }) ctx.DrawLine(NotaGraph.GridPen, new Point(x0, Y(d)), new Point(x1, Y(d)));

        bool has = _count > 1 && _max.Length >= _count && _min.Length >= _count;
        double peak = 0;
        if (has) for (int k = 0; k < _count; k++) peak = Math.Max(peak, Math.Max(Math.Abs(_max[k]), Math.Abs(_min[k])));
        has &= peak > 1e-5;

        int cols = Math.Max(2, (int)(x1 - x0));
        if (has)
        {
            // The input, scaled to its own peak: the shaper reads shape, not level.
            double scale = (mid - top) * 0.9 / peak;
            var wave = new Pen(NotaPalette.TextTertiary, 0.8);
            for (int c = 0; c < cols; c++)
            {
                int a = (int)((long)c * _count / cols), b = Math.Max(a + 1, (int)((long)(c + 1) * _count / cols));
                double hi = 0, lo = 0;
                for (int k = a; k < b && k < _count; k++) { hi = Math.Max(hi, _max[k]); lo = Math.Min(lo, _min[k]); }
                double x = x0 + c + 0.5;
                ctx.DrawLine(wave, new Point(x, mid - hi * scale), new Point(x, mid - lo * scale - 0.5));
            }
        }

        ctx.DrawLine(new Pen(NotaPalette.GraphBorder, 1) { DashStyle = new DashStyle([3, 3], 0) }, new Point(x0, mid), new Point(x1, mid));

        if (has && _atk.Length >= _count && _sus.Length >= _count)
        {
            var pts = new List<Point>(cols);
            for (int c = 0; c < cols; c++)
            {
                int a = (int)((long)c * _count / cols), b = Math.Max(a + 1, (int)((long)(c + 1) * _count / cols));
                double g = 0;
                for (int k = a; k < b && k < _count; k++) { double v = _atk[k] + _sus[k]; if (Math.Abs(v) > Math.Abs(g)) g = v; }
                pts.Add(new Point(x0 + c + 0.5, Y(g)));
            }
            CompDraw.Polyline(ctx, new Pen(NotaPalette.Accent, 1.6, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), pts);
        }

        // The scale on the right, in its own gutter so the trace never runs through a label.
        double ax = x1 + 4;
        foreach (double d in Compact ? new[] { 12.0, 0, -12 } : new[] { 12.0, 6, 0, -6, -12 })
        {
            var ft = NotaGraph.AxisText(d > 0 ? NotaNum.F($"+{d:0}") : d < 0 ? NotaNum.F($"−{-d:0}") : "0");
            ctx.DrawText(ft, new Point(ax, Math.Clamp(Y(d) - ft.Height / 2, 1, h - ft.Height - 1)));
        }

        if (!has)
        {
            var ft = CompDraw.Text(Loc.T("device.transient.no_input"), NotaPalette.TextTertiary, NotaGraph.AxisSize);
            ctx.DrawText(ft, new Point((x0 + x1 - ft.Width) / 2, mid + 6));
        }
    }
}

// The key's spectrum (the raw key, before its high-pass) under the high-pass's response. A drag
// sideways moves the high-pass; the far left is off. Listen draws the window's edge in brass.
internal sealed class TransientKeyView : Control, IValueHandles
{
    private const int FftN = 2048, Bins = FftN / 2;
    private const double FMin = 20, FMax = 20000, HpMin = 20, HpMax = 2000, Off = 20.5;
    private readonly double[] _re = new double[FftN], _im = new double[FftN], _hann = new double[FftN], _db = new double[Bins];
    private double _sr = 48000, _hp = 20;
    private bool _steep = true, _listen, _has, _hover;
    private int _silentTicks;
    private readonly LastInputs _last = new();
    private readonly ValueGrab _grab;

    public event Action<double>? Changed;   // Hz (≤ 20.5 = off)
    public event Action? GestureBegin;
    public event Action? GestureEnd;
    public event Action? Reset;
    public bool Dragging => _grab.Held;

    public TransientKeyView()
    {
        _grab = new ValueGrab(this, () => { GestureEnd?.Invoke(); InvalidateVisual(); });
        ClipToBounds = true;
        Cursor = new Cursor(StandardCursorType.SizeWestEast);
        for (int i = 0; i < FftN; i++) _hann[i] = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (FftN - 1));
        Array.Fill(_db, -120);
    }

    public void SetFilter(double hpHz, bool steep, bool listen)
    {
        if (!_grab.Held) _hp = hpHz;
        _steep = steep; _listen = listen;
        if (_last.Start().Add(_hp).Add(steep).Add(listen).Changed) InvalidateVisual();
    }

    /// <summary>Analyse the key samples (oldest → newest, at least 2048). A silent frame keeps the
    /// last frame with signal for about a second, so a drum key does not blink out between hits.</summary>
    public void SetKey(float[] src, int offset, int count, double sampleRate)
    {
        if (count < FftN) { if (_has) { _has = false; InvalidateVisual(); } return; }
        _sr = sampleRate > 0 ? sampleRate : 48000;
        int s0 = offset + count - FftN;
        double energy = 0;
        for (int i = 0; i < FftN; i++) { double v = src[s0 + i]; energy += v * v; _re[i] = v * _hann[i]; _im[i] = 0; }
        if (energy <= 1e-10)
        {
            if (++_silentTicks > 60 && _has) { _has = false; InvalidateVisual(); }
            return;
        }
        _silentTicks = 0;
        _has = true;
        CompKeyView.Fft(_re, _im);
        double refMag = FftN / 4.0;
        for (int k = 1; k < Bins; k++) _db[k] = 20 * Math.Log10(Math.Sqrt(_re[k] * _re[k] + _im[k] * _im[k]) / refMag + 1e-9);
        InvalidateVisual();
    }

    private static double XOf(double hz, double w) => Math.Log(Math.Clamp(hz, FMin, FMax) / FMin) / Math.Log(FMax / FMin) * w;
    private static double HzOf(double x, double w) => FMin * Math.Pow(FMax / FMin, Math.Clamp(x / Math.Max(1, w), 0, 1));

    public int HandleAt(Point p) => 0;
    public Rect HandleRect(int handle) => ValueEntry.Near(new Point(XOf(_hp, Bounds.Width), 14), Bounds.Size);

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        if (e.ClickCount == 2) { Reset?.Invoke(); e.Handled = true; return; }
        double was = _hp;
        if (!_grab.Take(e, () => _hp = was)) return;   // EffectCardEditing puts the parameter back
        GestureBegin?.Invoke();
        Apply(e.GetPosition(this).X);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_grab.Held) { Apply(e.GetPosition(this).X); return; }
        if (!_hover) { _hover = true; InvalidateVisual(); }
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (_hover) { _hover = false; InvalidateVisual(); }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _grab.LetGo();
    }

    private void Apply(double x)
    {
        double hz = Math.Clamp(HzOf(x, Bounds.Width), HpMin, HpMax);
        if (Math.Abs(hz - _hp) < 1e-3) return;
        _hp = hz;
        Changed?.Invoke(hz);
        InvalidateVisual();
    }

    // |H| of the high-pass at f: one or two Butterworth stages.
    private double HpMag(double f)
    {
        double r = f / _hp, re = 1 - r * r, im = r * Math.Sqrt(2);
        double m = r * r / Math.Max(Math.Sqrt(re * re + im * im), 1e-9);
        return _steep ? m * m : m;
    }

    public override void Render(DrawingContext ctx)
    {
        double w = Bounds.Width, h = Bounds.Height;
        if (w < 20 || h < 20) return;
        var rect = new Rect(0, 0, w, h);
        NotaGraph.Window(ctx, rect);
        if (_listen) ctx.DrawRectangle(null, new Pen(NotaPalette.BorderBrass, 1), new RoundedRect(rect.Deflate(0.5), NotaGraph.Radius));
        double top = NotaGraph.PlotTop, bot = h - NotaGraph.PlotFloor;
        const double floor = -84, ceil = 0;
        double Y(double db) => top + Math.Clamp((ceil - db) / (ceil - floor), 0, 1) * (bot - top);
        foreach (double f in new[] { 100.0, 1000, 10000 }) { double gx = XOf(f, w); ctx.DrawLine(NotaGraph.GridPen, new Point(gx, top), new Point(gx, bot)); }
        for (int i = 1; i <= 3; i++) { double gy = top + (bot - top) * i / 4.0; ctx.DrawLine(NotaGraph.GridPen, new Point(2, gy), new Point(w - 2, gy)); }

        if (_has)
        {
            var pts = new List<Point>();
            int cols = Math.Max(8, (int)(w / 2));
            for (int c = 0; c <= cols; c++)
            {
                double f0 = HzOf((c - 0.5) * w / cols, w), f1 = HzOf((c + 0.5) * w / cols, w);
                int k0 = Math.Max(1, (int)(f0 * FftN / _sr)), k1 = Math.Min(Bins - 1, Math.Max(k0, (int)(f1 * FftN / _sr)));
                double db = -120; for (int k = k0; k <= k1; k++) db = Math.Max(db, _db[k]);
                pts.Add(new Point(c * w / cols, Y(db)));
            }
            CompDraw.Polyline(ctx, NotaGraph.PrimaryPen, pts);
        }

        // The high-pass response, pinned at −6 dB under the top grid line.
        bool on = _hp > Off;
        var fp = new List<Point>();
        for (int i = 0; i <= 96; i++)
        {
            double x = w * i / 96.0, m = on ? HpMag(HzOf(x, w)) : 1;
            fp.Add(new Point(x, Y(20 * Math.Log10(Math.Max(m, 1e-6)) - 6)));
        }
        CompDraw.Polyline(ctx, new Pen(NotaPalette.TextSecondary, 1.2) { DashStyle = new DashStyle([4, 3], 0) }, fp);

        bool hot = _grab.Held || _hover;
        double hx = Math.Clamp(XOf(_hp, w), 3, w - 3);
        ctx.DrawLine(new Pen(hot ? NotaPalette.AccentBright : NotaPalette.BorderStrong, 1), new Point(hx, top), new Point(hx, bot));
        NotaGraph.Node(ctx, new Point(hx, Y(-6)), active: hot);
        string lbl = !on ? Loc.T("device.transient.off") : _hp >= 1000 ? NotaNum.F($"{_hp / 1000:0.#}\u2009kHz") : NotaNum.F($"{_hp:0}\u2009Hz");
        var ft = CompDraw.Text(lbl, hot ? NotaPalette.AccentBright : on ? NotaPalette.TextSecondary : NotaPalette.TextAxis);
        ctx.DrawText(ft, new Point(Math.Clamp(hx - ft.Width / 2, 3, w - 3 - ft.Width), h - ft.Height - 2));

        NotaGraph.Title(ctx, rect, Loc.T("device.transient.key_title"));
        NotaGraph.Legend(ctx, w - 6, 3, (Loc.T("device.transient.key_legend"), NotaPalette.VizInk, NotaGraph.Mark.Line),
            (Loc.T("device.transient.key_hp_legend"), NotaPalette.TextSecondary, NotaGraph.Mark.Dashed));
        if (!_has)
        {
            var nt = CompDraw.Text(Loc.T("device.comp.no_key_signal"), NotaPalette.TextTertiary, NotaGraph.AxisSize);
            ctx.DrawText(nt, new Point((w - nt.Width) / 2, top + (bot - top) * 0.7 - nt.Height / 2));
        }
    }
}
