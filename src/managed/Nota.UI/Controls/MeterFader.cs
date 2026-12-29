// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The compact Mixer strip's level control (specs/070, #386): a wide stereo meter that is also
// the volume fader. Two 18 px channels — wider than the 11 px meter rule, an accepted
// exception (DESIGN.md) because the wide meter is what makes a 72 px strip readable — with a
// small triangle on the right edge at the volume's dB *on the meter's own scale*, so 0 dB on
// the handle lines up with 0 dB on the meter, and a hairline across the channels at that
// height. The whole control is the drag target (relative, like VFader: a click never jumps the
// value); a click without a drag clears the peak hold, as on MeterBar. Value is VFader's
// 0..1.5 linear, so the strip wires it exactly like the regular fader.

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace Nota.UI;

/// <summary>A wide level meter that is also the volume fader, for a narrow mixer strip. The value is a gain from
/// 0 to 1.5, and its mark stands at its decibels on the meter's own scale. A click clears the peak marks.</summary>
public sealed class MeterFader : ValueControl
{
    /// <summary>The left peak.</summary>
    public static readonly DirectProperty<MeterFader, double> LeftProperty = AvaloniaProperty.RegisterDirect<MeterFader, double>(
        nameof(Left), m => m.Left, (m, v) => m.Left = v);

    /// <summary>The right peak.</summary>
    public static readonly DirectProperty<MeterFader, double> RightProperty = AvaloniaProperty.RegisterDirect<MeterFader, double>(
        nameof(Right), m => m.Right, (m, v) => m.Right = v);

    internal const double Max = 1.5;
    private const double ScaleW = 14, ChannelW = 18, ChannelGap = 3, GutterW = 11, HandleW = 9, HandleH = 10;
    /// <summary>The control's natural width: scale · two channels · handle gutter.</summary>
    internal const double NaturalWidth = ScaleW + 1 + ChannelW * 2 + ChannelGap + GutterW;
    private static readonly double[] Marks = { 6, 0, -12, -48 };
    private static readonly string[] MarkText = { "+6", "0", "−12", "−48" };

    private double _left, _right;   // the reading, 1 at 0 dBFS
    private double _levelL, _levelR, _holdL, _holdR;
    private bool _moved;
    private double _startY, _startDb;

    /// <summary>A fader at silence.</summary>
    public MeterFader() : this(0) { }

    internal MeterFader(double value)
    {
        _max = Max;
        Value = value;
        Width = NaturalWidth;
        MinHeight = 40;
        Cursor = new Cursor(StandardCursorType.SizeNorthSouth);
        ToolTip.SetTip(this, UiText.Get("control.meter_fader.drag_to_set_the_volume"));
    }

    /// <summary>Sets the value without raising ValueChanged (external sync, the dB field).</summary>
    internal void SetValueExternal(double v) => Value = v;

    /// <summary>The fader as a typeable value, as <see cref="VFader.EntryField"/>.</summary>
    internal ValueField EntryField(string name, Func<double, string> fmt, double? def)
        => new(name, () => _value / Max, n => fmt(n * Max), n => Set(n * Max),
            Begin, End, def is { } d ? Math.Clamp(d, 0, Max) / Max : null);

    /// <summary>The left peak as a gain, 1 at 0 dBFS.</summary>
    public double Left { get => _left; set => Push((float)value, (float)_right); }

    /// <summary>The right peak as a gain, 1 at 0 dBFS.</summary>
    public double Right { get => _right; set => Push((float)_left, (float)value); }

    /// <summary>Show a new reading, both peaks as gains, 1 at 0 dBFS; repaints only when something moved (#55).</summary>
    public void Push(float peakL, float peakR)
    {
        SetAndRaise(LeftProperty, ref _left, peakL);
        SetAndRaise(RightProperty, ref _right, peakR);
        double l = MeterScale.Norm(peakL), r = MeterScale.Norm(peakR);
        double hl = Math.Max(_holdL, l), hr = Math.Max(_holdR, r);
        if (l == _levelL && r == _levelR && hl == _holdL && hr == _holdR) return;
        _levelL = l; _levelR = r; _holdL = hl; _holdR = hr;
        InvalidateVisual();
    }

