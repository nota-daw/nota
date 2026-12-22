// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Avalonia.Controls;

namespace Nota.App;

/// <summary>The two columns of an Arrangement band: the header, on its side, and the lanes. The
/// header column has a fixed width, not Auto: an Auto column could keep its old width after the
/// header changed, and the band slid out of line with the tracks (#1357).</summary>
internal static class SideRowLayout
{
    internal static void Place(Grid grid, Control header, Control[] lanes, bool headersRight, double headerWidth)
    {
        var headerColumn = new ColumnDefinition(new GridLength(headerWidth));
        var laneColumn = new ColumnDefinition(GridLength.Star);
        grid.ColumnDefinitions = headersRight ? [laneColumn, headerColumn] : [headerColumn, laneColumn];
        Grid.SetColumn(header, headersRight ? 1 : 0);
        foreach (var lane in lanes) Grid.SetColumn(lane, headersRight ? 0 : 1);
    }

    internal static void SetHeaderWidth(Grid grid, bool headersRight, double headerWidth)
        => grid.ColumnDefinitions[headersRight ? 1 : 0].Width = new GridLength(headerWidth);
}
