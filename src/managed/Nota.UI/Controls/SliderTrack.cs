// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The value bar, the slider inside devices (style guide, spec 038): 9 high, corner 4, in a
// groove; the soft orange tint fills up to the value and a 3px orange line marks it. While
// hovered the fill lifts a little toward orange, and while dragged it deepens further. Bipolar bars fill from the centre, with a 1px
// centre mark. An inactive bar (IsDim) keeps its position in ink 4, so the number next to
// it stays meaningful. A role chroma (Ink) recolours the line. An upright bar (Vertical, for
// a device's faders) is 16 wide and fills from the bottom; it drags up and down only.
//
// It works in normalised 0..1; the caller maps to the parameter (linear, log, stepped).
// Interaction follows the almanac (§ Interaction contract), with the one exception it allows:
// a slider drags along its own axis (#115) — right increases and the handle follows the
// pointer — and a vertical drag still works as on a knob (up increases, full range over
// ~140px). Shift (or Ctrl/⌘) is fine on both; ew-resize; a click never jumps the value.
// Double-click resets when a reset is supplied; ⌥-click types a value (ValueEntry, attached
// by the row); right-click opens the parameter menu.
// GestureBegin / GestureEnd bracket the drag so automation writes are recorded, and the
// row's live-follow refresher should skip while Dragging.
//
// A Shell bar is the same control outside a device (the clip editors' rows): drawn like
// MiniFader — flat on the Sunken fill, a quiet grey fill, a 2px ink-2 line and its value
// written inside — taking the soft tint and an orange line only under the pointer or in the hand.

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace Nota.UI;

/// <summary>A slider: the value bar of a device card, or with <see cref="Shell"/> the grey bar used
/// elsewhere, which writes its value inside.</summary>
public sealed class SliderTrack : RangedValueControl, IInlineReadout, IResettableControl
{
    private static readonly IBrush Fill = NotaPalette.AccentSoft;
    private static readonly IBrush FillDrag = NotaPalette.Derived(() => Mix(NotaPalette.AccentSoft.Color, NotaPalette.Accent.Color, 0.45));
    private static readonly IBrush FillHover = NotaPalette.Derived(() => Mix(NotaPalette.AccentSoft.Color, NotaPalette.Accent.Color, 0.2));
    private static readonly IBrush Line = NotaPalette.Accent;
    private static readonly IBrush FillDim = NotaPalette.Well;
    private static readonly IBrush LineDim = NotaPalette.TextDisabled;
    private static readonly IBrush Mark = NotaPalette.TextSecondary;   // a live level against the value
    private static readonly IBrush Centre = NotaPalette.BorderStrong;
    private static readonly IBrush ReachFill = NotaPalette.AccentDeep;  // as far as cables move it
    private static readonly IBrush Now = NotaPalette.TextPrimary;       // and where it is now

    private static readonly IBrush ShellGround = NotaPalette.BgSunken;
    private static readonly IBrush ShellFill = NotaPalette.Derived(() => Mix(NotaPalette.BgSunken.Color, NotaPalette.TextTertiary.Color, 0.4));
    private static readonly IBrush ShellLine = NotaPalette.TextSecondary;
    private static readonly Typeface Face = NotaFonts.Sans;

    // A device bar is 9 high (DeviceH); a Shell bar and an upright fader are 16 (Height0).
    internal const double LineW = 3, Height0 = 16, DeviceH = 9, ShellLineW = 2;

    internal static Color Mix(Color a, Color b, double t)
        => Color.FromRgb((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));

    private double _lastX, _lastY;

    /// <summary>The value fills from the centre.</summary>
    public bool Bipolar { get => _bipolar; set { _bipolar = value; InvalidateVisual(); } }
    private bool _bipolar;

    /// <summary>Outside a device: flat and grey at rest, the value written inside (see above).</summary>
    public bool Shell { get => _shell; set { _shell = value; if (!_vertical) Height = value ? Height0 : DeviceH; InvalidateVisual(); } }
    private bool _shell;

    /// <summary>The value written inside a Shell bar where Format does not say it.</summary>
    internal Func<string>? Text { get; set; }

    private Rect _textRect;

    // The value written inside the bar is the read-out: a double-click on it types (ValueEntry),
    // with a few pixels' grace either side; a double-click elsewhere on the bar resets.
    bool IInlineReadout.ReadoutAt(Point p) => _textRect.Width > 0 && _textRect.Inflate(new Thickness(4, 0)).Contains(p);

    /// <summary>An upright value bar (a device fader): 16 wide, filling from the bottom. Set it
    /// once, before a size of your own: it swaps the default height for a width.</summary>
    public bool Vertical
    {
        get => _vertical;
        set
        {
            _vertical = value;
            if (!value) return;
            Height = double.NaN; Width = Height0; MinWidth = 0; MinHeight = 24;
            Cursor = new Cursor(StandardCursorType.SizeNorthSouth);
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Stretch;
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center;
        }
    }
    private bool _vertical;

    /// <summary>A modulation depth: orange like any value bar, but its fill is hatched (the
    /// modulation mark, DESIGN.md § Modulation) so it reads apart from a plain value.</summary>
    public bool Modulation { get => _modulation; set { _modulation = value; InvalidateVisual(); } }
    private bool _modulation;

