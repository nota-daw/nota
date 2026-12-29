// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// A performance wheel — the pitch-bend / modulation pair every hardware synth puts left of
// the keys, drawn flat to the almanac: a sunken pill, a hairline border, tick marks and a
// neutral bar at the value (accent while dragged). Nota Operator's card keeps both on screen on every tab.
//
// Interaction matches the knob contract: vertical drag (up increases) over the wheel's own
// height, Shift/Ctrl/⌘ for fine, a click never jumps the value, double-click restores the
// default, and a spring wheel (pitch bend) returns to its default when released.

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace Nota.UI;

/// <summary>A pitch or modulation wheel.</summary>
public sealed class PerformWheel : RangedValueControl
{
    private const double Travel = 140;   // px of drag for the full range — the knob's feel

    private static readonly IBrush Well = NotaPalette.BgSunken;
    private static readonly IBrush Face = NotaPalette.SurfaceRaised;
    private static readonly IBrush Edge = NotaPalette.BorderDefault;
    private static readonly IBrush Tick = NotaPalette.BorderStrong;
    private static readonly IBrush Bar = NotaPalette.VizInk;
    private static readonly IBrush BarOff = NotaPalette.TextTertiary;

    private double _startY, _startV;

    /// <summary>A pitch wheel: let go, it returns to its default.</summary>
    public bool Springs { get; set; }

    /// <summary>A wheel from 0 to 1, at 0.</summary>
    public PerformWheel()
    {
        Default = 0;
        Width = 16;
        Cursor = new Cursor(StandardCursorType.SizeNorthSouth);
        Focusable = false;
    }

    private double Rest => double.IsNaN(Default) ? _min : Default;

    private protected override void LetGone()
    {
        InvalidateVisual();
        if (Springs) SetByHand(Rest);
        End();
    }

    /// <summary>The value's place, 0 to 1, to follow a write from elsewhere.</summary>
    internal double Norm { get => PlaceOf(_value); set { double v = Math.Clamp(value, 0, 1); if (Math.Abs(v - PlaceOf(_value)) >= 1e-6) Value = ValueAt(v); } }

    /// <inheritdoc/>
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        var pt = e.GetCurrentPoint(this);
        if (!pt.Properties.IsLeftButtonPressed) return;   // right-click bubbles to the CV / learn menu
        if ((e.ClickCount == 2 || (e.KeyModifiers & KeyModifiers.Alt) != 0)) { InOne(() => SetByHand(Rest)); e.Handled = true; return; }
        if (!_grab.Take(e, () => Write(_startV))) return;
        _startY = pt.Position.Y; _startV = PlaceOf(_value);
        Begin();
    }

    /// <inheritdoc/>
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        if (!_grab.Held) return;
        double fine = e.KeyModifiers.HasFlag(KeyModifiers.Shift) || e.KeyModifiers.HasFlag(KeyModifiers.Control)
                   || e.KeyModifiers.HasFlag(KeyModifiers.Meta) ? 0.25 : 1.0;
        Write(_startV + (_startY - e.GetPosition(this).Y) / Travel * fine);
    }

    /// <summary>End a drag from outside: spring back, end the gesture and drop the accent. The pointer
    /// does nothing more until it is pressed again.</summary>
    internal void LetGo() => _grab.LetGo();

    /// <summary>The wheel as a typeable value (a held wheel — not a spring one, which would not stay put).</summary>
    internal ValueField EntryField(string name, Func<double, string> fmt)
        => new(name, () => PlaceOf(_value), fmt, Write, Begin, End, Default);

    private protected override void SetByHand(double value) => Write(PlaceOf(value));

    private void Write(double place)
    {
        place = Math.Clamp(place, 0, 1);
        if (Math.Abs(place - PlaceOf(_value)) >= 1e-6) Move(ValueAt(place));
    }

    /// <inheritdoc/>
    public override void Render(DrawingContext ctx)
    {
        double w = Bounds.Width, h = Bounds.Height;
        if (w <= 2 || h <= 6) return;
        double r = w / 2;
        var body = new Rect(0.5, 0.5, w - 1, h - 1);
        ctx.DrawRectangle(Well, new Pen(Edge, 1), body, r, r);

        // A short raised face — the part the thumb touches — that rides with the value, the
        // way a real wheel's grip turns under the thumb. Its centre travels the well's free
        // height, so at the ends it stops flush with the rim instead of wrapping.
        double faceH = Math.Max(10, h * 0.34);
        double top = 1.5, travel = Math.Max(0, h - 3 - faceH);
        double faceY = top + (1 - PlaceOf(_value)) * travel;
        ctx.DrawRectangle(Face, null, new Rect(1.5, faceY, w - 3, faceH), r - 1, r - 1);

        // Grip ticks over the face, evenly spaced — they move with it.
        for (int i = 1; i <= 3; i++)
        {
            if (i == 2) continue;   // the middle one is the value bar
            double ty = faceY + faceH * i / 4.0;
            ctx.DrawLine(new Pen(Tick, 1), new Point(3, ty), new Point(w - 3, ty));
        }

        // The value bar, on the face's centreline. Pitch rests in the middle of the well.
        double y = faceY + faceH / 2;
        bool live = !_dim && Math.Abs(PlaceOf(_value) - PlaceOf(Rest)) > 1e-3;
        ctx.DrawRectangle(_grab.Held ? NotaPalette.Accent : live ? Bar : BarOff, null, new Rect(1.5, y - 1, w - 3, 2), NotaSkin.MapRadius(1), NotaSkin.MapRadius(1));
    }
}
