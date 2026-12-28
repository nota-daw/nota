// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Nota Rhythm's windows (the almanac's Rhythm card):
//
//   RhythmHitView     the selected synth voice's hit: the amp contour (neutral ink) over the
//                     pitch drop (dim) or the attack click, the trigger as a grey tick; the
//                     corner reads the pitch time · the decay. Drag it: across = Decay,
//                     up / down = Tune. Lights (accent) when the voice fires.
//   RhythmSampleView  the selected sample voice: the file as bars in the voice's hue, the
//                     played region between a Start line and a dashed End line (drag
//                     either; the dragged one turns accent), the part outside dimmed, the play position in grey.
//                     ⌥-click a line (or the hit) to type its value — the card attaches the fields (specs/035).
//   RhythmStepStrip   the sixteen steps of the selected voice and, under them, the velocity
//                     lane. Click toggles, shift-click accents, alt-click makes a quiet step;
//                     drag across paints, drag up / down (or the wheel) sets the velocity;
//                     right-click asks the card for the step menu.

using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Nota.Application;
using Nota.Application.Localization;

namespace Nota.App;

internal static class RhythmInk
{
    public static FormattedText Mono(string t, IBrush ink, double size = NotaGraph.AxisSize)
        => new NotaFormattedText(t, NotaNum.Culture, FlowDirection.LeftToRight, NotaFonts.Measure, size, ink, NotaTextSize.InCard);

    public static void TopRight(DrawingContext ctx, double w, string t, IBrush ink)
    {
        var ft = Mono(t, ink);
        ctx.DrawText(ft, new Point(w - 5 - ft.Width, 3));
    }

    public static void BottomRight(DrawingContext ctx, double w, double h, string t)
    {
        var ft = Mono(t, NotaPalette.TextAxis);
        ctx.DrawText(ft, new Point(w - 5 - ft.Width, h - 2 - ft.Height));
    }
}

internal sealed class RhythmHitView : Control
{
    private string _name = "Kick", _caption = "";
    private double _decaySec = 0.3, _pitchSec, _windowSec = 1, _punch = 0.5, _flash;

    /// <summary>Drag gesture: begin, a change (Δdecay, Δtune in normalized units), end.</summary>
    public Action? DragBegin, DragEnd;
    public Action<double, double>? Dragged;
    /// <summary>Esc: put back what <see cref="DragBegin"/> found.</summary>
    public Action? PutBack;

    private readonly ValueGrab _grab;
    private Point _last;

    public RhythmHitView()
    {
        Cursor = new Cursor(StandardCursorType.SizeAll);
        ClipToBounds = true;
        _grab = new ValueGrab(this, () => { InvalidateVisual(); DragEnd?.Invoke(); });
    }

    public void Set(string name, double decaySec, double pitchSec, double windowSec, double punch, double flash, string caption)
    {
        windowSec = Math.Max(0.05, windowSec);
        if ((name, decaySec, pitchSec, windowSec, punch, flash, caption) == (_name, _decaySec, _pitchSec, _windowSec, _punch, _flash, _caption)) return;
        (_name, _decaySec, _pitchSec, _windowSec, _punch, _flash, _caption) = (name, decaySec, pitchSec, windowSec, punch, flash, caption);
        InvalidateVisual();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        if (!_grab.Take(e, () => PutBack?.Invoke())) return;
        _last = e.GetPosition(this);
        DragBegin?.Invoke();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        if (!_grab.Held) return;
        var p = e.GetPosition(this);
        double fine = (e.KeyModifiers & KeyModifiers.Shift) != 0 ? 0.25 : 1.0;
        double dx = (p.X - _last.X) / Math.Max(40, Bounds.Width) * fine;
        double dy = -(p.Y - _last.Y) / Math.Max(40, Bounds.Height) * fine;
        _last = p;
        Dragged?.Invoke(dx, dy);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        _grab.LetGo();
    }