    /// <summary>Clears the meter and its peak marks.</summary>
    public void Reset()
    {
        SetAndRaise(LeftProperty, ref _left, 0);
        SetAndRaise(RightProperty, ref _right, 0);
        _levelL = _levelR = _holdL = _holdR = 0;
        InvalidateVisual();
    }

    private protected override void SetByHand(double value) => Set(value);

    private protected override void LetGone()
    {
        InvalidateVisual();
        if (_moved) End();   // a click that moved nothing began nothing
    }

    private void Set(double v)
    {
        v = Math.Clamp(v, 0, Max);
        if (Math.Abs(v - _value) < 1e-9) return;
        Move(v);
    }

    // The volume in dB on the meter's scale (−60…+6); silence sits at the floor.
    private static double ToDb(double v) => v <= 1e-4 ? MeterScale.FloorDb : Math.Max(MeterScale.FloorDb, AudioMath.LinToDb(v));
    private static double FromDb(double db) => db <= MeterScale.FloorDb + 1e-6 ? 0 : Math.Min(Max, AudioMath.DbToLin(db));

    /// <inheritdoc/>
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        double start = _value;
        if (ResetBy(e) || !_grab.Take(e, () => Set(start))) return;   // right-click bubbles to MIDI Learn
        _moved = false;
        _startY = e.GetPosition(this).Y; _startDb = ToDb(_value);
    }

    /// <inheritdoc/>
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        if (!_grab.Held) return;
        double h = Bounds.Height; if (h <= 0) return;
        double dy = _startY - e.GetPosition(this).Y;
        if (!_moved)
        {
            if (Math.Abs(dy) < 2) return;   // below this it is still a click
            _moved = true; Begin();
        }
        bool fine = ValueDrag.IsFine(e.KeyModifiers);
        double span = MeterScale.CeilDb - MeterScale.FloorDb;
        Set(FromDb(Math.Clamp(_startDb + dy / h * span / (fine ? 10 : 1), MeterScale.FloorDb, MeterScale.CeilDb)));
    }

    /// <inheritdoc/>
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        if (_grab.Held && !_moved) { _holdL = _levelL; _holdR = _levelR; }   // a click clears the peak hold
        _grab.LetGo();
    }

    /// <inheritdoc/>
    public override void Render(DrawingContext ctx)
    {
        ControlMark.Draw(ctx, this);   // automated / overridden (specs/138)
        double w = Bounds.Width, h = Bounds.Height;
        if (w <= 0 || h <= 0) return;
        // Centre the natural layout if the host is wider.
        double x = Math.Max(0, (w - NaturalWidth) / 2);

        for (int i = 0; i < Marks.Length; i++)
        {
            var t = new NotaFormattedText(MarkText[i], System.Globalization.CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
                NotaFonts.Measure, 7, NotaPalette.TextDisabled);
            double y = (1 - MeterScale.NormDb(Marks[i])) * h - t.Height / 2;
            ctx.DrawText(t, new Point(x + ScaleW - 1 - t.Width, Math.Clamp(y, 0, h - t.Height)));
        }

        double cx = x + ScaleW + 1;
        MeterScale.DrawChannel(ctx, new Rect(cx, 0, ChannelW, h), _levelL, _holdL, false);
        MeterScale.DrawChannel(ctx, new Rect(cx + ChannelW + ChannelGap, 0, ChannelW, h), _levelR, _holdR, false);

        // The volume: a hairline across the channels and the triangle in the gutter — neutral
        // at rest, the accent only while hovered or dragged.
        bool live = _grab.Held || _hover;
        var ink = live ? NotaPalette.Accent : NotaPalette.VizInk;
        double hy = Math.Round((1 - MeterScale.NormDb(ToDb(_value))) * h);
        double chW = ChannelW * 2 + ChannelGap;
        ctx.FillRectangle(NotaPalette.Wash(ink, 0x8C), new Rect(cx, Math.Clamp(hy, 0, h - 1), chW, 1));
        double gx = cx + chW + 2;
        double ty = Math.Clamp(hy, HandleH / 2, h - HandleH / 2);
        var tri = new StreamGeometry();
        using (var g = tri.Open())
        {
            g.BeginFigure(new Point(gx, ty), true);
            g.LineTo(new Point(gx + HandleW, ty - HandleH / 2));
            g.LineTo(new Point(gx + HandleW, ty + HandleH / 2));
            g.EndFigure(true);
        }
        ctx.DrawGeometry(ink, null, tri);
    }
}
