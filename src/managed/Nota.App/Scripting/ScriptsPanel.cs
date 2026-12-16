// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The Scripts panel (specs/127 T026, T052), in the right-hand area above the Assistant: the
// item picker (a flyout with the project's scripts and the library's, a search and New
// script) with Run/Stop, the trust and draft bars, the editor, the tool section (the
// inspector, ToolInspector.cs, folded under the editor) and the console. Ctrl+S saves; Run
// saves first. A run is one undo step; a failing run is reverted and says where.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Nota.Application.Localization;
using Nota.Scripting;
using Nota.Scripting.Model;
using Nota.Scripting.Runtime;

namespace Nota.App.Scripting;

internal sealed partial class ScriptsPanel : Grid
{
    private const int MaxConsoleRows = 200;

    private readonly ScriptingService _svc;
    private readonly Func<string, string, string, Task<bool>> _ask;   // title, message, affirmative
    private readonly TextBox _search;
    private readonly StackPanel _list = new() { Spacing = 1 };
    private readonly TextBlock _title = new() { FontSize = NotaType.Heading, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _meta = new() { FontSize = NotaType.Caption, Foreground = NotaPalette.TextTertiary, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
    private readonly Button _runBtn;
    private readonly TextBlock _runLabel = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly Glyph _runGlyph = new() { Kind = GlyphKind.Play, Width = 12, Height = 12 };
    private readonly (Border Bar, TextBlock Text) _projectTrust, _trust, _draft, _problem;
    private readonly CodeEditor _editor = new();
    private readonly StackPanel _console = new() { Spacing = 2, Margin = new Thickness(10, 4, 10, 6) };
    private readonly ScrollViewer _consoleScroll;
    private readonly TextBlock _status = new() { FontSize = NotaType.Caption, Foreground = NotaPalette.TextTertiary, VerticalAlignment = VerticalAlignment.Center };
    private readonly ToolInspector _inspector;
    private readonly TextBlock _inspectorTitle = new() { FontSize = NotaType.Caption, Foreground = NotaPalette.TextSecondary, VerticalAlignment = VerticalAlignment.Center };
    private readonly Button _picker;
    private readonly Flyout _pick;
    private readonly Grid _body;
    private readonly TextBlock _empty;

    private ScriptItem? _item;
    private Draft? _seenDraft;   // the open item's draft the editor has shown (T054)
    private bool _loading, _dirty, _showingDraft, _projectTrustDismissed;
    private CancellationTokenSource? _run;

    /// <summary>A status-bar message for the main window.</summary>
    public event Action<string>? Status;

    public ScriptsPanel(ScriptingService svc, Func<string, string, string, Task<bool>> ask)
    {
        _svc = svc;
        _ask = ask;
        Background = NotaPalette.Panel;
        // One column, for the right-hand area beside the Assistant (FR-005a, research R21): the
        // project trust bar, the item picker with Run, then the editor, the tool section and the
        // console.
        RowDefinitions = new RowDefinitions("Auto,Auto,*");
        MinWidth = 320;

        // ---- the picker: a flyout with the search, the list and New script -------------------
        _search = new TextBox { Classes = { "search" }, PlaceholderText = Loc.T("scripts.find"), Margin = new Thickness(8, 8, 8, 6) };
        _search.TextChanged += (_, _) => RebuildList();
        var newBtn = new Button { Classes = { "ghost" }, Content = Loc.T("scripts.new_script"), HorizontalAlignment = HorizontalAlignment.Left };
        newBtn.Click += (_, _) => { _pick!.Hide(); NewScript(); };
        var newPatch = new Button { Classes = { "ghost" }, Content = Loc.T("scripts.new_patch"), HorizontalAlignment = HorizontalAlignment.Left };
        ToolTip.SetTip(newPatch, Loc.T("scripts.new_patch_tip"));
        newPatch.Click += (_, _) => { _pick!.Hide(); NewPatch(); };
        var listPane = new DockPanel { Width = 300, MaxHeight = 420 };
        DockPanel.SetDock(_search, Dock.Top);
        listPane.Children.Add(_search);
        var foot = new Border { Padding = new Thickness(8, 6), BorderBrush = NotaPalette.Rule, BorderThickness = new Thickness(0, 1, 0, 0),
            Child = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { newBtn, newPatch, ToolSharingUi.ImportButton(this, () => _pick!.Hide(), s => Status?.Invoke(s)) } } };
        DockPanel.SetDock(foot, Dock.Bottom);
        listPane.Children.Add(foot);
        listPane.Children.Add(new ScrollViewer { Content = _list, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled });
        _pick = new Flyout { Content = listPane, Placement = PlacementMode.BottomEdgeAlignedLeft };
        _pick.Opened += (_, _) => _search.Focus();
        _picker = new Button
        {
            Classes = { "ghost" }, Height = 26, Padding = new Thickness(6, 0), MinWidth = 0, HorizontalAlignment = HorizontalAlignment.Left,
            HorizontalContentAlignment = HorizontalAlignment.Left, Flyout = _pick,
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 6,
                Children = { _title, new Glyph { Kind = GlyphKind.ChevronDown, Width = 12, Height = 12, Foreground = NotaPalette.TextTertiary, VerticalAlignment = VerticalAlignment.Center } },
            },
        };
        _title.TextTrimming = TextTrimming.CharacterEllipsis;
        ToolTip.SetTip(_picker, Loc.T("scripts.pick_tip"));

        _runBtn = new Button
        {
            Classes = { "primary" }, Padding = new Thickness(10, 0), Height = 24,
            Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { _runGlyph, _runLabel } },
        };
        _runBtn.Click += (_, _) => _ = RunOrStopAsync();
        var header = new DockPanel { Margin = new Thickness(6, 4, 10, 4) };
        DockPanel.SetDock(_runBtn, Dock.Right);
        header.Children.Add(_runBtn);
        _meta.Margin = new Thickness(6, 0, 0, 0);
        _meta.TextTrimming = TextTrimming.CharacterEllipsis;
        header.Children.Add(new StackPanel { Children = { _picker, _meta }, VerticalAlignment = VerticalAlignment.Center });
        var headerRow = new Border { BorderBrush = NotaPalette.Rule, BorderThickness = new Thickness(0, 0, 0, 1), Child = header };
        SetRow(headerRow, 1);
        Children.Add(headerRow);

