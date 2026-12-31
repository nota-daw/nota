// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Media;

namespace Nota.UI;

/// <summary>A shell search field with the same well, icon and focus ring in every view.</summary>
public sealed class SearchField : Border
{
    /// <summary>What the user typed.</summary>
    public static readonly StyledProperty<string?> TextProperty =
        AvaloniaProperty.Register<SearchField, string?>(nameof(Text), defaultBindingMode: BindingMode.TwoWay);

    /// <summary>The hint shown while the field is empty.</summary>
    public static readonly StyledProperty<string?> PlaceholderProperty = AvaloniaProperty.Register<SearchField, string?>(nameof(Placeholder));

    /// <summary>What the user typed.</summary>
    public string? Text { get => GetValue(TextProperty); set => SetValue(TextProperty, value); }

    /// <summary>The hint shown while the field is empty.</summary>
    public string? Placeholder { get => GetValue(PlaceholderProperty); set => SetValue(PlaceholderProperty, value); }

    /// <summary>The text box inside.</summary>
    public TextBox Input { get; }

    /// <summary>An empty field without a hint.</summary>
    public SearchField() : this("") { }

    /// <summary>A field with a hint and, on the right, <paramref name="trailing"/>.</summary>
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
        if (placeholder.Length > 0) Placeholder = placeholder;
        Input.PropertyChanged += (_, e) => { if (e.Property == TextBox.TextProperty && Text != Input.Text) SetCurrentValue(TextProperty, Input.Text); };
    }

    /// <inheritdoc/>
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (Input is null) return;   // a default set by the base constructor
        if (change.Property == TextProperty && Input.Text != Text) Input.Text = Text;
        else if (change.Property == PlaceholderProperty) Input.PlaceholderText = Placeholder;
    }
}
