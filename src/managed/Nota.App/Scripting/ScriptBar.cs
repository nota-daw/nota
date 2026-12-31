// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// A message bar over the script editor: an icon, the text and its buttons.

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Nota.App.Scripting;

internal static class ScriptBar
{
    /// <summary>A hidden bar; its Tag is the panel of buttons.</summary>
    public static (Border Bar, TextBlock Text) New(GlyphKind icon, IBrush ink, params (string Label, bool Primary, Action Click)[] buttons)
    {
        var text = new TextBlock { FontSize = NotaType.Body, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Foreground = NotaPalette.TextPrimary };
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
        foreach (var (label, primary, click) in buttons)
        {
            var b = new Button { Content = label, Height = 22, Padding = new Thickness(10, 0) };
            if (primary) b.Classes.Add("primary");
            b.Click += (_, _) => click();
            actions.Children.Add(b);
        }
        var g = new Glyph { Kind = icon, Width = 14, Height = 14, Foreground = ink, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
        var dock = new DockPanel();
        DockPanel.SetDock(g, Dock.Left);
        DockPanel.SetDock(actions, Dock.Right);
        dock.Children.Add(g);
        dock.Children.Add(actions);
        dock.Children.Add(text);
        var bar = new Border
        {
            Background = NotaPalette.Wash(ink is SolidColorBrush s ? s : NotaPalette.Warning, 0x22),
            BorderBrush = NotaPalette.Rule, BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(12, 6, 10, 6), Child = dock, IsVisible = false, Tag = actions,
        };
        return (bar, text);
    }
}
