// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Nota Orbit views (device kind 9) — the pictures on the Orbit card:
//   OrbitGainView — both channels' gain over two LFO cycles (L neutral ink, R a darker grey, offset by Phase),
//                   the floor the depth reaches, and a running head with the gain dots on it.
//                   Drag up / down for Amount, left / right for Phase; double-click resets both.
//   OrbitPanBar   — the stereo position now on an L—R line, over the swing the LFO covers.
//   OrbitMeter    — a thin output meter in its channel's chroma.
// The engine supplies the stereo gain curves and live values.

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace Nota.App;

internal static class OrbitMath
{
    public static readonly string[] Waves = { "Sine", "Tri", "Saw", "Sqr", "S&H" };
    public static readonly string[] WaveNames = { "Sine", "Triangle", "Saw", "Square", "S&H" };
    // Sync divisions, slowest → fastest (AutoPan::kDivBeats / kDivNames).
    public static readonly double[] DivBeats = { 16, 8, 4, 3, 2, 4.0 / 3, 1.5, 1, 2.0 / 3, 0.75, 0.5, 1.0 / 3, 0.375, 0.25, 1.0 / 6, 0.125 };
    public static readonly string[] DivNames = { "4/1", "2/1", "1/1", "1/2D", "1/2", "1/2T", "1/4D", "1/4", "1/4T", "1/8D", "1/8", "1/8T", "1/16D", "1/16", "1/16T", "1/32" };

    public static int DivIndex(double v) => Math.Clamp((int)Math.Round(v * (DivBeats.Length - 1)), 0, DivBeats.Length - 1);
    public static double DivNorm(int i) => (double)Math.Clamp(i, 0, DivBeats.Length - 1) / (DivBeats.Length - 1);
    public static int WaveIndex(double v) => Math.Clamp((int)Math.Round(v * 4), 0, 4);
    public static double FreeHz(double v) => 0.01 * Math.Pow(4000, Math.Clamp(v, 0, 1));

    public static string Db(double g) => g < 0.001 ? "−∞" : g >= 0.9995 ? "0.0" : NotaNum.F($"{20 * Math.Log10(g):0.0}");
}

internal sealed class OrbitGainView : Control
{
    private readonly StereoLfoTrace _trace;
    private double _floor = 0.3, _gl = 1, _gr = 1, _periodMs = 690;
    private bool _on = true, _drag;
    private Point _start;
    private double _a0, _p0;

    /// <summary>Amount and Phase (0..1) at the start of a drag.</summary>
    public Func<(double Amount, double Phase)>? Value { get; set; }
    public event Action? GestureBegin;
    public event Action? GestureEnd;
    public event Action<double, double>? Changed;
    public event Action? ResetRequested;
    public bool Dragging => _drag;

    public OrbitGainView(StereoLfoTrace trace)
    {
        _trace = trace;
        ClipToBounds = true;
        MinHeight = 40;
        Cursor = new Cursor(StandardCursorType.SizeAll);
    }