    /// <summary>A role chroma for the value line (rose for a destructive amount), overriding
    /// orange. May change live.</summary>
    internal IBrush? Ink { get => _ink; set { if (ReferenceEquals(_ink, value)) return; _ink = value; InvalidateVisual(); } }
    private IBrush? _ink;

    /// <summary>A 1px mark at this 0..1 position (a live level against the value); NaN hides it.</summary>
    public double Marker { get => _marker; set { if (value.Equals(_marker)) return; _marker = value; InvalidateVisual(); } }
    private double _marker = double.NaN;

    /// <summary>How far cables move the value, as places on the bar (specs/170): hatched in place of the fill, with
    /// the value's own line in ink 2 and <see cref="Marker"/> where it stands now.</summary>
    internal (double Low, double High)? Reach { get => _reach; set { if (value == _reach) return; _reach = value; InvalidateVisual(); } }
    private (double Low, double High)? _reach;

    /// <summary>Restores the default where Default does not say it. ⌥-click types a
    /// value once the row attaches ValueEntry (DeviceCardKit.SliderRow does).</summary>
    internal Action? Reset { get; init; }

    private bool CanReset => Reset is not null || !double.IsNaN(Default);
    bool IResettableControl.CanReset => CanReset;
    void IResettableControl.ResetToDefault() => ResetNow();

    private void ResetNow()
    {
        if (!CanReset) return;
        Begin();
        if (Reset is { } reset) reset(); else SetByHand(Default);
        End();
    }

    internal event Action<double>? Changed { add => ValueChanged += value; remove => ValueChanged -= value; }

    /// <summary>The value's place on the bar, 0 to 1.</summary>
    internal double Norm { get => PlaceOf(_value); set { if (Math.Clamp(value, 0, 1) != PlaceOf(_value)) Value = ValueAt(Math.Clamp(value, 0, 1)); } }

    /// <summary>A slider from 0 to 1, at 0.</summary>
    public SliderTrack()
    {
        Height = DeviceH;
        MinWidth = 24;
        Cursor = new Cursor(StandardCursorType.SizeWestEast);
        VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center;
    }

