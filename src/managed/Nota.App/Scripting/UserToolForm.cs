// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// A user tool's parameters in the command palette (specs/127 T037, mockup.html § 2): picking a
// tool with parameters opens this under the list; Enter or Run runs it with these values as one
// undo step, Esc or Cancel goes back to the list. Numbers with a range are shell value bars,
// yes/no a switch, a choice a dropdown, a track a list of the project's tracks (or the selected
// one); anything else is a field.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using Nota.Application.Localization;
using Nota.Application.Scripts;
using Safety = Nota.Application.Assistant.Safety;

namespace Nota.App.Scripting;

internal sealed class UserToolForm : Border
{
    private const double LabelW = 120;

    private readonly ToolDeclaration _tool;
    private readonly List<Func<JsonNode?>> _values = [];
    private readonly Button _run;

    /// <summary>Run with these arguments (the palette closes).</summary>
    public event Action<JsonObject>? Run;
    /// <summary>Back to the list.</summary>
    public event Action? Cancelled;

    public UserToolForm(string title, ToolDeclaration tool, IReadOnlyList<(int Id, string Name)> tracks)
    {
        _tool = tool;
        BorderBrush = NotaPalette.GraphBorder;
        BorderThickness = new Thickness(0, 1, 0, 0);
        Background = NotaPalette.Panel;
        Padding = new Thickness(12, 10, 12, 10);

        var root = new StackPanel { Spacing = 8 };
        var head = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        head.Children.Add(new TextBlock { Text = title, FontSize = NotaType.Body, FontWeight = FontWeight.SemiBold, Foreground = NotaPalette.TextPrimary, VerticalAlignment = VerticalAlignment.Center });
        head.Children.Add(new TextBlock
        {
            Text = tool.Can switch
            {
                Safety.Read => Loc.T("scripts.form.reads"),
                Safety.Destroy => Loc.T("scripts.form.destroys"),
                _ => Loc.T("scripts.form.changes"),
            },
            FontSize = NotaType.Caption, Foreground = NotaPalette.TextTertiary, VerticalAlignment = VerticalAlignment.Center,
        });
        root.Children.Add(head);

        foreach (var p in tool.Params) root.Children.Add(RowFor(p, tracks));

        var cancel = new Button { Content = Loc.T("common.cancel"), Height = 24, Padding = new Thickness(10, 0) };
        cancel.Click += (_, _) => Cancelled?.Invoke();
        _run = new Button { Content = Loc.T("scripts.run"), Classes = { "primary" }, Height = 24, Padding = new Thickness(10, 0) };
        _run.Click += (_, _) => Submit();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, HorizontalAlignment = HorizontalAlignment.Right, Children = { cancel, _run } };
        root.Children.Add(buttons);
        Child = root;

