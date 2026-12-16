// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The Patch editor's board (specs/127 T073, mockup § 3): a dotted ground, the boxes, and the
// wires between them — event wires dashed, value wires solid. Drag a box by its header to move
// it; drag from an output port to an input to wire them, checked as you go: a wire that cannot
// work is drawn red and the reason shown beside the pointer (FR-017). Click a box or a wire to
// pick it, Delete removes it; drag the empty ground to look around, Ctrl+wheel (⌘ on a Mac)
// zooms around the pointer, the wheel scrolls. Every change goes through the owner (Edit), which
// keeps the undo history (FR-019).

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Nota.Application.Patches;
using Nota.Scripting.Patches;

namespace Nota.App.Scripting;

internal sealed class PatchBoard : Panel
{
    private readonly Func<PatchDocument> _doc;
    private readonly Func<IPatchCatalog> _blocks;   // what the boxes are: tool or device boxes
    private readonly Action<string, Action<PatchDocument>> _edit;   // (what, change): one undo step
    private readonly Canvas _boxes = new();
    private readonly Panel _world = new() { RenderTransformOrigin = new RelativePoint(0, 0, RelativeUnit.Absolute) };
    private double _zoom = 1;
    private readonly Canvas _overlay = new() { IsHitTestVisible = false };
    private readonly Border _tip;
    private readonly TextBlock _tipText = new() { FontSize = NotaType.Caption, TextWrapping = TextWrapping.Wrap, MaxWidth = 260 };
    private readonly Dictionary<string, PatchBox> _byId = new();
    private Vector _pan = new(0, 0);
    private string? _selBox;
    private PatchWire? _selWire;
    private IReadOnlyDictionary<string, string> _errors = new Dictionary<string, string>();
    private IReadOnlyDictionary<string, IBrush> _marks = new Dictionary<string, IBrush>();

    /// <summary>Boxes to ring quietly (new or changed in a device patch since it was applied).</summary>
    public void SetMarks(IReadOnlyDictionary<string, IBrush> marks)
    {
        _marks = marks;
        foreach (var (id, box) in _byId)
        {
            box.Mark = _marks.GetValueOrDefault(id);
            box.SetState(id == _selBox, _errors.GetValueOrDefault(id));
        }
    }

    // A wire being drawn: from (block, port), the pointer, the target found and whether it is refused.
    private (string Block, PortDef Port)? _drawing;
    private Point _pointer;
    private (string Block, PortDef Port)? _target;
    private string? _refusal;

    // A box being moved, or the ground being panned.
    private (string Id, Point Start, Point Origin, bool Moved)? _moving;
    private (Point Start, Vector Pan)? _panning;

    public PatchBoard(Func<PatchDocument> doc, Func<IPatchCatalog> blocks, Action<string, Action<PatchDocument>> edit)
    {
        _doc = doc;
        _blocks = blocks;
        _edit = edit;
        ClipToBounds = true;
        Focusable = true;
        Background = NotaPalette.SurfaceDeep;
        _tip = new Border
        {
            Background = NotaPalette.SurfaceRaised, BorderBrush = NotaPalette.Danger, BorderThickness = new Thickness(1),
            CornerRadius = NotaRadius.Cell, Padding = new Thickness(6, 3), Child = _tipText, IsVisible = false,
        };
        _overlay.Children.Add(_tip);
        _world.Children.Add(new WireLayer(this));
        _world.Children.Add(_boxes);
        Children.Add(_world);
        Children.Add(_overlay);
        PointerPressed += OnGroundPressed;
        PointerMoved += OnMoved;
        PointerReleased += OnReleased;
        KeyDown += OnKey;
        PointerWheelChanged += OnWheel;
    }

    /// <summary>The pan or zoom changed, or the boxes did (the map follows).</summary>
    public event Action? ViewChanged;

    /// <summary>A box or a wire was picked, or nothing.</summary>
    public event Action? SelectionChanged;

    public const double MinZoom = 0.3, MaxZoom = 2;

    /// <summary>The user panned or zoomed since the last Fit (the editor stops fitting on resize).</summary>
    public bool Moved { get; private set; }

    /// <summary>How large the patch is drawn (1 = its own size).</summary>
    public double Zoom
    {
        get => _zoom;
        set => ZoomAt(value, new Point(Bounds.Width / 2, Bounds.Height / 2));
    }

