// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The graphs of the cycle modulators and of a cable's curve (specs/170). What they draw comes from the
// engine, so a graph shows the shape that plays. A drag previews here and is written once, on release.

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Nota.Engine;

namespace Nota.App;

/// <summary>A modulator's output over one cycle, with a line where it is now.</summary>
internal abstract class CycleGraph(ModulatorCollection mods, int id) : Control
{
    protected ModulatorCollection Mods => mods;
    protected int Id => id;
    protected double Cycle { get; private set; }

    /// <summary>Reads the modulator again; the host calls it on each tick.</summary>
    public virtual void Update()
    {
        Cycle = mods.ReadCycle(id);
        InvalidateVisual();
    }

    protected float Live(int field) => mods.ReadLiveField(id, field);

    protected static StreamGeometry Line(ReadOnlySpan<float> values, Func<float, double> y, double width, bool steps)
    {
        var g = new StreamGeometry();
        using var c = g.Open();
        c.BeginFigure(new Point(0, y(values[0])), false);
        for (int i = 1; i < values.Length; i++)
        {
            double x = width * i / (values.Length - 1);
            if (steps && Math.Abs(values[i] - values[i - 1]) > 0.02f) c.LineTo(new Point(x, y(values[i - 1])));
            c.LineTo(new Point(x, y(values[i])));
        }
        c.EndFigure(false);
        return g;
    }

    protected static void Guides(DrawingContext ctx, Rect r)
    {
        for (int i = 1; i < 4; i++) ctx.DrawLine(NotaGraph.GridPen, new Point(r.Width * i / 4, 0), new Point(r.Width * i / 4, r.Height));
        ctx.DrawLine(NotaGraph.GridPen, new Point(0, r.Height / 2), new Point(r.Width, r.Height / 2));
    }

    protected static void Now(DrawingContext ctx, Rect r, double share) =>
        ctx.FillRectangle(NotaPalette.Accent, new Rect(Math.Round(share * (r.Width - 1)), 0, 1, r.Height));
}

/// <summary>LFO and Random: the curve between Min and Max.</summary>
internal sealed class WaveGraph : CycleGraph
{
    private readonly float[] _values = new float[192];
    private readonly bool _random;
    private int _count, _span = 1;

    public WaveGraph(ModulatorCollection mods, int id) : base(mods, id)
    {
        _random = mods.GetKindById(id) == ModulatorKind.Random;
        Update();
    }

    public override void Update()
    {
        _count = Mods.ReadPreview(Id, _values);
        _span = Mods.PreviewCycles(Id);
        base.Update();
    }

    public override void Render(DrawingContext ctx)
    {
        var r = new Rect(Bounds.Size);
        NotaGraph.Window(ctx, r, () =>
        {
            Guides(ctx, r);
            if (_count < 2) return;
            double min = Live(ModulatorFields.Min), max = Live(ModulatorFields.Max), amount = Live(ModulatorFields.Depth);
            double Y(float v) => 6 + (r.Height - 12) * (0.5 - 0.5 * amount * (min + (v * 0.5 + 0.5) * (max - min)));
            bool held = _span > 1 && (!_random || (Live(ModulatorFields.SlideAfter) <= 0 && Live(ModulatorFields.SlideBefore) <= 0));
            ctx.DrawGeometry(null, NotaGraph.PrimaryPen, Line(_values.AsSpan(0, _count), Y, r.Width, held));
            Now(ctx, r, Cycle / _span - Math.Floor(Cycle / _span));
        });
    }
}

/// <summary>Steps: a bar for each step, drawn with the pointer.</summary>
internal sealed class StepsGraph : CycleGraph
{
    private readonly float[] _steps = new float[ModulatorShape.MaxSteps];
    private int _count, _last = -1;
    private bool _drawing;

    public StepsGraph(ModulatorCollection mods, int id) : base(mods, id)
    {
        Cursor = new Cursor(StandardCursorType.Cross);
        Update();
    }

    public override void Update()
    {
        _count = Math.Clamp((int)Mods.ReadFieldById(Id, ModulatorFields.StepCount), 1, _steps.Length);
        if (!_drawing && Mods.ReadShape(Id) is { } shape)
            for (int i = 0; i < _steps.Length; i++) _steps[i] = i < shape.Steps.Count ? shape.Steps[i] : 0;
        base.Update();
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var point = e.GetCurrentPoint(this);
        if (!point.Properties.IsLeftButtonPressed) return;
        e.Pointer.Capture(this);
        e.Handled = _drawing = true;
        _last = -1;
        DrawAt(point.Position);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (!_drawing) return;
        e.Handled = true;
        DrawAt(e.GetPosition(this));
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (!_drawing) return;
        e.Handled = true;
        Commit();
        e.Pointer.Capture(null);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        base.OnPointerCaptureLost(e);
        Commit();
    }

