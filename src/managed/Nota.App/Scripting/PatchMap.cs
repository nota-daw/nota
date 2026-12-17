// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The patch board's map (specs/127 T130): every box as a small block, the picked one orange and a
// box with a problem red, and the part the board shows as a frame. A click or a drag on the map
// moves the board there.

using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Nota.Application;

namespace Nota.App.Scripting;

internal sealed class PatchMap : Control
{
    private readonly PatchBoard _board;
    private bool _dragging;

    public PatchMap(PatchBoard board)
    {
        _board = board;
        Width = 168;
        Height = 104;
        Cursor = new Cursor(StandardCursorType.Hand);
        board.ViewChanged += InvalidateVisual;
        board.SelectionChanged += InvalidateVisual;
        PointerPressed += (_, e) => { _dragging = true; e.Pointer.Capture(this); Go(e.GetPosition(this)); e.Handled = true; };
        PointerMoved += (_, e) => { if (_dragging) Go(e.GetPosition(this)); };
        PointerReleased += (_, e) => { _dragging = false; e.Pointer.Capture(null); };
    }

    // What the map spans in patch coordinates (every box and the view), and its scale.
    private (Rect World, double Scale) Frame()
    {
        var world = _board.Extents().Select(e => e.Box).Append(_board.Viewport).Aggregate((a, b) => a.Union(b)).Inflate(40);
        double scale = Math.Min((Bounds.Width - 8) / world.Width, (Bounds.Height - 8) / world.Height);
        return (world, scale);
    }

    private Point ToMap(Point p, Rect world, double scale) => new(4 + (p.X - world.X) * scale, 4 + (p.Y - world.Y) * scale);

    private void Go(Point map)
    {
        var (world, scale) = Frame();
        if (scale <= 0) return;
        _board.CenterAt(new Point(world.X + (map.X - 4) / scale, world.Y + (map.Y - 4) / scale));
    }

    public override void Render(DrawingContext ctx)
    {
        var r = new Rect(Bounds.Size);
        ctx.DrawRectangle(NotaPalette.Panel, new Pen(NotaPalette.Seam, 1), r, NotaRadius.Field.TopLeft, NotaRadius.Field.TopLeft);
        var (world, scale) = Frame();
        if (scale <= 0 || double.IsInfinity(scale)) return;
        foreach (var (box, error, selected) in _board.Extents())
        {
            var a = ToMap(box.TopLeft, world, scale);
            var b = ToMap(box.BottomRight, world, scale);
            IBrush fill = error ? NotaPalette.Danger : selected ? NotaPalette.Accent : NotaPalette.KnobCap;
            ctx.DrawRectangle(fill, null, new Rect(a, b), 1.5, 1.5);
        }
        var v = _board.Viewport;
        ctx.DrawRectangle(null, new Pen(NotaPalette.TextTertiary, 1), new Rect(ToMap(v.TopLeft, world, scale), ToMap(v.BottomRight, world, scale)));
    }
}
