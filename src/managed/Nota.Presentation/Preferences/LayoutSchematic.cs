// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Collections.Generic;
using Nota.Application;

namespace Nota.Presentation.Preferences;

/// <summary>The blocks of the Layout page's window preview (specs/138).</summary>
public enum LayoutBlock { Browser, Main, Headers, Detail, Side }

/// <summary>One block of the preview, in a 0–1 unit frame (x right, y down).</summary>
public readonly record struct SchematicBlock(LayoutBlock Kind, double X, double Y, double W, double H)
{
    public double Right => X + W;
    public double Bottom => Y + H;
}

/// <summary>The main window drawn as blocks for a placement and header side: the side area
/// (Scripts / Assistant) as a full-height column on the right, the browser on the left, the
/// main view with its track-header strip, and the Detail panel either across the bottom
/// (Bottom) or under the main view only (Center). Neighbouring blocks leave a
/// <see cref="Gap"/> between them, like the window's seams.</summary>
public static class LayoutSchematic
{
    public const double Gap = 0.012;
    private const double BrowserW = 0.2, SideW = 0.18, DetailH = 0.3, HeadersShare = 0.22;

    public static IReadOnlyList<SchematicBlock> Blocks(DetailPlacement placement, bool headersRight)
    {
        double sideX = 1 - SideW;
        double bodyRight = sideX - Gap;
        double mainX = BrowserW + Gap;
        double mainW = bodyRight - mainX;
        double detailY = 1 - DetailH;
        double topH = detailY - Gap;
        bool center = placement == DetailPlacement.Center;

        var browser = new SchematicBlock(LayoutBlock.Browser, 0, 0, BrowserW, center ? 1 : topH);
        var main = new SchematicBlock(LayoutBlock.Main, mainX, 0, mainW, topH);
        double headersW = mainW * HeadersShare;
        var headers = new SchematicBlock(LayoutBlock.Headers,
            headersRight ? main.Right - headersW : mainX, 0, headersW, topH);
        var detail = center
            ? new SchematicBlock(LayoutBlock.Detail, mainX, detailY, mainW, DetailH)
            : new SchematicBlock(LayoutBlock.Detail, 0, detailY, bodyRight, DetailH);
        var side = new SchematicBlock(LayoutBlock.Side, sideX, 0, SideW, 1);
        return new[] { browser, main, headers, detail, side };
    }
}
