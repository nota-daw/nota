// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Nota.App;

/// <summary>A shell search field with the same well, icon and focus ring in every view.</summary>
internal sealed class SearchField : Border
{
    public TextBox Input { get; }

    public SearchField(string placeholder, Control? trailing = null)
    {
        Input = new TextBox
        {
            PlaceholderText = placeholder,
            VerticalAlignment = VerticalAlignment.Center,
            Classes = { "search" },
        };
        var icon = new Glyph(GlyphKind.Search, 16)
        {
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 8, 0),
            IsHitTestVisible = false,
        };
        icon.BindResource(Glyph.ForegroundProperty, "Brush.TextTertiary");
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
        grid.Children.Add(icon);
        Grid.SetColumn(Input, 1);
        grid.Children.Add(Input);
        if (trailing is not null)
        {
            Grid.SetColumn(trailing, 2);
            grid.Children.Add(trailing);
        }

        Height = NotaSize.Search;
        CornerRadius = NotaRadius.Group;
        BorderThickness = new Thickness(1);
        BorderBrush = Brushes.Transparent;
        Padding = new Thickness(9, 0, 10, 0);
        Child = grid;
        this.BindResource(BackgroundProperty, "Brush.Well");
        Input.GotFocus += (_, _) => this.BindResource(BorderBrushProperty, "Brush.Accent");
        Input.LostFocus += (_, _) => BorderBrush = Brushes.Transparent;
    }
}