        _projectTrust = Bar(GlyphKind.Lock, NotaPalette.Warning,
            (Loc.T("scripts.trust.review"), false, ReviewProjectTrust),
            (Loc.T("scripts.trust.keep_off"), false, () => { _projectTrustDismissed = true; Refresh(); }),
            (Loc.T("scripts.trust.allow_all"), true, AllowProject));
        _trust = Bar(GlyphKind.Lock, NotaPalette.Warning, (Loc.T("scripts.trust.allow"), true, AllowCurrent));
        _draft = Bar(GlyphKind.Assistant, NotaPalette.AccentBright,
            (Loc.T("scripts.draft.show_mine"), false, ToggleDraftView),
            (Loc.T("scripts.draft.discard"), false, DiscardDraft),
            (Loc.T("scripts.draft.allow"), true, AllowDraft));
        _problem = Bar(GlyphKind.Cross, NotaPalette.Danger);
        _patch = Bar(GlyphKind.Patch, NotaPalette.TextSecondary, (Loc.T("scripts.patch.open"), true, OpenPatch));

        _editor.TextChanged += (_, _) => { if (_loading || _showingDraft) return; _dirty = true; UpdateHeader(); };
        _editor.TextArea.Caret.PositionChanged += (_, _) => UpdateStatus();
        _editor.KeyDown += OnEditorKey;
        _editor.GotFocus += (_, _) => Focused?.Invoke(_item);