    /// <inheritdoc/>
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        if ((e.ClickCount == 2 || (e.KeyModifiers & KeyModifiers.Alt) != 0) && CanReset)
        {
            ResetNow();
            e.Handled = true;
            return;
        }
        double start = _value;
        if (!_grab.Take(e, () => Write(start))) return;
        var p = e.GetPosition(this);
        _lastX = p.X;
        _lastY = p.Y;
        Begin();
    }

    /// <inheritdoc/>
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        if (!_grab.Held) return;
        var p = e.GetPosition(this);
        double dx = p.X - _lastX, dy = _lastY - p.Y;   // right = increase, up = increase
        _lastX = p.X;
        _lastY = p.Y;
        if (dx == 0 && dy == 0) return;
        // Along the bar the handle tracks the pointer; across a level bar a vertical drag still
        // works as on a knob (#115, #1311). Fine steps come from the shared drag rule (#1311).
        double delta = _vertical ? dy / Math.Max(Bounds.Height, 24) : dx / Math.Max(Bounds.Width, 24) + dy / 140.0;
        Nudge(delta / (ValueDrag.IsFine(e.KeyModifiers) ? ValueDrag.FineFactor : 1.0));
    }

    private void Nudge(double delta)
    {
        double at = PlaceOf(_value), v = Math.Clamp(at + delta, 0, 1);
        if (Math.Abs(v - at) >= 1e-6) Write(ValueAt(v));
    }

    private protected override void SetByHand(double value) => Write(Math.Clamp(value, _min, _max));

    private void Write(double v) { if (v != _value) Move(v); }

    /// <inheritdoc/>
    public override void Render(DrawingContext ctx)
    {
        RenderTrack(ctx);
        ControlMark.Draw(ctx, this);
    }

    private void RenderTrack(DrawingContext ctx)
    {
        double w = Bounds.Width, h = Bounds.Height;
        if (w <= 0 || h <= 0) return;
        ctx.FillRectangle(Brushes.Transparent, new Rect(0, 0, w, h));   // whole row height hit-tests
        if (_vertical) { RenderUpright(ctx, w, h); return; }
        if (_shell) { RenderShell(ctx, w, h); return; }
        double bh = Math.Min(Height0, h), ty = (h - bh) / 2;
        var bar = new RoundedRect(new Rect(0, ty, w, bh), NotaRadius.ValueBarValue);
        NotaDepth.Groove(ctx, this, bar);

        double x = PlaceOf(_value) * w;
        double a = Bipolar ? Math.Min(w / 2, x) : 0, b = Bipolar ? Math.Max(w / 2, x) : x;
        using (ctx.PushClip(bar))
        {
            if (_reach is { } reach)
                Hatch(ctx, _dim ? FillDim : ReachFill, new Rect(Math.Clamp(reach.Low, 0, 1) * w, ty, Math.Max(0, Math.Clamp(reach.High, 0, 1) - Math.Clamp(reach.Low, 0, 1)) * w, bh));
            else if (b - a > 0.5) FillValue(ctx, _dim ? FillDim : _grab.Held ? FillDrag : _hover ? FillHover : Fill, new Rect(a, ty, b - a, bh));
            if (Bipolar) ctx.FillRectangle(Centre, new Rect(Math.Round(w / 2) - 0.5, ty + 3, 1, bh - 6));
            if (!double.IsNaN(_marker) && !_dim)
                ctx.FillRectangle(_reach is null ? Mark : Now, new Rect(Math.Round(Math.Clamp(_marker, 0, 1) * (w - 1)), ty, _reach is null ? 1 : 1.5, bh));
            double lx = Math.Clamp(x, LineW / 2, w - LineW / 2) - LineW / 2;
            ctx.FillRectangle(_dim ? LineDim : _ink ?? Line, new Rect(lx, ty, LineW, bh));
        }
    }

    // The fill up to the value; a modulation depth hatches it (2 px on, 2 px off across the bar).
    private void FillValue(DrawingContext ctx, IBrush ink, Rect r)
    {
        if (!Modulation) { ctx.FillRectangle(ink, r); return; }
        if (_vertical) for (double y = r.Bottom - 2; y > r.Y - 2; y -= 4) ctx.FillRectangle(ink, new Rect(r.X, Math.Max(r.Y, y), r.Width, Math.Min(2, y + 2 - Math.Max(r.Y, y))));
        else Hatch(ctx, ink, r);
    }

    private static void Hatch(DrawingContext ctx, IBrush ink, Rect r)
    {
        for (double x = r.X; x < r.Right; x += 4) ctx.FillRectangle(ink, new Rect(x, r.Y, Math.Min(2, r.Right - x), r.Height));
    }

    private void RenderShell(DrawingContext ctx, double w, double h)
    {
        double bh = Math.Min(Height0, h), ty = (h - bh) / 2;
        var bar = new RoundedRect(new Rect(0, ty, w, bh), NotaRadius.ValueBarValue);
        ctx.DrawRectangle(ShellGround, null, bar);
        bool live = !_dim && (_grab.Held || _hover);
        double x = PlaceOf(_value) * w;
        double a = Bipolar ? Math.Min(w / 2, x) : 0, b = Bipolar ? Math.Max(w / 2, x) : x;
        using (ctx.PushClip(bar))
        {
            if (b - a > 0.5 && !_dim) ctx.FillRectangle(_grab.Held ? FillDrag : live ? Fill : ShellFill, new Rect(a, ty, b - a, bh));
            if (Bipolar) ctx.FillRectangle(Centre, new Rect(Math.Round(w / 2) - 0.5, ty + 3, 1, bh - 6));
            double lx = Math.Clamp(x, ShellLineW / 2, w - ShellLineW / 2) - ShellLineW / 2;
            ctx.FillRectangle(_dim ? LineDim : live ? Line : ShellLine, new Rect(lx, ty, ShellLineW, bh));
            if ((Text is { } own ? own() : HasText ? TextOf(_value) : null) is { Length: > 0 } str && bh >= 14)
            {
                var t = new NotaFormattedText(str, NotaNum.Culture, FlowDirection.LeftToRight, Face, 10.5,
                    _dim ? NotaPalette.TextDisabled : NotaPalette.TextPrimary, this);
                double fx = Bipolar ? 0 : x;
                double tx = Bipolar || t.Width + 12 <= fx ? 6 : Math.Min(fx + ShellLineW + 4, w - t.Width - 4);
                ctx.DrawText(t, new Point(tx, ty + (bh - t.Height) / 2));
                _textRect = new Rect(tx, ty, t.Width, bh);
            }
            else _textRect = default;
        }
    }

    private void RenderUpright(DrawingContext ctx, double w, double h)
    {
        double bw = Math.Min(Height0, w), tx = (w - bw) / 2;
        var bar = new RoundedRect(new Rect(tx, 0, bw, h), NotaRadius.ValueBarValue);
        NotaDepth.Groove(ctx, this, bar);

        double y = (1 - PlaceOf(_value)) * h;
        double a = Bipolar ? Math.Min(h / 2, y) : y, b = Bipolar ? Math.Max(h / 2, y) : h;
        using (ctx.PushClip(bar))
        {
            if (b - a > 0.5) FillValue(ctx, _dim ? FillDim : _grab.Held ? FillDrag : _hover ? FillHover : Fill, new Rect(tx, a, bw, b - a));
            if (Bipolar) ctx.FillRectangle(Centre, new Rect(tx + 3, Math.Round(h / 2) - 0.5, bw - 6, 1));
            if (!double.IsNaN(_marker) && !_dim)
                ctx.FillRectangle(Mark, new Rect(tx, Math.Round((1 - Math.Clamp(_marker, 0, 1)) * (h - 1)), bw, 1));
            double ly = Math.Clamp(y, LineW / 2, h - LineW / 2) - LineW / 2;
            ctx.FillRectangle(_dim ? LineDim : _ink ?? Line, new Rect(tx, ly, bw, LineW));
        }
    }
}