    // A fast move passes over steps: they take the values between.
    private void DrawAt(Point p)
    {
        int step = Math.Clamp((int)(p.X / Math.Max(1, Bounds.Width) * _count), 0, _count - 1);
        float value = (float)Math.Clamp(1 - (p.Y - 4) / Math.Max(1, Bounds.Height - 8), 0, 1);
        if (_last < 0) _last = step;
        float from = _last == step ? value : _steps[_last];
        int gap = Math.Abs(step - _last), way = Math.Sign(step - _last);
        for (int i = 1; i <= gap; i++) _steps[_last + i * way] = from + (value - from) * i / gap;
        _steps[step] = value;
        _last = step;
        InvalidateVisual();
    }

    private void Commit()
    {
        if (!_drawing) return;
        _drawing = false;
        if (Mods.ReadShape(Id) is { } shape) Mods.SetShape(Id, shape with { Steps = [.. _steps] });
    }

    public override void Render(DrawingContext ctx)
    {
        var r = new Rect(Bounds.Size);
        NotaGraph.Window(ctx, r, () =>
        {
            double w = r.Width / _count;
            double turn = Cycle / _count;
            int now = Math.Clamp((int)((turn - Math.Floor(turn)) * _count), 0, _count - 1);
            for (int i = 0; i < _count; i++)
            {
                if (i > 0 && i % 4 == 0) ctx.DrawLine(NotaGraph.GridPen, new Point(i * w, 0), new Point(i * w, r.Height));
                double h = Math.Max(1, _steps[i] * (r.Height - 8));
                ctx.FillRectangle(i == now ? NotaPalette.Accent : NotaPalette.VizInk, new Rect(i * w + 1, r.Height - 4 - h, Math.Max(1, w - 2), h));
            }
        });
    }
}

/// <summary>Points on a line from x = 0 to 1: drag one, double-click to add or remove. The ends keep their x.
/// A cable's drawn curve and an LFO's drawn shape.</summary>
internal class PointsGraph : Control
{
    private const double Pad = 8, Reach = 10;
    private readonly int _most;
    private List<ShapePoint> _points = [];
    private int _held = -1, _hover = -1;
    private bool _moved;

    public PointsGraph(int most)
    {
        _most = most;
        Cursor = new Cursor(StandardCursorType.Cross);
    }

    /// <summary>Called once for an edit, with the points as they are now.</summary>
    public event Action<IReadOnlyList<ShapePoint>>? Edited;
    public bool Editable { get; set; } = true;
    public int Columns { get; set { field = value; InvalidateVisual(); } } = 4;
    /// <summary>Lines up points with the columns; Shift lets one go.</summary>
    public bool Snap { get; set; }
    public bool Holding => _held >= 0;

    public IReadOnlyList<ShapePoint> Points
    {
        get => _points;
        set { if (_held >= 0) return; _points = [.. value]; InvalidateVisual(); }
    }

    protected double X(double x) => 6 + x * (Bounds.Width - 12);   // room for the ends' handles
    protected Point Place(double x, double y) => new(X(x), Pad + (1 - y) * (Bounds.Height - 2 * Pad));

    private int Near(Point p)
    {
        int best = -1;
        double near = Reach;
        for (int i = 0; i < _points.Count; i++)
        {
            double away = Point.Distance(p, Place(_points[i].X, _points[i].Y));
            if (away < near) (best, near) = (i, away);
        }
        return best;
    }

    private ShapePoint At(Point p, bool free)
    {
        double x = Math.Clamp((p.X - 6) / Math.Max(1, Bounds.Width - 12), 0, 1), y = Math.Clamp(1 - (p.Y - Pad) / Math.Max(1, Bounds.Height - 2 * Pad), 0, 1);
        if (Snap && !free) x = Math.Round(x * Columns) / Columns;
        return new((float)x, (float)y);
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        var at = e.GetCurrentPoint(this);
        if (!Editable || !at.Properties.IsLeftButtonPressed) return;
        e.Handled = true;
        int near = Near(at.Position);
        if (e.ClickCount == 2)
        {
            if (near > 0 && near < _points.Count - 1) _points.RemoveAt(near);
            else if (near < 0 && _points.Count < _most) Insert(At(at.Position, e.KeyModifiers.HasFlag(KeyModifiers.Shift)));
            else return;
            (_held, _moved) = (-1, false);
            InvalidateVisual();
            Edited?.Invoke([.. _points]);
            return;
        }
        if (near < 0) return;
        (_held, _moved) = (near, false);
        e.Pointer.Capture(this);
        InvalidateVisual();
    }

