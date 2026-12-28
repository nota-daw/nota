// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// One box on the Patch editor's board (specs/127 T074, mockup § 3). Raised like a Modular node
// (corner 7, Shadow.Card) with a 22-px header tinted by family (event: orange wash 16 %,
// operation: Steel 24 %, logic and values: the device header), then one 18-px row per input
// and per output. An event port is a square, a value port a diamond; an input nobody wired
// shows its value inline, to edit in place. A box picked is ringed in orange, a box with an
// error in red with the reason as its tooltip.
//
// A device patch's box (BlockDef.Signals, mockups/device-editor.html) has a quiet header: a dot
// in the colour of what the box makes, its name and its family, over a seam. Its ports are
// round, on the box's edge, coloured by what they carry: audio teal, control orange, notes
// steel, triggers rose; its wires take the same colours.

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
using Nota.Application.Localization;
using Nota.Application.Patches;
using Nota.Scripting.Patches;
using ValueType = Nota.Application.Patches.ValueType;

namespace Nota.App.Scripting;

internal sealed partial class PatchBox : Border
{
    public const double HeaderH = 22, RowH = 18;

    public PatchBlock Block { get; }
    public BlockDef Def { get; }

    private readonly Border _ring;
    private readonly List<(PortDef Port, bool Output, double Y)> _ports = [];

    /// <summary>Set a value on the box: (input name, value or null for the default).</summary>
    public event Action<string, JsonNode?>? ValueSet;
    /// <summary>A press on a port (to wire from an output).</summary>
    public event Action<PortDef, bool, PointerPressedEventArgs>? PortPressed;
    /// <summary>A press on the header or a row (select, move).</summary>
    public event Action<PointerPressedEventArgs>? BodyPressed;

    /// <summary>Tracks to offer for a track input: (id, name).</summary>
    public static Func<IReadOnlyList<(int Id, string Name)>>? Tracks { get; set; }

    public PatchBox(PatchBlock block, BlockDef def, Func<string, bool> wiredIn)
    {
        Block = block;
        Def = def;
        Width = def.Type == "formula" ? 300 : def.Signals ? 168 : def.Family == BlockFamily.Operation ? 190 : 160;
        CornerRadius = NotaRadius.Group;
        Background = NotaPalette.SurfaceRaised;
        this.BindResource(BoxShadowProperty, "Shadow.Card");

        var rows = new StackPanel();
        var head = new Border
        {
            Height = HeaderH, CornerRadius = NotaRadius.Top(NotaRadius.GroupValue), Padding = new Thickness(8, 0),
            Background = def.Signals ? Brushes.Transparent : def.Family switch
            {
                BlockFamily.Event => NotaPalette.Wash(NotaPalette.Accent, 41),
                BlockFamily.Operation => NotaPalette.Wash(NotaPalette.Steel, 61),
                _ => NotaPalette.DeviceHeader,
            },
            BorderBrush = NotaPalette.Seam, BorderThickness = new Thickness(0, 0, 0, def.Signals ? 1 : 0),
            Child = HeadRow(def),
            Cursor = new Cursor(StandardCursorType.SizeAll),
        };
        ToolTip.SetTip(head, def.Description.Length > 0 ? def.Description : null);
        rows.Children.Add(head);

        double y = HeaderH;
        foreach (var p in def.Inputs)
        {
            bool wired = wiredIn(p.Name);
            rows.Children.Add(InputRow(p, wired));
            if (!p.InlineOnly) _ports.Add((p, false, y + RowH / 2));
            y += RowH;
        }
        foreach (var p in def.Outputs)
        {
            rows.Children.Add(OutputRow(p));
            _ports.Add((p, true, y + RowH / 2));
            y += RowH;
        }
        if (def.Type == "formula") rows.Children.Add(FormulaRows());
        rows.Children.Add(new Border { Height = 4 });

        _ring = new Border
        {
            CornerRadius = new CornerRadius(NotaRadius.GroupValue + 1), Margin = new Thickness(-1.5),
            BorderThickness = new Thickness(1.5), IsHitTestVisible = false, IsVisible = false,
        };
        var stack = new Panel { Children = { new Border { CornerRadius = NotaRadius.Group, Child = rows }, _ring } };
        Child = stack;
        head.PointerPressed += (_, e) => BodyPressed?.Invoke(e);
        PointerPressed += (_, e) => { if (!e.Handled) BodyPressed?.Invoke(e); };
    }

