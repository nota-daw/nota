// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The clip editor's tool palette in the header (specs/125, FR-011–FR-014a): one segment per
// tool the editor offers, the primary tool in the picked look and a small ink 2 mark on the
// secondary tool; a click picks the primary, a right-click the secondary. Beside it, the
// active tool's name and its options (FR-013) — only that tool's. Every open editor shares
// one tool state (ClipToolPrefs), so the palettes stay in step.

using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Nota.App.Input;
using Nota.Application.Editing;
using Nota.Application.Editing.EditTools;
using Nota.Application.Input;
using Nota.Application.Localization;

namespace Nota.App;

internal sealed class ClipToolPalette : StackPanel
{
    private readonly ToolEditor _kind;
    private readonly List<(EditTool Tool, ToggleButton Button, Ellipse Mark)> _buttons = new();
    private readonly ContentControl _options = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly Button? _openOptions;
    private EditTool? _optionsFor;

    /// <summary>The draw lengths Draw offers besides "Last used": 1/32 … 1 bar.</summary>
    internal static readonly GridStep[] DrawLengths = { GridStep.Of(0, false), GridStep.Of(1, false), GridStep.Of(2, false), GridStep.Of(3, false), GridStep.Of(4, false), GridStep.Of(5, false) };

    /// <summary>What is edited takes no other tool than the pointer (a clip's ADSR).</summary>
    public bool PointerOnly { get => _pointerOnly; set { _pointerOnly = value; Paint(); } }
    private bool _pointerOnly;