    // Zoom so the patch point under `screen` stays where it is.
    private void ZoomAt(double zoom, Point screen)
    {
        zoom = Math.Clamp(zoom, MinZoom, MaxZoom);
        if (Math.Abs(zoom - _zoom) < 1e-6) return;
        var patch = ToPatch(screen);
        _zoom = zoom;
        _world.RenderTransform = new ScaleTransform(_zoom, _zoom);
        _pan = new Vector(screen.X / _zoom - patch.X, screen.Y / _zoom - patch.Y);
        Moved = true;
        InvalidateArrange();
        Place();
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        _world.Arrange(new Rect(0, 0, finalSize.Width / _zoom, finalSize.Height / _zoom));
        _overlay.Arrange(new Rect(finalSize));
        return finalSize;
    }

    /// <summary>Each box's place and size in patch coordinates, and whether it has a problem (for the map).</summary>
    public IEnumerable<(Rect Box, bool Error, bool Selected)> Extents()
    {
        var doc = _doc();
        foreach (var (id, box) in _byId)
        {
            var (x, y) = doc.Position(id);
            yield return (new Rect(x, y, Math.Max(box.Bounds.Width, 120), Math.Max(box.Bounds.Height, 40)), _errors.ContainsKey(id), id == _selBox);
        }
    }

    /// <summary>What is shown, in patch coordinates.</summary>
    public Rect Viewport => new(-_pan.X, -_pan.Y, Bounds.Width / _zoom, Bounds.Height / _zoom);

    /// <summary>Show the patch point in the middle.</summary>
    public void CenterAt(Point patch)
    {
        _pan = new Vector(Bounds.Width / _zoom / 2 - patch.X, Bounds.Height / _zoom / 2 - patch.Y);
        Moved = true;
        Place();
    }

    /// <summary>Pick a box and bring it into the middle.</summary>
    public void Reveal(string id)
    {
        Select(id);
        if (Extents().Zip(_byId.Keys).FirstOrDefault(t => t.Second == id) is { First.Box: var r } && r.Width > 0) CenterAt(r.Center);
    }

    /// <summary>Zoom and pan so every box shows.</summary>
    public void Fit()
    {
        var all = Extents().Select(e => e.Box).ToList();
        if (all.Count == 0 || Bounds.Width <= 0) return;
        var r = all.Aggregate((a, b) => a.Union(b)).Inflate(40);
        double zoom = Math.Clamp(Math.Min(Bounds.Width / r.Width, Bounds.Height / r.Height), MinZoom, 1);
        _zoom = zoom;
        _world.RenderTransform = new ScaleTransform(_zoom, _zoom);
        InvalidateArrange();
        CenterAt(r.Center);
        Moved = false;
    }

