// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Nota.Application.Localization;
using Nota.Presentation.Devices;

namespace Nota.App;

internal sealed class FusionPadControl : Control, IMidiLearnRegions
{
    private const int FadeLineCount = 23;
    private readonly Point[] _trail = new Point[12];
    private int _next, _count;
    private Point _value, _lastPointer;
    private bool _hover, _initialized;
    private (MidiTarget Target, string Name)? _directionLearn, _morphLearn;
    public bool Dragging => Grab.Held;
    private ValueGrab? _grab;
    private ValueGrab Grab => _grab ??= new ValueGrab(this, () => { InvalidateVisual(); End?.Invoke(); });
    public event Action? Begin, End, Reset;
    public event Action<double, double>? Changed;

    public void SetLearnTargets((MidiTarget Target, string Name)? direction, (MidiTarget Target, string Name)? morph)
    {
        _directionLearn = direction;
        _morphLearn = morph;
    }

    // Left half targets X-fade (Direction), right half targets Morph — same convention as VoltFilter.
    public IReadOnlyList<(Rect rect, MidiTarget target, string name)> GetMidiLearnRegions()
    {
        var list = new List<(Rect, MidiTarget, string)>(2);
        var plot = Plot;
        double half = plot.Width / 2.0;
        if (_directionLearn is { } dir) list.Add((new Rect(plot.X, plot.Y, half, plot.Height), dir.Target, dir.Name));
        if (_morphLearn is { } morph) list.Add((new Rect(plot.X + half, plot.Y, half, plot.Height), morph.Target, morph.Name));
        return list;
    }

    private bool Compact => Bounds.Width < 210 || Bounds.Height < 140;

