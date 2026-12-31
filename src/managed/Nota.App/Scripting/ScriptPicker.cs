// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The Scripts panel's picker: a flyout with the search, the project's items and the library's,
// New script, New patch and Import….

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Nota.Application.Localization;
using Nota.Application.Scripts;
using Nota.Presentation.Scripts;

namespace Nota.App.Scripting;

internal sealed class ScriptPicker : Flyout
{
    private readonly ScriptsModel _model;
    private readonly Control _owner;
    private readonly Action<string> _status;
    private readonly TextBox _search;
    private readonly StackPanel _list = new() { Spacing = 1 };

    public ScriptPicker(ScriptsModel model, Control owner, Action newScript, Action newPatch, Action<string> status)
    {
        _model = model;
        _owner = owner;
        _status = status;
        _search = new TextBox { Classes = { "search" }, PlaceholderText = Loc.T("scripts.find"), Margin = new Thickness(8, 8, 8, 6) };
        _search.TextChanged += (_, _) => Rebuild();
        var newBtn = new Button { Classes = { "ghost" }, Content = Loc.T("scripts.new_script"), HorizontalAlignment = HorizontalAlignment.Left };
        newBtn.Click += (_, _) => { Hide(); newScript(); };
        var patchBtn = new Button { Classes = { "ghost" }, Content = Loc.T("scripts.new_patch"), HorizontalAlignment = HorizontalAlignment.Left };
        ToolTip.SetTip(patchBtn, Loc.T("scripts.new_patch_tip"));
        patchBtn.Click += (_, _) => { Hide(); newPatch(); };
        var listPane = new DockPanel { Width = 300, MaxHeight = 420 };
        DockPanel.SetDock(_search, Dock.Top);
        listPane.Children.Add(_search);
        var foot = new Border { Padding = new Thickness(8, 6), BorderBrush = NotaPalette.Rule, BorderThickness = new Thickness(0, 1, 0, 0),
            Child = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { newBtn, patchBtn, ToolSharingUi.ImportButton(owner, () => Hide(), status) } } };
        DockPanel.SetDock(foot, Dock.Bottom);
        listPane.Children.Add(foot);
        listPane.Children.Add(new ScrollViewer { Content = _list, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled });
        Content = listPane;
        Placement = PlacementMode.BottomEdgeAlignedLeft;
        Opened += (_, _) => _search.Focus();
    }

    public void Rebuild()
    {
        _list.Children.Clear();
        string q = _search.Text?.Trim() ?? "";
        var groups = _model.Groups(q);
        foreach (var (head, items) in groups)
        {
            _list.Children.Add(new TextBlock { Text = head, FontSize = NotaType.Caption, Foreground = NotaPalette.TextTertiary, Margin = new Thickness(12, 8, 8, 3) });
            foreach (var i in items) _list.Children.Add(ItemRow(i));
        }
        if (groups.Count == 0)
            _list.Children.Add(new TextBlock { Text = q.Length == 0 ? Loc.T("scripts.none_yet") : Loc.T("scripts.nothing_found"), Foreground = NotaPalette.TextTertiary, FontSize = NotaType.Body, Margin = new Thickness(12, 10) });
    }

    private Control ItemRow(ScriptItem item)
    {
        bool picked = ReferenceEquals(item, _model.Item);
        var name = new TextBlock { Text = item.Name, FontSize = NotaType.Body, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        var row = new DockPanel { LastChildFill = true };
        if (_model.TagOf(item) is { } kind && Tag(kind) is var tag)
        {
            var chip = new Border
            {
                Background = NotaPalette.Well, CornerRadius = new CornerRadius(NotaRadius.CellValue), Padding = new Thickness(5, 0), Height = 16,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0),
                Child = new TextBlock { Text = tag.Text, FontSize = NotaType.Caption, Foreground = tag.Ink, VerticalAlignment = VerticalAlignment.Center },
            };
            DockPanel.SetDock(chip, Dock.Right);
            row.Children.Add(chip);
        }
        var glyph = new Glyph { Kind = item.Kind == ScriptKind.ToolPatch ? GlyphKind.Patch : item.Tool is null ? GlyphKind.Doc : GlyphKind.Action, Width = 12, Height = 12, Margin = new Thickness(0, 0, 8, 0), Foreground = NotaPalette.TextSecondary };
        DockPanel.SetDock(glyph, Dock.Left);
        row.Children.Add(glyph);
        row.Children.Add(name);
        var cell = new Border
        {
            Height = 24, Padding = new Thickness(10, 0), Margin = new Thickness(4, 0), CornerRadius = new CornerRadius(NotaRadius.CellValue),
            Background = picked ? NotaPalette.SurfaceActive : Brushes.Transparent, Child = row, Cursor = new Cursor(StandardCursorType.Hand),
        };
        cell.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(cell).Properties.IsRightButtonPressed) return;
            Hide();
            _model.Select(item);
        };
        cell.ContextMenu = ItemMenu(item);
        return cell;
    }

    private static (string Text, IBrush Ink) Tag(ScriptTag tag) => tag switch
    {
        ScriptTag.NotAllowed => (Loc.T("scripts.tag.not_allowed"), NotaPalette.Warning),
        ScriptTag.Draft => (Loc.T("scripts.tag.draft"), NotaPalette.AccentBright),
        ScriptTag.Error => (Loc.T("scripts.tag.error"), NotaPalette.Danger),
        ScriptTag.Off => (Loc.T("scripts.tag.off"), NotaPalette.TextTertiary),
        ScriptTag.Destroys => (Loc.T("scripts.tag.destroys"), NotaPalette.TextSecondary),
        _ => (Loc.T("scripts.tag.listens"), NotaPalette.TextSecondary),
    };

    private ContextMenu ItemMenu(ScriptItem item)
    {
        var menu = new ContextMenu();
        var move = new MenuItem
        {
            Header = (item.Origin == ScriptOrigin.Library ? Loc.T("scripts.menu.move_to_project") : Loc.T("scripts.menu.move_to_library")),
        };
        move.Click += (_, _) => _model.Move(item);
        var delete = new MenuItem { Header = Loc.T("scripts.menu.delete") };
        delete.Click += (_, _) => _ = _model.DeleteAsync(item);
        menu.Items.Add(move); ToolSharingUi.AddItems(menu, item, _owner, _status, () => { if (ReferenceEquals(item, _model.Item)) _model.Show(keepText: false); });
        menu.Items.Add(new Separator());
        menu.Items.Add(delete);
        return menu;
    }
}
