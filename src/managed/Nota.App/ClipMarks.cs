// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The small marks on an arrangement clip: a source shared with other clips, and an ARA plug-in's
// work on it (specs/155).

using System;
using Avalonia;
using Avalonia.Media;
using Nota.Engine;

namespace Nota.App;

internal static class ClipMarks
{
    /// <summary>The icon after the clip's name while a plug-in plays it, or when it couldn't read it.</summary>
    public static GlyphKind? Title(AraClipInfo clip) => clip switch
    {
        { Plays: true, State: AraClipState.Playing } => GlyphKind.Ara,
        { Plays: true, State: AraClipState.Unreadable } => GlyphKind.Cross,
        _ => null,
    };

    /// <summary>What lies on the clip's lower edge.</summary>
    public static void Draw(DrawingContext ctx, ArrangementView.ClipVM clip, Rect rect, IBrush ink)
    {
        if (rect.Height < 16) return;
        if (clip.SharesSource && rect.Width >= 22)
            Glyph.Draw(ctx, GlyphKind.ChainLink, new Rect(rect.X + 5, rect.Bottom - 12, 8, 8), ink);
        // How far the plug-in's analysis is; the clip plays as recorded until then.
        if (clip.Ara is not { Plays: true, State: AraClipState.Analysing } || rect.Width < 24) return;
        var track = new Rect(rect.X + 6, rect.Bottom - 8, rect.Width - 12, 3);
        ctx.DrawRectangle(NotaPalette.WellTrack, null, track, NotaRadius.FineValue, NotaRadius.FineValue);
        ctx.DrawRectangle(NotaPalette.TextSecondary, null, track.WithWidth(track.Width * Math.Clamp(clip.Ara.Progress, 0, 1)), NotaRadius.FineValue, NotaRadius.FineValue);
    }
}
