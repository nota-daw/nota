// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The standardized Nota mark drawn as geometry so it always stays crisp and identical across
// themes (colours from assets/icons/svg/nota.svg): a dark rounded tile holding a knob —
// a 270° track, an amber arc over its first part and a white needle.
// Proportions come from the start-screen mockup (a 52-unit glyph set at 40 in a 56 tile).

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Nota.App;

internal sealed class BrandMark : Control
{
    private const double TileSize = 56, TileRadius = 12, GlyphSize = 40, Units = 52;
    private const double R = 17, Stroke = 5;
    private const double StartDeg = 135, TrackSweep = 270, ValueSweep = 167.5, NeedleDeg = 32, NeedleLen = 16;

    // Official Nota mark colours (assets/icons/svg/nota.svg).
    private static readonly IBrush TileFill = new SolidColorBrush(Color.FromRgb(0x1E, 0x1F, 0x22));
    private static readonly IBrush TrackBrush = new SolidColorBrush(Color.FromRgb(0x14, 0x15, 0x17));
    private static readonly IBrush ArcBrush = new SolidColorBrush(Color.FromRgb(0xFF, 0x9F, 0x1C));
    private static readonly IBrush NeedleBrush = new SolidColorBrush(Color.FromRgb(0xF4, 0xF5, 0xF6));
    private static readonly Pen TileBorder = new(new SolidColorBrush(Color.FromRgb(0x32, 0x34, 0x39)), 1);

    public BrandMark()
    {
        Width = TileSize;
        Height = TileSize;
    }

    public override void Render(DrawingContext ctx)
    {
        var tile = new Rect(0.5, 0.5, TileSize - 1, TileSize - 1);
        ctx.DrawRectangle(TileFill, TileBorder, new RoundedRect(tile, TileRadius));

        double k = GlyphSize / Units;
        var c = new Point(TileSize / 2, TileSize / 2);
        double r = R * k;

        ctx.DrawGeometry(null, RoundPen(TrackBrush, Stroke * k), Arc(c, r, StartDeg, TrackSweep));
        ctx.DrawGeometry(null, RoundPen(ArcBrush, Stroke * k), Arc(c, r, StartDeg, ValueSweep));

        // Needle: straight up from the centre, turned clockwise.
        double a = (NeedleDeg - 90) * Math.PI / 180;
        var tip = new Point(c.X + Math.Cos(a) * NeedleLen * k, c.Y + Math.Sin(a) * NeedleLen * k);
        ctx.DrawLine(RoundPen(NeedleBrush, Stroke * k), c, tip);
    }

    private static Pen RoundPen(IBrush brush, double w) => new(brush, w) { LineCap = PenLineCap.Round };

    // Clockwise arc in screen angles (0° = 3 o'clock).
    private static StreamGeometry Arc(Point c, double r, double startDeg, double sweepDeg)
    {
        static Point At(Point c, double r, double deg)
        {
            double t = deg * Math.PI / 180;
            return new Point(c.X + Math.Cos(t) * r, c.Y + Math.Sin(t) * r);
        }
        var g = new StreamGeometry();
        using var s = g.Open();
        s.BeginFigure(At(c, r, startDeg), false);
        s.ArcTo(At(c, r, startDeg + sweepDeg), new Size(r, r), 0, sweepDeg > 180, SweepDirection.Clockwise);
        s.EndFigure(false);
        return g;
    }
}
