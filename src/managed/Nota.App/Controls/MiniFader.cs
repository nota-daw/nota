// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The slider outside devices (style guide, spec 038) — track volume, Master, sends: a flat
// 16px bar, corner 4, on the Sunken fill with no groove. A quiet grey fills up to the value
// and a 2px Text-secondary line marks it; the value itself is written inside the bar at the
// left (10.5 / 400), or just past the line when the fill is too short to hold it. Under the
// pointer or in the hand it takes the value bar's colours: the soft orange tint and an
// orange line. A double-click on the written value types one; elsewhere it resets.
//
// Interaction follows the almanac (§ Interaction contract) like SliderTrack: the bar drags
// along its own axis (#1311) — right increases and the fill follows the pointer — and a
// vertical drag still works as on a knob (up increases, full range over ~140px). Shift
// (or Ctrl/⌘) is fine on both; ew-resize; a click never jumps the value.

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace Nota.App;

public sealed class MiniFader : Control, IInlineReadout, IResettableControl
{
    private static readonly IBrush Ground = NotaPalette.BgSunken;
    private static readonly IBrush Fill = NotaPalette.Derived(() => Mix(NotaPalette.BgSunken.Color, NotaPalette.TextTertiary.Color, 0.4));
    private static readonly IBrush Line = NotaPalette.TextSecondary;
    private static readonly IBrush FillLive = NotaPalette.AccentSoft;
    private static readonly IBrush FillDrag = NotaPalette.Derived(() => Mix(NotaPalette.AccentSoft.Color, NotaPalette.Accent.Color, 0.45));
    private static readonly IBrush LineLive = NotaPalette.Accent;
    private static readonly IBrush Ink = NotaPalette.TextPrimary;
    private static readonly Typeface Face = NotaFonts.Sans;

    public const double BarH = 16, LineW = 2, MinW = 40;

    private static Color Mix(Color a, Color b, double t)
        => Color.FromRgb((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));

    /// <summary>The value written inside the bar (from the raw 0..max value); null writes nothing.</summary>
    public Func<double, string>? Text { get; init; }
    /// <summary>A volume: the value is a gain and its place on the bar follows <see cref="FaderScale"/>.
    /// Otherwise the bar is even in the value.</summary>
    public bool Volume { get; init; }
    /// <summary>Double-click target value, or negative to disable reset.</summary>
    public double Default { get; init; } = -1;

    bool IResettableControl.CanReset => Default >= 0;
    void IResettableControl.ResetToDefault()
    {
        if (Default < 0) return;
        GestureBegin?.Invoke();
        SetValue(Default);
        GestureEnd?.Invoke();
    }

    private readonly double _max;
    private double _value;
    private readonly ValueGrab _grab;

    public event Action<double>? ValueChanged;
    public event Action? GestureBegin;   // pointer down (M9-C automation write)
    public event Action? GestureEnd;     // pointer up

    /// <summary>True while the user is dragging — callers skip external value writes then.</summary>
    public bool Dragging => _grab.Held;

    /// <summary>The unavailable look (<see cref="Inactive"/>): ink 4, the value still readable.</summary>
    public bool IsDim { get => _dim; set { if (_dim == value) return; _dim = value; InvalidateVisual(); } }
    private bool _dim;

    public double Value
    {
        get => _value;
        set { _value = Math.Clamp(value, 0, _max); InvalidateVisual(); }
    }

    private double PosOf(double value) => Volume ? FaderScale.Frac(value) : _max > 0 ? value / _max : 0;
    private double At(double pos) => Volume ? FaderScale.Gain(pos) : pos * _max;

    public MiniFader(double value = 1.0, double max = FaderScale.Max)
    {
        _grab = new ValueGrab(this, () => { InvalidateVisual(); GestureEnd?.Invoke(); });
        _max = max;
        _value = Math.Clamp(value, 0, max);
        Height = BarH;
        MinWidth = MinW;
        Cursor = new Cursor(StandardCursorType.SizeWestEast);
    }

    private Point _last;
    private Rect _textRect;