    public override void Render(DrawingContext ctx)
    {
        double w = Bounds.Width, h = Bounds.Height;
        if (w < 20 || h < 20) return;
        NotaGraph.Window(ctx, new Rect(0, 0, w, h));

        const double x0 = 8, top = 20;
        double baseY = h - 20, x1 = w - 4;
        ctx.DrawLine(NotaGraph.GridPen, new Point(1, baseY + 2), new Point(w - 1, baseY + 2));
        // The trigger.
        ctx.DrawLine(new Pen(NotaPalette.TextTertiary, 1), new Point(x0, 1), new Point(x0, h - 1));

        double span = x1 - x0 - 2;
        double X(double sec) => x0 + 2 + Math.Min(1.0, sec / _windowSec) * span;

        // The pitch drop (Kick / Tom) — or, for the other voices, the attack click by Punch.
        if (_pitchSec > 0)
        {
            var pg = new StreamGeometry();
            using (var g = pg.Open())
            {
                g.BeginFigure(new Point(x0 + 2, top + 6), false);
                for (double x = x0 + 2; x <= x1; x += 2)
                {
                    double t = (x - x0 - 2) / span * _windowSec;
                    double e = Math.Exp(-6.9 * t / _pitchSec * 0.5);
                    g.LineTo(new Point(x, baseY - (baseY - top - 6) * (0.18 + 0.82 * e)));
                }
            }
            ctx.DrawGeometry(null, NotaGraph.SecondaryPen(NotaPalette.TextTertiary, 1.2), pg);
        }
        else if (_punch > 0.02)
        {
            double ch = (baseY - top) * (0.25 + 0.6 * _punch);
            ctx.DrawLine(NotaGraph.SecondaryPen(NotaPalette.TextTertiary, 1.2), new Point(x0 + 4, baseY), new Point(x0 + 4, baseY - ch));
        }

        // The amp contour: a fast rise, then the decay (−20 dB at the Decay time, so the tail reads).
        var ag = new StreamGeometry();
        using (var g = ag.Open())
        {
            g.BeginFigure(new Point(x0 - 2, h - 4), false);
            g.LineTo(new Point(x0 + 2, top));
            double end = X(_decaySec * 2.5);
            for (double x = x0 + 3; x <= x1; x += 1.5)
            {
                double t = (x - x0 - 2) / span * _windowSec;
                double e = Math.Exp(-2.3 * t / Math.Max(1e-3, _decaySec));
                g.LineTo(new Point(x, baseY - (baseY - top) * e));
                if (x > end) { g.LineTo(new Point(x1, baseY)); break; }
            }
        }
        var ampInk = _flash > 0.3 ? NotaPalette.Accent : NotaPalette.VizInk;
        ctx.DrawGeometry(null, new Pen(ampInk, NotaGraph.PrimaryWidth, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round), ag);

        NotaGraph.Title(ctx, new Rect(0, 0, w, h), "Hit");
        RhythmInk.TopRight(ctx, w, _name, NotaPalette.TextPrimary);
        RhythmInk.BottomRight(ctx, w, h, _caption);
    }
}

internal sealed class RhythmSampleView : Control, IValueHandles
{
    private float[] _peaks = Array.Empty<float>();
    private string _name = "", _caption = "";
    private double _start, _end = 1, _pos = -1;
    private bool _reverse, _has;
    private IBrush _hue = NotaPalette.VizInk;

    /// <summary>A handle drag: which (0 Start, 1 End), then its new place 0..1 of the file.</summary>
    public Action<int>? DragBegin, DragEnd;
    public Action<int, double>? Dragged;
    /// <summary>Esc: put back what <see cref="DragBegin"/> found.</summary>
    public Action? PutBack;
    /// <summary>Double-click: load a file.</summary>
    public Action? LoadRequested;

    private int _drag = -1;

    private readonly ValueGrab _grab;

    public RhythmSampleView()
    {
        ClipToBounds = true;
        _grab = new ValueGrab(this, () => { int d = _drag; _drag = -1; InvalidateVisual(); DragEnd?.Invoke(d); });
    }

