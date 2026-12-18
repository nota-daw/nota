// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Nota.Application.Localization;

namespace Nota.App;

internal sealed class FusionPadControl : Control
{
    private readonly Point[] _trail = new Point[12];
    private int _next, _count;
    private Point _value, _lastPointer;
    private bool _hover, _initialized;
    public bool Dragging { get; private set; }
    public event Action? Begin, End, Reset;
    public event Action<double, double>? Changed;

    private Rect Plot => new(18, 19, Math.Max(1, Bounds.Width - 36), Math.Max(1, Bounds.Height - 38));

    public void Set(double direction, double morph)
    {
        var next = new Point(direction, morph);
        if (_initialized && _value == next) return;
        if (_initialized)
        {
            _trail[_next] = _value;
            _next = (_next + 1) % _trail.Length;
            _count = Math.Min(_count + 1, _trail.Length);
        }
        _initialized = true;
        _value = next;
        InvalidateVisual();
    }

    private Point Screen(Point value) => new(Plot.X + value.X * Plot.Width, Plot.Bottom - value.Y * Plot.Height);

    public override void Render(DrawingContext dc)
    {
        var bounds = new Rect(Bounds.Size);
        NotaGraph.Window(dc, bounds);
        var plot = Plot;
        dc.DrawRectangle(null, NotaGraph.FramePen, plot);
        dc.DrawLine(NotaGraph.FramePen, Screen(new Point(0.5, 0)), Screen(new Point(0.5, 1)));
        dc.DrawLine(NotaGraph.FramePen, Screen(new Point(0, 0.5)), Screen(new Point(1, 0.5)));
        NotaGraph.Axis(dc, bounds, NotaGraph.Corner.TopLeft, "B");
        NotaGraph.Axis(dc, bounds, NotaGraph.Corner.TopRight, "A");
        NotaGraph.Axis(dc, bounds, NotaGraph.Corner.BottomLeft, "A");
        NotaGraph.Axis(dc, bounds, NotaGraph.Corner.BottomRight, "B");
        for (int i = 0; i < _count; i++)
        {
            int index = (_next - _count + i + _trail.Length) % _trail.Length;
            dc.DrawEllipse(NotaPalette.TextDisabled, null, Screen(_trail[index]), 1.5, 1.5);
        }
        NotaGraph.Node(dc, Screen(_value), true);
        if (!_hover && !Dragging) return;
        var readout = NotaGraph.AxisText(Loc.F("device.fusion.pad_values", Math.Round(_value.Y * 100), Math.Round(_value.X * 100)));
        NotaGraph.PlateText(dc, readout, new Point((Bounds.Width - readout.Width) / 2, 4));
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || e.KeyModifiers.HasFlag(KeyModifiers.Alt)) return;
        e.Handled = true;
        if (e.ClickCount == 2) { Reset?.Invoke(); return; }
        _lastPointer = e.GetPosition(this);
        Dragging = true;
        Begin?.Invoke();
        e.Pointer.Capture(this);
        if (e.KeyModifiers.HasFlag(KeyModifiers.Shift)) return;
        var plot = Plot;
        double x = (_lastPointer.X - plot.X) / plot.Width;
        double y = (plot.Bottom - _lastPointer.Y) / plot.Height;
        Move(new Point(x, y));
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        if (!Dragging) return;
        Point current = e.GetPosition(this);
        Vector delta = current - _lastPointer;
        _lastPointer = current;
        double scale = e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? 0.1 : 1;
        Move(new Point(_value.X + scale * delta.X / Plot.Width, _value.Y - scale * delta.Y / Plot.Height));
    }

    private void Move(Point next)
    {
        Set(Math.Clamp(next.X, 0, 1), Math.Clamp(next.Y, 0, 1));
        Changed?.Invoke(_value.X, _value.Y);
    }

    protected override void OnPointerEntered(PointerEventArgs e) { _hover = true; InvalidateVisual(); }
    protected override void OnPointerExited(PointerEventArgs e) { _hover = false; InvalidateVisual(); }
    protected override void OnPointerReleased(PointerReleasedEventArgs e) => e.Pointer.Capture(null);

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        if (!Dragging) return;
        Dragging = false;
        End?.Invoke();
        InvalidateVisual();
    }
}
