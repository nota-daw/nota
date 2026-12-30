// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The Patch editor (specs/127 US5, T072, mockup § 3): a tool drawn as boxes and wires instead
// of written. Left, the box browser (search, groups with counts; click a box to put it in the
// middle of the board, or drag it onto the board). Middle, the board. The header has the
// name, Run, Undo / Redo and Show as script, which prints the JavaScript the patch runs as
// (read-only). Every change is one undo step and is saved at once, like a script's Save; a
// change the patch cannot run with marks its box red and says why. A draft from the
// Assistant shows above the board, to look at, allow or discard (FR-005). PatchModel holds the
// patch and decides; this file draws it.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Nota.Application.Localization;
using Nota.Application.Scripts;
using Nota.Application.Patches;
using Nota.Presentation.Scripts;

namespace Nota.App.Scripting;

internal sealed class PatchEditor : NotaWindow
{
    private static readonly Dictionary<Guid, PatchEditor> Open = new();

    private readonly PatchModel _model;
    private readonly PatchBoard _board;
    private readonly TextBox _name = new() { Classes = { "field" }, Width = 220, FontSize = NotaType.Body };
    private readonly TextBlock _meta = new() { FontSize = NotaType.Caption, Foreground = NotaPalette.TextTertiary, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
    private readonly Button _undoBtn, _redoBtn, _runBtn, _scriptBtn;
    private readonly TextBox _search = new() { Classes = { "search" }, Margin = new Thickness(8, 8, 8, 6) };
    private readonly StackPanel _browser = new();
    private readonly TextBlock _problem = new() { FontSize = NotaType.Caption, Foreground = NotaPalette.Danger, TextWrapping = TextWrapping.Wrap };
    private readonly Border _problemBar;
    private readonly Border _draftBar;
    private readonly TextBlock _draftText = new() { FontSize = NotaType.Caption, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly Button _draftShow;
    private readonly CodeEditor _script = new();
    private readonly Border _scriptPane;
    private BlockDef? _dragging;  // a box being dragged from the browser

    /// <summary>Open the editor for this tool patch, or bring its window forward.</summary>
    public static void Show(IScriptLibrary svc, ScriptItem item, Window? owner, Func<string, string, string, Task<bool>> ask)
    {
        if (Open.TryGetValue(item.Id, out var w)) { w.Activate(); return; }
        w = new PatchEditor(svc, item, ask);
        Open[item.Id] = w;
        w.Closed += (_, _) => Open.Remove(item.Id);
        if (owner is not null) w.Show(owner); else w.Show();
    }

    private PatchEditor(IScriptLibrary svc, ScriptItem item, Func<string, string, string, Task<bool>> ask)
    {
        _model = new PatchModel(svc, item, ask, action => Dispatcher.UIThread.Post(action));
        Title = Loc.F("patch.title", item.Name);
        Width = 1180;
        Height = 720;
        MinWidth = 720;
        MinHeight = 420;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = NotaPalette.Panel;

        _board = new PatchBoard(() => _model.Document, () => _model.Blocks, (_, change) => _model.Edit(change));
        PatchBox.Tracks = () => svc.TrackNames?.Invoke() ?? [];

        // ---- header ----------------------------------------------------------------------------
        _name.Text = _model.Document.Name;
        _name.LostFocus += (_, _) => Rename();
        _name.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Rename(); _board.Focus(); e.Handled = true; } };
        _undoBtn = TextButton(Loc.T("patch.undo"), Loc.T("patch.undo_tip"), _model.Undo);
        _redoBtn = TextButton(Loc.T("patch.redo"), Loc.T("patch.redo_tip"), _model.Redo);
        _runBtn = new Button { Content = Loc.T("scripts.run"), Classes = { "ghost" }, Margin = new Thickness(6, 0, 0, 0) };
        _runBtn.Click += async (_, _) => await RunAsync();
        _scriptBtn = new Button { Content = Loc.T("patch.show_script"), Classes = { "ghost" }, Margin = new Thickness(6, 0, 0, 0) };
        _scriptBtn.Click += (_, _) => ToggleScript();
        ToolTip.SetTip(_scriptBtn, Loc.T("patch.show_script_tip"));
        var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Children = { _name, _meta } };
        var right = new StackPanel
        {
            Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right,
            Children = { _undoBtn, _redoBtn, _scriptBtn, _runBtn },
        };
        var headGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { left, right } };
        Grid.SetColumn(right, 1);
        var head = new Border { Padding = new Thickness(10, 7), BorderBrush = NotaPalette.Rule, BorderThickness = new Thickness(0, 0, 0, 1), Child = headGrid };

        // ---- draft and problem bars -----------------------------------------------------------
        _draftShow = new Button { Classes = { "ghost" } };
        _draftShow.Click += (_, _) => _model.ToggleDraft();
        var allow = new Button { Content = Loc.T("scripts.draft.allow"), Classes = { "primary" } };
        allow.Click += (_, _) => _model.AllowDraft();
        var discard = new Button { Content = Loc.T("scripts.draft.discard"), Classes = { "ghost" } };
        discard.Click += (_, _) => _model.DiscardDraft();
        var draftButtons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { _draftShow, discard, allow } };
        var draftGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
        var draftGlyph = new Glyph { Kind = GlyphKind.Assistant, Width = 14, Height = 14, Foreground = NotaPalette.AccentBright, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(_draftText, 1);
        Grid.SetColumn(draftButtons, 2);
        draftGrid.Children.Add(draftGlyph);
        draftGrid.Children.Add(_draftText);
        draftGrid.Children.Add(draftButtons);
        _draftBar = new Border { Background = NotaPalette.AccentSoft, Padding = new Thickness(10, 5), Child = draftGrid, IsVisible = false };
        _problemBar = new Border
        {
            Padding = new Thickness(10, 5), BorderBrush = NotaPalette.Rule, BorderThickness = new Thickness(0, 1, 0, 0), Child = _problem, IsVisible = false,
        };

        // ---- the browser -------------------------------------------------------------------------
        _search.PlaceholderText = Loc.T("patch.find_box");
        _search.TextChanged += (_, _) => RebuildBrowser();
        var browserPane = new DockPanel { Width = 230 };
        DockPanel.SetDock(_search, Dock.Top);
        browserPane.Children.Add(_search);
        browserPane.Children.Add(new ScrollViewer { Content = _browser, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled });
        var browserBorder = new Border { BorderBrush = NotaPalette.Seam, BorderThickness = new Thickness(0, 0, 1, 0), Child = browserPane };

        // ---- Show as script ------------------------------------------------------------------------
        _scriptPane = new Border { Width = 380, BorderBrush = NotaPalette.Seam, BorderThickness = new Thickness(1, 0, 0, 0), Child = _script, IsVisible = false };

        var body = new DockPanel();
        DockPanel.SetDock(head, Dock.Top); body.Children.Add(head);
        DockPanel.SetDock(_draftBar, Dock.Top); body.Children.Add(_draftBar);
        DockPanel.SetDock(_problemBar, Dock.Bottom); body.Children.Add(_problemBar);
        DockPanel.SetDock(browserBorder, Dock.Left); body.Children.Add(browserBorder);
        DockPanel.SetDock(_scriptPane, Dock.Right); body.Children.Add(_scriptPane);
        body.Children.Add(_board);
        SetBody(body);

        // A box dragged from the browser lands where the pointer is let go over the board.
        body.AddHandler(PointerMovedEvent, (_, e) => { if (_dragging is not null) Cursor = new Cursor(Over(e) ? StandardCursorType.DragCopy : StandardCursorType.No); }, handledEventsToo: true);
        body.AddHandler(PointerReleasedEvent, (_, e) =>
        {
            if (_dragging is not { } def) return;
            _dragging = null;
            Cursor = Cursor.Default;
            if (Over(e)) Place(def, _board.ToPatch(e.GetPosition(_board)));
        }, handledEventsToo: true);

        KeyDown += OnKey;
        _model.Changed += Show;
        _model.BlocksChanged += RebuildBrowser;
        _model.Gone += Close;
        _model.Problem += text => { _problem.Text = text; _problemBar.IsVisible = true; };
        Closed += (_, _) => { _model.Dispose(); Rename(); };
        RebuildBrowser();
        Show();
    }

    private bool Over(PointerEventArgs e)
    {
        var p = e.GetPosition(_board);
        return p.X >= 0 && p.Y >= 0 && p.X < _board.Bounds.Width && p.Y < _board.Bounds.Height;
    }

    private static Button TextButton(string text, string tip, Action click)
    {
        var b = new Button { Classes = { "ghost" }, Content = text, Margin = new Thickness(6, 0, 0, 0) };
        ToolTip.SetTip(b, tip);
        b.Click += (_, _) => click();
        return b;
    }

    private void Rename()
    {
        if (_model.Rename(_name.Text ?? "")) Title = Loc.F("patch.title", _model.Item.Name);
    }

    /// <summary>Draw everything again: boxes, errors, the header, the draft bar, the script.</summary>
    private void Show()
    {
        var check = _model.Check();
        var compiled = check.Compiled;
        _board.Rebuild();
        _board.SetErrors(check.Errors);
        _problem.Text = check.Problem;
        _problemBar.IsVisible = check.Problem.Length > 0;

        _name.Text = _model.Document.Name;
        _name.IsReadOnly = _model.ShowingDraft;
        _meta.Text = _model.Meta();
        _undoBtn.IsEnabled = _model.CanUndo;
        _redoBtn.IsEnabled = _model.CanRedo;
        _runBtn.IsEnabled = _model.CanRun(compiled);
        ToolTip.SetTip(_runBtn, _model.Item.Tool is null ? Loc.T("patch.run_needs_on_run") : Loc.T("scripts.run_tip"));

        _draftBar.IsVisible = _model.Item.Draft is not null;
        if (_model.Item.Draft is { } draft)
        {
            _draftText.Text = PatchModel.DraftText(draft);
            _draftShow.Content = _model.ShowingDraft ? Loc.T("scripts.draft.show_mine") : Loc.T("scripts.draft.show_draft");
        }
        if (_scriptPane.IsVisible) _script.Load(compiled.Ok ? compiled.Script : string.Join("\n", compiled.Errors.Select(e => "// " + e)), readOnly: true);
    }

    private void ToggleScript()
    {
        _scriptPane.IsVisible = !_scriptPane.IsVisible;
        _scriptBtn.Content = _scriptPane.IsVisible ? Loc.T("patch.hide_script") : Loc.T("patch.show_script");
        Show();
    }

    // ---- running ----------------------------------------------------------------------------------

    private async Task RunAsync()
    {
        _runBtn.IsEnabled = false;
        await _model.RunAsync();
    }

    // ---- the browser --------------------------------------------------------------------------------

    private readonly HashSet<string> _folded = [];

    private void RebuildBrowser()
    {
        _browser.Children.Clear();
        string q = _search.Text?.Trim() ?? "";
        foreach (var group in _model.Blocks.All.GroupBy(b => b.Group))
        {
            var list = group.Where(b => q.Length == 0 || b.Title.Contains(q, StringComparison.OrdinalIgnoreCase)
                                        || b.Type.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
            if (list.Count == 0) continue;
            bool folded = q.Length == 0 && _folded.Contains(group.Key);
            var caret = new Glyph { Kind = folded ? GlyphKind.CaretRight : GlyphKind.CaretDown, Width = 10, Height = 10, Foreground = NotaPalette.TextTertiary, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center };
            var headRow = new DockPanel { Margin = new Thickness(10, 8, 10, 3), Background = Brushes.Transparent, Cursor = new Cursor(StandardCursorType.Hand) };
            var count = new TextBlock { Text = list.Count.ToString(), FontSize = NotaType.Caption, Foreground = NotaPalette.TextTertiary };
            DockPanel.SetDock(caret, Dock.Left);
            DockPanel.SetDock(count, Dock.Right);
            headRow.Children.Add(caret);
            headRow.Children.Add(count);
            headRow.Children.Add(new TextBlock { Text = group.Key, FontSize = NotaType.Caption, Foreground = NotaPalette.TextTertiary });
            string key = group.Key;
            headRow.PointerPressed += (_, _) => { if (!_folded.Remove(key)) _folded.Add(key); RebuildBrowser(); };
            _browser.Children.Add(headRow);
            if (folded) continue;
            foreach (var def in list) _browser.Children.Add(BrowserRow(def));
        }
        if (_browser.Children.Count == 0)
            _browser.Children.Add(new TextBlock { Text = Loc.T("scripts.nothing_found"), FontSize = NotaType.Body, Foreground = NotaPalette.TextTertiary, Margin = new Thickness(12, 10) });
    }

    private Control BrowserRow(BlockDef def)
    {
        var mark = new Border
        {
            Width = 8, Height = 8, CornerRadius = NotaRadius.Fine, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center,
            Background = def.Family switch
            {
                BlockFamily.Event => NotaPalette.Accent,
                BlockFamily.Operation => NotaPalette.Steel,
                _ => NotaPalette.TextTertiary,
            },
        };
        var row = new DockPanel();
        DockPanel.SetDock(mark, Dock.Left);
        row.Children.Add(mark);
        row.Children.Add(new TextBlock { Text = def.Title, FontSize = NotaType.Body, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center });
        var cell = new Border
        {
            Height = 24, Padding = new Thickness(10, 0), Margin = new Thickness(4, 0), CornerRadius = new CornerRadius(NotaRadius.CellValue),
            Background = Brushes.Transparent, Child = row, Cursor = new Cursor(StandardCursorType.Hand),
        };
        ToolTip.SetTip(cell, def.Description.Length > 0 ? def.Description : null);
        cell.PointerEntered += (_, _) => cell.Background = NotaPalette.SurfaceHover;
        cell.PointerExited += (_, _) => cell.Background = Brushes.Transparent;
        Point? down = null;
        cell.PointerPressed += (_, e) => { if (e.GetCurrentPoint(cell).Properties.IsLeftButtonPressed) down = e.GetPosition(this); };
        cell.PointerMoved += (_, e) =>
        {
            if (down is { } d && Point.Distance(d, e.GetPosition(this)) > 6 && _dragging is null && !_model.ShowingDraft) _dragging = def;
        };
        cell.PointerReleased += (_, e) =>
        {
            bool click = down is not null && _dragging is null;
            down = null;
            if (click && !_model.ShowingDraft) Place(def, _board.Centre - new Vector(80, 30));
        };
        return cell;
    }

    private void Place(BlockDef def, Point at)
    {
        string? id = null;
        _model.Edit(d => id = d.AddBlock(def.Type, at.X, at.Y).Id);
        if (id is not null) _board.Select(id);
        _board.Focus();
    }

    private void OnKey(object? sender, KeyEventArgs e)
    {
        if (e.Source is TextBox) return;
        bool mod = e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta);
        if (!mod) return;
        if (e.Key == Key.Z && e.KeyModifiers.HasFlag(KeyModifiers.Shift) || e.Key == Key.Y) { _model.Redo(); e.Handled = true; }
        else if (e.Key == Key.Z) { _model.Undo(); e.Handled = true; }
        else if (e.Key == Key.Enter) { _ = RunAsync(); e.Handled = true; }
    }
}