    private Rect Plot => Compact
        ? new(14, 18, Math.Max(1, Bounds.Width - 28), Math.Max(1, Bounds.Height - 32))
        : new(18, 22, Math.Max(1, Bounds.Width - 40), Math.Max(1, Bounds.Height - 40));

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
        if (bounds.Width <= 0 || bounds.Height <= 0) return;
        NotaGraph.Window(dc, bounds, () =>
        {
            var plot = Plot;
            DrawFadeLines(dc, plot);
            DrawFrame(dc, plot);
            DrawLabels(dc, bounds, plot);
            DrawCursor(dc, plot);
        });
    }

    private void DrawFadeLines(DrawingContext dc, Rect plot)
    {
        int lines = Compact ? 15 : FadeLineCount;
        double midY = plot.Center.Y;
        double maxHalf = plot.Height * 0.44;
        double minHalf = Math.Max(2.5, plot.Height * 0.035);
        var basePen = NotaGraph.GridPen;
        var nearPen = new Pen(NotaPalette.Wash(NotaPalette.Accent, 0x38), 1);
        var activePen = new Pen(NotaPalette.Wash(NotaPalette.Accent, 0x88), 1);

        for (int i = 0; i < lines; i++)
        {
            double u = lines > 1 ? i / (double)(lines - 1) : 0.5;
            double x = Math.Round(plot.X + (0.04 + 0.92 * u) * plot.Width) + 0.5;
            double taper = Math.Abs(2.0 * u - 1.0);
            double half = minHalf + (maxHalf - minHalf) * taper;
            double dist = Math.Abs(u - _value.X);
            var pen = dist < 0.055 ? activePen : dist < 0.14 ? nearPen : basePen;
            dc.DrawLine(pen, new Point(x, midY - half), new Point(x, midY + half));
        }

        var cursor = Screen(_value);
        if (_hover || Dragging)
        {
            var guide = new Pen(NotaPalette.Wash(NotaPalette.Accent, 0x40), 1);
            dc.DrawLine(guide, new Point(plot.X, Math.Round(cursor.Y) + 0.5), new Point(plot.Right, Math.Round(cursor.Y) + 0.5));
            dc.DrawLine(guide, new Point(Math.Round(cursor.X) + 0.5, plot.Y), new Point(Math.Round(cursor.X) + 0.5, plot.Bottom));
        }
    }

    private static void DrawFrame(DrawingContext dc, Rect plot)
    {
        dc.DrawRectangle(null, NotaGraph.FramePen, new RoundedRect(plot, NotaRadius.SwitchValue));
        double cx = Math.Round(plot.Center.X) + 0.5;
        double cy = Math.Round(plot.Center.Y) + 0.5;
        dc.DrawLine(NotaGraph.FramePen, new Point(cx, plot.Y), new Point(cx, plot.Y + 4));
        dc.DrawLine(NotaGraph.FramePen, new Point(cx, plot.Bottom - 4), new Point(cx, plot.Bottom));
        dc.DrawLine(NotaGraph.FramePen, new Point(plot.X, cy), new Point(plot.X + 4, cy));
        dc.DrawLine(NotaGraph.FramePen, new Point(plot.Right - 4, cy), new Point(plot.Right, cy));
    }

    private void DrawLabels(DrawingContext dc, Rect bounds, Rect plot)
    {
        var aux = Loc.T("device.fusion.aux");
        var a = Loc.T("device.fusion.a");
        double wTopLeft = (1 - _value.X) * _value.Y;
        double wTopRight = _value.X * _value.Y;
        double wBotLeft = (1 - _value.X) * (1 - _value.Y);
        double wBotRight = _value.X * (1 - _value.Y);

        IBrush CornerInk(double weight) => weight > 0.55 ? NotaPalette.TextPrimary : NotaGraph.AxisInk;
        DrawCorner(dc, new Point(plot.X + 4, plot.Y + 2), aux, CornerInk(wTopLeft), false);
        DrawCorner(dc, new Point(plot.Right - 4, plot.Y + 2), a, CornerInk(wTopRight), true);
        DrawCorner(dc, new Point(plot.X + 4, plot.Bottom - 12), a, CornerInk(wBotLeft), false);
        DrawCorner(dc, new Point(plot.Right - 4, plot.Bottom - 12), aux, CornerInk(wBotRight), true);

        var readout = NotaGraph.AxisText(
            Loc.F("device.fusion.pad_values", Math.Round(_value.Y * 100), Math.Round(_value.X * 100)),
            _hover || Dragging ? NotaPalette.TextPrimary : NotaPalette.TextSecondary);
        dc.DrawText(readout, new Point((bounds.Width - readout.Width) / 2, Compact ? 4 : 5));

        var xAxis = NotaGraph.AxisText(Loc.T("device.fusion.xfade"));
        dc.DrawText(xAxis, new Point(plot.Center.X - xAxis.Width / 2, bounds.Bottom - xAxis.Height - 3));

        if (Compact) return;
        var yAxis = NotaGraph.AxisText(Loc.T("device.fusion.morph"));
        double rx = bounds.Right - 10;
        double ry = plot.Center.Y;
        using (dc.PushTransform(Matrix.CreateTranslation(-yAxis.Width / 2, -yAxis.Height / 2)
            * Matrix.CreateRotation(-Math.PI / 2)
            * Matrix.CreateTranslation(rx, ry)))
        {
            dc.DrawText(yAxis, new Point(0, 0));
        }
    }

    private static void DrawCorner(DrawingContext dc, Point at, string text, IBrush ink, bool rightAligned)
    {
        var ft = NotaGraph.AxisText(text, ink);
        double x = rightAligned ? at.X - ft.Width : at.X;
        dc.DrawText(ft, new Point(x, at.Y));
    }

    private void DrawCursor(DrawingContext dc, Rect plot)
    {
        for (int i = 0; i < _count; i++)
        {
            int index = (_next - _count + i + _trail.Length) % _trail.Length;
            dc.DrawEllipse(NotaPalette.TextDisabled, null, Screen(_trail[index]), 1.3, 1.3);
        }

        var p = Screen(_value);
        double outer = Compact ? 7 : 9;
        double tick = Compact ? 2.5 : 3.5;
        if (_hover || Dragging)
            dc.DrawEllipse(NotaPalette.AccentSoft, null, p, outer, outer);

        var ringPen = new Pen(NotaPalette.Accent, 1.3);
        dc.DrawEllipse(null, ringPen, p, outer, outer);
        dc.DrawLine(ringPen, new Point(p.X - outer - tick, p.Y), new Point(p.X - outer + 2, p.Y));
        dc.DrawLine(ringPen, new Point(p.X + outer - 2, p.Y), new Point(p.X + outer + tick, p.Y));
        dc.DrawLine(ringPen, new Point(p.X, p.Y - outer - tick), new Point(p.X, p.Y - outer + 2));
        dc.DrawLine(ringPen, new Point(p.X, p.Y + outer - 2), new Point(p.X, p.Y + outer + tick));
        NotaGraph.Node(dc, p, true);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || e.KeyModifiers.HasFlag(KeyModifiers.Alt)) return;
        e.Handled = true;
        if (e.ClickCount == 2) { Reset?.Invoke(); return; }
        if (!Grab.Take(e, () => { })) return;   // EffectCardEditing puts the values back
        _lastPointer = e.GetPosition(this);
        InvalidateVisual();
        Begin?.Invoke();
        if (e.KeyModifiers.HasFlag(KeyModifiers.Shift)) return;
        if (CornerHit(_lastPointer) is { } corner)
        {
            Move(corner);
            return;
        }
        var plot = Plot;
        double x = (_lastPointer.X - plot.X) / plot.Width;
        double y = (plot.Bottom - _lastPointer.Y) / plot.Height;
        Move(new Point(x, y));
    }

    private static Rect CornerLabelRect(Point at, string text, bool rightAligned)
    {
        var ft = NotaGraph.AxisText(text, NotaGraph.AxisInk);
        double x = rightAligned ? at.X - ft.Width : at.X;
        return new Rect(x - 4, at.Y - 2, ft.Width + 8, ft.Height + 4);
    }

    internal Point? CornerHit(Point point)
    {
        var plot = Plot;
        var aux = Loc.T("device.fusion.aux");
        var a = Loc.T("device.fusion.a");
        if (CornerLabelRect(new Point(plot.X + 4, plot.Y + 2), aux, false).Contains(point)) return new Point(0, 1);
        if (CornerLabelRect(new Point(plot.Right - 4, plot.Y + 2), a, true).Contains(point)) return new Point(1, 1);
        if (CornerLabelRect(new Point(plot.X + 4, plot.Bottom - 12), a, false).Contains(point)) return new Point(0, 0);
        if (CornerLabelRect(new Point(plot.Right - 4, plot.Bottom - 12), aux, true).Contains(point)) return new Point(1, 0);
        return null;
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
    protected override void OnPointerReleased(PointerReleasedEventArgs e) => Grab.LetGo();
}

