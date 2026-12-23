// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Nota.Application;
using Nota.Presentation.Preferences;

namespace Nota.App.Features.Preferences;

/// <summary>The Layout page's window preview (specs/138): <see cref="LayoutSchematic"/>'s
/// blocks drawn into a rounded frame with the theme's brushes — the shell surface with a rule
/// edge, the track-header strip a step darker, the highlighted block in the soft accent tint
/// with an accent edge. It only paints; the page sets what to draw.</summary>
internal sealed class LayoutPreview : Control
{
    private const double Pad = 10, Radius = 4;
    private DetailPlacement _placement;
    private BrowserSide _side;
    private bool _headersRight;
    private LayoutBlock _highlight = LayoutBlock.Detail;

    public LayoutPreview()
    {
        Height = 150;
        ClipToBounds = true;
    }

    public void Show(DetailPlacement placement, BrowserSide side, bool headersRight, LayoutBlock highlight)
    {
        if (placement == _placement && side == _side && headersRight == _headersRight && highlight == _highlight) return;
        _placement = placement;
        _side = side;
        _headersRight = headersRight;
        _highlight = highlight;
        InvalidateVisual();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        NotaThemeService.Changed += OnTheme;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        NotaThemeService.Changed -= OnTheme;
        base.OnDetachedFromVisualTree(e);
    }

    private void OnTheme() => Avalonia.Threading.Dispatcher.UIThread.Post(InvalidateVisual);

    // Drawn while attached, so the theme tokens resolve; a missing token draws nothing.
    private IBrush Brush(string key) =>
        this.TryFindResource(key, ActualThemeVariant, out var v) && v is IBrush b ? b : Brushes.Transparent;

    public override void Render(DrawingContext context)
    {
        var frame = new Rect(Bounds.Size);
        if (frame.Width < 2 * Pad || frame.Height < 2 * Pad) return;
        var ground = Brush("Brush.BgApp");
        var surface = Brush("Brush.SurfaceRaised");
        var deep = Brush("Brush.SurfaceDeep");
        var rule = new Pen(Brush("Brush.Rule"), 1);
        var tint = Brush("Brush.AccentSoft");
        var accent = new Pen(Brush("Brush.Accent"), 1.5);

        context.DrawRectangle(ground, rule, new RoundedRect(frame.Deflate(0.5), 8));
        var inner = frame.Deflate(Pad);
        foreach (var b in LayoutSchematic.Blocks(_placement, _side, _headersRight))
        {
            var r = new Rect(inner.X + b.X * inner.Width, inner.Y + b.Y * inner.Height,
                Math.Max(1, b.W * inner.Width), Math.Max(1, b.H * inner.Height)).Deflate(0.5);
            bool lit = b.Kind == _highlight;
            var fill = lit ? tint : b.Kind == LayoutBlock.Headers ? deep : surface;
            context.DrawRectangle(fill, lit ? accent : rule, new RoundedRect(r, Radius));
        }
    }
}
