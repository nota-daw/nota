// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace Nota.UI;

/// <summary>A tall fader with a cap, for a mixer strip.</summary>
public sealed class VFader : Fader
{
    private const double CapH = 14;
    private static readonly IBrush Track = NotaPalette.BgSunken;
    private static readonly IBrush Cap = NotaPalette.SurfaceHover;
    private static readonly IPen CapBorder = new Pen(NotaPalette.TextDisabled, 1);
    private readonly IBrush _capLine;

    /// <summary>A fader from 0 to 1, at 0.</summary>
    public VFader() : this(0, NotaPalette.TextSecondary) => (Volume, Maximum) = (false, 1);

    /// <summary>A volume fader, its cap marked in the track's colour.</summary>
    internal VFader(double value, IBrush capLine) { (Volume, _max) = (true, FaderScale.Max); Value = value; _capLine = capLine; Width = 30; }

    /// <summary>Sets the value without raising ValueChanged (external sync, e.g. dB field).</summary>
    internal void SetValueExternal(double v) => Value = v;

    /// <summary>The fader as a typeable value; <paramref name="fmt"/> is its read-out at a value
    /// (0..1.5), <paramref name="def"/> the value a double-click restores.</summary>
    internal ValueField EntryField(string name, Func<double, string> fmt, double? def)
        => new(name, () => PlaceOf(_value), n => fmt(ValueAt(n)), n => Set(ValueAt(n)),
            Begin, End, def is { } d ? PlaceOf(d) : null);

    private protected override void SetByHand(double value) => Set(value);

    private void Set(double v)
    {
        v = Math.Clamp(v, _min, _max);
        if (v != _value) Move(v);
    }

    // Relative, like every value control (DESIGN.md § Interaction contract): a click never
    // jumps the value — so the first click of a double-click (reset) moves nothing.
    private double _startY, _startV;
    /// <inheritdoc/>
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        if (ResetBy(e) || !_grab.Take(e, () => Set(_startV))) return;
        _startY = e.GetPosition(this).Y; _startV = _value;
        Begin();
    }
    /// <inheritdoc/>
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        if (!_grab.Held) return;
        double h = Bounds.Height - CapH; if (h <= 0) return;
        bool fine = ValueDrag.IsFine(e.KeyModifiers);
        Set(ValueAt(PlaceOf(_startV) + (_startY - e.GetPosition(this).Y) / h / (fine ? 10 : 1)));
    }

    /// <summary>Where the middle of the cap stands at a gain, on a volume fader <paramref name="height"/> high.</summary>
    internal static double CapMiddle(double gain, double height) => CapAt(FaderScale.Frac(gain), height);

    private static double CapAt(double place, double height) => (height - CapH) * (1 - place) + CapH / 2;

    /// <inheritdoc/>
    public override void Render(DrawingContext ctx)
    {
        ControlMark.Draw(ctx, this);   // automated / overridden (specs/138)
        double w = Bounds.Width, h = Bounds.Height, cx = w / 2;
        ctx.DrawRectangle(Track, null, new Rect(cx - 2, 0, 4, h), NotaRadius.FineValue, NotaRadius.FineValue);
        double capY = CapAt(PlaceOf(_value), h) - CapH / 2;
        var cap = new Rect(cx - 13, capY, 26, CapH);
        ctx.DrawRectangle(_dim ? NotaPalette.SurfaceCard : Cap, CapBorder, cap, NotaRadius.ValueBarValue, NotaRadius.ValueBarValue);
        ctx.FillRectangle(_dim ? NotaPalette.TextDisabled : _capLine, new Rect(cx - 9, capY + 5, 18, 2));
    }
}
