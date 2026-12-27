// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace Nota.App;

/// <summary>Thin vertical volume fader (a gain, placed by <see cref="FaderScale"/>) with drag + automation-write gestures.
/// Extracted from MixerView (R2-3); self-contained.</summary>
internal sealed class VFader : Control
{
    private const double CapH = 14, Max = FaderScale.Max;
    private static readonly IBrush Track = NotaPalette.BgSunken;
    private static readonly IBrush Cap = NotaPalette.SurfaceHover;
    private static readonly IPen CapBorder = new Pen(NotaPalette.TextDisabled, 1);
    private readonly IBrush _capLine;
    private double _value;
    private readonly ValueGrab _grab;
    public event Action<double>? ValueChanged;
    public bool Dragging => _grab.Held;
    public double Value => _value;
    public event Action? GestureBegin;   // M9-C automation write
    public event Action? GestureEnd;

    public VFader(double value, IBrush capLine) { _grab = new ValueGrab(this, () => { InvalidateVisual(); GestureEnd?.Invoke(); }); _value = Math.Clamp(value, 0, Max); _capLine = capLine; Width = 30; }

    /// <summary>Sets the value without raising ValueChanged (external sync, e.g. dB field).</summary>
    public void SetValueExternal(double v) { _value = Math.Clamp(v, 0, Max); InvalidateVisual(); }

    /// <summary>The fader as a typeable value; <paramref name="fmt"/> is its read-out at a value
    /// (0..1.5), <paramref name="def"/> the value a double-click restores.</summary>
    internal ValueField EntryField(string name, Func<double, string> fmt, double? def)
        => new(name, () => FaderScale.Frac(_value), n => fmt(FaderScale.Gain(n)), n => Set(FaderScale.Gain(n)),
            () => GestureBegin?.Invoke(), () => GestureEnd?.Invoke(), def is { } d ? FaderScale.Frac(d) : null);

    private void Set(double v)
    {
        v = Math.Clamp(v, 0, Max);
        if (v == _value) return;
        _value = v; InvalidateVisual(); ValueChanged?.Invoke(v);
    }

    // Relative, like every value control (DESIGN.md § Interaction contract): a click never
    // jumps the value — so the first click of a double-click (reset) moves nothing.
    private double _startY, _startV;
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        if (!_grab.Take(e, () => Set(_startV))) return;
        _startY = e.GetPosition(this).Y; _startV = _value;
        GestureBegin?.Invoke();
    }
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        if (!_grab.Held) return;
        double h = Bounds.Height - CapH; if (h <= 0) return;
        bool fine = (e.KeyModifiers & (KeyModifiers.Shift | KeyModifiers.Control | KeyModifiers.Meta)) != 0;
        Set(FaderScale.Gain(FaderScale.Frac(_startV) + (_startY - e.GetPosition(this).Y) / h / (fine ? 10 : 1)));
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e) => _grab.LetGo();

    /// <summary>Where the middle of the cap stands at a gain, on a fader <paramref name="height"/> high.</summary>
    internal static double CapMiddle(double gain, double height) => (height - CapH) * (1 - FaderScale.Frac(gain)) + CapH / 2;

    /// <summary>The unavailable look (<see cref="Inactive"/>).</summary>
    public bool IsDim { get => _dim; set { if (_dim == value) return; _dim = value; InvalidateVisual(); } }
    private bool _dim;

    public override void Render(DrawingContext ctx)
    {
        AutomationMarker.Draw(ctx, this);   // automated / overridden (specs/138)
        double w = Bounds.Width, h = Bounds.Height, cx = w / 2;
        ctx.DrawRectangle(Track, null, new Rect(cx - 2, 0, 4, h), NotaRadius.FineValue, NotaRadius.FineValue);
        double capY = CapMiddle(_value, h) - CapH / 2;
        var cap = new Rect(cx - 13, capY, 26, CapH);
        ctx.DrawRectangle(_dim ? NotaPalette.SurfaceCard : Cap, CapBorder, cap, NotaRadius.ValueBarValue, NotaRadius.ValueBarValue);
        ctx.FillRectangle(_dim ? NotaPalette.TextDisabled : _capLine, new Rect(cx - 9, capY + 5, 18, 2));
    }
}
