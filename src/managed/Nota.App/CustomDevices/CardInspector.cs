// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The Card view's right column (specs/127 T131): the picked control — the parameter or tap it
// shows, its label, a knob's size and whether its value shows, its place and size — or, with
// nothing picked, the card itself and Arrange the parameters. Every change goes through the
// designer, one undo step each.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Nota.Application;
using Nota.Application.Localization;
using Nota.Application.Patches;

namespace Nota.App.CustomDevices;

internal sealed class CardInspector : Border
{
    private readonly StackPanel _inspector = new() { Spacing = 2 };
    private readonly Func<IReadOnlyList<CardControl>> _controls;
    private readonly Func<List<CustomParamView>> _params;
    private readonly Action<Func<CardControl, CardControl>> _change;
    private readonly Action _remove;
    private readonly Action<List<CardControl>, int> _commit;

    public CardInspector(Func<IReadOnlyList<CardControl>> controls, Func<List<CustomParamView>> parameters,
        Action<Func<CardControl, CardControl>> change, Action remove, Action<List<CardControl>, int> commit)
    {
        _controls = controls;
        _params = parameters;
        _change = change;
        _remove = remove;
        _commit = commit;
        Width = 236;
        BorderBrush = NotaPalette.Seam;
        BorderThickness = new Thickness(1, 0, 0, 0);
        Background = NotaPalette.Panel;
        Child = new ScrollViewer { Content = _inspector, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
    }

    /// <summary>Show the control at this index (−1: the card itself).</summary>
    public void Show(int selected)
    {
        _inspector.Children.Clear();
        var controls = _controls();
        if (selected < 0 || selected >= controls.Count)
        {
            Heading(Loc.T("patch.card.title"), Loc.T("patch.card.hint"));
            var arrange = new Button { Content = Loc.T("patch.card.arrange"), Classes = { "ghost" }, Margin = new Thickness(12, 6) };
            ToolTip.SetTip(arrange, Loc.T("patch.card.arrange_tip"));
            arrange.Click += (_, _) =>
            {
                var ps = _params();
                _commit(FreeCard.Arrange(null, ps.Select(p => (p.Name, p.Kind, p.Choices?.Count ?? 0)).ToList()), -1);
            };
            _inspector.Children.Add(arrange);
            return;
        }
        var c = controls[selected];
        Heading(TypeName(c.Type), TypeTip(c.Type));

        if (CardControlTypes.ShowsParam(c.Type))
        {
            var names = _params().Select(p => p.Name).ToArray();
            int at = Array.IndexOf(names, c.Param);
            var (pick, _) = DeviceCardKit.Dropdown(names.Length > 0 ? names : ["—"], () => Math.Max(0, at), i =>
            {
                if (i < names.Length) _change(o => o with { Param = names[i] });
            }, Loc.T("patch.card.param_tip"));
            Row(Loc.T("patch.card.parameter"), pick);
        }
        if (CardControlTypes.ShowsTap(c.Type))
            Row(Loc.T("patch.card.tap"), Field(c.Tap.ToString(NotaNum.Culture), t =>
            {
                if (int.TryParse(t, NumberStyles.Integer, CultureInfo.InvariantCulture, out int n)) _change(o => o with { Tap = Math.Clamp(n, 0, 15) });
            }, Loc.T("patch.card.tap_tip")));
        if (c.Type is not (CardControlTypes.Meter or CardControlTypes.Scope))
            Row(c.Type switch
            {
                CardControlTypes.Section => Loc.T("patch.card.section_name"),
                CardControlTypes.Label => Loc.T("patch.card.text"),
                _ => Loc.T("patch.card.label"),
            }, Field(c.Text, t => _change(o => o with { Text = t }), c.Param ?? ""));
        if (c.Type == CardControlTypes.Knob)
        {
            int[] sizes = [24, 34, 36, 44];
            var seg = DeviceCardKit.Segments(sizes.Select(s => s.ToString(NotaNum.Culture)).ToArray(),
                () => Math.Max(0, Array.IndexOf(sizes, c.Size)), i => _change(o => o with { Size = sizes[i] }), out _);
            Row(Loc.T("patch.card.size"), seg);
            var sw = DeviceCardKit.Switch("", () => c.ShowValue, () => _change(o => o with { ShowValue = !o.ShowValue }), out _);
            Row(Loc.T("patch.card.show_value"), sw);
        }

        Section(Loc.T("patch.card.place"));
        Row("x · y", Pair(c.X, c.Y, (x, y) => _change(o => o with { X = Math.Clamp(x, 0, FreeCard.Width), Y = Math.Clamp(y, 0, FreeCard.Height) })));
        if (c.Type != CardControlTypes.Knob)
        {
            var (w, h) = c.Extent;
            Row(Loc.T("patch.card.size_wh"), Pair(w, h, (nw, nh) => _change(o => o with { W = Math.Max(8, nw), H = CardControlTypes.Resizable(o.Type) ? Math.Max(8, nh) : o.H })));
        }
        var remove = new Button { Content = Loc.T("patch.card.remove"), Classes = { "ghost" }, Margin = new Thickness(12, 14, 12, 6), Foreground = NotaPalette.Danger };
        remove.Click += (_, _) => _remove();
        _inspector.Children.Add(remove);
    }

    private void Heading(string title, string text)
    {
        _inspector.Children.Add(new TextBlock { Text = title, FontSize = NotaType.Body + 1, FontWeight = FontWeight.SemiBold, Margin = new Thickness(12, 12, 12, 2) });
        _inspector.Children.Add(new Border
        {
            BorderBrush = NotaPalette.Rule, BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(12, 0, 12, 10),
            Child = new TextBlock { Text = text, FontSize = NotaType.Caption, Foreground = NotaPalette.TextTertiary, TextWrapping = TextWrapping.Wrap },
        });
    }

    private void Section(string title) => _inspector.Children.Add(new TextBlock
    {
        Text = title, FontSize = NotaType.Caption, Foreground = NotaPalette.TextTertiary, Margin = new Thickness(12, 12, 12, 2),
    });

    private void Row(string label, Control control)
    {
        var l = new TextBlock { Text = label, FontSize = NotaType.Body, Foreground = NotaPalette.TextTertiary, Width = 78, VerticalAlignment = VerticalAlignment.Center };
        control.VerticalAlignment = VerticalAlignment.Center;
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Margin = new Thickness(12, 4), Children = { l, control } };
        Grid.SetColumn(control, 1);
        _inspector.Children.Add(grid);
    }