    private static Control HeadRow(BlockDef def)
    {
        var title = new TextBlock
        {
            Text = def.Title, FontSize = NotaType.Body, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        var kind = new TextBlock
        {
            // A device patch's box says its library family (or in and out) where a tool's says its kind.
            Text = def.Tool is { } family && def.Family != BlockFamily.Operation ? family : def.Family switch
            {
                BlockFamily.Event => Loc.T("patch.kind.event"),
                BlockFamily.Operation => def.Safety switch
                {
                    Nota.Application.Assistant.Safety.Read => Loc.T("patch.kind.reads"),
                    Nota.Application.Assistant.Safety.Change => Loc.T("patch.kind.changes"),
                    _ => Loc.T("patch.kind.destroys"),
                },
                BlockFamily.Logic => Loc.T("patch.kind.logic"),
                _ => Loc.T("patch.kind.value"),
            },
            FontSize = NotaType.Caption, Foreground = NotaPalette.TextTertiary, VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(6, 0, 0, 0),
        };
        if (!def.Signals)
        {
            var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            Grid.SetColumn(kind, 1);
            g.Children.Add(title);
            g.Children.Add(kind);
            return g;
        }
        // A device box: the dot in the colour of what the box makes, then its name and family.
        var made = def.Outputs.FirstOrDefault()?.Carries ?? def.Inputs.FirstOrDefault()?.Carries ?? PortSignal.Control;
        var dot = new Border { Width = 8, Height = 8, CornerRadius = NotaRadius.Fine, Background = Ink(made), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 7, 0) };
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
        Grid.SetColumn(title, 1);
        Grid.SetColumn(kind, 2);
        row.Children.Add(dot);
        row.Children.Add(title);
        row.Children.Add(kind);
        return row;
    }

    /// <summary>The colour of what a device patch's port carries (its connector and its wires).</summary>
    public static IBrush Ink(PortSignal signal) => signal switch
    {
        PortSignal.Audio => NotaPalette.Teal,
        PortSignal.Note => NotaPalette.Steel,
        PortSignal.Trigger => NotaPalette.Rose,
        _ => NotaPalette.AccentBright,
    };

    /// <summary>A quieter ring when nothing else rings the box: a device patch's draft diff marks a
    /// box new or changed since the version that is applied.</summary>
    public IBrush? Mark { get; set; }

    /// <summary>Picked (orange ring) or carrying an error (red ring, the reason as tooltip).</summary>
    public void SetState(bool selected, string? error)
    {
        _ring.IsVisible = selected || error is not null || Mark is not null;
        _ring.BorderBrush = error is not null ? NotaPalette.Danger : selected ? NotaPalette.Accent : Mark;
        ToolTip.SetTip(this, error);
        ShowFormulaError(error);
    }

    /// <summary>The port's centre in the box's own coordinates.</summary>
    public Point? PortAt(string name, bool output) =>
        _ports.FirstOrDefault(p => p.Port.Name == name && p.Output == output) is { Port: not null } hit
            ? new Point(output ? Width : 0, hit.Y) : null;

    public IEnumerable<(PortDef Port, bool Output, Point At)> Ports => _ports.Select(p => (p.Port, p.Output, new Point(p.Output ? Width : 0, p.Y)));

    // ---- rows ----------------------------------------------------------------------------------

