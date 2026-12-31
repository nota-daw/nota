// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace Nota.UI.Showcase.Pages;

/// <summary>Parts that several pages use.</summary>
internal static class Common
{
    public static TextBlock Heading(string text)
    {
        var heading = Kit.Text(text, "TextHeading", 12, FontWeight.SemiBold);
        heading.Margin = new Thickness(0, 12, 0, -6);
        return heading;
    }

    /// <summary>Run <paramref name="read"/> when the control comes on screen and after every theme change.</summary>
    public static void WhileWorn(Control control, Action read)
    {
        void Worn(object? sender, EventArgs e) => read();
        control.AttachedToVisualTree += (_, _) => { App.Look.Worn += Worn; read(); };
        control.DetachedFromVisualTree += (_, _) => App.Look.Worn -= Worn;
    }

    /// <summary>A card per built-in theme, drawn in that theme's own colours. A click puts it on.</summary>
    public static Control ThemeCards() => Kit.Cards(NotaThemes.BuiltIn.Select(theme =>
    {
        var bars = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*,*,*,*"), ColumnSpacing = 6, Margin = new Thickness(10), Height = 54 };
        (string Key, double Height)[] shown = [("Panel", 54), ("SurfaceRaised", 43), ("Accent", 30), ("TextPrimary", 19), ("Track4", 35)];
        for (int i = 0; i < shown.Length; i++)
        {
            var bar = new Border { Height = shown[i].Height, VerticalAlignment = VerticalAlignment.Bottom, CornerRadius = new CornerRadius(4), Background = new SolidColorBrush(theme[shown[i].Key]) };
            Grid.SetColumn(bar, i);
            bars.Children.Add(bar);
        }
        var kind = Kit.Text(theme.IsDark ? "Dark" : "Light", "TextTertiary");
        DockPanel.SetDock(kind, Dock.Right);
        var label = new DockPanel { Margin = new Thickness(10, 7), Children = { kind, Kit.Text(theme.Name) } };
        var frame = Kit.Panel(new StackPanel { Children = { new Border { Child = bars, Background = new SolidColorBrush(theme["BgApp"]) }, label } });
        var card = new Button { HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch, Height = double.NaN, Padding = default, HorizontalContentAlignment = HorizontalAlignment.Stretch, Content = frame }.Class("ghost");
        card.Click += (_, _) => App.Look.Theme = theme.Id;
        WhileWorn(card, () => frame.Res(Border.BorderBrushProperty, App.Look.Theme == theme.Id ? "Brush.TextPrimary" : "Brush.Seam"));
        return (Control)card;
    }).ToArray());

    /// <summary>A pan from −1 to 1, as Nota writes it: "C", "24L", "50R".</summary>
    public static string Pan(double v) => Math.Round(Math.Abs(v) * 50) is var amount && amount == 0 ? "C" : amount + (v < 0 ? "L" : "R");

    /// <summary>A segment group: exactly one option is picked.</summary>
    public static Border Segments(string[] options, int current, int disabled = -1, Action<int>? picked = null)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        for (int i = 0; i < options.Length; i++)
        {
            var cell = new ToggleButton { Content = options[i], IsChecked = i == current, IsEnabled = i != disabled }.Class("seg");
            int index = i;
            cell.Click += (_, _) =>
            {
                picked?.Invoke(index);
                foreach (var other in row.Children.OfType<ToggleButton>()) other.IsChecked = other == cell;
            };
            row.Children.Add(cell);
        }
        return new Border { Child = row, HorizontalAlignment = HorizontalAlignment.Left }.Class("segmented");
    }
}
