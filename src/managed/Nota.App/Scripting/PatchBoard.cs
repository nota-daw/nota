// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The Patch editor's board (specs/127 T073, mockup § 3): a dotted ground, the boxes, and the
// wires between them — event wires dashed, value wires solid. Drag a box by its header to move
// it; drag from an output port to an input to wire them, checked as you go: a wire that cannot
// work is drawn red and the reason shown beside the pointer (FR-017). Click a box or a wire to
// pick it, Delete removes it; drag the empty ground to look around. Every change goes through
// the owner (Edit), which keeps the undo history (FR-019).

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Nota.Scripting.Patches;

namespace Nota.App.Scripting;

/// <summary>What a board draws its boxes from: a box's ports, and why a wire cannot be drawn.
/// Tool patches and device patches each have one.</summary>
internal interface IPatchCatalog
{
    BlockDef? Def(PatchDocument doc, PatchBlock block);
    string? CheckWire(PatchDocument doc, PatchWire wire);
}

internal sealed class ToolPatchCatalog(Func<ToolBlocks> blocks) : IPatchCatalog
{
    public BlockDef? Def(PatchDocument doc, PatchBlock block) => blocks().Find(block.Type);
    public string? CheckWire(PatchDocument doc, PatchWire wire) => ToolPatchCompiler.CheckWire(doc, blocks(), wire);
}

internal sealed class PatchBoard : Panel
{
    private readonly Func<PatchDocument> _doc;
    private readonly IPatchCatalog _blocks;
    private readonly Action<string, Action<PatchDocument>> _edit;   // (what, change): one undo step
    private readonly Canvas _boxes = new();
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

    public PatchBoard(Func<PatchDocument> doc, IPatchCatalog blocks, Action<string, Action<PatchDocument>> edit)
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
        Children.Add(new WireLayer(this));
        Children.Add(_boxes);
        Children.Add(_overlay);
        PointerPressed += OnGroundPressed;
        PointerMoved += OnMoved;
        PointerReleased += OnReleased;
        KeyDown += OnKey;
    }

    /// <summary>The board point (patch coordinates) at the middle of what is shown.</summary>
    public Point Centre => new(Bounds.Width / 2 - _pan.X, Bounds.Height / 2 - _pan.Y);

    /// <summary>A screen point on the board as patch coordinates.</summary>
    public Point ToPatch(Point screen) => new(screen.X - _pan.X, screen.Y - _pan.Y);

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
            if (_blocks.Def(doc, b) is not { } def) continue;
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
    }

    private void InvalidateWires()
    {
        foreach (var c in Children.OfType<WireLayer>()) c.InvalidateVisual();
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
            if (_doc().Block(wire.FromBlock) is { } fb && _blocks.Def(_doc(), fb)?.Output(wire.FromPort) is { } from)
                _drawing = (wire.FromBlock, from);
        }
        else _drawing = (block, port);
        _pointer = e.GetPosition(this);
        e.Pointer.Capture(this);
        InvalidateWires();
    }

    private void OnBoxPressed(string id, PointerPressedEventArgs e)
    {
        Focus();
        Select(id);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        var (x, y) = _doc().Position(id);
        _moving = (id, e.GetPosition(this), new Point(x, y), false);
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    private void OnGroundPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.Handled) return;
        Focus();
        var p = e.GetPosition(this);
        if (WireAt(p) is { } w)
        {
            _selBox = null;
            _selWire = w;
            foreach (var (id, b) in _byId) b.SetState(false, _errors.GetValueOrDefault(id));
            InvalidateWires();
            return;
        }
        Select(null);
        _panning = (p, _pan);
        e.Pointer.Capture(this);
    }

    private void OnMoved(object? sender, PointerEventArgs e)
    {
        var p = e.GetPosition(this);
        if (_drawing is { } from)
        {
            _pointer = p;
            _target = InputAt(p);
            _refusal = null;
            if (_target is { } t)
                _refusal = _blocks.CheckWire(_doc(), new PatchWire(from.Block, from.Port.Name, t.Block, t.Port.Name));
            _tip.IsVisible = _refusal is not null;
            if (_refusal is not null)
            {
                _tipText.Text = _refusal;
                Canvas.SetLeft(_tip, p.X + 14);
                Canvas.SetTop(_tip, p.Y + 10);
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
            var blocks = _b._blocks;
            foreach (var wire in doc.Wires)
            {
                if (_b.Anchor(wire.FromBlock, wire.FromPort, true) is not { } a || _b.Anchor(wire.ToBlock, wire.ToPort, false) is not { } c) continue;
                bool ev = doc.Block(wire.FromBlock) is { } fb && blocks.Def(doc, fb)?.Output(wire.FromPort)?.Kind == PortKind.Event;
                bool sel = wire == _b._selWire;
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
