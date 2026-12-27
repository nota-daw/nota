// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;

namespace Nota.App.Generation;

/// <summary>The small pieces the Generate audio panel is put together from.</summary>
internal static class GenerateUi
{
    public static TextBlock Text(string text, IBrush? ink = null, double size = NotaType.Body, FontWeight weight = FontWeight.Normal) => new()
    {
        Text = text, FontSize = size, FontWeight = weight, Foreground = ink ?? NotaPalette.TextPrimary,
        TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center,
    };

    /// <summary>Supporting copy: a note under a control or a button.</summary>
    public static TextBlock Note(string text) => Text(text, NotaPalette.TextTertiary, NotaType.Caption);

    /// <summary>A heading over a control, with something at its right end.</summary>
    public static Control Head(string text, Control? right = null)
    {
        var row = new DockPanel { MinHeight = 20, Margin = new Thickness(0, 0, 0, 4) };
        if (right is not null) row.AddDock(right, Dock.Right);
        row.Children.Add(Text(text, NotaPalette.TextMuted, NotaType.Caption));
        return row;
    }

    /// <summary>One line of the settings: its name and its control.</summary>
    public static Control Row(string name, Control value)
    {
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("62,*"), MinHeight = 26 };
        row.Children.Add(Text(name, NotaPalette.TextMuted));
        Grid.SetColumn(value, 1);
        value.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(value);
        return row;
    }

    public static StackPanel Stack(double spacing, params IEnumerable<Control> children)
    {
        var stack = new StackPanel { Spacing = spacing };
        stack.Children.AddRange(children);
        return stack;
    }

    /// <summary>A quiet button beside a value or a heading.</summary>
    public static Button Small(string text, Action click)
    {
        var b = new Button { Classes = { "chip" }, Content = text, Height = 22, Padding = new Thickness(8, 0), MinWidth = 0, VerticalAlignment = VerticalAlignment.Center };
        b.Click += (_, _) => click();
        return b;
    }

    /// <summary>A chip that is on or off. <paramref name="click"/> decides which.</summary>
    public static ToggleButton Chip(string text, bool on, Action click, double height = NotaSize.Chip)
    {
        var b = new ToggleButton { Classes = { "chip" }, Content = text, IsChecked = on, Height = height, Padding = new Thickness(9, 0), MinWidth = 0, VerticalAlignment = VerticalAlignment.Center };
        b.Click += (_, _) => click();
        return b;
    }

    public static Button Primary(string text, Action click, bool enabled = true)
    {
        var b = new Button
        {
            Classes = { "primary" }, Content = text, Height = 32, FontSize = NotaType.Heading, IsEnabled = enabled,
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center,
        };
        b.Click += (_, _) => click();
        return b;
    }

    public static TextBox Field(string text, string name, int lines, string watermark = "")
    {
        var box = new TextBox
        {
            Classes = { "field" }, Text = text, PlaceholderText = watermark, AcceptsReturn = lines > 1, TextWrapping = lines > 1 ? TextWrapping.Wrap : TextWrapping.NoWrap,
            FontSize = NotaType.Body, MinWidth = 0, VerticalContentAlignment = lines > 1 ? VerticalAlignment.Top : VerticalAlignment.Center,
        };
        if (lines > 1) { box.Height = 18 + lines * 16; box.Padding = new Thickness(9, 8); }
        Avalonia.Automation.AutomationProperties.SetName(box, name);
        return box;
    }

    public static Control Line() => new Border { Height = 1, Background = NotaPalette.Rule };

    public static string Gigabytes(long bytes) => NotaNum.Unit(bytes / (double)(1L << 30), "0.0", "GB");
}