internal sealed class FusionContourControl : Control
{
    private readonly LastInputs _last = new();
    private readonly float[] _contour = new float[64];
    private int _length;
    private float _activity;

    public void Update(EffectCardEditing edit, float activity)
    {
        _length = edit.ReadLayerWave(1, _contour, _contour.Length);
        _activity = activity;
        if (_last.Start().Add(_contour.AsSpan(0, Math.Clamp(_length, 0, _contour.Length))).Add(activity).Changed) InvalidateVisual();
    }

    public override void Render(DrawingContext dc)
    {
        var bounds = new Rect(Bounds.Size);
        if (bounds.Width <= 0 || bounds.Height <= 0) return;
        NotaGraph.Window(dc, bounds, () =>
        {
            var plot = new Rect(8, 22, Math.Max(1, Bounds.Width - 16), Math.Max(1, Bounds.Height - 30));
            NotaGraph.Title(dc, bounds, Loc.T("device.fusion.formant"));
            var reading = NotaGraph.AxisText(Loc.F("device.fusion.transient_reading", Math.Round(_activity * 100)));
            dc.DrawText(reading, new Point(Math.Max(8, Bounds.Width - reading.Width - 8), 5));
            for (int i = 1; i < _length; i++)
            {
                Point At(int index) => new(plot.X + plot.Width * index / (_length - 1),
                    plot.Bottom - Math.Clamp(_contour[index], 0, 1) * plot.Height);
                dc.DrawLine(NotaGraph.PrimaryPen, At(i - 1), At(i));
            }
        });
    }
}
