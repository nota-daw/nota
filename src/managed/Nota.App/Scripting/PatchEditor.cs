// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The Patch editor (specs/127 US5, T072, mockup § 3): a tool drawn as boxes and wires instead
// of written. Left, the box browser (search, groups with counts; click a box to put it in the
// middle of the board, or drag it onto the board). Middle, the board. The header has the
// name, Run, Undo / Redo and Show as script, which prints the JavaScript the patch runs as
// (read-only). Every change is one undo step and is saved at once, like a script's Save; a
// change the patch cannot run with marks its box red and says why. A draft from the
// Assistant shows above the board, to look at, allow or discard (FR-005).

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Nota.Application.Localization;
using Nota.Scripting;
using Nota.Scripting.Model;
using Nota.Application.Patches;
using Nota.Scripting.Patches;
using Nota.Scripting.Runtime;

namespace Nota.App.Scripting;

internal sealed class PatchEditor : NotaWindow
{
    private static readonly Dictionary<Guid, PatchEditor> Open = new();

    private readonly ScriptingService _svc;
    private readonly ScriptItem _item;
    private readonly Func<string, string, string, Task<bool>> _ask;
    private PatchDocument _doc;
    private ToolBlocks _blocks;
    private readonly PatchBoard _board;
    private readonly Stack<string> _undo = new(), _redo = new();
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
    private bool _showingDraft;
    private string? _runError;   // the box a failed run stopped at, and why
    private string? _runErrorBox;
    private BlockDef? _dragging;  // a box being dragged from the browser

    /// <summary>Open the editor for this tool patch, or bring its window forward.</summary>
    public static void Show(ScriptingService svc, ScriptItem item, Window? owner, Func<string, string, string, Task<bool>> ask)
    {
        if (Open.TryGetValue(item.Id, out var w)) { w.Activate(); return; }
        w = new PatchEditor(svc, item, ask);
        Open[item.Id] = w;
        w.Closed += (_, _) => Open.Remove(item.Id);
        if (owner is not null) w.Show(owner); else w.Show();
    }