    private void Insert(ShapePoint p)
    {
        int i = _points.FindIndex(q => q.X > p.X);
        _points.Insert(i <= 0 ? Math.Max(1, _points.Count - 1) : i, p);
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var at = e.GetPosition(this);
        if (_held < 0)
        {
            int hover = Editable ? Near(at) : -1;
            if (hover != _hover) { _hover = hover; InvalidateVisual(); }
            return;
        }
        e.Handled = _moved = true;
        var p = At(at, e.KeyModifiers.HasFlag(KeyModifiers.Shift));
        float x = _held == 0 ? 0 : _held == _points.Count - 1 ? 1 : Math.Clamp(p.X, _points[_held - 1].X, _points[_held + 1].X);
        _points[_held] = new(x, p.Y);
        InvalidateVisual();
    }

    protected override void OnPointerExited(PointerEventArgs e) { base.OnPointerExited(e); if (_hover >= 0) { _hover = -1; InvalidateVisual(); } }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_held < 0) return;
        e.Handled = true;
        Commit();
        e.Pointer.Capture(null);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e) { base.OnPointerCaptureLost(e); Commit(); }

    private void Commit()
    {
        if (_held < 0) return;
        _held = -1;
        InvalidateVisual();
        if (_moved) Edited?.Invoke([.. _points]);
    }

    protected StreamGeometry Through(IEnumerable<Point> points)
    {
        var g = new StreamGeometry();
        using var c = g.Open();
        bool first = true;
        foreach (var p in points)
        {
            if (first) c.BeginFigure(p, false); else c.LineTo(p);
            first = false;
        }
        if (!first) c.EndFigure(false);
        return g;
    }

    /// <summary>The line the points make; a graph with more to show draws it itself.</summary>
    protected virtual void DrawCurve(DrawingContext ctx) =>
        ctx.DrawGeometry(null, NotaGraph.PrimaryPen, Through(_points.Select(p => Place(p.X, p.Y))));

    public override void Render(DrawingContext ctx)
    {
        var r = new Rect(Bounds.Size);
        NotaGraph.Window(ctx, r, () =>
        {
            for (int i = 1; i < Columns; i++)
                ctx.DrawLine(NotaGraph.GridPen, new Point(X((double)i / Columns), 0), new Point(X((double)i / Columns), r.Height));
            ctx.DrawLine(NotaGraph.GridPen, new Point(0, r.Height / 2), new Point(r.Width, r.Height / 2));
            DrawCurve(ctx);
            if (!Editable) return;
            for (int i = 0; i < _points.Count; i++) NotaGraph.Node(ctx, Place(_points[i].X, _points[i].Y), i == (_held >= 0 ? _held : _hover));
        });
    }
}

/// <summary>A cable's curve, with a dot where the source is now.</summary>
internal sealed class CableCurveGraph() : PointsGraph(CvCurve.MaxPoints)
{
    private double _now = double.NaN;
    public double Now { set { if (value.Equals(_now)) return; _now = value; InvalidateVisual(); } }
    public CvCurveKind Kind { get; set; }

    public static double At(CvCurveKind kind, IReadOnlyList<ShapePoint> points, double u)
    {
        switch (kind)
        {
            case CvCurveKind.Exponential: return u * u * u;
            case CvCurveKind.Logarithmic: return 1 - Math.Pow(1 - u, 3);
            case CvCurveKind.S: return u * u * (3 - 2 * u);
            case CvCurveKind.Drawn when points.Count > 0:
                for (int i = 1; i < points.Count; i++)
                    if (u <= points[i].X)
                    {
                        double width = points[i].X - points[i - 1].X;
                        return width > 1e-6 ? points[i - 1].Y + (points[i].Y - points[i - 1].Y) * (u - points[i - 1].X) / width : points[i].Y;
                    }
                return points[^1].Y;
            default: return u;
        }
    }

    protected override void DrawCurve(DrawingContext ctx)
    {
        var curve = Kind == CvCurveKind.Drawn ? Points.Select(p => Place(p.X, p.Y))
            : Enumerable.Range(0, 65).Select(i => Place(i / 64.0, At(Kind, Points, i / 64.0)));
        ctx.DrawGeometry(null, NotaGraph.PrimaryPen, Through(curve));
        if (!double.IsNaN(_now)) ctx.DrawEllipse(NotaPalette.Accent, null, Place(_now, At(Kind, Points, _now)), 3, 3);
    }
}
