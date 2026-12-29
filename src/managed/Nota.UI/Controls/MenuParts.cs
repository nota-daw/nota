// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace Nota.UI;

/// <summary>The parts of a context menu: items with an icon, a shortcut, a value or a switch, and the rows that a
/// plain menu item cannot show.</summary>
public static partial class MenuParts
{
    /// <summary>A menu icon. Its ink inherits the item's foreground, so it follows hover and
    /// disabled like the label does.</summary>
    public static Control Icon(GlyphKind kind) => new Glyph(kind, 11);

    /// <summary>A command with its icon and shortcut. The shortcut is only shown: the app handles the key itself.</summary>
    public static MenuItem Item(string header, GlyphKind? icon = null, Action? click = null,
                                KeyGesture? gesture = null, bool enabled = true)
    {
        var mi = new MenuItem { Header = header, IsEnabled = enabled, InputGesture = gesture };
        if (icon is { } k) mi.Icon = Icon(k);
        if (click is not null) mi.Click += (_, _) => click();
        return mi;
    }

    /// <summary>A destructive command (delete, remove, clear, discard): danger ink at rest,
    /// the usual accent fill while highlighted. It belongs in the menu's last group.</summary>
    public static MenuItem Danger(string header, GlyphKind? icon, Action click,
                                  KeyGesture? gesture = null, bool enabled = true)
    {
        var mi = Item(header, icon, click, gesture, enabled);
        mi.Classes.Add("danger");
        return mi;
    }

    /// <summary>A submenu item that shows its current choice in muted ink before the caret
    /// ("Record input   In 1–2 ›"); the caller adds the choices to <c>Items</c>.</summary>
    public static MenuItem ValueItem(string header, GlyphKind? icon, string value)
    {
        var mi = Item(header, icon);
        MenuTrailing.SetContent(mi, value);
        return mi;
    }

    /// <summary>Adds groups to a menu with a rule between non-empty ones, so callers can pass
    /// groups that may come out empty without leaving doubled or trailing separators.</summary>
    public static void AddGroups(ItemCollection items, params IEnumerable<Control>?[] groups)
    {
        foreach (var g in groups)
        {
            if (g is null) continue;
            var list = g.ToList();
            if (list.Count == 0) continue;
            if (items.Count > 0 && items[^1] is not Separator) items.Add(new Separator());
            foreach (var c in list) items.Add(c);
        }
    }

    /// <summary>The object a menu acts on, named at its top: colour chip (when it has one),
    /// name in the heading weight, and a muted mono badge with its type and position or count
    /// ("Audio · 3", "3 tracks"). Not interactive.</summary>
    public static MenuItem Header(string name, IBrush? colour, string badge)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), MinHeight = 28 };
        if (colour is not null)
            grid.Children.Add(new Border
            {
                Width = 8, Height = 8, CornerRadius = NotaRadius.Cell, Background = colour,
                Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center,
            });
        var title = new TextBlock
        {
            Text = name, FontWeight = FontWeight.SemiBold, FontSize = NotaType.Name,
            Foreground = NotaPalette.TextHeading, TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
        };
        Grid.SetColumn(title, 1);
        grid.Children.Add(title);
        if (badge.Length > 0)
        {
            var tag = new TextBlock
            {
                Text = badge, FontFamily = NotaFonts.ValuesFamily, FontSize = NotaType.Value,
                Foreground = NotaPalette.TextTertiary, Margin = new Thickness(12, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
            };
            Grid.SetColumn(tag, 2);
            grid.Children.Add(tag);
        }
        var mi = new MenuItem { Header = grid, IsHitTestVisible = false, Focusable = false, IsEnabled = false };
        mi.Classes.Add("inline");
        return mi;
    }
}