    private PatchEditor(ScriptingService svc, ScriptItem item, Func<string, string, string, Task<bool>> ask)
    {
        _svc = svc;
        _item = item;
        _ask = ask;
        _doc = PatchDocument.Parse(item.Source).Doc ?? new PatchDocument("tool", item.Name);
        _blocks = svc.Blocks();
        Title = Loc.F("patch.title", item.Name);
        Width = 1180;
        Height = 720;
        MinWidth = 720;
        MinHeight = 420;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = NotaPalette.Panel;

        _board = new PatchBoard(() => _doc, () => _blocks, Edit);
        PatchBox.Tracks = Tracks;

        // ---- header ----------------------------------------------------------------------------
        _name.Text = _doc.Name;
        _name.LostFocus += (_, _) => Rename();
        _name.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Rename(); _board.Focus(); e.Handled = true; } };
        _undoBtn = TextButton(Loc.T("patch.undo"), Loc.T("patch.undo_tip"), Undo);
        _redoBtn = TextButton(Loc.T("patch.redo"), Loc.T("patch.redo_tip"), Redo);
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
        _draftShow.Click += (_, _) => { _showingDraft = !_showingDraft; Reload(); };
        var allow = new Button { Content = Loc.T("scripts.draft.allow"), Classes = { "primary" } };
        allow.Click += (_, _) => AllowDraft();
        var discard = new Button { Content = Loc.T("scripts.draft.discard"), Classes = { "ghost" } };
        discard.Click += (_, _) => { _svc.DiscardDraft(_item); _showingDraft = false; Reload(); };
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
        _svc.Changed += OnServiceChanged;
        _svc.Host.ListenersChanged += OnListenersChanged;
        Closed += (_, _) => { _svc.Changed -= OnServiceChanged; _svc.Host.ListenersChanged -= OnListenersChanged; Rename(); };
        RebuildBrowser();
        Reload();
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

    private IReadOnlyList<(int Id, string Name)> Tracks() => _svc.TrackNames?.Invoke() ?? [];

    // ---- the document ---------------------------------------------------------------------------

    /// <summary>One change: kept for Undo, saved, the board redrawn and checked again.</summary>
    private void Edit(string what, Action<PatchDocument> change)
    {
        if (_showingDraft) return;
        string before = _doc.ToJson();
        var next = _doc.Clone();
        change(next);
        string after = next.ToJson();
        if (after == before) return;
        _undo.Push(before);
        _redo.Clear();
        _doc = next;
        Commit();
    }

    private void Undo()
    {
        if (_showingDraft || _undo.Count == 0) return;
        _redo.Push(_doc.ToJson());
        _doc = PatchDocument.Parse(_undo.Pop()).Doc!;
        Commit();
    }

    private void Redo()
    {
        if (_showingDraft || _redo.Count == 0) return;
        _undo.Push(_doc.ToJson());
        _doc = PatchDocument.Parse(_redo.Pop()).Doc!;
        Commit();
    }

    private void Commit()
    {
        _runError = null;
        _runErrorBox = null;
        _saving = true;
        try { _svc.SavePatch(_item, _doc.ToJson()); }
        finally { _saving = false; }
        Show();
    }

    private bool _saving;

    private void OnServiceChanged()
    {
        if (_saving) return;
        Dispatcher.UIThread.Post(() =>
        {
            if (_svc.Find(_item.Id) is null) { Close(); return; }
            _blocks = _svc.Blocks();   // the user's tools may have changed
            // Text written to the item elsewhere (the Assistant allowed, the panel) replaces what is shown.
            if (!_showingDraft && _item.Source != _doc.ToJson() && PatchDocument.Parse(_item.Source).Doc is { } d) _doc = d;
            RebuildBrowser();
            Show();
        });
    }

    private void OnListenersChanged() => Dispatcher.UIThread.Post(Show);

    private void Reload()
    {
        if (_showingDraft && _item.Draft is null) _showingDraft = false;
        var source = _showingDraft ? _item.Draft!.Source : _item.Source;
        if (PatchDocument.Parse(source).Doc is { } d) _doc = d;
        Show();
    }

    private void Rename()
    {
        string name = _name.Text?.Trim() ?? "";
        if (name.Length == 0 || name == _doc.Name || _showingDraft) return;
        Edit("", d => d.Name = name);
        _svc.Rename(_item, name);
        Title = Loc.F("patch.title", _item.Name);
    }

    private void AllowDraft()
    {
        if (_svc.AllowDraft(_item) is { } clash) { _problem.Text = clash; _problemBar.IsVisible = true; return; }
        _showingDraft = false;
        _undo.Clear();
        _redo.Clear();
        Reload();
    }

    /// <summary>Draw everything again: boxes, errors, the header, the draft bar, the script.</summary>
    private IPatchCatalog Catalog => _blocks;

    private void Show()
    {
        var compiled = Catalog.Compile(_doc);
        var errors = new Dictionary<string, string>();
        foreach (var e in compiled.Errors)
            if (e.Block is { } b && !errors.ContainsKey(b)) errors[b] = e.Message;
        if (_runErrorBox is { } rb && _runError is { } re) errors[rb] = re;
        _board.Rebuild();
        _board.SetErrors(errors);

        var first = compiled.Errors.FirstOrDefault();
        _problem.Text = first?.ToString() ?? (_runError is { } r ? Loc.F("patch.run_failed", r) : "");
        _problemBar.IsVisible = _problem.Text.Length > 0;

        _name.Text = _doc.Name;
        _name.IsReadOnly = _showingDraft;
        var parts = new List<string> { Loc.Plural("patch.boxes", _doc.Blocks.Count) };
        if (_item.Tool is { } t) parts.Add(t.ToolName);
        if (_item.Listens.Count > 0) parts.Add(_svc.Host.Listening.Contains(_item.Id) ? Loc.T("patch.listening") : Loc.T("scripts.inspector.not_listening"));
        parts.Add(_item.Origin == ScriptOrigin.Project ? Loc.T("scripts.in_this_project") : Loc.T("scripts.library"));
        _meta.Text = string.Join(" · ", parts);
        _undoBtn.IsEnabled = !_showingDraft && _undo.Count > 0;
        _redoBtn.IsEnabled = !_showingDraft && _redo.Count > 0;
        _runBtn.IsEnabled = !_showingDraft && _item.Tool is not null && compiled.Ok && _svc.TrustOf(_item) == ScriptTrustState.Allowed;
        ToolTip.SetTip(_runBtn, _item.Tool is null ? Loc.T("patch.run_needs_on_run") : Loc.T("scripts.run_tip"));

        _draftBar.IsVisible = _item.Draft is not null;
        if (_item.Draft is { } draft)
        {
            string from = draft.By == "assistant" ? Loc.T("scripts.draft.from_assistant") : Loc.T("scripts.draft.from_mcp");
            _draftText.Text = draft.Request.Length > 0 ? $"{from} · “{draft.Request}”" : from;
            _draftShow.Content = _showingDraft ? Loc.T("scripts.draft.show_mine") : Loc.T("scripts.draft.show_draft");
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
        try
        {
            var r = await _svc.RunAsync(_item, null, what => Dispatcher.UIThread.InvokeAsync(() =>
                _ask(Loc.T("scripts.confirm.title"), Loc.F("scripts.confirm.message", _item.Name, what), Loc.T("scripts.confirm.allow"))));
            _runError = r.Ok ? null : r.Error;
            _runErrorBox = r.Ok ? null : _svc.BlockAt(_item, r.ErrorLine);
        }
        finally { Show(); }
    }

    // ---- the browser --------------------------------------------------------------------------------

    private readonly HashSet<string> _folded = [];

    private void RebuildBrowser()
    {
        _browser.Children.Clear();
        string q = _search.Text?.Trim() ?? "";
        foreach (var group in _blocks.All.GroupBy(b => b.Group))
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
            if (down is { } d && Point.Distance(d, e.GetPosition(this)) > 6 && _dragging is null && !_showingDraft) _dragging = def;
        };
        cell.PointerReleased += (_, e) =>
        {
            bool click = down is not null && _dragging is null;
            down = null;
            if (click && !_showingDraft) Place(def, _board.Centre - new Vector(80, 30));
        };
        return cell;
    }

    private void Place(BlockDef def, Point at)
    {
        string? id = null;
        Edit("", d => id = d.AddBlock(def.Type, at.X, at.Y).Id);
        if (id is not null) _board.Select(id);
        _board.Focus();
    }

    private void OnKey(object? sender, KeyEventArgs e)
    {
        if (e.Source is TextBox) return;
        bool mod = e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta);
        if (!mod) return;
        if (e.Key == Key.Z && e.KeyModifiers.HasFlag(KeyModifiers.Shift) || e.Key == Key.Y) { Redo(); e.Handled = true; }
        else if (e.Key == Key.Z) { Undo(); e.Handled = true; }
        else if (e.Key == Key.Enter) { _ = RunAsync(); e.Handled = true; }
    }
}