    private Control InputRow(PortDef p, bool wired)
    {
        var g = new Grid { Height = RowH, ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(10, 0, 8, 0) };
        var label = new TextBlock
        {
            Text = p.Label, FontSize = NotaType.Caption, VerticalAlignment = VerticalAlignment.Center,
            Foreground = NotaPalette.TextSecondary, TextTrimming = TextTrimming.CharacterEllipsis,
        };
        if (p.Description is { Length: > 0 } d) ToolTip.SetTip(label, d);
        g.Children.Add(label);
        if (p.Kind == PortKind.Value && !wired)
        {
            var editor = Editor(p);
            Grid.SetColumn(editor, 1);
            g.Children.Add(editor);
        }
        return WithPort(g, p, output: false);
    }

    private Control OutputRow(PortDef p)
    {
        var g = new Grid { Height = RowH, Margin = new Thickness(8, 0, 10, 0) };
        g.Children.Add(new TextBlock
        {
            Text = p.Label, FontSize = NotaType.Caption, VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Right, Foreground = NotaPalette.TextSecondary,
        });
        return WithPort(g, p, output: true);
    }

    private Control WithPort(Control row, PortDef p, bool output)
    {
        if (!output && p.InlineOnly) return row;
        var dot = new PortMark(p.Kind, p.Carries)
        {
            HorizontalAlignment = output ? HorizontalAlignment.Right : HorizontalAlignment.Left,
            Margin = new Thickness(output ? 0 : -5, 0, output ? -5 : 0, 0),
        };
        ToolTip.SetTip(dot, p.Signal is { } signal ? p.Label + " · " + signal
            : p.Kind == PortKind.Event ? Loc.T("patch.port_event") : p.Label + " · " + PatchWords.Of(p.Type));
        dot.PointerPressed += (_, e) => { e.Handled = true; PortPressed?.Invoke(p, output, e); };
        return new Panel { Children = { row, dot } };
    }

    private JsonNode? Current(PortDef p) => Block.Params[p.Name] ?? p.Default;

    private Control Editor(PortDef p)
    {
        var current = Current(p);
        if (p.Choices is { Count: > 0 } choices) return ChoiceEditor(p, choices, current);
        if (p.Type == ValueType.Bool)
        {
            var sw = new SwitchTrack(shell: true) { IsOn = current is JsonValue v && v.TryGetValue<bool>(out var b) && b, VerticalAlignment = VerticalAlignment.Center };
            sw.PointerPressed += (_, e) => { e.Handled = true; ValueSet?.Invoke(p.Name, !sw.IsOn); };
            return sw;
        }
        if (p.Type == ValueType.Int && (p.Name is "trackId" or "track" || Def.Type == "value.track") && Tracks?.Invoke() is { Count: > 0 } tracks)
            return TrackEditor(p, tracks, current);
        return TextEditor(p, current);
    }

    private Control ChoiceEditor(PortDef p, IReadOnlyList<string> choices, JsonNode? current)
    {
        {
            var box = new ComboBox
            {
                ItemsSource = choices, SelectedItem = (string?)current ?? choices[0], FontSize = NotaType.Caption,
                MinHeight = 16, Height = 16, Padding = new Thickness(6, 0), VerticalAlignment = VerticalAlignment.Center,
            };
            box.SelectionChanged += (_, _) => { if (box.SelectedItem is string s) ValueSet?.Invoke(p.Name, s); };
            return box;
        }
    }

    private Control TrackEditor(PortDef p, IReadOnlyList<(int Id, string Name)> tracks, JsonNode? current)
    {
        {
            int id = current is JsonValue tv && tv.TryGetValue<double>(out var td) ? (int)td : 0;
            var items = tracks.Select(t => $"{t.Id} · {t.Name}").ToList();
            var box = new ComboBox
            {
                ItemsSource = items, FontSize = NotaType.Caption, MinHeight = 16, Height = 16, MaxWidth = 120,
                Padding = new Thickness(6, 0), VerticalAlignment = VerticalAlignment.Center, PlaceholderText = Loc.T("patch.track"),
                SelectedIndex = tracks.ToList().FindIndex(t => t.Id == id),
            };
            box.SelectionChanged += (_, _) => { if (box.SelectedIndex >= 0) ValueSet?.Invoke(p.Name, tracks[box.SelectedIndex].Id); };
            return box;
        }
    }

