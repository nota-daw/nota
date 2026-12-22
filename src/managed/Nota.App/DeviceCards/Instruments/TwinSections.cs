// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using static Nota.App.DeviceCardKit;

namespace Nota.App;

internal static class TwinSections
{
    internal static TextBlock Cap(string t) => new()
    {
        Text = NotaText.Label(t), FontSize = NotaType.KnobLabel, FontWeight = FontWeight.Medium,
        Foreground = TextTertiary, VerticalAlignment = VerticalAlignment.Center,
    };
    internal static TextBlock Title(string t) => new()
    {
        Text = NotaText.Label(t), FontSize = NotaType.DeviceSection, FontWeight = FontWeight.SemiBold,
        Foreground = NotaPalette.TextMuted, VerticalAlignment = VerticalAlignment.Center,
    };

    internal static StackPanel Row(params Control[] cells)
    {
        var p = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, HorizontalAlignment = HorizontalAlignment.Center };
        foreach (var c in cells) p.Children.Add(c);
        return p;
    }

    // A section of a tab: title (and an optional control at its right) on a 16 px header row,
    // over rows. `w` fixes its width; 0 lets it take what the tab has left (the last one).
    internal static Control Island(string title, Control? head, double w, params Control[] rows)
    {
        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Height = 16 };
        header.Children.Add(Title(title));
        if (head is not null) { head.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(head, 1); header.Children.Add(head); }
        var stack = new StackPanel { Spacing = 4, Margin = new Thickness(8, 5, 8, 4) };
        stack.Children.Add(header);
        foreach (var r in rows) stack.Children.Add(r);
        var s = Section(stack);
        if (w > 0) s.Width = w;
        return s;
    }
    // A tab's sections side by side, butted on their rules; the last one fills.
    internal static DockPanel Chain(params Control[] islands)
    {
        var p = new DockPanel { LastChildFill = true };
        foreach (var c in islands) { DockPanel.SetDock(c, Dock.Left); p.Children.Add(c); }
        return p;
    }
    // A row that keeps a fixed height, so the rows after it line up across sections.
    internal static Control Fixed(double h, Control? c = null) => new Border { Height = h, Child = c, VerticalAlignment = VerticalAlignment.Top };
}
