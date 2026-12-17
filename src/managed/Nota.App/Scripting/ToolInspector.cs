// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The right column of the Scripts tab (specs/127 T040, mockup.html § 1): whether the item is on,
// its name, and — when it declares a tool — the description, what it can do, its parameters and
// where it can be run from. The declaration lives in the text (`tool({...})`), so everything but
// the switch and the name is shown here, not edited.

using System;
using System.Linq;
using System.Text.Json.Nodes;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Nota.Application.Localization;
using Nota.Scripting;
using Nota.Scripting.Events;
using Nota.Scripting.Model;
using Safety = Nota.Application.Assistant.Safety;

namespace Nota.App.Scripting;

internal sealed class ToolInspector : ScrollViewer
{
    private readonly ScriptingService _svc;
    private readonly StackPanel _root = new() { Margin = new Thickness(0, 0, 0, 10) };
    private ScriptItem? _item;

    /// <summary>The name was changed here.</summary>
    public event Action? Renamed;

    public ToolInspector(ScriptingService svc)
    {
        _svc = svc;
        Content = _root;
        HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled;
    }

    public void Show(ScriptItem? item)
    {
        _item = item;
        _root.Children.Clear();
        if (item is null) return;
        var tool = item.Tool;

        // On / off and the name.
        var sw = new SwitchTrack(shell: true) { IsOn = item.Enabled, VerticalAlignment = VerticalAlignment.Center, Cursor = new Cursor(StandardCursorType.Hand) };
        ToolTip.SetTip(sw, (item.Enabled ? Loc.T("scripts.inspector.turn_off") : Loc.T("scripts.inspector.turn_on")));
        sw.PointerPressed += (_, e) => { e.Handled = true; _svc.SetEnabled(item, !item.Enabled); };
        var name = new TextBox { Text = item.Name, Classes = { "field" }, MaxLength = ScriptItem.MaxNameLength, IsEnabled = tool is null };
        if (tool is not null) ToolTip.SetTip(name, Loc.T("scripts.inspector.name_from_tool"));
        void Commit()
        {
            string text = name.Text?.Trim() ?? "";
            if (text == item.Name) return;
            if (ScriptItem.CheckName(text) is not null) { name.Text = item.Name; return; }
            _svc.Rename(item, text);
            Renamed?.Invoke();
        }
        name.LostFocus += (_, _) => Commit();
        name.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Commit(); e.Handled = true; } };
        var sec = Section((tool is null ? Loc.T("scripts.inspector.script") : Loc.T("scripts.inspector.tool")), sw);
        sec.Children.Add(FieldRow(Loc.T("scripts.inspector.name"), name));
        if (tool is null)
        {
            sec.Children.Add(Note(Loc.T("scripts.inspector.not_a_tool")));
            _root.Children.Add(Wrap(sec, last: item.Listens.Count == 0));
            AddListens(item);
            return;
        }
        sec.Children.Add(FieldRow(Loc.T("scripts.inspector.description"),
            Value(tool.Description.Length > 0 ? tool.Description : Loc.T("scripts.inspector.no_description"), tool.Description.Length == 0)));
        sec.Children.Add(FieldRow(Loc.T("scripts.inspector.can"), CanSegments(tool.Can)));
        _root.Children.Add(Wrap(sec));

        // Parameters.
        var ps = Section(Loc.T("scripts.inspector.parameters"));
        if (tool.Params.Count == 0) ps.Children.Add(Note(Loc.T("scripts.inspector.no_parameters")));
        foreach (var p in tool.Params)
        {
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto"), Margin = new Thickness(0, 2) };
            var label = new TextBlock { Text = p.Name, FontSize = NotaType.Body, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            if (p.Description is { Length: > 0 } d) ToolTip.SetTip(label, d);
            var kind = new TextBlock { Text = KindOf(p), FontSize = NotaType.Caption, Foreground = NotaPalette.TextTertiary, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0) };
            var def = new TextBlock { Text = DefaultOf(p), FontSize = NotaType.Body, Foreground = NotaPalette.TextSecondary, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(kind, 1);
            Grid.SetColumn(def, 2);
            row.Children.Add(label);
            row.Children.Add(kind);
            row.Children.Add(def);
            ps.Children.Add(row);
        }
        _root.Children.Add(Wrap(ps));

        // Run from.
        var rs = Section(Loc.T("scripts.inspector.run_from"));
        bool live = item.Enabled && _svc.TrustOf(item) == ScriptTrustState.Allowed && item.DeclarationError is null;
        var chips = new WrapPanel { Orientation = Orientation.Horizontal };
        chips.Children.Add(Chip(Loc.T("scripts.inspector.palette"), live));
        chips.Children.Add(Chip(Loc.T("scripts.inspector.mcp_and_assistant"), live));
        rs.Children.Add(chips);
        rs.Children.Add(Note(live ? Loc.F("scripts.inspector.published_as", tool.ToolName) : Loc.T("scripts.inspector.not_published")));
        _root.Children.Add(Wrap(rs, last: item.Listens.Count == 0));
        AddListens(item);
    }

    // "Listens to" (T064): each on(...) with its filter, what On stop does, and whether it is
    // listening now (a listener that failed three times in a row is off until the script is saved).
    private void AddListens(ScriptItem item)
    {
        if (item.Listens.Count == 0) return;
        var ls = Section(Loc.T("scripts.inspector.listens_to"));
        var state = _svc.Host.ListenerState(item.Id);
        bool listening = _svc.Host.Listening.Contains(item.Id);
        for (int i = 0; i < item.Listens.Count; i++)
        {
            var spec = item.Listens[i];
            bool off = i < state.Count && !state[i].Enabled;
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(0, 2) };
            string filter = spec.Filter is { Count: > 0 } f ? " · " + string.Join(", ", f.Select(kv => $"{kv.Key} {kv.Value?.ToJsonString()}")) : "";
            var label = new TextBlock
            {
                Text = spec.Event + filter, FontSize = NotaType.Body, VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                Foreground = off || !listening ? NotaPalette.TextTertiary : NotaPalette.TextPrimary,
            };
            var stop = new TextBlock
            {
                Text = off ? Loc.F("scripts.inspector.listener_off", Nota.Scripting.Runtime.ScriptHost.MaxListenerFailures)
                    : spec.OnStop == StopMode.Keep ? Loc.T("scripts.inspector.on_stop_keep") : Loc.T("scripts.inspector.on_stop_restore"),
                FontSize = NotaType.Caption, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0),
                Foreground = off ? NotaPalette.Danger : NotaPalette.TextSecondary,
            };
            ToolTip.SetTip(stop, Loc.T("scripts.inspector.on_stop_tip"));
            Grid.SetColumn(stop, 1);
            row.Children.Add(label);
            row.Children.Add(stop);
            ls.Children.Add(row);
        }
        if (!listening) ls.Children.Add(Note(Loc.T("scripts.inspector.not_listening")));
        _root.Children.Add(Wrap(ls, last: true));
    }

    private static string KindOf(ToolParam p) => p.Type switch
    {
        ParamType.Number or ParamType.Int when p.Min is { } lo && p.Max is { } hi =>
            NotaNum.Str(lo, "0.##") + "–" + NotaNum.Str(hi, "0.##") + (p.Unit is { Length: > 0 } u ? " " + u : ""),
        ParamType.Bool => Loc.T("scripts.param.yes_no"),
        ParamType.Choice => string.Join(" / ", p.Options ?? []),
        ParamType.Text => Loc.T("scripts.param.text"),
        ParamType.Track => Loc.T("scripts.param.track"),
        ParamType.Clip => Loc.T("scripts.param.clip"),
        ParamType.Device => Loc.T("scripts.param.device"),
        _ => Loc.T("scripts.param.number"),
    };

    private static string DefaultOf(ToolParam p) => p.Default switch
    {
        null => "",
        JsonValue v when v.TryGetValue(out bool b) => (b ? Loc.T("scripts.yes") : Loc.T("scripts.no")),
        JsonValue v when v.TryGetValue(out double d) => NotaNum.Str(d, "0.###") + (p.Unit is { Length: > 0 } u ? " " + u : ""),
        JsonValue v when v.TryGetValue(out string? s) => s ?? "",
        var n => n.ToJsonString(),
    };

    private static Control CanSegments(Safety can)
    {
        var group = new Border { Classes = { "segmented" }, HorizontalAlignment = HorizontalAlignment.Left };
        var cells = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 1 };
        foreach (var (s, label) in new[] { (Safety.Read, Loc.T("scripts.can.read")), (Safety.Change, Loc.T("scripts.can.change")), (Safety.Destroy, Loc.T("scripts.can.destroy")) })
            cells.Children.Add(new ToggleButton { Classes = { "seg" }, Content = label, IsChecked = s == can, IsHitTestVisible = false, Focusable = false });
        group.Child = cells;
        ToolTip.SetTip(group, Loc.T("scripts.inspector.can_from_tool"));
        return group;
    }

    private static Control Chip(string text, bool on) => new ToggleButton
    {
        Classes = { "chip" }, Content = text, IsChecked = on, IsHitTestVisible = false, Focusable = false, Margin = new Thickness(0, 0, 6, 6),
    };

    private static StackPanel Section(string title, Control? right = null)
    {
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
        if (right is not null) { DockPanel.SetDock(right, Dock.Right); head.Children.Add(right); }
        head.Children.Add(new TextBlock { Text = title, FontSize = NotaType.Caption, FontWeight = FontWeight.SemiBold, Foreground = NotaPalette.TextSecondary, VerticalAlignment = VerticalAlignment.Center });
        return new StackPanel { Spacing = 4, Children = { head } };
    }

    private static Border Wrap(Control c, bool last = false) => new()
    {
        Padding = new Thickness(12, 10), Child = c,
        BorderBrush = NotaPalette.Rule, BorderThickness = new Thickness(0, 0, 0, last ? 0 : 1),
    };

    private static Control FieldRow(string label, Control value)
    {
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("76,*"), Margin = new Thickness(0, 1) };
        var l = new TextBlock { Text = label, FontSize = NotaType.Caption, Foreground = NotaPalette.TextTertiary, VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(value, 1);
        g.Children.Add(l);
        g.Children.Add(value);
        return g;
    }

    private static TextBlock Value(string text, bool quiet) => new()
    {
        Text = text, FontSize = NotaType.Body, TextWrapping = TextWrapping.Wrap,
        Foreground = quiet ? NotaPalette.TextTertiary : NotaPalette.TextSecondary,
    };

    private static TextBlock Note(string text) => new()
    {
        Text = text, FontSize = NotaType.Caption, Foreground = NotaPalette.TextTertiary, TextWrapping = TextWrapping.Wrap,
    };
}
