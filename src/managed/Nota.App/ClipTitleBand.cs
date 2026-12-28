// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The title band of a clip on the arrangement: filled, with the clip's name on it in readable ink.
// The Solid style has had one since spec 091; the Tinted one since specs/148.

using System;
using Avalonia;
using Avalonia.Media;

namespace Nota.App;

/// <param name="Fill">The band's colour; the name's ink follows from it.</param>
/// <param name="Height">With a name on it.</param>
/// <param name="Inset">Left free around it for the outline of a selected clip.</param>
internal readonly record struct ClipTitleBand(SolidColorBrush Fill, double Height, double FontSize, double PadX, double Inset = 0)
{
    /// <summary>What stays of the band on a clip too low for a name.</summary>
    public const double Thin = 3;
    private const double MarkSize = 9, MarkGap = 4;

    /// <param name="tall">There is room for the name.</param>
    /// <param name="name">Null on a clip that shows none.</param>
    /// <param name="mark">A small icon after the name.</param>
    public void Draw(DrawingContext ctx, Rect clip, double radius, double viewWidth, bool tall, string? name, GlyphKind? mark = null)
    {
        if (clip.Width <= Thin) return;
        var shown = SnapChip.ClampHorizontal(clip, viewWidth, radius + 8).Deflate(Inset);
        using (ctx.PushClip(new RoundedRect(shown, Math.Max(0, radius - Inset))))
            ctx.FillRectangle(Fill, shown.WithHeight(tall ? Height - Inset : Thin));
        if (!tall || clip.Width <= 24 || (name is null && mark is null)) return;
        var ft = new NotaFormattedText(name ?? "", NotaNum.Culture, FlowDirection.LeftToRight, NotaFonts.SansSemiBold, FontSize, NotaPalette.InkOn(Fill))
        { MaxTextWidth = Math.Max(8, clip.Width - 2 * PadX - (mark is null ? 0 : MarkSize + MarkGap)), MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis };
        using var _ = ctx.PushClip(clip);
        ctx.DrawText(ft, new Point(clip.X + PadX, clip.Y + (Height - ft.Height) / 2));
        if (mark is { } kind)
            Glyph.Draw(ctx, kind, new Rect(clip.X + PadX + (name is null ? 0 : ft.Width + MarkGap), clip.Y + (Height - MarkSize) / 2, MarkSize, MarkSize), NotaPalette.InkOn(Fill));
    }
}
