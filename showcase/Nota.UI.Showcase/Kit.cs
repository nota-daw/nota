// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;

namespace Nota.UI.Showcase;

/// <summary>Small builders the pages share.</summary>
internal static class Kit
{
    /// <summary>Follow a theme resource, now and after every theme change.</summary>
    public static T Res<T>(this T control, AvaloniaProperty property, string key) where T : Control
    {
        control.Bind(property, control.GetResourceObservable(key));
        return control;
    }

    public static T Class<T>(this T control, params string[] classes) where T : Control
    {
        control.Classes.AddRange(classes);
        return control;
    }

    /// <summary>Hold a control in a state that needs a pointer or the keyboard, for the row of states.</summary>
    public static T In<T>(this T control, params string[] pseudoClasses) where T : Control
    {
        foreach (var name in pseudoClasses) ((IPseudoClasses)control.Classes).Set(name, true);
        return control.Still();
    }

    /// <summary>A picture of a control: it takes no pointer and no focus.</summary>
    public static T Still<T>(this T control) where T : Control
    {
        control.IsHitTestVisible = false;
        control.Focusable = false;
        return control;
    }

    public static T Off<T>(this T control) where T : Control
    {
        control.IsEnabled = false;
        return control;
    }

    public static TextBlock Text(string text, string ink = "TextPrimary", double size = 11, FontWeight weight = FontWeight.Normal) =>
        new TextBlock { Text = text, FontSize = size, FontWeight = weight, VerticalAlignment = VerticalAlignment.Center }
            .Res(TextBlock.ForegroundProperty, "Brush." + ink);

    public static StackPanel Row(double gap, params Control[] children) => Stack(Orientation.Horizontal, gap, children);

    public static StackPanel Column(double gap, params Control[] children) => Stack(Orientation.Vertical, gap, children);

    public static WrapPanel Wrap(double gap, params Control[] children)
    {
        var panel = new WrapPanel { ItemSpacing = gap, LineSpacing = gap };
        panel.Children.AddRange(children);
        return panel;
    }

    /// <summary>Cards of one width that fill the row: at least 196 wide, and two in a row on a phone.</summary>
    public static Panel Cards(params Control[] children)
    {
        var panel = new CardGrid();
        panel.Children.AddRange(children);
        return panel;
    }

    private sealed class CardGrid : Panel
    {
        private const double Gap = 10, Least = 196;

        private static (int Columns, double Width) Fit(double width)
        {
            int columns = Math.Max(2, (int)((width + Gap) / (Least + Gap)));
            return (columns, Math.Max(0, (width - Gap * (columns - 1)) / columns));   // no width yet: Android lays out once before the screen has a size
        }

        protected override Size MeasureOverride(Size available)
        {
            double width = double.IsInfinity(available.Width) ? Least * 2 + Gap : available.Width;
            var (columns, card) = Fit(width);
            foreach (var child in Children) child.Measure(new Size(card, double.PositiveInfinity));
            return new Size(width, Rows(columns).Sum(r => r + Gap) - (Children.Count > 0 ? Gap : 0));
        }

        protected override Size ArrangeOverride(Size final)
        {
            var (columns, card) = Fit(final.Width);
            double y = 0;
            int i = 0;
            foreach (double height in Rows(columns).ToArray())
            {
                for (int column = 0; column < columns && i < Children.Count; column++, i++)
                    Children[i].Arrange(new Rect(column * (card + Gap), y, card, height));
                y += height + Gap;
            }
            return final;
        }

        private IEnumerable<double> Rows(int columns) => Children.Chunk(columns).Select(row => row.Max(c => c.DesiredSize.Height));
    }

    /// <summary>A panel on the page: the ground, a seam around it and the group's corners.</summary>
    public static Border Panel(Control child, double padding = 0) =>
        new Border { Child = child, Padding = new Thickness(padding), ClipToBounds = true, BorderThickness = new Thickness(1) }
            .Res(Border.BackgroundProperty, "Brush.Panel").Res(Border.BorderBrushProperty, "Brush.Seam").Res(Border.CornerRadiusProperty, "Radius.Group");

    /// <summary>A section of a device card.</summary>
    public static Border Device(Control child) => new Border { Child = child, Padding = new Thickness(12, 10) }
        .Res(Border.BackgroundProperty, "Brush.DeviceSection").Res(Border.CornerRadiusProperty, "Radius.Group").Res(Border.BoxShadowProperty, "Shadow.Section");

    /// <summary>A table whose first row is the heading.</summary>
    public static Control Table(string columns, string[] heading, IEnumerable<Control[]> rows)
    {
        var table = new StackPanel();
        void Add(IEnumerable<Control> cells, bool last)
        {
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions(columns) };
            int column = 0;
            foreach (var cell in cells)
            {
                if (cell is not Border) cell.Margin = new Thickness(10, 8);
                Grid.SetColumn(cell, column++);
                grid.Children.Add(cell);
            }
            table.Children.Add(new Border { Child = grid, BorderThickness = new Thickness(0, 0, 0, last ? 0 : 1) }
                .Res(Border.BorderBrushProperty, "Brush.GridBeat"));
        }
        var all = rows.ToList();
        Add(heading.Select(h => (Control)Text(h, "TextDisabled", 9.5)), false);
        for (int i = 0; i < all.Count; i++) Add(all[i], i == all.Count - 1);
        // A narrow window scrolls the table sideways; no column is cut off.
        return Panel(new ScrollViewer { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = table });
    }

    private static StackPanel Stack(Orientation orientation, double gap, Control[] children)
    {
        var panel = new StackPanel { Orientation = orientation, Spacing = gap };
        panel.Children.AddRange(children);
        return panel;
    }
}