    // The written value is the read-out: a double-click on it types (ValueEntry), with a few
    // pixels' grace either side; a double-click elsewhere on the bar resets.
    bool IInlineReadout.ReadoutAt(Point p) => Text is not null && _textRect.Width > 0 && _textRect.Inflate(new Thickness(4, 0)).Contains(p);

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        // Left button only — right-click bubbles to the CV-modulate / MIDI Learn menu.
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        // Double-click resets to the default value (e.g. 0 dB for a track volume) — ValueEntry
        // handles it first once attached; ⌥-click types a value there.
        if ((e.ClickCount == 2 || (e.KeyModifiers & KeyModifiers.Alt) != 0) && Default >= 0)
        {
            GestureBegin?.Invoke();
            SetValue(Default);
            GestureEnd?.Invoke();
            e.Handled = true;
            return;
        }
        double start = _value;
        if (!_grab.Take(e, () => Write(start))) return;
        _last = e.GetPosition(this);
        GestureBegin?.Invoke();
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        if (!_grab.Held) return;
        var now = e.GetPosition(this);
        var (dx, dy) = ValueDrag.Delta(_last, now);   // right = increase, up = increase
        _last = now;
        if (dx == 0 && dy == 0) return;
        // Along the bar the handle tracks the pointer; across a level bar a vertical drag still
        // works as on a knob (#115, #1311).
        SetValue(At(PosOf(_value) + ValueDrag.Step(dx, dy, Bounds.Width, ValueDrag.IsFine(e.KeyModifiers))));
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e) => _grab.LetGo();

    // Under the pointer (or in the hand) the control is live and takes the accent; at rest
    // its value is neutral ink — the accent marks a knob or fader only while focused or dragged.
    private bool _hover;
    protected override void OnPointerEntered(PointerEventArgs e) { base.OnPointerEntered(e); _hover = true; InvalidateVisual(); }
    protected override void OnPointerExited(PointerEventArgs e) { base.OnPointerExited(e); _hover = false; InvalidateVisual(); }

    /// <summary>The fader as a typeable value; <paramref name="fmt"/> is its read-out at a value (0..max).</summary>
    internal ValueField EntryField(string name, Func<double, string> fmt)
        => new(name, () => PosOf(_value), n => fmt(At(n)), n => SetValue(At(n)),
            () => GestureBegin?.Invoke(), () => GestureEnd?.Invoke(), Default >= 0 ? PosOf(Math.Clamp(Default, 0, _max)) : null);

    private void SetValue(double raw)
    {
        double v = Math.Clamp(raw, 0, _max);
        // By place, not by value: near silence a visible step is a tiny change of gain.
        if (Math.Abs(PosOf(v) - PosOf(_value)) >= (Volume ? 1e-6 : 1e-4 / _max)) Write(v);
    }

    private void Write(double v)
    {
        if (v == _value) return;
        _value = v;
        InvalidateVisual();
        ValueChanged?.Invoke(_value);
    }

    public override void Render(DrawingContext ctx)
    {
        AutomationMarker.Draw(ctx, this);   // automated / overridden (specs/138)
        double w = Bounds.Width, h = Bounds.Height;
        if (w <= 0 || h <= 0) return;
        double bh = Math.Min(BarH, h), ty = (h - bh) / 2;
        double fx = PosOf(_value) * w;
        bool live = (_grab.Held || _hover) && !_dim;
        var bar = new RoundedRect(new Rect(0, ty, w, bh), NotaRadius.ValueBarValue);
        ctx.DrawRectangle(Ground, null, bar);
        using (ctx.PushClip(bar))
        {
            if (fx > 0.5) ctx.FillRectangle(_grab.Held && !_dim ? FillDrag : live ? FillLive : _dim ? NotaPalette.Well : Fill, new Rect(0, ty, fx, bh));
            double lx = Math.Clamp(fx, LineW / 2, w - LineW / 2) - LineW / 2;
            ctx.FillRectangle(live ? LineLive : _dim ? NotaPalette.TextDisabled : Line, new Rect(lx, ty, LineW, bh));
            if (Text is { } fmt && bh >= 14)
            {
                var t = new NotaFormattedText(fmt(_value), NotaNum.Culture, FlowDirection.LeftToRight, Face, 10.5, _dim ? NotaPalette.TextDisabled : Ink, this);
                // Inside the fill at the left when it fits; otherwise just past the line.
                double tx = t.Width + 12 <= fx ? 6 : Math.Min(fx + LineW + 4, w - t.Width - 4);
                ctx.DrawText(t, new Point(tx, ty + (bh - t.Height) / 2));
                _textRect = new Rect(tx, ty, t.Width, bh);
            }
        }
    }
}
