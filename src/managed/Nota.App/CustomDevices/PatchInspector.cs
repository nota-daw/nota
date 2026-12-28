// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The Patch view's right column (specs/127 T130, mockups/device-editor.html § Patch): what the
// picked box is and does — its inputs (wired from another box, which a click shows, or a value to
// type), where its outputs go, a formula's text — and, with nothing picked, the device's
// parameters. Under either, every problem the patch has; a click shows the box it is in.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Nota.Application;
using Nota.Application.Localization;
using Nota.Application.Patches;

namespace Nota.App.CustomDevices;

internal sealed class PatchInspector : Border
{
    private readonly Func<PatchDocument> _doc;
    private readonly Func<IPatchCatalog> _catalog;
    private readonly Action<string, Action<PatchDocument>> _edit;
    private readonly Action<string> _reveal;
    private readonly DevicePatchParams _params;
    private readonly StackPanel _body = new() { Spacing = 2 };
    private readonly StackPanel _problems = new();
    private IReadOnlyList<CustomScriptProblem> _issues = [];
    private string? _box;

    public PatchInspector(Func<PatchDocument> doc, Func<IPatchCatalog> catalog, Action<string, Action<PatchDocument>> edit,
        Action<string> reveal, DevicePatchParams parameters)
    {
        _doc = doc;
        _catalog = catalog;
        _edit = edit;
        _reveal = reveal;
        _params = parameters;
        Width = 268;
        Background = NotaPalette.Panel;
        BorderBrush = NotaPalette.Seam;
        BorderThickness = new Thickness(1, 0, 0, 0);
        var stack = new StackPanel { Children = { _body, _problems } };
        Child = new ScrollViewer { Content = stack, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
    }

    /// <summary>Show this box (null: the device's parameters).</summary>
    public void Show(string? box)
    {
        _box = box;
        Refresh();
    }

    public void SetProblems(IReadOnlyList<CustomScriptProblem> problems)
    {
        _issues = problems;
        FillProblems();
    }

    public void Refresh()
    {
        _body.Children.Clear();
        var doc = _doc();
        if (_box is { } id && doc.Block(id) is { } block && _catalog().Def(doc, block) is { } def) ShowBox(doc, block, def);
        else Heading(Loc.T("patch.inspect.device"), Loc.T("patch.inspect.device_hint"));
        // The device's parameters are always at hand, under the picked box's values.
        if (_params.Parent is Panel old) old.Children.Remove(_params);
        _params.Margin = new Thickness(0, 10, 0, 0);
        _body.Children.Add(_params);
        _params.Refresh();
        FillProblems();
    }

    private void ShowBox(PatchDocument doc, PatchBlock block, BlockDef def)
    {
        Heading(def.Title, def.Description, block.Id);
        var wires = doc.Wires;

        if (block.Type == "formula")
        {
            Section(Loc.T("patch.inspect.formula"));
            var text = new TextBox
            {
                Classes = { "field" }, Height = double.NaN,   // several lines: as tall as the formula
                Text = block.Formula, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 56,
                FontSize = NotaType.Body, Margin = new Thickness(12, 2, 12, 4),
            };
            text.LostFocus += (_, _) =>
            {
                if (text.Text != block.Formula) _edit(Loc.T("patch.inspect.formula"), d => d.SetFormula(block.Id, block.Inputs, block.Outputs, text.Text ?? ""));
            };
            _body.Children.Add(text);
        }

        if (def.Inputs.Count > 0) Section(Loc.T("patch.inspect.inputs"));
        foreach (var port in def.Inputs)
        {
            var from = wires.FirstOrDefault(w => w.ToBlock == block.Id && w.ToPort == port.Name);
            Control value;
            if (from is not null) value = Link(from.From, from.FromBlock);
            else if (port.Kind == PortKind.Value) value = Value(block, port);
            else value = Quiet(Loc.T("patch.inspect.not_wired"));
            Row(port.Label, value, port.Description);
        }

        if (def.Outputs.Count > 0) Section(Loc.T("patch.inspect.outputs"));
        foreach (var port in def.Outputs)
        {
            var to = wires.Where(w => w.FromBlock == block.Id && w.FromPort == port.Name).ToList();
            Control value = to.Count == 0 ? Quiet(Loc.T("patch.inspect.not_wired"))
                : Stack(to.Select(w => Link(w.To, w.ToBlock)));
            Row(port.Label, value, port.Description);
        }

        var remove = new Button { Content = Loc.T("patch.inspect.remove"), Classes = { "ghost" }, Foreground = NotaPalette.Danger, Margin = new Thickness(12, 12, 12, 4) };
        remove.Click += (_, _) => _edit(Loc.T("patch.inspect.remove"), d => d.RemoveBlock(block.Id));
        _body.Children.Add(remove);
    }

    // A box's own value for an input no wire feeds: a number, a word, or on/off.
    private Control Value(PatchBlock block, PortDef port)
    {
        var current = block.Params[port.Name] ?? port.Default;
        if (port.Type == Nota.Application.Patches.ValueType.Bool)
        {
            bool on = current is JsonValue jb && jb.TryGetValue(out bool b) && b;
            var check = new CheckBox { IsChecked = on };
            check.IsCheckedChanged += (_, _) => _edit(port.Label, d => d.SetParam(block.Id, port.Name, JsonValue.Create(check.IsChecked == true)));
            return check;
        }
        string shown = current switch
        {
            JsonValue v when v.TryGetValue(out double d) => d.ToString("0.###", NotaNum.Culture),
            JsonValue v when v.TryGetValue(out string? s) => s ?? "",
            null => "",
            _ => current.ToJsonString(),
        };
        var box = new TextBox { Classes = { "field" }, Text = shown, FontSize = NotaType.Body, Height = 24, MinWidth = 0, Padding = new Thickness(6, 0) };
        if (port.InlineOnly) ToolTip.SetTip(box, Loc.T("patch.inspect.inline_only"));
        void Done()
        {
            string t = (box.Text ?? "").Trim();
            if (t == shown) return;
            JsonNode? next = t.Length == 0 ? null
                : double.TryParse(t.Replace('\u2212', '-'), NumberStyles.Float, CultureInfo.InvariantCulture, out double n) ? JsonValue.Create(n)
                : port.Type is Nota.Application.Patches.ValueType.Number or Nota.Application.Patches.ValueType.Int ? null
                : JsonValue.Create(t);
            if (next is null && t.Length > 0) { box.Text = shown; return; }
            _edit(port.Label, d => d.SetParam(block.Id, port.Name, next));
        }
        box.LostFocus += (_, _) => Done();
        box.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Done(); e.Handled = true; } };
        return box;
    }

    private Control Link(string text, string box)
    {
        var t = new TextBlock
        {
            Text = text, FontSize = NotaType.Body, Foreground = NotaPalette.Steel, Cursor = new Cursor(StandardCursorType.Hand),
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        ToolTip.SetTip(t, Loc.T("patch.inspect.show_box"));
        t.PointerPressed += (_, e) => { _reveal(box); e.Handled = true; };
        return t;
    }

    private static StackPanel Stack(IEnumerable<Control> items)
    {
        var p = new StackPanel();
        p.Children.AddRange(items);
        return p;
    }

    private static TextBlock Quiet(string text) => new() { Text = text, FontSize = NotaType.Body, Foreground = NotaPalette.TextTertiary };

    private void Heading(string title, string text, string? id = null)
    {
        var head = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(12, 12, 12, 2) };
        head.Children.Add(new TextBlock { Text = title, FontSize = NotaType.Body + 1, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
        if (id is not null)
        {
            var tag = new TextBlock { Text = id, FontSize = NotaType.Caption, Foreground = NotaPalette.TextTertiary, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(tag, 1);
            head.Children.Add(tag);
        }
        _body.Children.Add(head);
        _body.Children.Add(new Border
        {
            BorderBrush = NotaPalette.Rule, BorderThickness = new Thickness(0, 0, 0, 1), Padding = new Thickness(12, 0, 12, 10),
            Child = new TextBlock { Text = text, FontSize = NotaType.Caption, Foreground = NotaPalette.TextTertiary, TextWrapping = TextWrapping.Wrap },
        });
    }

    private void Section(string title) => _body.Children.Add(new TextBlock
    {
        Text = title, FontSize = NotaType.Caption, Foreground = NotaPalette.TextTertiary, Margin = new Thickness(12, 10, 12, 2),
    });

    private void Row(string label, Control value, string? tip)
    {
        var l = new TextBlock { Text = label, FontSize = NotaType.Body, Foreground = NotaPalette.TextSecondary, Width = 86, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        if (tip is { Length: > 0 }) ToolTip.SetTip(l, tip);
        value.VerticalAlignment = VerticalAlignment.Center;
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Margin = new Thickness(12, 3), Children = { l, value } };
        Grid.SetColumn(value, 1);
        _body.Children.Add(grid);
    }

    private void FillProblems()
    {
        _problems.Children.Clear();
        if (_issues.Count == 0) return;
        _problems.Children.Add(new TextBlock
        {
            Text = Loc.F("patch.inspect.problems", _issues.Count), FontSize = NotaType.Caption, Foreground = NotaPalette.Danger,
            Margin = new Thickness(12, 14, 12, 4),
        });
        foreach (var p in _issues.Take(20))
        {
            var row = new Border
            {
                Padding = new Thickness(12, 3), Background = Brushes.Transparent,
                Child = new TextBlock { Text = p.Text, FontSize = NotaType.Caption, Foreground = NotaPalette.TextSecondary, TextWrapping = TextWrapping.Wrap },
            };
            if (p.Block is { } box)
            {
                row.Cursor = new Cursor(StandardCursorType.Hand);
                ToolTip.SetTip(row, Loc.T("patch.inspect.show_box"));
                row.PointerEntered += (_, _) => row.Background = NotaPalette.Well;
                row.PointerExited += (_, _) => row.Background = Brushes.Transparent;
                row.PointerPressed += (_, e) => { _reveal(box); e.Handled = true; };
            }
            _problems.Children.Add(row);
        }
    }
}
