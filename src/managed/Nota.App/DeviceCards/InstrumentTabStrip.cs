// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Nota.Presentation.Devices;
using static Nota.App.DeviceCardKit;

namespace Nota.App;

/// <summary>Instrument pages stay mounted. The card supplies its hint and owns its readouts.</summary>
internal static class InstrumentTabStrip
{
    internal static Grid Build(DeviceTabs tabs, Control[] bodies, TextBlock hint, double height, Action refresh)
    {
        var tabCells = new Border[tabs.Tabs.Count];
        var tabTexts = new TextBlock[tabs.Tabs.Count];
        var tabRow = new StackPanel { Orientation = Orientation.Horizontal };
        for (int i = 0; i < tabs.Tabs.Count; i++)
        {
            int iv = i;
            var tb = new TextBlock { Text = tabs.Tabs[i], FontSize = NotaType.DeviceSection, VerticalAlignment = VerticalAlignment.Center };
            var cell = new Border
            {
                Padding = new Thickness(8, 0), BorderThickness = new Thickness(0, 0, 0, 2),
                Cursor = new Cursor(StandardCursorType.Hand), Child = tb,
            };
            cell.PointerPressed += (_, e) =>
            {
                if (!e.GetCurrentPoint(cell).Properties.IsLeftButtonPressed) return;
                tabs.Select(iv); e.Handled = true;
            };
            tabCells[i] = cell; tabTexts[i] = tb; tabRow.Children.Add(cell);
        }
        var tabStrip = new Grid { Height = height, ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        tabStrip.Children.Add(tabRow);
        Grid.SetColumn(hint, 1); tabStrip.Children.Add(hint);

        tabs.Changed += selected =>
        {
            for (int i = 0; i < tabs.Tabs.Count; i++)
            {
                bool on = i == selected;
                tabCells[i].Background = on ? NotaPalette.SurfaceRaised : Brushes.Transparent;
                tabCells[i].BorderBrush = on ? Brass : Brushes.Transparent;
                tabTexts[i].Foreground = on ? TextPrimary : TextTertiary;
                tabTexts[i].FontWeight = on ? FontWeight.SemiBold : FontWeight.Normal;
                bodies[i].IsVisible = on;
            }
            refresh();
        };
        return tabStrip;
    }
}