    public void Set(double floor, double gl, double gr, double periodMs, bool on)
    {
        _floor = floor;
        _gl = gl;
        _gr = gr;
        _periodMs = periodMs;
        _on = on;
        InvalidateVisual();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        if ((e.ClickCount == 2 || (e.KeyModifiers & KeyModifiers.Alt) != 0)) { ResetRequested?.Invoke(); e.Handled = true; return; }
        var v = Value?.Invoke() ?? (0.7, 0.5);
        _a0 = v.Amount; _p0 = v.Phase; _start = e.GetPosition(this); _drag = true;
        GestureBegin?.Invoke(); e.Pointer.Capture(this); e.Handled = true;
    }
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!_drag) return;
        var p = e.GetPosition(this);
        bool fine = (e.KeyModifiers & (KeyModifiers.Shift | KeyModifiers.Control | KeyModifiers.Meta)) != 0;
        double k = fine ? 0.2 : 1;
        // The depth follows the floor line: dragging down lowers the floor.
        double a = Math.Clamp(_a0 + (p.Y - _start.Y) * k / Math.Max(60, Bounds.Height * 0.88), 0, 1);
        // Phase: one window width = 360°.
        double ph = Math.Clamp(_p0 + (p.X - _start.X) * k / Math.Max(120, Bounds.Width), 0, 1);
        Changed?.Invoke(a, ph);
    }
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (!_drag) return;
        _drag = false; e.Pointer.Capture(null); GestureEnd?.Invoke(); InvalidateVisual();
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        // Capture taken away mid-drag (the window deactivates): end the gesture and drop the accent.
        if (_drag) { _drag = false; GestureEnd?.Invoke(); InvalidateVisual(); }
        base.OnPointerCaptureLost(e);
    }

    public override void Render(DrawingContext ctx)
    {
        double w = Bounds.Width, h = Bounds.Height;
        if (w <= 0 || h <= 0) return;
        var frame = new Rect(0, 0, w, h);
        NotaGraph.Window(ctx, frame);
        double x0 = 1, x1 = w - 1, top = h * 0.06, bot = h * 0.94;
        double X(double p) => x0 + p / 2 * (x1 - x0);
        double Y(double g) => top + (1 - Math.Clamp(g, 0, 1)) * (bot - top);

        for (int i = 1; i <= 3; i++)
        {
            double gy = Y(1 - i * 0.25);
            ctx.DrawLine(NotaGraph.GridPen, new Point(x0, gy), new Point(x1, gy));
        }
        ctx.DrawLine(new Pen(NotaPalette.GraphBorder, 1, new DashStyle(new double[] { 2, 3 }, 0)), new Point(X(1), 0), new Point(X(1), h));

        double fy = Y(_floor);
        ctx.DrawLine(new Pen(NotaPalette.BorderStrong, 1, new DashStyle(new double[] { 4, 3 }, 0)), new Point(x0, fy), new Point(x1, fy));

        // R first so L reads on top where they meet (tremolo).
        if (_on)
        {
            _trace.Refresh();
            _trace.Draw(ctx, true, NotaGraph.SecondaryPen(NotaPalette.TextTertiary, 1.6), X, Y);
            _trace.Draw(ctx, false, NotaGraph.SecondaryPen(NotaPalette.VizInk, 1.6), X, Y);
        }
        else
            ctx.DrawLine(NotaGraph.SecondaryPen(NotaPalette.TextDisabled, 1.6), new Point(x0, Y(1)), new Point(x1, Y(1)));

        NotaGraph.Axis(ctx, frame, NotaGraph.Corner.TopLeft, "0\u2009dB");
        // The floor's level over its line; near the bottom it steps right of the 0° corner label.
        var fl = NotaGraph.AxisText(OrbitMath.Db(_floor) + "\u2009dB");
        var zero = NotaGraph.AxisText("0°");
        double flX = fy > h - 4 - zero.Height - fl.Height ? 4 + zero.Width + 8 : 4;
        if (fy - fl.Height - 1 > fl.Height + 4) ctx.DrawText(fl, new Point(flX, fy - fl.Height - 1));
        NotaGraph.Axis(ctx, frame, NotaGraph.Corner.BottomLeft, "0°");
        var mid = NotaGraph.AxisText("360°");
        ctx.DrawText(mid, new Point(X(1) - mid.Width / 2, h - 4 - mid.Height + 1));
        NotaGraph.Axis(ctx, frame, NotaGraph.Corner.BottomRight, NotaNum.F($"{_periodMs * 2:0}\u2009ms"));

        if (_on && _trace.Phase >= 0)
        {
            double hx = X(Math.Clamp(_trace.Phase, 0, 2));
            ctx.DrawLine(new Pen(NotaPalette.TextTertiary, 1), new Point(hx, 0), new Point(hx, h));
            NotaGraph.Node(ctx, new Point(hx, Y(_gr)), true, NotaPalette.TextTertiary);
            NotaGraph.Node(ctx, new Point(hx, Y(_gl)), true, NotaPalette.Accent);   // the live value
        }

    }
}

internal sealed class OrbitPanBar : Control
{
    private double _pan, _min, _max;

    public OrbitPanBar() { Height = 11; }

    public void Set(double pan, double min, double max)
    {
        if (Math.Abs(pan - _pan) < 1e-4 && Math.Abs(min - _min) < 1e-4 && Math.Abs(max - _max) < 1e-4) return;
        _pan = pan; _min = min; _max = max;
        InvalidateVisual();
    }

    public override void Render(DrawingContext ctx)
    {
        double w = Bounds.Width, h = Bounds.Height;
        if (w <= 8) return;
        double x0 = 4.5, x1 = w - 4.5, cy = h / 2;
        double X(double v) => x0 + (Math.Clamp(v, -1, 1) + 1) / 2 * (x1 - x0);
        ctx.DrawLine(new Pen(NotaPalette.BorderDefault, 1), new Point(0, cy), new Point(w, cy));
        ctx.DrawLine(new Pen(NotaPalette.BorderStrong, 1), new Point(Math.Round(w / 2) + 0.5, cy - 3.5), new Point(Math.Round(w / 2) + 0.5, cy + 3.5));
        if (_max > _min)
            ctx.DrawRectangle(NotaPalette.TextTertiary, null, new RoundedRect(new Rect(X(_min), cy - 1.5, Math.Max(1, X(_max) - X(_min)), 3), NotaSkin.MapRadius(1.5)));
        ctx.DrawEllipse(NotaPalette.Accent, new Pen(NotaPalette.DeviceSection, 2), new Point(X(_pan), cy), 4, 4);
    }
}

internal sealed class OrbitMeter : Control
{
    private double _norm;
    public IBrush Ink { get; set; } = NotaPalette.VizInk;

    public OrbitMeter() { Height = 3; }

    public void Set(double norm)
    {
        norm = Math.Clamp(norm, 0, 1);
        if (Math.Abs(norm - _norm) < 1e-4) return;
        _norm = norm; InvalidateVisual();
    }

    public override void Render(DrawingContext ctx)
    {
        double w = Bounds.Width, h = Bounds.Height;
        if (w <= 0 || h <= 0) return;
        var r = new RoundedRect(new Rect(0, 0, w, h), NotaRadius.FineValue);
        ctx.DrawRectangle(NotaPalette.Well, null, r);
        if (_norm > 0)
            using (ctx.PushClip(r)) ctx.DrawRectangle(Ink, null, new Rect(0, 0, w * _norm, h));
    }
}
