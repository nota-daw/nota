// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Nota.Application.Localization;

namespace Nota.App;

internal readonly record struct FusionZoneBand(bool Active, bool Muted, double First, double Last);

internal sealed class FusionWaveControl : Control, IValueHandles
{
    private readonly float[] _wave = new float[256];
    private int _length, _slices, _handle = -1;
    private double _start, _end = 1, _playing = -1;
    private FusionZoneBand[] _zones = [];
    private string _name = "";

    public event Action<int>? GestureBegin, GestureEnd;
    public event Action<int, double>? TrimChanged;

    private Rect Plot => new(8, 24, Math.Max(1, Bounds.Width - 16), Math.Max(1, Bounds.Height - 33));
    private double X(double norm) => Plot.X + norm * Plot.Width;

    public void Update(EffectCardEditing edit, double min, double max, float playing, int slices, FusionZoneBand[] zones)
    {
        _name = edit.ReadText(0);
        _length = edit.ReadLayerWave(0, _wave, _wave.Length);
        if (_handle < 0) { _start = min; _end = max; }
        _playing = playing;
        _slices = slices;
        _zones = zones;
        InvalidateVisual();
    }

    public override void Render(DrawingContext dc)
    {
        var bounds = new Rect(Bounds.Size);
        NotaGraph.Window(dc, bounds, () =>
        {
            NotaGraph.Title(dc, bounds, _name.Length > 0 ? _name : Loc.T("device.fusion.no_file"));
            if (_length <= 0) return;
            DrawSlice(dc);
            DrawWave(dc);
            DrawRanges(dc);
        });
    }

    private void DrawWave(DrawingContext dc)
    {
        var plot = Plot;
        double middle = plot.Center.Y;
        dc.DrawLine(NotaGraph.GridPen, new Point(plot.X, middle), new Point(plot.Right, middle));
        for (int i = 0; i < _length; i++)
        {
            double x = X((double)i / Math.Max(1, _length - 1));
            double amplitude = Math.Clamp(_wave[i], 0, 1) * plot.Height * 0.41;
            dc.DrawLine(NotaGraph.PrimaryPen, new Point(x, middle - amplitude), new Point(x, middle + amplitude));
        }
        int stride = Math.Max(1, (_slices + 79) / 80);
        for (int i = 0; i < _slices; i += stride)
        {
            double x = X(i / (double)_slices);
            dc.DrawLine(NotaGraph.FramePen, new Point(x, plot.Bottom - 6), new Point(x, plot.Bottom));
        }
    }

    private void DrawRanges(DrawingContext dc)
    {
        Rect plot = Plot;
        dc.DrawRectangle(NotaPalette.Wash(NotaPalette.SurfaceAbyss, 0xA0), null, new Rect(plot.X, plot.Y, X(_start) - plot.X, plot.Height));
        dc.DrawRectangle(NotaPalette.Wash(NotaPalette.SurfaceAbyss, 0xA0), null, new Rect(X(_end), plot.Y, plot.Right - X(_end), plot.Height));
        for (int i = 0; i < _zones.Length; i++)
        {
            var zone = _zones[i];
            if (!zone.Active) continue;
            double left = X(Math.Min(zone.First, zone.Last));
            double right = X(Math.Max(zone.First, zone.Last));
            var pen = NotaGraph.SecondaryPen(zone.Muted ? NotaPalette.TextDisabled : NotaGraph.Chroma(i));
            double y = plot.Y + 3 + i * 4;
            dc.DrawLine(pen, new Point(left, y), new Point(right, y));
        }
        for (int i = 0; i < 2; i++)
            NotaGraph.Node(dc, new Point(X(i == 0 ? _start : _end), plot.Center.Y), i == _handle);
    }

    private void DrawSlice(DrawingContext dc)
    {
        if (_playing < 0 || _slices <= 0) return;
        Rect plot = Plot;
        double x = X(_playing);
        double width = plot.Width / _slices;
        dc.DrawRectangle(NotaPalette.AccentSoft, null, new Rect(x, plot.Y, Math.Min(width, plot.Right - x), plot.Height));
        dc.DrawLine(new Pen(NotaPalette.Accent, 1), new Point(x, plot.Y), new Point(x, plot.Bottom));
    }

    public int HandleAt(Point p)
    {
        if (_length <= 0 || p.Y < Plot.Top || p.Y > Plot.Bottom) return -1;
        double first = Math.Abs(p.X - X(_start));
        double last = Math.Abs(p.X - X(_end));
        if (Math.Min(first, last) > 10) return -1;
        return first <= last ? 0 : 1;
    }

    public Rect HandleRect(int handle) => new(X(handle == 0 ? _start : _end) - 5, Plot.Center.Y - 5, 10, 10);

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || e.KeyModifiers.HasFlag(KeyModifiers.Alt)) return;
        _handle = HandleAt(e.GetPosition(this));
        if (_handle < 0) return;
        GestureBegin?.Invoke(_handle);
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        if (_handle < 0) return;
        double value = Math.Clamp((e.GetPosition(this).X - Plot.X) / Plot.Width, 0, 1);
        if (_handle == 0) { _start = Math.Min(value, _end); value = _start; }
        else { _end = Math.Max(value, _start); value = _end; }
        TrimChanged?.Invoke(_handle, value);
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e) => e.Pointer.Capture(null);

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        if (_handle < 0) return;
        int handle = _handle;
        _handle = -1;
        GestureEnd?.Invoke(handle);
        InvalidateVisual();
    }
}

internal sealed class FusionContourControl : Control
{
    private readonly float[] _contour = new float[64];
    private int _length;
    private float _activity;

    public void Update(EffectCardEditing edit, float activity)
    {
        _length = edit.ReadLayerWave(1, _contour, _contour.Length);
        _activity = activity;
        InvalidateVisual();
    }

    public override void Render(DrawingContext dc)
    {
        var bounds = new Rect(Bounds.Size);
        NotaGraph.Window(dc, bounds);
        var plot = new Rect(8, 24, Math.Max(1, Bounds.Width - 16), Math.Max(1, Bounds.Height - 32));
        NotaGraph.Title(dc, bounds, Loc.T("device.fusion.formant"));
        var reading = NotaGraph.AxisText(Loc.F("device.fusion.transient_reading", Math.Round(_activity * 100)));
        dc.DrawText(reading, new Point(Math.Max(8, Bounds.Width - reading.Width - 8), 6));
        for (int i = 1; i < _length; i++)
        {
            Point At(int index) => new(plot.X + plot.Width * index / (_length - 1),
                plot.Bottom - Math.Clamp(_contour[index], 0, 1) * plot.Height);
            dc.DrawLine(NotaGraph.PrimaryPen, At(i - 1), At(i));
        }
    }
}