    private void OnWheel(object? sender, PointerWheelEventArgs e)
    {
        bool zoom = (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != 0;
        if (zoom) ZoomAt(_zoom * Math.Pow(1.15, e.Delta.Y), e.GetPosition(this));
        else
        {
            bool sideways = (e.KeyModifiers & KeyModifiers.Shift) != 0;
            var by = sideways ? new Vector(e.Delta.Y, 0) : new Vector(e.Delta.X, e.Delta.Y);
            _pan += by * (40 / _zoom);
            Moved = true;
            Place();
        }
        e.Handled = true;
    }

    /// <summary>The board point (patch coordinates) at the middle of what is shown.</summary>
    public Point Centre => new(Bounds.Width / _zoom / 2 - _pan.X, Bounds.Height / _zoom / 2 - _pan.Y);

    /// <summary>A screen point on the board as patch coordinates.</summary>
    public Point ToPatch(Point screen) => new(screen.X / _zoom - _pan.X, screen.Y / _zoom - _pan.Y);

    public string? SelectedBox => _selBox;

    /// <summary>Boxes with an error: id → reason (from the last compile or a failed run).</summary>
    public void SetErrors(IReadOnlyDictionary<string, string> errors)
    {
        _errors = errors;
        foreach (var (id, box) in _byId) box.SetState(id == _selBox, _errors.GetValueOrDefault(id));
    }

    public void Select(string? box)
    {
        _selBox = box;
        _selWire = null;
        foreach (var (id, b) in _byId) b.SetState(id == _selBox, _errors.GetValueOrDefault(id));
        InvalidateWires();
        SelectionChanged?.Invoke();
    }

    /// <summary>Build the boxes again from the document (after any edit, undo or redo).</summary>
    public void Rebuild()
    {
        var doc = _doc();
        _boxes.Children.Clear();
        _byId.Clear();
        var wires = doc.Wires;
        foreach (var b in doc.Blocks)
        {
            if (_blocks().Def(doc, b) is not { } def) continue;
            var box = new PatchBox(b, def, port => wires.Any(w => w.ToBlock == b.Id && w.ToPort == port));
            string id = b.Id;
            box.ValueSet += (name, value) => _edit("", d => d.SetParam(id, name, value));
            box.FormulaSet += (ins, outs, text) => _edit("", d => d.SetFormula(id, ins, outs, text));
            box.Mark = _marks.GetValueOrDefault(id);
            box.PortPressed += (port, output, e) => OnPortPressed(id, port, output, e);
            box.BodyPressed += e => OnBoxPressed(id, e);
            _byId[id] = box;
            _boxes.Children.Add(box);
        }
        if (_selBox is { } s && !_byId.ContainsKey(s)) _selBox = null;
        if (_selWire is { } w && !wires.Contains(w)) _selWire = null;
        Place();
        foreach (var (id, box) in _byId) box.SetState(id == _selBox, _errors.GetValueOrDefault(id));
    }

    private void Place()
    {
        var doc = _doc();
        foreach (var (id, box) in _byId)
        {
            var (x, y) = doc.Position(id);
            Canvas.SetLeft(box, x + _pan.X);
            Canvas.SetTop(box, y + _pan.Y);
        }
        InvalidateWires();
        ViewChanged?.Invoke();
    }

    private void InvalidateWires()
    {
        foreach (var c in _world.Children.OfType<WireLayer>()) c.InvalidateVisual();
    }

    // ---- geometry -----------------------------------------------------------------------------

    private Point? Anchor(string block, string port, bool output)
    {
        if (!_byId.TryGetValue(block, out var box) || box.PortAt(port, output) is not { } p) return null;
        return new Point(Canvas.GetLeft(box) + p.X, Canvas.GetTop(box) + p.Y);
    }

    private static (Point, Point, Point, Point) Curve(Point a, Point b)
    {
        double dx = Math.Max(30, Math.Abs(b.X - a.X) * 0.5);
        return (a, new Point(a.X + dx, a.Y), new Point(b.X - dx, b.Y), b);
    }

    private static Point Bezier((Point A, Point C1, Point C2, Point B) c, double t)
    {
        double u = 1 - t;
        return c.A * (u * u * u) + c.C1 * (3 * u * u * t) + c.C2 * (3 * u * t * t) + c.B * (t * t * t);
    }

    private PatchWire? WireAt(Point p)
    {
        foreach (var w in _doc().Wires)
        {
            if (Anchor(w.FromBlock, w.FromPort, true) is not { } a || Anchor(w.ToBlock, w.ToPort, false) is not { } b) continue;
            var c = Curve(a, b);
            for (int i = 0; i <= 24; i++)
                if (Point.Distance(Bezier(c, i / 24.0), p) < 5) return w;
        }
        return null;
    }

    private (string Block, PortDef Port)? InputAt(Point p)
    {
        foreach (var (id, box) in _byId)
            foreach (var (port, output, at) in box.Ports)
                if (!output && Point.Distance(new Point(Canvas.GetLeft(box) + at.X, Canvas.GetTop(box) + at.Y), p) < 10)
                    return (id, port);
        return null;
    }

    // ---- pointer ------------------------------------------------------------------------------

    private void OnPortPressed(string block, PortDef port, bool output, PointerPressedEventArgs e)
    {
        Focus();
        if (!output)
        {
            // An input that has a wire: pick the wire up from it, to move or drop it.
            var wire = _doc().Wires.FirstOrDefault(w => w.ToBlock == block && w.ToPort == port.Name);
            if (wire is null) return;
            _edit("", d => d.RemoveWire(wire));
            if (_doc().Block(wire.FromBlock) is { } fb && _blocks().Def(_doc(), fb)?.Output(wire.FromPort) is { } from)
                _drawing = (wire.FromBlock, from);
        }
        else _drawing = (block, port);
        _pointer = e.GetPosition(_world);
        e.Pointer.Capture(this);
        InvalidateWires();
    }

    private void OnBoxPressed(string id, PointerPressedEventArgs e)
    {
        Focus();
        Select(id);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        var (x, y) = _doc().Position(id);
        _moving = (id, e.GetPosition(_world), new Point(x, y), false);
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    private void OnGroundPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.Handled) return;
        Focus();
        var p = e.GetPosition(_world);
        if (WireAt(p) is { } w)
        {
            _selBox = null;
            _selWire = w;
            foreach (var (id, b) in _byId) b.SetState(false, _errors.GetValueOrDefault(id));
            InvalidateWires();
            SelectionChanged?.Invoke();
            return;
        }
        Select(null);
        _panning = (p, _pan);
        e.Pointer.Capture(this);
    }

