// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// A device patch's parameters (specs/127 T130): one row each — its name in the patch (the
// Parameters box's output and the knob's label), its range and default, and its unit — with Add
// and a remove button per row. A row is confirmed when a field loses focus; every change is one
// undo step of the patch. A name that cannot be used is kept as typed and the patch says why.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Nota.Application.Localization;
using Nota.Application.Patches;

namespace Nota.App.CustomDevices;

internal sealed class DevicePatchParams : Border
{
    private readonly Func<IReadOnlyList<PatchParam>> _get;
    private readonly Action<IReadOnlyList<PatchParam>> _set;
    private readonly StackPanel _rows = new() { Spacing = 3 };

    public DevicePatchParams(Func<IReadOnlyList<PatchParam>> get, Action<IReadOnlyList<PatchParam>> set)
    {
        _get = get;
        _set = set;
        BorderBrush = NotaPalette.Rule;
        BorderThickness = new Thickness(0, 1, 0, 0);
        Padding = new Thickness(12, 8, 8, 10);
        var title = new TextBlock { Text = Loc.T("patch.device.params"), FontSize = NotaType.Caption, Foreground = NotaPalette.TextTertiary, VerticalAlignment = VerticalAlignment.Center };
        var plus = new Glyph(GlyphKind.Plus, 12) { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 0) };
        plus.BindResource(Glyph.ForegroundProperty, "Brush.TextSecondary");
        var add = new Button
        {
            Classes = { "ghost" }, Padding = new Thickness(6, 2),
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Children = { plus, new TextBlock { Text = Loc.T("patch.device.param_add"), FontSize = NotaType.Caption, Foreground = NotaPalette.TextSecondary, VerticalAlignment = VerticalAlignment.Center } },
            },
        };
        ToolTip.SetTip(add, Loc.T("patch.device.param_add_tip"));
        add.Click += (_, _) => Add();
        var head = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { title, add }, Margin = new Thickness(0, 0, 0, 4) };
        Grid.SetColumn(add, 1);
        // No scroller of its own: the inspector scrolls, and one inside it would scroll twice.
        Child = new StackPanel { Children = { head, Columns(), _rows } };
    }

    public void Refresh()
    {
        _rows.Children.Clear();
        var all = _get();
        for (int i = 0; i < all.Count; i++) _rows.Children.Add(Row(all, i));
        if (all.Count == 0)
            _rows.Children.Add(new TextBlock { Text = Loc.T("patch.device.params_none"), FontSize = NotaType.Caption, Foreground = NotaPalette.TextTertiary, Margin = new Thickness(0, 4) });
    }

    // The column names over the rows, in the rows' own grid so they line up.
    private static Control Columns()
    {
        var g = RowGrid();
        g.Margin = new Thickness(0, 0, 0, 2);
        string[] names = [Loc.T("patch.device.col_name"), Loc.T("patch.device.col_min"), Loc.T("patch.device.col_max"), Loc.T("patch.device.col_default"), Loc.T("patch.device.col_unit")];
        for (int i = 0; i < names.Length; i++)
        {
            var t = new TextBlock { Text = names[i], FontSize = NotaType.Caption, Foreground = NotaPalette.TextTertiary, Margin = new Thickness(4, 0, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
            Grid.SetColumn(t, i);
            g.Children.Add(t);
        }
        var spacer = new Border { Width = 18 };   // over the remove buttons
        Grid.SetColumn(spacer, names.Length);
        g.Children.Add(spacer);
        return g;
    }

    private static Grid RowGrid() => new() { ColumnDefinitions = new ColumnDefinitions("*,40,40,50,40,Auto"), ColumnSpacing = 3 };

    private void Add()
    {
        var all = _get().ToList();
        string id = "p1";
        for (int n = 2; all.Any(p => p.Id == id); n++) id = "p" + n;
        all.Add(new PatchParam(id, id, 0, 1, 0.5, "%", "linear", []));
        _set(all);
    }

    private Control Row(IReadOnlyList<PatchParam> all, int index)
    {
        var p = all[index];
        var name = Field(p.Id, Loc.T("patch.device.param_name"));
        var min = Field(Num(p.Min), Loc.T("patch.device.param_min"));
        var max = Field(Num(p.Max), Loc.T("patch.device.param_max"));
        var def = Field(Num(p.Default), Loc.T("patch.device.param_default"));
        var unit = Field(p.Unit, Loc.T("patch.device.param_unit"));
        var remove = new Button { Content = new Glyph { Kind = GlyphKind.Close, Width = 12, Height = 12 }, Classes = { "ghost" }, Padding = new Thickness(3), Width = 18 };
        ToolTip.SetTip(remove, Loc.T("patch.device.param_remove"));
        remove.Click += (_, _) => _set(all.Where((_, i) => i != index).ToList());
        void Confirm()
        {
            var next = p with
            {
                Id = (name.Text ?? "").Trim(),
                Name = (name.Text ?? "").Trim(),
                Min = Parse(min.Text, p.Min),
                Max = Parse(max.Text, p.Max),
                Default = Parse(def.Text, p.Default),
                Unit = (unit.Text ?? "").Trim(),
            };
            if (next == p) return;
            _set(all.Select((x, i) => i == index ? next : x).ToList());
        }
        foreach (var f in new[] { name, min, max, def, unit }) f.LostFocus += (_, _) => Confirm();
        var g = RowGrid();
        Control[] cells = [name, min, max, def, unit, remove];
        for (int i = 0; i < cells.Length; i++)
        {
            Grid.SetColumn(cells[i], i);
            g.Children.Add(cells[i]);
        }
        return g;
    }

    private static TextBox Field(string text, string tip)
    {
        // MinWidth 0: the theme's text box is at least 64 wide, which would spill over the next column.
        var t = new TextBox { Text = text, FontSize = NotaType.Caption, MinHeight = 18, Height = 18, MinWidth = 0, Padding = new Thickness(4, 0), Classes = { "field" } };
        ToolTip.SetTip(t, tip);
        return t;
    }

    private static string Num(double v) => v.ToString("0.###");   // the display culture: a point and a true minus

    private static double Parse(string? text, double fallback) =>
        double.TryParse((text ?? "").Replace('−', '-'), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && double.IsFinite(d) ? d : fallback;
}