        // ---- the tool section: the inspector, folded under the editor ------------------------
        _inspector = new ToolInspector(svc) { MaxHeight = 280 };
        _inspector.Renamed += () => UpdateHeader();
        _inspector.IsVisible = InspectorOpen;
        var fold = new Glyph { Kind = GlyphKind.ChevronDown, Width = 12, Height = 12, Foreground = NotaPalette.TextTertiary, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
        fold.RenderTransform = InspectorOpen ? null : new RotateTransform(-90);
        var foldHead = new Button
        {
            Classes = { "ghost" }, Height = 24, Padding = new Thickness(10, 0), HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Left, CornerRadius = NotaRadius.Docked,
            Content = new StackPanel { Orientation = Orientation.Horizontal, Children = { fold, _inspectorTitle } },
        };
        foldHead.Click += (_, _) =>
        {
            InspectorOpen = !InspectorOpen;
            _inspector.IsVisible = InspectorOpen;
            fold.RenderTransform = InspectorOpen ? null : new RotateTransform(-90);
        };
        var inspectorPane = new DockPanel { Background = NotaPalette.Panel };
        DockPanel.SetDock(foldHead, Dock.Top);
        inspectorPane.Children.Add(foldHead);
        inspectorPane.Children.Add(_inspector);

        var consoleHead = new DockPanel { Margin = new Thickness(10, 4, 6, 0) };
        var clear = new Button { Classes = { "ghost" }, Content = Loc.T("scripts.console.clear"), Padding = new Thickness(6, 0), Height = 20 };
        clear.Click += (_, _) => _console.Children.Clear();
        DockPanel.SetDock(clear, Dock.Right);
        consoleHead.Children.Add(clear);
        consoleHead.Children.Add(new TextBlock { Text = Loc.T("scripts.console"), FontSize = NotaType.Caption, Foreground = NotaPalette.TextSecondary, VerticalAlignment = VerticalAlignment.Center });
        _consoleScroll = new ScrollViewer { Content = _console };
        var consolePane = new DockPanel { Height = 96, Background = NotaPalette.SurfaceDeep };
        DockPanel.SetDock(consoleHead, Dock.Top);
        consolePane.Children.Add(consoleHead);
        consolePane.Children.Add(_consoleScroll);

        var statusRow = new Border { Height = 22, Padding = new Thickness(10, 0), BorderBrush = NotaPalette.Rule, BorderThickness = new Thickness(0, 1, 0, 0), Child = _status };

        _body = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,Auto,*,Auto,Auto,Auto") };
        _body.Children.Add(Row(_trust.Bar, 0));
        _body.Children.Add(Row(_draft.Bar, 1));
        _body.Children.Add(Row(_problem.Bar, 2));
        _body.Children.Add(Row(_patch.Bar, 2));
        _body.Children.Add(Row(_editor, 3));
        _body.Children.Add(Row(new Border { BorderBrush = NotaPalette.Seam, BorderThickness = new Thickness(0, 1, 0, 0), Child = inspectorPane }, 4));
        _body.Children.Add(Row(new Border { BorderBrush = NotaPalette.Seam, BorderThickness = new Thickness(0, 1, 0, 0), Child = consolePane }, 5));
        _body.Children.Add(Row(statusRow, 6));
        _empty = new TextBlock
        {
            Text = Loc.T("scripts.empty"), Foreground = NotaPalette.TextTertiary, FontSize = NotaType.Body, TextWrapping = TextWrapping.Wrap,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0),
        };
        SetRow(_body, 2);
        Children.Add(_body);
        SetRow(_empty, 2);
        Children.Add(_empty);

        Children.Add(_projectTrust.Bar);   // row 0