    public void SetSamples(float[] interleaved, int channels)
    {
        const int cols = 64;
        var p = new float[cols];
        channels = Math.Max(1, channels);
        long frames = interleaved.Length / channels;
        if (frames > 0)
            for (int c = 0; c < cols; c++)
            {
                long a = frames * c / cols, b = Math.Max(a + 1, frames * (c + 1) / cols);
                float mx = 0;
                for (long f = a; f < b && f < frames; f++)
                    for (int ch = 0; ch < channels; ch++) mx = Math.Max(mx, Math.Abs(interleaved[f * channels + ch]));
                p[c] = Math.Min(1f, mx);
            }
        _peaks = p;
        _has = frames > 0;
        InvalidateVisual();
    }

    public void Set(string name, IBrush hue, double start, double end, bool reverse, double pos, string caption)
    {
        if (ReferenceEquals(hue, _hue) && (name, start, end, reverse, pos, caption) == (_name, _start, _end, _reverse, _pos, _caption)) return;
        (_name, _hue, _start, _end, _reverse, _pos, _caption) = (name, hue, start, end, reverse, pos, caption);
        InvalidateVisual();
    }

    private const double Pad = 6;
    private double X(double f) => Pad + Math.Clamp(f, 0, 1) * Math.Max(1, Bounds.Width - 2 * Pad);
    private double F(double x) => Math.Clamp((x - Pad) / Math.Max(1, Bounds.Width - 2 * Pad), 0, 1);

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        var p = e.GetPosition(this);
        if (_drag >= 0) { Dragged?.Invoke(_drag, F(p.X)); return; }
        bool near = _has && (Math.Abs(p.X - X(_start)) < 6 || Math.Abs(p.X - X(_end)) < 6);
        Cursor = near ? new Cursor(StandardCursorType.SizeWestEast) : new Cursor(StandardCursorType.Hand);
    }

    // Typed entry: handle 0 = Start, 1 = End (the nearer line, as a drag picks it); none without a file.
    public int HandleAt(Point p) => !_has ? -1 : Math.Abs(p.X - X(_start)) <= Math.Abs(p.X - X(_end)) ? 0 : 1;
    public Rect HandleRect(int handle) => ValueEntry.Near(new Point(X(handle == 0 ? _start : _end), 0), Bounds.Size);

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        e.Handled = true;
        if (e.ClickCount >= 2 || !_has) { LoadRequested?.Invoke(); return; }
        var p = e.GetPosition(this);
        if (!_grab.Take(e, () => PutBack?.Invoke())) return;
        _drag = Math.Abs(p.X - X(_start)) <= Math.Abs(p.X - X(_end)) ? 0 : 1;
        DragBegin?.Invoke(_drag);
        Dragged?.Invoke(_drag, F(p.X));
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        _grab.LetGo();
    }

    public override void Render(DrawingContext ctx)
    {
        double w = Bounds.Width, h = Bounds.Height;
        if (w < 20 || h < 20) return;
        NotaGraph.Window(ctx, new Rect(0, 0, w, h));
        double mid = (14 + h - 12) / 2, amp = (h - 26) / 2;
        ctx.DrawLine(NotaGraph.GridPen, new Point(1, mid), new Point(w - 1, mid));
        NotaGraph.Title(ctx, new Rect(0, 0, w, h), "Sample");
        if (!_has)
        {
            var t = RhythmInk.Mono(Loc.T("device.rhythm.double_click_or_drop_a"), NotaPalette.TextTertiary);
            ctx.DrawText(t, new Point((w - t.Width) / 2, mid - t.Height / 2));
            return;
        }

        var inPen = new Pen(_hue, 2.2, lineCap: PenLineCap.Round);
        var outPen = new Pen(NotaPalette.TextDisabled, 2.2, lineCap: PenLineCap.Round);
        int n = _peaks.Length, bars = Math.Max(4, (int)((w - 2 * Pad) / 5));
        for (int i = 0; i < bars; i++)
        {
            double f = (i + 0.5) / bars, x = X(f);
            double a = Math.Max(0.5, _peaks[Math.Min(n - 1, (int)(f * n))] * amp);
            bool inside = f >= _start && f <= _end;
            ctx.DrawLine(inside ? inPen : outPen, new Point(x, mid - a), new Point(x, mid + a));
        }

        IBrush Ink(int handle) => _drag == handle ? NotaPalette.Accent : NotaPalette.VizInk;
        Pen Solid(int handle) => new(Ink(handle), 1);
        Pen Dashed(int handle) => new(Ink(handle), 1) { DashStyle = new DashStyle(new double[] { 3, 3 }, 0) };
        double xs = X(_start), xe = X(_end);
        ctx.DrawLine(_reverse ? Dashed(0) : Solid(0), new Point(xs, 1), new Point(xs, h - 1));
        ctx.DrawLine(_reverse ? Solid(1) : Dashed(1), new Point(xe, 1), new Point(xe, h - 1));
        if (_pos >= 0)
        {
            double xp = X(_pos);
            ctx.DrawLine(new Pen(NotaPalette.TextSecondary, 1), new Point(xp, 12), new Point(xp, h - 12));
        }

        RhythmInk.TopRight(ctx, w, _name, NotaPalette.TextPrimary);
        RhythmInk.BottomRight(ctx, w, h, _caption);
    }
}