        AddHandler(KeyDownEvent, OnKey, RoutingStrategies.Tunnel);
    }

    /// <summary>The values as the tool's arguments; a track left on "Selected track" is left out.</summary>
    public JsonObject Arguments()
    {
        var o = new JsonObject();
        for (int i = 0; i < _tool.Params.Count; i++)
            if (_values[i]() is { } v) o[_tool.Params[i].Name] = v;
        return o;
    }

    public void Submit() => Run?.Invoke(Arguments());

    /// <summary>Focus the first field, so Enter and Esc reach the form.</summary>
    public void FocusFirst()
    {
        Control first = this.GetVisualDescendants().OfType<Control>().FirstOrDefault(c => c is TextBox or ComboBox) ?? _run;
        first.Focus();
    }

    private void OnKey(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) { e.Handled = true; Cancelled?.Invoke(); }
        else if (e.Key == Key.Enter && e.Source is not ComboBox { IsDropDownOpen: true }) { e.Handled = true; Submit(); }
    }

    // ---- rows ----------------------------------------------------------------------------------

    private Control RowFor(ToolParam p, IReadOnlyList<(int Id, string Name)> tracks)
    {
        string label = LabelOf(p.Name);
        return p.Type switch
        {
            ParamType.Number or ParamType.Int when p.Min is { } lo && p.Max is { } hi && hi > lo => SliderFor(p, label, lo, hi),
            ParamType.Bool => SwitchFor(p, label),
            ParamType.Choice when p.Options is { Count: > 0 } options => ChoiceFor(p, label, options),
            ParamType.Track => TrackFor(p, label, tracks),
            ParamType.Number or ParamType.Int or ParamType.Clip or ParamType.Device => NumberFor(p, label),
            _ => TextFor(p, label),
        };
    }

    private Control SliderFor(ToolParam p, string label, double lo, double hi)
    {
        bool isInt = p.Type == ParamType.Int;
        double def = Math.Clamp(Num(p.Default) ?? lo, lo, hi);
        double value = def;
        double Snap(double v) => isInt ? Math.Round(v) : v;
        string Text(double v) => Format(v, isInt) + (p.Unit is { Length: > 0 } u ? " " + u : "");
        var row = ClipEditorKit.SliderRow(label, LabelW, () => (value - lo) / (hi - lo), n => value = Snap(lo + n * (hi - lo)),
            () => Text(value), out var sync, reset: () => value = def, textAt: n => Text(Snap(lo + n * (hi - lo))));
        sync();
        _values.Add(() => isInt ? JsonValue.Create((long)value) : JsonValue.Create(value));
        return row;
    }

    private Control SwitchFor(ToolParam p, string label)
    {
        var sw = new ToggleSwitch(p.Default?.GetValueKind() == System.Text.Json.JsonValueKind.True, shell: true) { VerticalAlignment = VerticalAlignment.Center };
        _values.Add(() => JsonValue.Create(sw.IsOn));
        return Labelled(label, sw);
    }

    private Control ChoiceFor(ToolParam p, string label, IReadOnlyList<string> options)
    {
        var combo = new ComboBox { ItemsSource = options, MinWidth = 160 };
        string? def = p.Default is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
        combo.SelectedIndex = Math.Max(0, def is null ? 0 : options.ToList().IndexOf(def));
        _values.Add(() => JsonValue.Create(options[Math.Max(0, combo.SelectedIndex)]));
        return Labelled(label, combo);
    }

    private Control TrackFor(ToolParam p, string label, IReadOnlyList<(int Id, string Name)> tracks)
    {
        var names = new List<string> { Loc.T("scripts.form.selected_track") };
        names.AddRange(tracks.Select(t => t.Name));
        var combo = new ComboBox { ItemsSource = names, MinWidth = 160, SelectedIndex = 0 };
        if (Num(p.Default) is { } id && tracks.ToList().FindIndex(t => t.Id == (int)id) is var at and >= 0) combo.SelectedIndex = at + 1;
        _values.Add(() => combo.SelectedIndex > 0 ? JsonValue.Create(tracks[combo.SelectedIndex - 1].Id) : null);
        return Labelled(label, combo);
    }

    private Control NumberFor(ToolParam p, string label)
    {
        bool isInt = p.Type != ParamType.Number;
        double? def = Num(p.Default);
        var box = new TextBox { Classes = { "field" }, Width = 96, Text = def is { } d ? Format(d, isInt) : "", HorizontalContentAlignment = HorizontalAlignment.Right };
        _values.Add(() =>
        {
            string t = (box.Text ?? "").Trim().Replace('−', '-');
            if (!double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var v)) return null;
            if (p.Min is { } min) v = Math.Max(min, v);
            if (p.Max is { } max) v = Math.Min(max, v);
            return isInt ? JsonValue.Create((long)Math.Round(v)) : JsonValue.Create(v);
        });
        return Labelled(label, box, p.Unit);
    }

    private Control TextFor(ToolParam p, string label)
    {
        var box = new TextBox { Classes = { "field" }, MinWidth = 200, Text = p.Default is JsonValue v && v.TryGetValue<string>(out var s) ? s : "" };
        _values.Add(() => JsonValue.Create(box.Text ?? ""));
        return Labelled(label, box);
    }

    private static Control Labelled(string label, Control control, string? unit = null)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 0 };
        row.Children.Add(new TextBlock
        {
            Text = label, Width = LabelW, FontSize = NotaType.Caption, Foreground = NotaPalette.TextTertiary,
            VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis,
        });
        row.Children.Add(control);
        if (unit is { Length: > 0 })
            row.Children.Add(new TextBlock { Text = unit, Margin = new Thickness(6, 0, 0, 0), FontSize = NotaType.Caption, Foreground = NotaPalette.TextTertiary, VerticalAlignment = VerticalAlignment.Center });
        return row;
    }

    private static double? Num(JsonNode? n) => n is JsonValue v && v.TryGetValue<double>(out var d) ? d : null;

    private static string Format(double v, bool isInt) => isInt
        ? Math.Round(v).ToString("0", NotaNum.Culture)
        : v.ToString("0.###", NotaNum.Culture);

    /// <summary>"keepDownbeats" or "keep_downbeats" → "Keep downbeats".</summary>
    internal static string LabelOf(string name)
    {
        var sb = new StringBuilder();
        for (int i = 0; i < name.Length; i++)
        {
            char c = name[i];
            if (c == '_') { if (sb.Length > 0 && sb[^1] != ' ') sb.Append(' '); continue; }
            if (char.IsUpper(c) && i > 0 && !char.IsUpper(name[i - 1]) && sb.Length > 0 && sb[^1] != ' ') sb.Append(' ');
            sb.Append(sb.Length == 0 ? char.ToUpperInvariant(c) : char.ToLowerInvariant(c));
        }
        return sb.ToString().Trim();
    }
}