        _svc.Changed += () => Dispatcher.UIThread.Post(Refresh);
        if (Devices is { } devices) devices.Changed += () => Dispatcher.UIThread.Post(Refresh);
        // A listener started, stopped or turned itself off: the inspector's "Listens to" follows.
        _svc.Host.ListenerConsole += (id, line) => Dispatcher.UIThread.Post(() =>
        {
            if (_item?.Id == id) AddConsole(line);
        });
        _svc.Host.ListenersChanged += () => Dispatcher.UIThread.Post(() => _inspector.Show(_item));
        Refresh();
    }

    // The tool section: folded at first so the editor keeps its height; it stays as the user left it
    // while the app runs.
    private static bool InspectorOpen;

    /// <summary>The user is working in this item's editor (AssistantFocus, research R21).</summary>
    public event Action<ScriptItem?>? Focused;

    /// <summary>The item shown in the editor.</summary>
    public ScriptItem? Current => _item;

    /// <summary>Whether a script is running from this panel.</summary>
    public bool Running => _run is not null;

    /// <summary>Stop a running script (it is reverted) — before the project closes or Nota quits.</summary>
    public async Task StopAsync()
    {
        if (_run is null) return;
        _svc.Host.Stop();
        while (_run is not null) await Task.Delay(20);
    }

    /// <summary>Save what is typed, if anything (the project is about to be saved).</summary>
    public void SaveIfEdited()
    {
        if (_dirty && _item is not null) Save();
    }

    public void Focus(ScriptItem item) { Select(item); _editor.Focus(); }

    private readonly (Border Bar, TextBlock Text) _patch;

    /// <summary>A new tool patch (US5): made in the list, opened in the Patch editor.</summary>
    public void NewPatch()
    {
        var item = _svc.Create(Loc.T("scripts.untitled_patch"), "", ScriptKind.ToolPatch);
        Select(item);
        OpenPatch();
    }

    private void OpenPatch()
    {
        if (_item is { Kind: ScriptKind.ToolPatch } item)
            PatchEditor.Show(_svc, item, TopLevel.GetTopLevel(this) as Window, _ask);
    }

    // A tool patch shows here as the script it runs as, read-only (Show as script, FR-018).
    private string Shown(ScriptItem item, string source) =>
        item.Kind != ScriptKind.ToolPatch ? source
        : _svc.CompilePatch(source) is { Ok: true } c ? c.Script
        : string.Join("\n", _svc.CompilePatch(source).Errors.Select(e => "// " + e));

    public void NewScript()
    {
        var item = _svc.Create(Loc.T("scripts.untitled"), Templates.NewScript);
        Select(item);
        _editor.Focus();
    }

    // ---- list -------------------------------------------------------------------------------

    private void Refresh()
    {
        if (_item is not null && _svc.Find(_item.Id) is null) _item = null;
        _item ??= _svc.Items.FirstOrDefault();
        RebuildList();
        // A new draft for the open item (the Assistant at work, FR-005a) shows at once, unless
        // the user has typed something not yet saved.
        if (_item?.Draft is { } d && !ReferenceEquals(d, _seenDraft) && !_dirty)
        {
            _showingDraft = true;
            ShowItem(keepText: false);
        }
        else ShowItem(keepText: _dirty);
        _seenDraft = _item?.Draft;
        int scripts = _svc.ProjectItems.Count(i => _svc.TrustOf(i) == ScriptTrustState.Untrusted);
        int devices = Devices?.UntrustedCount() ?? 0;
        int untrusted = scripts + devices;
        // T105: custom devices from outside this Nota wait for the same Allow (FR-014).
        _projectTrust.Text.Text = devices == 0 ? Loc.Plural("scripts.trust.project", scripts)
            : scripts == 0 ? Loc.Plural("scripts.trust.project_devices", devices)
            : Loc.Plural("scripts.trust.project", scripts) + " " + Loc.Plural("scripts.trust.project_and_devices", devices);
        _projectTrust.Bar.IsVisible = untrusted > 0 && !_projectTrustDismissed;
        if (untrusted == 0) _projectTrustDismissed = false;
    }

    private void RebuildList()
    {
        _list.Children.Clear();
        string q = _search.Text?.Trim() ?? "";
        var shown = _svc.Items.Where(i => q.Length == 0 || i.Name.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
        void Group(string head, IEnumerable<ScriptItem> items)
        {
            var list = items.OrderBy(i => i.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
            if (list.Count == 0) return;
            _list.Children.Add(new TextBlock { Text = head, FontSize = NotaType.Caption, Foreground = NotaPalette.TextTertiary, Margin = new Thickness(12, 8, 8, 3) });
            foreach (var i in list) _list.Children.Add(ItemRow(i));
        }
        Group(Loc.T("scripts.in_this_project"), shown.Where(i => i.Origin == ScriptOrigin.Project));
        Group(Loc.T("scripts.library"), shown.Where(i => i.Origin == ScriptOrigin.Library));
        if (shown.Count == 0)
            _list.Children.Add(new TextBlock { Text = (q.Length == 0 ? Loc.T("scripts.none_yet") : Loc.T("scripts.nothing_found")), Foreground = NotaPalette.TextTertiary, FontSize = NotaType.Body, Margin = new Thickness(12, 10) });
    }

    private Control ItemRow(ScriptItem item)
    {
        bool picked = ReferenceEquals(item, _item);
        var name = new TextBlock { Text = item.Name, FontSize = NotaType.Body, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        var row = new DockPanel { LastChildFill = true };
        if (TagOf(item) is { } tag)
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
            _pick.Hide();
            Select(item);
        };
        cell.ContextMenu = ItemMenu(item);
        return cell;
    }

    private (string Text, IBrush Ink)? TagOf(ScriptItem item)
    {
        if (_svc.TrustOf(item) == ScriptTrustState.Untrusted) return (Loc.T("scripts.tag.not_allowed"), NotaPalette.Warning);
        if (item.Draft is not null) return (Loc.T("scripts.tag.draft"), NotaPalette.AccentBright);
        if (item.DeclarationError is not null) return (Loc.T("scripts.tag.error"), NotaPalette.Danger);
        if (!item.Enabled) return (Loc.T("scripts.tag.off"), NotaPalette.TextTertiary);
        if (item.Tool?.Can == Nota.Application.Assistant.Safety.Destroy) return (Loc.T("scripts.tag.destroys"), NotaPalette.TextSecondary);
        if (item.Listens.Count > 0) return (Loc.T("scripts.tag.listens"), NotaPalette.TextSecondary);
        return null;
    }

    private ContextMenu ItemMenu(ScriptItem item)
    {
        var menu = new ContextMenu();
        var move = new MenuItem
        {
            Header = (item.Origin == ScriptOrigin.Library ? Loc.T("scripts.menu.move_to_project") : Loc.T("scripts.menu.move_to_library")),
        };
        move.Click += (_, _) => _svc.SetOrigin(item, item.Origin == ScriptOrigin.Library ? ScriptOrigin.Project : ScriptOrigin.Library);
        var delete = new MenuItem { Header = Loc.T("scripts.menu.delete") };
        delete.Click += async (_, _) =>
        {
            if (await _ask(Loc.T("scripts.menu.delete"), Loc.F("scripts.delete_confirm", item.Name), Loc.T("scripts.menu.delete")))
                _svc.Delete(item);
        };
        menu.Items.Add(move); ToolSharingUi.AddItems(menu, item, this, s => Status?.Invoke(s), () => { if (ReferenceEquals(item, _item)) ShowItem(keepText: false); });
        menu.Items.Add(new Separator());
        menu.Items.Add(delete);
        return menu;
    }

    private void Select(ScriptItem item)
    {
        if (ReferenceEquals(item, _item)) return;
        if (_dirty && _item is not null) Save();
        _item = item;
        _dirty = false;
        _showingDraft = item.Draft is not null;
        _seenDraft = item.Draft;
        RebuildList();
        ShowItem(keepText: false);
        Focused?.Invoke(item);
    }

    // ---- the item -----------------------------------------------------------------------------

    private void ShowItem(bool keepText)
    {
        // MIDI Learn maps a controller to the open tool through its Run button (T039).
        MidiLearn.SetBinding(_runBtn, _item is { Tool: not null } tool ? new MidiBinding(MidiTarget.UserTool(tool.Id), tool.Name) : null);
        _body.IsVisible = _item is not null;
        _empty.IsVisible = _item is null;
        _inspector.Show(_item);
        _picker.IsVisible = true;
        if (_item is null) _title.Text = Loc.T("scripts.pick_none");
        if (_item is not { } item) return;
        _inspectorTitle.Text = item.Tool is null ? Loc.T("scripts.inspector.script") : Loc.T("scripts.inspector.tool");
        if (item.Draft is null) _showingDraft = false;
        if (!keepText)
        {
            _loading = true;
            if (_showingDraft) _editor.LoadDiff(LineDiff.Compute(Shown(item, item.Source), Shown(item, item.Draft!.Source)));
            else _editor.Load(Shown(item, item.Source), readOnly: item.Kind == ScriptKind.ToolPatch);
            _loading = false;
        }
        var trust = _svc.TrustOf(item);
        _trust.Text.Text = Loc.T("scripts.trust.this_script");
        _trust.Bar.IsVisible = trust == ScriptTrustState.Untrusted;
        if (item.Draft is { } d)
        {
            var (added, removed) = LineDiff.Count(Shown(item, item.Source), Shown(item, d.Source));
            string from = d.By == "assistant" ? Loc.T("scripts.draft.from_assistant") : Loc.T("scripts.draft.from_mcp");
            _draft.Text.Text = (d.Request.Length > 0 ? $"{from} · “{d.Request}” · " : from + " · ")
                               + Loc.F("scripts.draft.lines", added, removed) + " " + Loc.T("scripts.draft.keeps_running");
            ((Button)((StackPanel)_draft.Bar.Tag!).Children[0]).Content = (_showingDraft ? Loc.T("scripts.draft.show_mine") : Loc.T("scripts.draft.show_draft"));
        }
        _draft.Bar.IsVisible = item.Draft is not null;
        _problem.Text.Text = item.DeclarationError ?? "";
        _problem.Bar.IsVisible = item.DeclarationError is not null;
        _patch.Text.Text = Loc.T("scripts.patch.bar");
        _patch.Bar.IsVisible = item.Kind == ScriptKind.ToolPatch;
        UpdateHeader();
        UpdateStatus();
    }

    private void UpdateHeader()
    {
        if (_item is not { } item) return;
        _title.Text = item.Name;
        var parts = new List<string>();
        if (item.Tool is { } t)
            parts.Add(t.ToolName + " · " + (t.Can switch
            {
                Nota.Application.Assistant.Safety.Read => Loc.T("scripts.can.reads"),
                Nota.Application.Assistant.Safety.Destroy => Loc.T("scripts.can.destroys"),
                _ => Loc.T("scripts.can.changes"),
            }));
        parts.Add((item.Origin == ScriptOrigin.Project ? Loc.T("scripts.in_this_project") : Loc.T("scripts.library")));
        if (_dirty) parts.Add(Loc.T("scripts.edited"));
        _meta.Text = string.Join(" · ", parts);
        bool running = _run is not null;
        _runGlyph.Kind = running ? GlyphKind.Stop : GlyphKind.Play;
        _runLabel.Text = (running ? Loc.T("scripts.stop") : Loc.T("scripts.run"));
        _runBtn.IsEnabled = running || (!_showingDraft && _svc.TrustOf(item) != ScriptTrustState.Untrusted);
        ToolTip.SetTip(_runBtn, (running ? Loc.T("scripts.stop_tip") : Loc.T("scripts.run_tip")));
    }

    private void UpdateStatus()
    {
        if (_item is not { } item) return;
        var caret = _editor.TextArea.Caret;
        string version = Loc.F("scripts.status.version", item.Version);
        if (item.Draft is not null) version += " · " + Loc.T("scripts.tag.draft");
        _status.Text = $"{Loc.Plural("scripts.status.lines", _editor.Document.LineCount)} · {Loc.F("scripts.status.caret", caret.Line, caret.Column)} · {version}";
    }

    private void OnEditorKey(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.S && e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.Key == Key.S && e.KeyModifiers.HasFlag(KeyModifiers.Meta))
        {
            Save();
            e.Handled = true;
        }
        else if (e.Key == Key.Enter && (e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta)))
        {
            _ = RunOrStopAsync();
            e.Handled = true;
        }
    }

    private bool Save()
    {
        if (_item is not { } item || _showingDraft || item.Kind == ScriptKind.ToolPatch) return true;
        string? clash = _svc.Save(item, _editor.Text);
        if (clash is not null)
        {
            _problem.Text.Text = clash;
            _problem.Bar.IsVisible = true;
            return false;
        }
        _dirty = false;
        Status?.Invoke(Loc.F("scripts.saved", item.Name));
        return true;
    }

    // ---- running --------------------------------------------------------------------------------

    private async Task RunOrStopAsync()
    {
        if (_run is not null) { _svc.Host.Stop(); return; }
        if (_item is not { } item) return;
        if (_dirty && !Save()) return;
        _editor.ErrorLine = null;
        _run = new CancellationTokenSource();
        UpdateHeader();
        try
        {
            var result = await _svc.RunAsync(item,
                line => Dispatcher.UIThread.Post(() => AddConsole(line)),
                ConfirmDestroyAsync, _run.Token);
            Summarize(item, result);
        }
        finally
        {
            _run.Dispose();
            _run = null;
            UpdateHeader();
        }
    }

    private Task<bool> ConfirmDestroyAsync(string what) =>
        Dispatcher.UIThread.InvokeAsync(() => _ask(Loc.T("scripts.confirm.title"), Loc.F("scripts.confirm.message", _item?.Name ?? "", what), Loc.T("scripts.confirm.allow")));

    private void Summarize(ScriptItem item, RunResult r)
    {
        string ms = NotaNum.Unit(r.Elapsed.TotalMilliseconds, "0", "ms");
        if (r.Ok)
        {
            string tail = (r.LeftUndoStep ? Loc.T("scripts.run.one_undo_step") : Loc.T("scripts.run.nothing_changed"));
            string result = r.ResultJson is { Length: > 0 } j && j != "null" ? " · " + Shorten(j, 120) : "";
            AddConsole(new ConsoleLine(DateTimeOffset.Now, ConsoleKind.Summary, Loc.F("scripts.run.ran", item.Name, ms) + " · " + tail + result));
            Status?.Invoke(Loc.F("scripts.run.ran", item.Name, ms));
            return;
        }
        string where = r.ErrorLine is { } l ? Loc.F("scripts.run.line", l) + ": " : "";
        string after = (r.Reverted ? Loc.T("scripts.run.reverted") : Loc.T("scripts.run.nothing_changed"));
        AddConsole(new ConsoleLine(DateTimeOffset.Now, ConsoleKind.Error, where + r.Error + " · " + after, r.ErrorLine));
        _editor.ErrorLine = r.ErrorLine;
        if (r.ErrorLine is { } line && line <= _editor.Document.LineCount) _editor.ScrollToLine(line);
        Status?.Invoke(Loc.F("scripts.run.failed", item.Name));
    }

    private static string Shorten(string s, int n) => s.Length <= n ? s : s[..(n - 1)] + "…";

    private void AddConsole(ConsoleLine line)
    {
        var ink = line.Kind switch
        {
            ConsoleKind.Error => NotaPalette.Danger,
            ConsoleKind.Warn => NotaPalette.Warning,
            ConsoleKind.Summary => NotaPalette.TextPrimary,
            _ => NotaPalette.TextSecondary,
        };
        var row = new DockPanel();
        var time = new TextBlock { Text = line.At.ToLocalTime().ToString("HH:mm:ss", NotaNum.Culture), Foreground = NotaPalette.TextTertiary, FontSize = NotaType.Caption, Width = 56 };
        DockPanel.SetDock(time, Dock.Left);
        row.Children.Add(time);
        row.Children.Add(new SelectableTextBlock
        {
            Text = line.Text, Foreground = ink, FontSize = NotaType.Caption, TextWrapping = TextWrapping.Wrap,
            FontWeight = line.Kind == ConsoleKind.Summary ? FontWeight.SemiBold : FontWeight.Normal,
        });
        _console.Children.Add(row);
        while (_console.Children.Count > MaxConsoleRows) _console.Children.RemoveAt(0);
        _consoleScroll.ScrollToEnd();
    }

    // ---- trust and drafts -------------------------------------------------------------------------

    private void AllowCurrent()
    {
        if (_item is { } item) _svc.Allow(item);
    }

    private static Nota.Scripting.Devices.CustomDeviceService? Devices =>
        App.Services?.GetService(typeof(Nota.Scripting.Devices.CustomDeviceService)) as Nota.Scripting.Devices.CustomDeviceService;

    private async void AllowProject()
    {
        var items = _svc.ProjectItems.Where(i => _svc.TrustOf(i) == ScriptTrustState.Untrusted).ToList();
        var devices = Devices is { } d ? d.Devices().Where(x => d.NeedsTrust(x.Track, x.Device, x.Chain)).ToList() : [];
        if (items.Count + devices.Count == 0) return;
        var custom = App.Services?.GetService(typeof(Nota.Engine.CustomDevices)) as Nota.Engine.CustomDevices;
        var names = items.Select(i => i.Name).Concat(devices.Select(x =>
            custom is null ? "" : custom.GetDeviceDisplayName(x.Track, x.Device, x.Chain)));
        if (!await _ask(Loc.T("scripts.trust.allow_all"), Loc.F("scripts.trust.allow_all_confirm", items.Count + devices.Count, string.Join(", ", names)), Loc.T("scripts.trust.allow_all")))
            return;
        foreach (var i in items) _svc.Allow(i);
        foreach (var x in devices) Devices?.Allow(x.Track, x.Device, x.Chain);
    }

    // T048: each item with its text or its diff against the version last allowed here.
    private async void ReviewProjectTrust()
    {
        var items = _svc.ProjectItems.Where(i => _svc.TrustOf(i) == ScriptTrustState.Untrusted).ToList();
        if (items.Count == 0 || TopLevel.GetTopLevel(this) is not Window owner) return;
        var allowed = await new TrustReviewWindow(_svc, items).ShowDialog<List<ScriptItem>?>(owner);
        foreach (var i in allowed ?? []) _svc.Allow(i);
        if (allowed is { Count: > 0 } && allowed.Count < items.Count) _projectTrustDismissed = false;
        Refresh();
    }

    private void ToggleDraftView()
    {
        if (_item?.Draft is null) return;
        if (_dirty) Save();
        _showingDraft = !_showingDraft;
        ShowItem(keepText: false);
    }

    private void DiscardDraft()
    {
        if (_item is { } item) { _showingDraft = false; _svc.DiscardDraft(item); }
    }

    private void AllowDraft()
    {
        if (_item is not { } item) return;
        if (_svc.AllowDraft(item) is { } problem)
        {
            _problem.Text.Text = problem;
            _problem.Bar.IsVisible = true;
            return;
        }
        _showingDraft = false;
        _dirty = false;
        ShowItem(keepText: false);
    }

    // ---- building blocks -----------------------------------------------------------------------------

    private static Control Row(Control c, int row) { SetRow(c, row); return c; }

    private static (Border, TextBlock) Bar(GlyphKind icon, IBrush ink, params (string Label, bool Primary, Action Click)[] buttons)
    {
        var text = new TextBlock { FontSize = NotaType.Body, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center, Foreground = NotaPalette.TextPrimary };
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
        foreach (var (label, primary, click) in buttons)
        {
            var b = new Button { Content = label, Height = 22, Padding = new Thickness(10, 0) };
            if (primary) b.Classes.Add("primary");
            b.Click += (_, _) => click();
            actions.Children.Add(b);
        }
        var g = new Glyph { Kind = icon, Width = 14, Height = 14, Foreground = ink, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
        var dock = new DockPanel();
        DockPanel.SetDock(g, Dock.Left);
        DockPanel.SetDock(actions, Dock.Right);
        dock.Children.Add(g);
        dock.Children.Add(actions);
        dock.Children.Add(text);
        var bar = new Border
        {
            Background = NotaPalette.Wash(ink is SolidColorBrush s ? s : NotaPalette.Warning, 0x22),
            BorderBrush = NotaPalette.Rule, BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(12, 6, 10, 6), Child = dock, IsVisible = false, Tag = actions,
        };
        return (bar, text);
    }

    private static class Templates
    {
        public const string NewScript = """
            // Runs as one undo step. Press Run (Ctrl+Enter); Ctrl+S saves.
            // nota.<operation>({...}) calls any operation the MCP server has: nota.list() names them.

            const t = nota.get_transport();
            log("Tempo is", t.bpm);
            """;
    }

}
