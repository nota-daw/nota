// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Nota.App;

internal static class DspVisuals
{
    public static TextBlock Label(string text = "", double size = 12, bool strong = false) => new()
    {
        Text = text, FontSize = size, VerticalAlignment = VerticalAlignment.Center,
        Foreground = strong ? NotaPalette.TextHeading : NotaPalette.TextSecondary,
        FontWeight = strong ? FontWeight.SemiBold : FontWeight.Normal,
    };

    public static Grid Row(string columns, params Control[] cells)
    {
        var row = new Grid { ColumnDefinitions = new(columns), ColumnSpacing = 10 };
        for (int i = 0; i < cells.Length; i++)
        {
            Grid.SetColumn(cells[i], i);
            row.Children.Add(cells[i]);
        }
        return row;
    }

    public static Border Card(params Control[] controls)
    {
        var stack = new StackPanel { Spacing = 10 };
        foreach (var item in controls) stack.Children.Add(item);
        return new Border
        {
            Child = stack, CornerRadius = NotaRadius.Card, Background = NotaPalette.SurfaceInset,
            Padding = new Thickness(14, 12),
        };
    }

    public static Button ActionButton(string title, Action? action = null)
    {
        var button = new Button
        {
            Content = title, Focusable = true, IsTabStop = true, Height = 30, Padding = new Thickness(10, 0),
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center,
        };
        if (action != null) button.Click += (_, _) => action();
        return button;
    }

    public static Button Icon(string title, GlyphKind glyph, Action action)
    {
        var button = ActionButton(title, action);
        button.Content = new Glyph(glyph, 14);
        button.Classes.Add("ghost");
        ToolTip.SetTip(button, title);
        AutomationProperties.SetName(button, title);
        return button;
    }

    internal sealed class UsageBar : Control
    {
        private double _primary, _secondary;
        private IBrush _ink = NotaPalette.Teal;
        public UsageBar()
        {
            Height = 7;
            VerticalAlignment = VerticalAlignment.Center;
        }

        public void Show(double? percent, IBrush ink, double secondary = 0)
        {
            _primary = Math.Clamp(percent ?? 0, 0, 100);
            _secondary = Math.Clamp(secondary, 0, 100);
            _ink = ink;
            InvalidateVisual();
        }

        public override void Render(DrawingContext context)
        {
            void Segment(double percent, IBrush brush)
            {
                if (percent > 0)
                    context.DrawRectangle(brush, null, new Rect(0, 0, Bounds.Width * percent / 100, Bounds.Height), 3, 3);
            }
            Segment(100, NotaPalette.WellTrack);
            Segment(_secondary, NotaPalette.Steel);
            Segment(_primary, _ink);
        }
    }
}