    public ClipToolPalette(ToolEditor kind)
    {
        _kind = kind;
        Orientation = Orientation.Horizontal;
        Spacing = 10;
        VerticalAlignment = VerticalAlignment.Center;
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        foreach (var tool in EditTools.OfferedBy(kind))
        {
            var t = tool;
            var mark = new Ellipse
            {
                Width = 4, Height = 4, Fill = NotaPalette.TextSecondary, IsVisible = false, IsHitTestVisible = false,
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 3, 3, 0),
            };
            var b = new ToggleButton
            {
                Classes = { "seg" }, Width = 30, Padding = new Thickness(0),
                Content = new Glyph(GlyphOf(tool), 16), HorizontalContentAlignment = HorizontalAlignment.Center,
            };
            b.Click += (_, _) => { ClipToolPrefs.State.SetPrimary(t); Paint(); };
            if (kind == ToolEditor.Midi) MidiToolbarHelp.Attach(b, name: KeyActionCatalog.ToolName(t));
            b.AddHandler(PointerPressedEvent, (_, e) =>
            {
                if (!e.GetCurrentPoint(b).Properties.IsRightButtonPressed) return;
                ClipToolPrefs.State.SetSecondary(t);
                e.Handled = true;
            }, Avalonia.Interactivity.RoutingStrategies.Tunnel);
            row.Children.Add(new Panel { Children = { b, mark } });
            _buttons.Add((tool, b, mark));
        }
        Children.Add(new Border { Classes = { "segmented" }, Child = row, VerticalAlignment = VerticalAlignment.Center });
        if (kind == ToolEditor.Midi)
        {
            _openOptions = new Button
            {
                Name = "MidiToolOptions", Classes = { "ghost" }, Content = new Glyph(GlyphKind.ChevronDown, 10),
                Width = 24, Padding = new Thickness(0), Flyout = new Flyout { Content = _options },
            };
            MidiToolbarHelp.Attach(_openOptions, Loc.T("clip_editor.options"));
            Spacing = 2;
            Children.Add(_openOptions);
        }
        else Children.Add(_options);
        AttachedToVisualTree += (_, _) => { ClipToolPrefs.Changed += Paint; Paint(); };
        DetachedFromVisualTree += (_, _) => ClipToolPrefs.Changed -= Paint;
        Paint();
    }

    internal static GlyphKind GlyphOf(EditTool tool) => tool switch
    {
        EditTool.Draw => GlyphKind.Pencil,
        EditTool.Paint => GlyphKind.Brush,
        EditTool.Line => GlyphKind.LineTool,
        EditTool.Erase => GlyphKind.Eraser,
        EditTool.Split => GlyphKind.Split,
        EditTool.Mute => GlyphKind.MuteNote,
        _ => GlyphKind.Pointer,
    };

    private void Paint()
    {
        var s = ClipToolPrefs.State;
        string hold = Keys.Bindings.Current(ClipToolKeys.HoldId)?.ToGlyphs() ?? "";
        foreach (var (tool, b, mark) in _buttons)
        {
            b.IsChecked = tool == (_pointerOnly ? EditTool.Select : s.Primary);
            b.IsEnabled = !_pointerOnly || tool == EditTool.Select;
            mark.IsVisible = tool == s.Secondary && s.Secondary != s.Primary;
            string key = Keys.Bindings.Current(EditTools.ActionId(tool))?.ToGlyphs() ?? "";
            ToolTip.SetTip(b, Loc.F("clip_tools.tool_tip", KeyActionCatalog.ToolName(tool), key, hold)
                + (mark.IsVisible ? " · " + Loc.T("clip_tools.secondary_mark") : ""));
        }
        // Rebuilt only when the active tool changes, so a value being dragged keeps its control.
        var active = _pointerOnly ? EditTool.Select : s.ActiveFor(_kind);
        if (_optionsFor == active) return;
        var options = Options(active);
        _options.Content = options;
        if (_openOptions is not null)
        {
            _openOptions.IsEnabled = options is not null;
            if (options is null) _openOptions.Flyout!.Hide();
            else if (options is StackPanel row) LabelOptions(row);
        }
        _optionsFor = active;
    }

    private static void LabelOptions(StackPanel row)
    {
        string? label = null;
        foreach (var control in row.Children)
        {
            if (control is TextBlock text) label = text.Text;
            else if (control is ToggleButton toggle) MidiToolbarHelp.Attach(toggle, toggle.Content as string);
            else if (control is Border { Child: StackPanel group })
            {
                foreach (ToggleButton button in group.Children) MidiToolbarHelp.Attach(button, button.Content as string);
            }
            else if (control is Border { Child: DragNumber number })
            {
                MidiToolbarHelp.Attach(number, label);
                number.KeyDown += (_, e) =>
                {
                    if (!number.IsFocused || e.Key != Key.Enter) return;
                    number.BeginEdit();
                    e.Handled = true;
                };
            }
            else MidiToolbarHelp.Attach(control, label);
        }
    }

    // The active tool's options, or nothing when it has none in this editor. The audio editor
    // reads only Line's (its envelope ramp's shape and step).
    private Control? Options(EditTool tool)
    {
        if (_kind != ToolEditor.Midi && tool != EditTool.Line) return null;
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        switch (tool)
        {
            case EditTool.Select:
            {
                var seg = ClipEditorKit.Segments(new[] { Loc.T("clip_tools.marquee"), Loc.T("clip_tools.lasso") },
                    (int)ClipToolPrefs.Select.Shape, i => ClipToolPrefs.SetSelect(ClipToolPrefs.Select with { Shape = (SelectShape)i }), out _);
                row.Children.Add(seg);
                break;
            }
            case EditTool.Draw:
            {
                var d = ClipToolPrefs.Draw;
                var lengthText = new TextBlock { Text = LengthLabel(d.Length), FontSize = NotaType.Body, Foreground = NotaPalette.TextPrimary };
                var names = new string[DrawLengths.Length + 1];
                names[0] = Loc.T("clip_tools.last_used");
                for (int i = 0; i < DrawLengths.Length; i++) names[i + 1] = DrawLengths[i].Label;
                var length = ClipEditorKit.Dropdown(lengthText, a => ClipEditorKit.ShowMenu(a, names,
                    ClipToolPrefs.Draw.Length is { } l ? Array.IndexOf(DrawLengths, l) + 1 : 0,
                    i =>
                    {
                        ClipToolPrefs.SetDraw(ClipToolPrefs.Draw with { Length = i == 0 ? null : DrawLengths[i - 1] });
                        lengthText.Text = LengthLabel(ClipToolPrefs.Draw.Length);
                    }));
                row.Children.Add(ClipEditorKit.StripLabel(Loc.T("clip_tools.length")));
                row.Children.Add(length);
                var vel = new DragNumber(d.Velocity, 1, 127, 1) { Width = 34 };
                vel.ValueChanged += v => ClipToolPrefs.SetDraw(ClipToolPrefs.Draw with { Velocity = (int)Math.Round(v) });
                row.Children.Add(ClipEditorKit.StripLabel(Loc.T("clip_tools.velocity")));
                row.Children.Add(ClipEditorKit.Field(vel, 4));
                row.Children.Add(ClipEditorKit.StripLabel(Loc.T("clip_tools.chord")));
                row.Children.Add(ChordDropdown());
                break;
            }
            case EditTool.Paint:
            {
                var o = ClipToolPrefs.Paint;
                row.Children.Add(ClipEditorKit.StripLabel(Loc.T("clip_tools.step")));
                row.Children.Add(StepDropdown(o.Step, s => ClipToolPrefs.SetPaint(ClipToolPrefs.Paint with { Step = s })));
                row.Children.Add(ClipEditorKit.Segments(new[] { Loc.T("clip_tools.repeat"), Loc.T("clip_tools.up"), Loc.T("clip_tools.down"), Loc.T("clip_tools.random") },
                    (int)o.Pattern, i => ClipToolPrefs.SetPaint(ClipToolPrefs.Paint with { Pattern = (PaintPattern)i }), out _));
                var vel = new DragNumber(o.Velocity, 1, 127, 1) { Width = 34 };
                vel.ValueChanged += v => ClipToolPrefs.SetPaint(ClipToolPrefs.Paint with { Velocity = (int)Math.Round(v) });
                row.Children.Add(ClipEditorKit.StripLabel(Loc.T("clip_tools.velocity")));
                row.Children.Add(ClipEditorKit.Field(vel, 4));
                break;
            }
            case EditTool.Line:
            {
                var o = ClipToolPrefs.Line;
                row.Children.Add(ClipEditorKit.Segments(new[] { Loc.T("clip_tools.line_straight"), Loc.T("clip_tools.line_curve"), Loc.T("clip_tools.line_steps") },
                    (int)o.Shape, i => ClipToolPrefs.SetLine(ClipToolPrefs.Line with { Shape = (LineShape)i }), out _));
                row.Children.Add(ClipEditorKit.StripLabel(Loc.T("clip_tools.step")));
                row.Children.Add(StepDropdown(o.Step, s => ClipToolPrefs.SetLine(ClipToolPrefs.Line with { Step = s })));
                break;
            }
            case EditTool.Split:
            {
                var o = ClipToolPrefs.Split;
                row.Children.Add(ClipEditorKit.StripLabel(Loc.T("clip_tools.cut_at")));
                row.Children.Add(ClipEditorKit.Segments(new[] { Loc.T("clip_tools.cut_grid"), Loc.T("clip_tools.cut_pointer") },
                    (int)o.CutAt, i => ClipToolPrefs.SetSplit(ClipToolPrefs.Split with { CutAt = (CutAt)i }), out _));
                var all = new ToggleButton { Classes = { "chip" }, Content = Loc.T("clip_tools.every_note_under_cut"), IsChecked = o.AllUnderCut };
                all.IsCheckedChanged += (_, _) => ClipToolPrefs.SetSplit(ClipToolPrefs.Split with { AllUnderCut = all.IsChecked == true });
                row.Children.Add(all);
                break;
            }
            case EditTool.Erase:
            {
                var seg = ClipEditorKit.Segments(new[] { Loc.T("clip_tools.erase_notes"), Loc.T("clip_tools.erase_lane"), Loc.T("clip_tools.erase_both") },
                    (int)ClipToolPrefs.Erase.Target, i => ClipToolPrefs.SetErase(new EraseOptions { Target = (EraseTarget)i }), out _);
                row.Children.Add(seg);
                break;
            }
            default:
                return null;
        }
        return row;
    }

    // A grid-step dropdown (1/32 … 1/2) for Paint's and Line's Step.
    private static Control StepDropdown(GridStep current, Action<GridStep> pick)
    {
        var steps = DrawLengths[..^1];
        var text = new TextBlock { Text = current.Label, FontSize = NotaType.Body, Foreground = NotaPalette.TextPrimary };
        var names = Array.ConvertAll(steps, s => s.Label);
        return ClipEditorKit.Dropdown(text, a => ClipEditorKit.ShowMenu(a, names, Array.IndexOf(steps, current), i =>
        {
            current = steps[i];
            text.Text = current.Label;
            pick(current);
        }));
    }

    // Draw's chord stamp: Off or one of the chords, built up from the clicked pitch.
    private static Control ChordDropdown()
    {
        var ids = new string[Chords.All.Count];
        var names = new string[ids.Length];
        for (int i = 0; i < ids.Length; i++) { ids[i] = Chords.All[i].Id; names[i] = ChordName(ids[i]); }
        int Current() => Math.Max(0, Array.IndexOf(ids, ClipToolPrefs.Draw.Chord));
        var text = new TextBlock { Text = names[Current()], FontSize = NotaType.Body, Foreground = NotaPalette.TextPrimary };
        return ClipEditorKit.Dropdown(text, a => ClipEditorKit.ShowMenu(a, names, Current(), i =>
        {
            ClipToolPrefs.SetDraw(ClipToolPrefs.Draw with { Chord = ids[i] });
            text.Text = names[Current()];
        }));
    }

    private static string ChordName(string id) => id switch
    {
        Chords.Off => Loc.T("clip_tools.chord_off"),
        "major" => Loc.T("clip_tools.chord_major"),
        "minor" => Loc.T("clip_tools.chord_minor"),
        "diminished" => Loc.T("clip_tools.chord_diminished"),
        "augmented" => Loc.T("clip_tools.chord_augmented"),
        "sus2" => Loc.T("clip_tools.chord_sus2"),
        "sus4" => Loc.T("clip_tools.chord_sus4"),
        "major7" => Loc.T("clip_tools.chord_major7"),
        "minor7" => Loc.T("clip_tools.chord_minor7"),
        "dominant7" => Loc.T("clip_tools.chord_dominant7"),
        _ => id,
    };

    private static string LengthLabel(GridStep? step) => step is { } s ? s.Label : Loc.T("clip_tools.last_used");
}
