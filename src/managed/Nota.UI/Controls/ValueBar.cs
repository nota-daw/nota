// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// A draggable value box: a rounded field showing the
// value text centered over a horizontal fill that tracks the normalized value. Drag
// vertically to change (up = increase); double-click resets to the default, ⌥-click types a value. Fires
// GestureBegin/End so callers can bracket an automation write, like the gauge Knob.

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace Nota.UI;

/// <summary>A box with the value written over its fill. Drag it up or down.</summary>
public sealed class ValueBar : RangedValueControl
{
    private static readonly IBrush Bg = NotaPalette.BgSunken;
    private static readonly IBrush Border = NotaPalette.Rule;
    private static readonly IBrush FillAccent = NotaPalette.Wash(NotaPalette.Accent, 0x8C); // the guide keeps one orange for values
    private static readonly IBrush FillBrass = NotaPalette.Wash(NotaPalette.VizInk, 0x40); // at rest: neutral
    private static readonly IBrush FillLive = NotaPalette.Wash(NotaPalette.Accent, 0x8C);  // live
    private static readonly IBrush TextBrush = NotaPalette.TextPrimary;
    private static Typeface NumFace => NotaFonts.Measure;   // values role (spec 091): read live

    private double _lastY;

    /// <summary>A modulation amount: a hatched orange fill (the modulation mark, DESIGN.md
    /// § Modulation) instead of the neutral default, so it reads apart from a live bar.</summary>
    public bool Modulation { get => _modulation; set { _modulation = value; InvalidateVisual(); } }
    private bool _modulation;

    private const double PerPixel = 0.006;   // of the range

    /// <summary>A value box from 0 to 1, at 0.</summary>
    public ValueBar()
    {
        Height = 18;
        MinWidth = 46;
        Cursor = new Cursor(StandardCursorType.SizeNorthSouth);
    }

    internal ValueBar(double value, Func<double, string> fmt) : this() => (Value, Format, Label) = (value, fmt, UiText.Get("control.value_entry.value"));

    /// <inheritdoc/>
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;   // right-click bubbles to the menu
        if ((e.ClickCount == 2 || (e.KeyModifiers & KeyModifiers.Alt) != 0) && !double.IsNaN(Default)) { InOne(() => SetByHand(Default)); e.Handled = true; return; }
        double start = _value;
        if (!_grab.Take(e, () => SetByHand(start))) return;
        _lastY = e.GetPosition(this).Y;
        Begin();
    }

    /// <inheritdoc/>
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        if (!_grab.Held) return;
        double y = e.GetPosition(this).Y;
        double dv = (_lastY - y) * PerPixel;   // drag up → increase
        _lastY = y;
        if (dv != 0) Apply(PlaceOf(_value) + dv);
    }

    private protected override void SetByHand(double value) => Apply(PlaceOf(value));

    private void Apply(double place)
    {
        place = Math.Clamp(place, 0, 1);
        if (Math.Abs(place - PlaceOf(_value)) >= 1e-5) Move(ValueAt(place));
    }

    /// <inheritdoc/>
    public override void Render(DrawingContext ctx)
    {
        double w = Bounds.Width, h = Bounds.Height;
        if (w <= 0 || h <= 0) return;
        var rrect = new RoundedRect(new Rect(0, 0, w, h), NotaRadius.FieldValue);
        ctx.DrawRectangle(Bg, new Pen(Border, 1), rrect);
        double fw = PlaceOf(_value) * w;
        if (fw > 1)
        {
            using (ctx.PushClip(new RoundedRect(new Rect(0, 0, fw, h), NotaRadius.FieldValue)))
            {
                if (_dim) ctx.FillRectangle(NotaPalette.Well, new Rect(0, 0, fw, h));
                else if (_modulation) for (double x = 0; x < fw; x += 4) ctx.FillRectangle(FillAccent, new Rect(x, 0, Math.Min(2, fw - x), h));
                else ctx.DrawRectangle(_grab.Held || _hover ? FillLive : FillBrass, null, new Rect(0, 0, w, h), NotaRadius.FieldValue, NotaRadius.FieldValue);
            }
        }
        var text = new NotaFormattedText(TextOf(_value), System.Globalization.CultureInfo.InvariantCulture,
            FlowDirection.LeftToRight, NumFace, 9.5, _dim ? NotaPalette.TextDisabled : TextBrush, this);
        ctx.DrawText(text, new Point((w - text.Width) / 2, (h - text.Height) / 2));
    }
}