internal sealed class RhythmStepStrip : Control
{
    private const int N = RhythmModel.Steps;
    private const double Gap = 5, LaneH = 3, LaneGap = 3;

    public readonly bool[] On = new bool[N], Acc = new bool[N];
    public readonly float[] Vel = new float[N];
    private int _head = -1;

    /// <summary>A step changed (its on / velocity / accent now in the arrays).</summary>
    public Action<int>? Commit;
    /// <summary>Right-click on a step: the card shows its menu.</summary>
    public Action<int>? StepMenu;

    private readonly ValueGrab _grab;
    private readonly Dictionary<int, (bool On, float Vel, bool Acc)> _found = new();   // the steps this drag changed, and what they were
    private int _pressStep = -1, _lastPaint = -1;
    private bool _paintOn, _velMode;
    private Point _pressAt;
    private float _pressVel;

    public RhythmStepStrip()
    {
        Cursor = new Cursor(StandardCursorType.Hand);
        ToolTip.SetTip(this, Loc.T("device.rhythm.click_step_on_off_shift"));
        _grab = new ValueGrab(this, () => { _pressStep = -1; InvalidateVisual(); });
    }

    public void SetHead(int head) { if (head != _head) { _head = head; InvalidateVisual(); } }
    public void Changed() => InvalidateVisual();

    private double CellW => (Bounds.Width - Gap * (N - 1)) / N;
    private int StepAt(double x) => Math.Clamp((int)Math.Floor(x / (CellW + Gap)), 0, N - 1);

    private void Put(int s, bool on, float vel, bool acc)
    {
        if (On[s] == on && Math.Abs(Vel[s] - vel) < 1e-4f && Acc[s] == acc) return;
        if (_grab.Held) _found.TryAdd(s, (On[s], Vel[s], Acc[s]));
        On[s] = on; Vel[s] = vel; Acc[s] = acc && on;
        Commit?.Invoke(s);
        InvalidateVisual();
    }