    private Control TextEditor(PortDef p, JsonNode? current)
    {
        var text = new TextBox
        {
            Text = current switch { null => "", JsonValue jv when jv.TryGetValue<string>(out var s) => s, _ => current.ToJsonString() },
            FontSize = NotaType.Caption, MinHeight = 16, Height = 16, Width = p.Type == ValueType.Text || p.Type == ValueType.Any ? 90 : 56,
            Padding = new Thickness(4, 0), VerticalAlignment = VerticalAlignment.Center, Classes = { "field" },
            PlaceholderText = p.Required ? Loc.T("patch.needed") : null,
        };
        void Commit()
        {
            var value = Parse(text.Text ?? "", p.Type);
            if ((value?.ToJsonString() ?? "") == (Block.Params[p.Name]?.ToJsonString() ?? "")) return;
            ValueSet?.Invoke(p.Name, value);
        }
        text.LostFocus += (_, _) => Commit();
        text.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Commit(); e.Handled = true; } };
        return text;
    }

    /// <summary>What was typed, as the port's type: a number, yes/no, text; empty is the default.</summary>
    internal static JsonNode? Parse(string text, ValueType type)
    {
        text = text.Trim();
        if (text.Length == 0) return null;
        bool number = double.TryParse(text.Replace('−', '-'), NumberStyles.Float, CultureInfo.InvariantCulture, out var d);
        return type switch
        {
            ValueType.Number => number ? JsonValue.Create(d) : text,
            ValueType.Int => number ? JsonValue.Create((long)Math.Round(d)) : text,
            ValueType.Text => text,
            ValueType.List => TryJson(text) ?? text,
            _ => number ? JsonValue.Create(d) : text is "true" or "false" ? JsonValue.Create(text == "true") : TryJson(text) ?? text,
        };
    }

    private static JsonNode? TryJson(string text)
    {
        if (!(text.StartsWith('[') || text.StartsWith('{'))) return null;
        try { return JsonNode.Parse(text); }
        catch (System.Text.Json.JsonException) { return null; }
    }

    /// <summary>A port: a square for an event, a diamond for a value; a device patch's port is a
    /// dot in the colour of what it carries, ringed in the box's own fill so it sits on the edge.</summary>
    private sealed class PortMark : Control
    {
        private readonly PortKind _kind;
        private readonly PortSignal _signal;
        public PortMark(PortKind kind, PortSignal signal)
        {
            _kind = kind;
            _signal = signal;
            Width = 10;
            Height = 10;
            VerticalAlignment = VerticalAlignment.Center;
            Cursor = new Cursor(StandardCursorType.Cross);
        }

        public override void Render(DrawingContext ctx)
        {
            if (_signal != PortSignal.None)
            {
                ctx.DrawEllipse(NotaPalette.SurfaceRaised, null, new Point(5, 5), 5, 5);
                ctx.DrawEllipse(Ink(_signal), null, new Point(5, 5), 4, 4);
                return;
            }
            var pen = new Pen(NotaPalette.TextSecondary, 1.2);
            var fill = NotaPalette.Panel;
            if (_kind == PortKind.Event)
            {
                ctx.DrawRectangle(fill, pen, new Rect(1.5, 1.5, 7, 7), 1, 1);
                return;
            }
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(new Point(5, 0.8), true);
                c.LineTo(new Point(9.2, 5));
                c.LineTo(new Point(5, 9.2));
                c.LineTo(new Point(0.8, 5));
                c.EndFigure(true);
            }
            ctx.DrawGeometry(fill, pen, g);
        }
    }
}
