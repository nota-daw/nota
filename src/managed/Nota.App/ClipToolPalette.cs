// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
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
    private EditTool? _optionsFor;

    /// <summary>The draw lengths Draw offers besides "Last used": 1/32 … 1 bar.</summary>
    internal static readonly GridStep[] DrawLengths = { GridStep.Of(0, false), GridStep.Of(1, false), GridStep.Of(2, false), GridStep.Of(3, false), GridStep.Of(4, false), GridStep.Of(5, false) };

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
        Children.Add(_options);
        AttachedToVisualTree += (_, _) => { ClipToolPrefs.Changed += Paint; Paint(); };
        DetachedFromVisualTree += (_, _) => ClipToolPrefs.Changed -= Paint;
        Paint();
    }

    internal static GlyphKind GlyphOf(EditTool tool) => tool switch
    {
        EditTool.Draw => GlyphKind.Pencil,
        EditTool.Erase => GlyphKind.Eraser,
        _ => GlyphKind.Pointer,
    };

    private void Paint()
    {
        var s = ClipToolPrefs.State;
        string hold = Keys.Bindings.Current(ClipToolKeys.HoldId)?.ToGlyphs() ?? "";
        foreach (var (tool, b, mark) in _buttons)
        {
            b.IsChecked = tool == s.Primary;
            mark.IsVisible = tool == s.Secondary && s.Secondary != s.Primary;
            string key = Keys.Bindings.Current(EditTools.ActionId(tool))?.ToGlyphs() ?? "";
            ToolTip.SetTip(b, Loc.F("clip_tools.tool_tip", KeyActionCatalog.ToolName(tool), key, hold)
                + (mark.IsVisible ? " · " + Loc.T("clip_tools.secondary_mark") : ""));
        }
        // Rebuilt only when the active tool changes, so a value being dragged keeps its control.
        var active = s.ActiveFor(_kind);
        if (_optionsFor == active) return;
        _options.Content = Options(active);
        _optionsFor = active;
    }

    // The active tool's options, or nothing when it has none in this editor.
    private Control? Options(EditTool tool)
    {
        if (_kind != ToolEditor.Midi) return null;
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
                int current = d.Length is { } l ? Array.IndexOf(DrawLengths, l) + 1 : 0;
                var length = ClipEditorKit.Dropdown(lengthText, a => ClipEditorKit.ShowMenu(a, names, current,
                    i => ClipToolPrefs.SetDraw(ClipToolPrefs.Draw with { Length = i == 0 ? null : DrawLengths[i - 1] })));
                row.Children.Add(ClipEditorKit.StripLabel(Loc.T("clip_tools.length")));
                row.Children.Add(length);
                var vel = new DragNumber(d.Velocity, 1, 127, 1) { Width = 34 };
                vel.ValueChanged += v => ClipToolPrefs.SetDraw(ClipToolPrefs.Draw with { Velocity = (int)Math.Round(v) });
                row.Children.Add(ClipEditorKit.StripLabel(Loc.T("clip_tools.velocity")));
                row.Children.Add(ClipEditorKit.Field(vel, 4));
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

    private static string LengthLabel(GridStep? step) => step is { } s ? s.Label : Loc.T("clip_tools.last_used");
}