    private float OnVel(int s) => Vel[s] > 0.01f ? Vel[s] : RhythmModel.NormalVel;

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        var pt = e.GetCurrentPoint(this);
        int s = StepAt(pt.Position.X);
        e.Handled = true;
        if (_grab.Held) return;
        if (pt.Properties.IsRightButtonPressed) { StepMenu?.Invoke(s); return; }
        if (!pt.Properties.IsLeftButtonPressed) return;
        var mods = e.KeyModifiers;
        if ((mods & KeyModifiers.Shift) != 0)
        {
            bool acc = !(On[s] && Acc[s]);
            Put(s, true, acc ? Math.Max(OnVel(s), RhythmModel.NormalVel) : OnVel(s), acc);
            return;
        }
        if ((mods & KeyModifiers.Alt) != 0)
        {
            bool quiet = On[s] && !Acc[s] && Vel[s] < RhythmModel.QuietBelow;
            Put(s, true, quiet ? RhythmModel.NormalVel : RhythmModel.QuietVel, false);
            return;
        }
        if (!_grab.Take(e, PutBack)) return;
        _found.Clear();
        _paintOn = !On[s];
        Put(s, _paintOn, OnVel(s), Acc[s]);
        _pressStep = s; _lastPaint = s; _velMode = false;
        _pressAt = pt.Position; _pressVel = Vel[s];
    }

    private void PutBack()
    {
        foreach (var (s, was) in _found) Put(s, was.On, was.Vel, was.Acc);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        if (_pressStep < 0) return;
        var p = e.GetPosition(this);
        double dx = p.X - _pressAt.X, dy = p.Y - _pressAt.Y;
        if (!_velMode && _lastPaint == _pressStep && Math.Abs(dy) > 4 && Math.Abs(dy) > Math.Abs(dx) && On[_pressStep])
            _velMode = true;
        if (_velMode)
        {
            float v = (float)Math.Clamp(_pressVel - dy / 60.0, 0.05, 1.0);
            Put(_pressStep, true, v, Acc[_pressStep]);
            return;
        }
        int s = StepAt(p.X);
        if (s == _lastPaint) return;
        int dir = s > _lastPaint ? 1 : -1;
        for (int k = _lastPaint + dir; k != s + dir; k += dir) Put(k, _paintOn, OnVel(k), Acc[k]);
        _lastPaint = s;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        _grab.LetGo();
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        int s = StepAt(e.GetPosition(this).X);
        if (!On[s] || WheelInput.Step(e, this, s) is not { } dir) return;
        e.Handled = true;
        if (dir != 0) Put(s, true, (float)Math.Clamp(Vel[s] + dir * 0.05, 0.05, 1.0), Acc[s]);
    }

    public override void Render(DrawingContext ctx)
    {
        double w = Bounds.Width, h = Bounds.Height;
        if (w < N * 4 || h < 12) return;
        double cw = CellW, cellH = h - LaneH - LaneGap;
        var headPen = new Pen(NotaPalette.TextSecondary, 1);
        for (int s = 0; s < N; s++)
        {
            double x = s * (cw + Gap);
            var r = new Rect(x, 0, cw, cellH);
            bool on = On[s], acc = on && Acc[s], quiet = on && !acc && Vel[s] < RhythmModel.QuietBelow;
            if (!on) ctx.DrawRectangle(s % 4 == 0 ? NotaPalette.Groove : NotaGraph.Ground, null, r, NotaRadius.ValueBarValue, NotaRadius.ValueBarValue);
            else if (quiet) ctx.DrawRectangle(NotaPalette.AccentSoft, null, r, NotaRadius.ValueBarValue, NotaRadius.ValueBarValue);
            else ctx.DrawRectangle(acc ? NotaPalette.AccentBright : NotaPalette.Accent, null, r, NotaRadius.ValueBarValue, NotaRadius.ValueBarValue);
            if (on)
            {
                var ft = new NotaFormattedText((s + 1).ToString(NotaNum.Culture), NotaNum.Culture, FlowDirection.LeftToRight, NotaFonts.SansSemiBold,
                    NotaType.KnobValue, quiet ? NotaPalette.AccentBright : NotaPalette.TextOnAccent, this);
                ctx.DrawText(ft, new Point(x + (cw - ft.Width) / 2, (cellH - ft.Height) / 2));
            }
            if (s == _head) ctx.DrawRectangle(null, headPen, r.Deflate(0.5), NotaRadius.ValueBarValue, NotaRadius.ValueBarValue);

            // The velocity lane: grey by strength — accent the lightest, quiet the darkest.
            var lane = new Rect(x, h - LaneH, cw, LaneH);
            IBrush li = !on ? NotaPalette.Rule
                : acc ? NotaPalette.VizInk
                : NotaPalette.Wash(NotaPalette.VizInk, (byte)Math.Clamp(60 + Vel[s] * 140, 60, 200));
            ctx.DrawRectangle(li, null, lane, NotaSkin.MapRadius(1.5), NotaSkin.MapRadius(1.5));
        }
    }
}
