// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace Nota.UI;

/// <summary>A pan knob for outside a device card: −1 is left, 0 the centre, 1 right.</summary>
public sealed class PanKnob : ValueControl
{
    private static readonly IBrush Face = NotaPalette.BgSunken;
    private static readonly IPen Ring = new Pen(NotaPalette.BorderStrong, 1.5);
    private static readonly IPen Ind = new Pen(NotaPalette.TextSecondary, 2) { LineCap = PenLineCap.Round };
    private double _startY, _startPan;

    /// <summary>A pan knob at the centre.</summary>
    public PanKnob() : this(0) { }

    internal PanKnob(double pan) { (_min, _max, Default) = (-1, 1, 0); Value = pan; Width = 26; Height = 26; }

    internal double Pan => _value;

    internal event Action<double>? PanChanged { add => ValueChanged += value; remove => ValueChanged -= value; }

    /// <summary>The knob as a typeable value; <paramref name="fmt"/> is its read-out at a pan
    /// (−1..1). Double-click centres it.</summary>
    internal ValueField EntryField(string name, Func<double, string> fmt)
        => new(name, () => (_value + 1) / 2, n => fmt(n * 2 - 1), n => Set(n * 2 - 1),
            Begin, End, 0.5);

    /// <summary>Sets the pan without raising PanChanged (external sync).</summary>
    internal void SetPanExternal(double p) => Value = p;

    private protected override void SetByHand(double value) => Set(value);

    private void Set(double p)
    {
        p = Math.Clamp(p, -1, 1);
        if (Math.Abs(p - _value) >= 1e-9) Move(p);
    }

    /// <inheritdoc/>
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        if (ResetBy(e) || !_grab.Take(e, () => Set(_startPan))) return;
        _startY = e.GetPosition(this).Y; _startPan = _value;
        Begin();
    }
    /// <inheritdoc/>
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        if (!_grab.Held) return;
        Set(_startPan + (_startY - e.GetPosition(this).Y) / 60.0);   // drag up → pan right
    }

    /// <inheritdoc/>
    public override void Render(DrawingContext ctx)
    {
        ControlMark.Draw(ctx, this);   // automated / overridden (specs/138)
        double cx = Bounds.Width / 2, cy = Bounds.Height / 2, r = 11;
        ctx.DrawEllipse(Face, Ring, new Point(cx, cy), r, r);
        double ang = _value * 140 * Math.PI / 180.0;   // ±140° sweep
        var tip = new Point(cx + Math.Sin(ang) * (r - 2), cy - Math.Cos(ang) * (r - 2));
        ctx.DrawLine(_dim ? new Pen(NotaPalette.TextDisabled, Ind.Thickness) : Ind, new Point(cx, cy), tip);
    }
}
