// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Draws a SplashScene — the art on the launch splash (specs/150): the panel, the fades and
// the lines over them. Colours are read from the live NotaPalette slots inside Render, so the
// art follows the theme. This is the one view-like class allowed gradients: the splash
// exception to DESIGN.md rule 3, kept in Theme/ beside the plug-in preview wash and pinned
// there by DesignTokenCheck.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Nota.App;

internal sealed class SplashArtView : Control
{
    private readonly SplashScene _scene;

    public SplashArtView(SplashScene scene)
    {
        _scene = scene;
        Width = SplashScene.Width;
        Height = SplashScene.Height;
        IsHitTestVisible = false;
    }

    public override void Render(DrawingContext ctx)
    {
        var card = new Rect(0, 0, SplashScene.Width, SplashScene.Height);
        using var clip = ctx.PushClip(new RoundedRect(card, NotaRadius.CardValue));
        ctx.FillRectangle(NotaPalette.Panel, card);
        foreach (var fade in _scene.Fades) ctx.FillRectangle(Brush(fade), card);
        foreach (var line in _scene.Lines)
        {
            var ink = SliderTrack.Mix(NotaPalette.TrackColors[line.Ink.From], NotaPalette.TrackColors[line.Ink.To], line.Ink.Mix);
            ctx.DrawGeometry(null, new Pen(new SolidColorBrush(ink), SplashScene.LineWidth, lineJoin: PenLineJoin.Round), Geometry(line.Points));
        }
    }

    private static StreamGeometry Geometry(EqList<SPoint> points)
    {
        var g = new StreamGeometry();
        using var s = g.Open();
        s.BeginFigure(new Point(points[0].X, points[0].Y), false);
        for (int i = 1; i < points.Count; i++) s.LineTo(new Point(points[i].X, points[i].Y));
        s.EndFigure(false);
        return g;
    }

    /// <summary>A brush for one fade, built per render from the live palette — never stored,
    /// since a gradient brush snapshots its stop colours.</summary>
    private static GradientBrush Brush(SplashFade fade)
    {
        var start = new RelativePoint(fade.Start.X, fade.Start.Y, RelativeUnit.Absolute);
        GradientBrush brush = fade.IsRadial
            ? new RadialGradientBrush
            {
                Center = start,
                GradientOrigin = start,
                RadiusX = new RelativeScalar(fade.Radius, RelativeUnit.Absolute),
                RadiusY = new RelativeScalar(fade.Radius, RelativeUnit.Absolute),
            }
            : new LinearGradientBrush { StartPoint = start, EndPoint = new RelativePoint(fade.End.X, fade.End.Y, RelativeUnit.Absolute) };
        var c = NotaPalette.TrackColors[fade.Track];
        foreach (var (offset, level) in SplashFade.FallOff)
            brush.GradientStops.Add(new GradientStop(new Color((byte)(fade.Alpha(level) * 255 + 0.5), c.R, c.G, c.B), offset));
        return brush;
    }
}
