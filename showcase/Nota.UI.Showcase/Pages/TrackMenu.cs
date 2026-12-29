// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Avalonia.Controls;
using Avalonia.Media;

namespace Nota.UI.Showcase.Pages;

/// <summary>A track's menu with the rows a plain item cannot show. The page shows this class as its code.</summary>
internal sealed class TrackMenu
{
    private readonly IBrush[] _colours = Enumerable.Range(1, 9)
        .Select(n => (IBrush)Avalonia.Application.Current!.FindResource($"Brush.Track{n}")!).ToArray();
    private int _colour = 2, _height = 1;
    private bool _frozen;

    public ContextMenu Build()
    {
        var output = MenuParts.ValueItem("Output", GlyphKind.Sliders, "Main");
        output.Items.Add(MenuParts.Caption("Buses"));
        output.Items.Add(MenuParts.Item("Drum bus"));

        var menu = new ContextMenu();
        MenuParts.AddGroups(menu.Items,
            [MenuParts.Header("Lead vocal", _colours[Math.Max(0, _colour)], "Audio · 3")],
            [
                MenuParts.ColourGrid(_colours, 1, _colour, picked => _colour = picked),
                MenuParts.Segments("Height", [("Small", 0), ("Medium", 1), ("Large", 2)], _height, (picked, _) => _height = picked),
            ],
            [output, MenuParts.SwitchItem("Freeze", GlyphKind.Freeze, _frozen, () => _frozen = !_frozen)],
            [MenuParts.Danger("Delete", GlyphKind.Trash, () => { })]);
        return menu;
    }
}
