// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Nota.Presentation.Devices;
using static Nota.App.DeviceCardKit;

namespace Nota.App;

/// <summary>A device card's tab bar over the page it shows, with optional read-outs on the right
/// of the bar (Ceiling, Auto Filter). <see cref="DeviceTabs"/> holds the selection; a pick paints
/// the bar, swaps the page and then calls the device, in that order. The frame listens only to its
/// own model and buttons, so the card's controls take every handler with them when it goes.</summary>
internal static class DeviceTabFrame
{
    internal static Control Build(DeviceTabs tabs, ContentControl host, Func<int, Control> page, Action<int>? changed, Control? extras)
    {
        var buttons = new Border[tabs.Tabs.Count];
        void Paint()
        {
            for (int i = 0; i < buttons.Length; i++)
            {
                bool on = i == tabs.Selected;
                buttons[i].Background = on ? Card2 : Brushes.Transparent;
                buttons[i].BorderBrush = on ? Brass : Brushes.Transparent;
                var label = (TextBlock)buttons[i].Child!;
                label.Foreground = on ? NotaPalette.TextPrimary : TextTertiary;
                label.FontWeight = on ? FontWeight.SemiBold : FontWeight.Normal;
            }
        }
        var bar = new StackPanel { Orientation = Orientation.Horizontal };
        for (int i = 0; i < buttons.Length; i++)
        {
            int index = i;
            var button = new Border
            {
                Padding = new Thickness(9, 0), BorderThickness = new Thickness(0, 0, 0, 2), BorderBrush = Brushes.Transparent, Cursor = new Cursor(StandardCursorType.Hand),
                Child = new TextBlock { Text = tabs.Tabs[i], FontSize = 9, Foreground = TextTertiary, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center },
            };
            button.PointerPressed += (_, _) => tabs.Select(index);
            buttons[i] = button;
            bar.Children.Add(button);
        }
        tabs.Changed += index =>
        {
            Paint();
            host.Content = page(index);
            changed?.Invoke(index);
        };

        var barDock = new DockPanel { Height = 20, LastChildFill = false };
        if (extras != null)
        {
            var right = new Border { Padding = new Thickness(0, 0, 8, 0), Child = extras };
            DockPanel.SetDock(right, Dock.Right);
            barDock.Children.Add(right);
        }
        DockPanel.SetDock(bar, Dock.Left);
        barDock.Children.Add(bar);
        var barBorder = new Border { BorderBrush = BorderDef, BorderThickness = new Thickness(0, 0, 0, 1), Child = barDock };
        DockPanel.SetDock(barBorder, Dock.Top);
        Paint();
        host.Content = page(tabs.Selected);
        return new DockPanel { LastChildFill = true, Children = { barBorder, host } };
    }
}