    private void OnMoved(object? sender, PointerEventArgs e)
    {
        var p = e.GetPosition(_world);
        if (_drawing is { } from)
        {
            _pointer = p;
            _target = InputAt(p);
            _refusal = null;
            if (_target is { } t)
                _refusal = _blocks().CheckWire(_doc(), new PatchWire(from.Block, from.Port.Name, t.Block, t.Port.Name));
            _tip.IsVisible = _refusal is not null;
            if (_refusal is not null)
            {
                _tipText.Text = _refusal;
                var o = e.GetPosition(_overlay);
                Canvas.SetLeft(_tip, o.X + 14);
                Canvas.SetTop(_tip, o.Y + 10);
            }
            InvalidateWires();
        }
        else if (_moving is { } m && _byId.TryGetValue(m.Id, out var box))
        {
            var d = p - m.Start;
            if (!m.Moved && Math.Abs(d.X) + Math.Abs(d.Y) < 3) return;
            _moving = m with { Moved = true };
            Canvas.SetLeft(box, m.Origin.X + d.X + _pan.X);
            Canvas.SetTop(box, m.Origin.Y + d.Y + _pan.Y);
            InvalidateWires();
        }
        else if (_panning is { } pan)
        {
            _pan = pan.Pan + (p - pan.Start);
            Moved = true;
            Place();
        }
    }

    private void OnReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_drawing is { } from)
        {
            if (_target is { } t && _refusal is null)
            {
                var w = new PatchWire(from.Block, from.Port.Name, t.Block, t.Port.Name);
                _edit("", d => d.AddWire(w));
            }
            _drawing = null;
            _target = null;
            _refusal = null;
            _tip.IsVisible = false;
            InvalidateWires();
        }
        else if (_moving is { Moved: true } m && _byId.TryGetValue(m.Id, out var box))
        {
            double x = Canvas.GetLeft(box) - _pan.X, y = Canvas.GetTop(box) - _pan.Y;
            _edit("", d => d.SetPosition(m.Id, x, y));
        }
        _moving = null;
        _panning = null;
        e.Pointer.Capture(null);
    }

    private void OnKey(object? sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Delete or Key.Back) || e.Source is TextBox) return;
        if (_selWire is { } w)
        {
            _selWire = null;
            _edit("", d => d.RemoveWire(w));
            e.Handled = true;
        }
        else if (_selBox is { } id)
        {
            _selBox = null;
            _edit("", d => d.RemoveBlock(id));
            e.Handled = true;
        }
    }

    // ---- drawing ------------------------------------------------------------------------------

    private sealed class WireLayer : Control
    {
        private readonly PatchBoard _b;
        public WireLayer(PatchBoard b) { _b = b; IsHitTestVisible = false; }

        public override void Render(DrawingContext ctx)
        {
            double w = Bounds.Width, h = Bounds.Height;
            const double step = 22;
            double ox = _b._pan.X % step, oy = _b._pan.Y % step;
            for (double y = oy; y < h; y += step)
                for (double x = ox; x < w; x += step)
                    ctx.DrawEllipse(NotaPalette.SurfaceRaised, null, new Point(x, y), 1, 1);

            var doc = _b._doc();
            var blocks = _b._blocks();
            foreach (var wire in doc.Wires)
            {
                if (_b.Anchor(wire.FromBlock, wire.FromPort, true) is not { } a || _b.Anchor(wire.ToBlock, wire.ToPort, false) is not { } c) continue;
                var port = doc.Block(wire.FromBlock) is { } fb ? blocks.Def(doc, fb)?.Output(wire.FromPort) : null;
                bool ev = port?.Kind == PortKind.Event;
                bool sel = wire == _b._selWire;
                // A device patch's wire takes the colour of what it carries; audio is drawn heavier.
                if (port is { Carries: not PortSignal.None and var carries })
                    Draw(ctx, a, c, false, sel ? NotaPalette.TextPrimary : PatchBox.Ink(carries), carries == PortSignal.Audio ? (sel ? 2.6 : 2) : (sel ? 2.2 : 1.6));
                else
                    Draw(ctx, a, c, ev, sel ? NotaPalette.TextPrimary : NotaPalette.TextTertiary, sel ? 2 : 1.4);
            }
            if (_b._drawing is { } from && _b.Anchor(from.Block, from.Port.Name, true) is { } start)
            {
                var end = _b._target is { } t && _b.Anchor(t.Block, t.Port.Name, false) is { } at ? at : _b._pointer;
                Draw(ctx, start, end, from.Port.Kind == PortKind.Event, _b._refusal is null ? NotaPalette.AccentBright : NotaPalette.Danger, 1.6);
            }
        }

        private static void Draw(DrawingContext ctx, Point a, Point b, bool dashed, IBrush ink, double width)
        {
            var (p0, c1, c2, p1) = Curve(a, b);
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(p0, false);
                c.CubicBezierTo(c1, c2, p1);
                c.EndFigure(false);
            }
            var pen = new Pen(ink, width) { LineCap = PenLineCap.Round };
            if (dashed) pen.DashStyle = new DashStyle([3, 3], 0);
            ctx.DrawGeometry(null, pen, g);
        }
    }
}
