// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using MeterMarker = Nota.Engine.MeterMarker;
using Nota.Application.Localization;
using Nota.Presentation;

namespace Nota.App;

internal static class MetronomeOptions
{
    internal const double MetronomeLabelW = 72;
    // ---- Shared form pieces -------------------------------------------------------------

    /// <summary>A form of labelled rows: the label in ink 3 on the left, the control on the right.</summary>
    private static Grid MetronomeForm(params (string Label, Control Control)[] rows)
    {
        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions($"{MetronomeLabelW.ToString(NotaNum.Culture)},*"),
            ColumnSpacing = 8, RowSpacing = NotaSpace.Tile,
        };
        for (int i = 0; i < rows.Length; i++)
        {
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var label = new TextBlock { Text = rows[i].Label, Classes = { "CellLabel" }, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetRow(label, i);
            Grid.SetRow(rows[i].Control, i);
            Grid.SetColumn(rows[i].Control, 1);
            grid.Children.Add(label);
            grid.Children.Add(rows[i].Control);
        }
        return grid;
    }

    private static NumericUpDown MetronomeCountField(int value, int maximum) => new()
    {
        Minimum = 1, Maximum = maximum, Value = Math.Clamp(value, 1, maximum), Increment = 1, FormatString = "0",
        Width = 52, ShowButtonSpinner = false, HorizontalAlignment = HorizontalAlignment.Left, Classes = { "field" },
    };

    internal static TextBlock MetronomeAlert(string text) => new()
    {
        Text = text, Classes = { "Caption", "alert" }, IsVisible = false, TextWrapping = TextWrapping.Wrap,
    };

    // ---- Options: count-in and grid accents ---------------------------------------------

    internal static Control Build(MainWindowViewModel vm, MeterMarker marker, Func<int, int, uint, bool> applyGrid)
    {
        int[] bars = [0, 1, 2, 4];
        var choices = new ComboBox
        {
            ItemsSource = new[]
            {
                Loc.T("metronome.count_in_off"), Loc.T("metronome.count_in_one"),
                Loc.F("metronome.count_in_bars", 2), Loc.F("metronome.count_in_bars", 4),
            },
            SelectedIndex = Array.IndexOf(bars, vm.Transport.CountInBars),
            MinWidth = 120, HorizontalAlignment = HorizontalAlignment.Left,
        };
        choices.SelectionChanged += (_, _) =>
        {
            if (choices.SelectedIndex < 0) return;
            vm.Transport.CountInBars = bars[choices.SelectedIndex];
            vm.Settings.Current.CountInBars = vm.Transport.CountInBars;
            vm.Settings.Save();
        };
        return new StackPanel
        {
            Spacing = 12,
            Children = { MetronomeForm((Loc.T("metronome.count_in"), choices)), BuildGridAccentEditor(marker, applyGrid) },
        };
    }

    private static Control BuildGridAccentEditor(MeterMarker marker, Func<int, int, uint, bool> apply)
    {
        var count = MetronomeCountField(marker.GridCount > 0 ? marker.GridCount : marker.Numerator, 32);
        var columns = new WrapPanel { ItemSpacing = 4, LineSpacing = 4 };
        var invalid = MetronomeAlert(Loc.T("metronome.region_changed"));
        var clear = new Button { Content = Loc.T("metronome.clear_grid_accents"), Classes = { "ghost" } };
        uint accents = marker.GridAccents;

        int Subdivisions() => (int)(count.Value ?? 1);
        void Apply()
        {
            invalid.IsVisible = !apply(marker.Bar, Subdivisions(), accents);
            clear.IsVisible = accents != 0;
        }
        void Rebuild()
        {
            columns.Children.Clear();
            for (int i = 0; i < Subdivisions(); i++)
            {
                uint bit = 1u << i;
                var button = new ToggleButton
                {
                    Content = (i + 1).ToString(NotaNum.Culture),
                    IsChecked = (accents & bit) != 0,
                    Classes = { "chip" }, MinWidth = 26, Padding = new Thickness(0),
                    HorizontalContentAlignment = HorizontalAlignment.Center,
                };
                var name = Loc.F("metronome.grid_accent_at", i + 1);
                Avalonia.Automation.AutomationProperties.SetName(button, name);
                ToolTip.SetTip(button, name);
                button.Click += (_, _) =>
                {
                    accents = button.IsChecked == true ? accents | bit : accents & ~bit;
                    Apply();
                };
                columns.Children.Add(button);
            }
        }
        count.ValueChanged += (_, _) =>
        {
            accents &= uint.MaxValue >> (32 - Subdivisions());
            Rebuild();
            Apply();
        };
        clear.Click += (_, _) =>
        {
            accents = 0;
            Rebuild();
            Apply();
        };
        Rebuild();
        clear.IsVisible = accents != 0;   // only when there is something to clear

        var heading = new TextBlock { Text = Loc.T("metronome.grid_accents"), Classes = { "SectionLabel" }, VerticalAlignment = VerticalAlignment.Center };
        clear.HorizontalAlignment = HorizontalAlignment.Right;
        Grid.SetColumn(clear, 1);
        return new StackPanel
        {
            Spacing = NotaSpace.Tile,
            Children =
            {
                new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { heading, clear } },
                MetronomeForm((Loc.T("metronome.grid_subdivisions"), count)),
                columns,
                new TextBlock { Text = Loc.T("metronome.grid_accents_hint"), Classes = { "CellLabel" }, TextWrapping = TextWrapping.Wrap },
                invalid,
            },
        };
    }
}
