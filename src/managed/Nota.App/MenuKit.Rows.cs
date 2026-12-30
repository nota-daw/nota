// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The inline rows a context menu can carry (spec 034). The library draws them (MenuParts); here
// they get Nota's track palette and its "Recent" group.

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Media;
using Nota.Application.Localization;

namespace Nota.App;

internal static partial class MenuKit
{
    /// <inheritdoc cref="MenuParts.Header"/>
    public static MenuItem Header(string name, IBrush? colour, string badge) => MenuParts.Header(name, colour, badge);

    /// <summary>The track palette: 9 bases × (base, light, dark) plus Auto (−1).</summary>
    public static MenuItem ColourGrid(int current, Action<int> pick) => MenuParts.ColourGrid(
        Enumerable.Range(0, ArrangementView.ReturnColorBase).Select(IBrush (i) => ArrangementView.TrackBrush(i)).ToArray(),
        ArrangementView.PaletteShades, current, pick);

    /// <inheritdoc cref="MenuParts.Segments{T}"/>
    public static MenuItem Segments<T>(string label, IReadOnlyList<(string Label, T Value)> options, T? chosen,
                                       Action<T, bool> pick) where T : struct => MenuParts.Segments(label, options, chosen, pick);

    /// <inheritdoc cref="MenuParts.Swatch"/>
    public static Control Swatch(IBrush colour) => MenuParts.Swatch(colour);

    /// <summary>Appends a "Recent" caption and its items to a submenu (nothing when empty).</summary>
    public static void AddRecent(MenuItem submenu, IReadOnlyList<MenuItem>? recent)
    {
        if (recent is null || recent.Count == 0) return;
        submenu.Items.Add(new Separator());
        submenu.Items.Add(Caption(Loc.T("common.recent")));
        foreach (var mi in recent) submenu.Items.Add(mi);
    }

    /// <inheritdoc cref="MenuParts.Caption"/>
    public static MenuItem Caption(string text) => MenuParts.Caption(text);

    /// <inheritdoc cref="MenuParts.SwitchItem"/>
    public static MenuItem SwitchItem(string header, GlyphKind? icon, bool isOn, Action toggle)
        => MenuParts.SwitchItem(header, icon, isOn, toggle);
}