    private static TextBox Field(string text, Action<string> set, string placeholder)
    {
        var box = new TextBox { Text = text, PlaceholderText = placeholder, FontSize = NotaType.Body, MinHeight = 24, Padding = new Thickness(6, 2) };
        void Done() { if ((box.Text ?? "") != text) set(box.Text ?? ""); }
        box.LostFocus += (_, _) => Done();
        box.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Done(); e.Handled = true; } };
        return box;
    }

    private static Control Pair(double a, double b, Action<double, double> set)
    {
        double va = a, vb = b;
        TextBox One(double v, Action<double> keep) => Field(v.ToString("0", NotaNum.Culture), t =>
        {
            if (!double.TryParse(t.Replace('\u2212', '-'), NumberStyles.Float, CultureInfo.InvariantCulture, out double n)) return;
            keep(n);
            set(va, vb);
        }, "");
        var first = One(a, n => va = n);
        var second = One(b, n => vb = n);
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,6,*"), Children = { first, second } };
        Grid.SetColumn(second, 2);
        return grid;
    }

    // ---- words -----------------------------------------------------------------------------------

    internal static string TypeName(string type) => type switch
    {
        CardControlTypes.Knob => Loc.T("patch.card.type_knob"),
        CardControlTypes.ValueBar => Loc.T("patch.card.type_slider"),
        CardControlTypes.Switch => Loc.T("patch.card.type_switch"),
        CardControlTypes.Segments => Loc.T("patch.card.type_segments"),
        CardControlTypes.Menu => Loc.T("patch.card.type_menu"),
        CardControlTypes.Number => Loc.T("patch.card.type_number"),
        CardControlTypes.Label => Loc.T("patch.card.type_label"),
        CardControlTypes.Section => Loc.T("patch.card.type_section"),
        CardControlTypes.Meter => Loc.T("patch.card.type_meter"),
        CardControlTypes.Scope => Loc.T("patch.card.type_scope"),
        _ => type,
    };

    internal static string TypeTip(string type) => type switch
    {
        CardControlTypes.Knob => Loc.T("patch.card.tip_knob"),
        CardControlTypes.ValueBar => Loc.T("patch.card.tip_slider"),
        CardControlTypes.Switch => Loc.T("patch.card.tip_switch"),
        CardControlTypes.Segments => Loc.T("patch.card.tip_segments"),
        CardControlTypes.Menu => Loc.T("patch.card.tip_menu"),
        CardControlTypes.Number => Loc.T("patch.card.tip_number"),
        CardControlTypes.Label => Loc.T("patch.card.tip_label"),
        CardControlTypes.Section => Loc.T("patch.card.tip_section"),
        CardControlTypes.Meter => Loc.T("patch.card.tip_meter"),
        CardControlTypes.Scope => Loc.T("patch.card.tip_scope"),
        _ => "",
    };
}
