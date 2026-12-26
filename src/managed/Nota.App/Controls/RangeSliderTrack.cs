// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// A two-ended value bar in the SliderTrack look (style guide): a 16-high groove, the soft
// orange fill between the ends and a 3px orange line at each end. Works in
// normalised 0..1 (the caller maps to its units and keeps a minimum gap). A press picks the
// nearer handle and a horizontal drag moves it by the pointer's travel — a click never jumps
// a value; Shift (or Ctrl/⌘) drags fine. Double-click resets; ⌥-click types the nearer
// handle (the owner attaches the fields, specs/035). GestureBegin / GestureEnd
// (with the handle: 0 = low, 1 = high) bracket the drag for automation writes.
//
// A Shell bar is the same control outside a device (the MIDI map, specs/154): flat and grey,
// orange only while an end is dragged. Its fill is a wedge that rises towards the end full
// travel lands on (Reversed turns it round), its ends may cross, and a vertical drag works too.

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace Nota.App;

internal sealed class RangeSliderTrack : Control, IValueHandles
{
    private static readonly IBrush Fill = NotaPalette.AccentSoft;
    private static readonly IBrush Line = NotaPalette.Accent;
    private static readonly IBrush LineHot = NotaPalette.AccentBright;   // an end under the pointer or in the hand

    private static readonly IBrush ShellFill = NotaPalette.Derived(() => SliderTrack.Mix(NotaPalette.BgSunken.Color, NotaPalette.TextTertiary.Color, 0.4));

    private const double LineW = SliderTrack.LineW, WedgeThin = 2;

    private double _lo, _hi = 1;
    private Point _last;
    private readonly ValueGrab _grab;
    private int _drag = -1, _hover = -1;

    public double Lo { get => _lo; set { value = Math.Clamp(value, 0, 1); if (value == _lo) return; _lo = value; InvalidateVisual(); } }
    public double Hi { get => _hi; set { value = Math.Clamp(value, 0, 1); if (value == _hi) return; _hi = value; InvalidateVisual(); } }

    /// <summary>Outside a device: flat, grey at rest, with a direction (see above).</summary>
    public bool Shell { get; init; }

    /// <summary>A Shell bar's wedge rises towards Lo instead of Hi.</summary>
    public bool Reversed { get => _reversed; set { if (value == _reversed) return; _reversed = value; InvalidateVisual(); } }
    private bool _reversed;

    /// <summary>Double-click handler (restore the defaults). Null disables double-click.</summary>
    public Action? Reset { get; init; }

    /// <summary>A handle moved: (handle 0 = low / 1 = high, its proposed 0..1 position).</summary>
    public event Action<int, double>? Changed;
    public event Action<int>? GestureBegin;
    public event Action<int>? GestureEnd;

    public bool Dragging => _drag >= 0;

    public RangeSliderTrack()
    {
        _grab = new ValueGrab(this, () =>
        {
            int handle = _drag;
            _drag = -1;
            InvalidateVisual();
            GestureEnd?.Invoke(handle);
        });
        Height = SliderTrack.Height0;
        MinWidth = 40;
        Cursor = new Cursor(StandardCursorType.SizeWestEast);
        VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center;
    }

    private int Nearer(double x)
    {
        double w = Math.Max(1, Bounds.Width), dl = Math.Abs(x - _lo * w), dh = Math.Abs(x - _hi * w);
        return dl < dh || (dl == dh && x < _lo * w) ? 0 : 1;
    }

    // Typed entry: handle 0 = low, 1 = high (the nearer one, as a drag picks it).
    public int HandleAt(Point p) => Nearer(p.X);
    public Rect HandleRect(int handle) => new(Math.Max(1, Bounds.Width) * (handle == 0 ? _lo : _hi) - 20, 0, 40, Bounds.Height);

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        if ((e.ClickCount == 2 || (e.KeyModifiers & KeyModifiers.Alt) != 0) && Reset is not null)
        {
            Reset();
            e.Handled = true;
            return;
        }
        var at = e.GetPosition(this);
        double lo = _lo, hi = _hi;
        int handle = Nearer(at.X);
        if (!_grab.Take(e, () => Changed?.Invoke(handle, handle == 0 ? lo : hi))) return;
        _last = at;
        _drag = handle;
        GestureBegin?.Invoke(_drag);
        InvalidateVisual();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        var now = e.GetPosition(this);
        if (_drag < 0)
        {
            int h = IsPointerOver ? Nearer(now.X) : -1;
            if (h != _hover) { _hover = h; InvalidateVisual(); }
            return;
        }
        var (dx, dy) = ValueDrag.Delta(_last, now);
        _last = now;
        if (!Shell) dy = 0;
        if (dx == 0 && dy == 0) return;
        double cur = _drag == 0 ? _lo : _hi;
        double v = Math.Clamp(cur + ValueDrag.Step(dx, dy, Bounds.Width, ValueDrag.IsFine(e.KeyModifiers)), 0, 1);
        if (Math.Abs(v - cur) < 1e-9) return;
        Changed?.Invoke(_drag, v);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e) => _grab.LetGo();

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (_hover != -1) { _hover = -1; InvalidateVisual(); }
    }

    public override void Render(DrawingContext ctx)
    {
        double w = Bounds.Width, h = Bounds.Height;
        if (w <= 0 || h <= 0) return;
        ctx.FillRectangle(Brushes.Transparent, new Rect(0, 0, w, h));
        double bh = Math.Min(SliderTrack.Height0, h), ty = (h - bh) / 2;
        var bar = new RoundedRect(new Rect(0, ty, w, bh), NotaRadius.ValueBarValue);
        if (Shell) { RenderShell(ctx, bar); return; }
        NotaDepth.Groove(ctx, this, bar);
        double a = _lo * w, b = _hi * w;
        using (ctx.PushClip(bar))
        {
            if (b - a > 0.5) ctx.FillRectangle(Fill, new Rect(a, ty, b - a, bh));
            for (int k = 0; k < 2; k++)
            {
                double x = k == 0 ? a : b;
                double lx = Math.Clamp(x, LineW / 2, w - LineW / 2) - LineW / 2;
                bool hot = _drag == k || _hover == k;
                ctx.FillRectangle(hot ? LineHot : Line, new Rect(lx, ty, LineW, bh));
            }
        }
    }

    private void RenderShell(DrawingContext ctx, RoundedRect bar)
    {
        var r = bar.Rect;
        ctx.DrawRectangle(NotaPalette.BgSunken, null, bar);
        double from = (_reversed ? _hi : _lo) * r.Width, to = (_reversed ? _lo : _hi) * r.Width;
        using (ctx.PushClip(bar))
        {
            var wedge = new StreamGeometry();
            using (var g = wedge.Open())
            {
                g.BeginFigure(new Point(from, r.Bottom), true);
                g.LineTo(new Point(to, r.Bottom));
                g.LineTo(new Point(to, r.Top + WedgeThin));
                g.LineTo(new Point(from, r.Bottom - WedgeThin));
                g.EndFigure(true);
            }
            ctx.DrawGeometry(_drag >= 0 ? Fill : ShellFill, null, wedge);
            for (int k = 0; k < 2; k++)
            {
                double lw = _drag == k ? LineW : SliderTrack.ShellLineW;
                double x = Math.Clamp((k == 0 ? _lo : _hi) * r.Width - lw / 2, 0, Math.Max(0, r.Width - lw));
                ctx.FillRectangle(_drag == k ? Line : NotaPalette.TextSecondary, new Rect(x, r.Top, lw, r.Height));
            }
        }
    }
}
