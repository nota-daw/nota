// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The Scripts panel (specs/127 T026, T052), in the right-hand area above the Assistant: the
// item picker (a flyout with the project's scripts and the library's, a search and New
// script) with Run/Stop, the trust and draft bars, the editor, the tool section (the
// inspector, ToolInspector.cs, folded under the editor) and the console. Ctrl+S saves; Run
// saves first. ScriptsModel holds the state and decides; this file draws it.

using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Nota.Application.Localization;
using Nota.Application.Scripts;
using Nota.Presentation.Scripts;

namespace Nota.App.Scripting;

internal sealed class ScriptsPanel : Grid
{
    private readonly ScriptsModel _model;
    private readonly Func<string, string, string, Task<bool>> _ask;   // title, message, affirmative
    private readonly TextBlock _title = new() { FontSize = NotaType.Heading, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _meta = new() { FontSize = NotaType.Caption, Foreground = NotaPalette.TextTertiary, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
    private readonly Button _runBtn;
    private readonly TextBlock _runLabel = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly Glyph _runGlyph = new() { Kind = GlyphKind.Play, Width = 12, Height = 12 };
    private readonly (Border Bar, TextBlock Text) _projectTrust, _trust, _draft, _problem, _patch;
    private readonly CodeEditor _editor = new();
    private readonly ScriptConsole _console = new();
    private readonly TextBlock _status = new() { FontSize = NotaType.Caption, Foreground = NotaPalette.TextTertiary, VerticalAlignment = VerticalAlignment.Center };
    private readonly ToolInspector _inspector;
    private readonly TextBlock _inspectorTitle = new() { FontSize = NotaType.Caption, Foreground = NotaPalette.TextSecondary, VerticalAlignment = VerticalAlignment.Center };
    private readonly Button _picker;
    private readonly ScriptPicker _pick;
    private readonly Grid _body;
    private readonly TextBlock _empty;

    private bool _loading;

    /// <summary>A status-bar message for the main window.</summary>
    public event Action<string>? Status { add => _model.Status += value; remove => _model.Status -= value; }

    public ScriptsPanel(ScriptsModel model, Func<string, string, string, Task<bool>> ask)
    {
        _model = model;
        _ask = ask;
        Background = NotaPalette.Panel;
        // One column, for the right-hand area beside the Assistant (FR-005a, research R21): the
        // project trust bar, the item picker with Run, then the editor, the tool section and the
        // console.
        RowDefinitions = new RowDefinitions("Auto,Auto,*");
        MinWidth = 320;

        _pick = new ScriptPicker(model, this, NewScript, NewPatch, model.Report);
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
        _runBtn.Click += (_, _) => _ = model.RunOrStopAsync();
        var header = new DockPanel { Margin = new Thickness(6, 4, 10, 4) };
        DockPanel.SetDock(_runBtn, Dock.Right);
        header.Children.Add(_runBtn);
        _meta.Margin = new Thickness(6, 0, 0, 0);
        _meta.TextTrimming = TextTrimming.CharacterEllipsis;
        header.Children.Add(new StackPanel { Children = { _picker, _meta }, VerticalAlignment = VerticalAlignment.Center });
        var headerRow = new Border { BorderBrush = NotaPalette.Rule, BorderThickness = new Thickness(0, 0, 0, 1), Child = header };
        SetRow(headerRow, 1);
        Children.Add(headerRow);

        _projectTrust = ScriptBar.New(GlyphKind.Lock, NotaPalette.Warning,
            (Loc.T("scripts.trust.review"), false, ReviewProjectTrust),
            (Loc.T("scripts.trust.keep_off"), false, model.KeepProjectOff),
            (Loc.T("scripts.trust.allow_all"), true, () => _ = model.AllowProjectAsync()));
        _trust = ScriptBar.New(GlyphKind.Lock, NotaPalette.Warning, (Loc.T("scripts.trust.allow"), true, model.AllowItem));
        _draft = ScriptBar.New(GlyphKind.Assistant, NotaPalette.AccentBright,
            (Loc.T("scripts.draft.show_mine"), false, model.ToggleDraft),
            (Loc.T("scripts.draft.discard"), false, model.DiscardDraft),
            (Loc.T("scripts.draft.allow"), true, model.AllowDraft));
        _problem = ScriptBar.New(GlyphKind.Cross, NotaPalette.Danger);
        _patch = ScriptBar.New(GlyphKind.Patch, NotaPalette.TextSecondary, (Loc.T("scripts.patch.open"), true, OpenPatch));

        _editor.TextChanged += (_, _) => { if (!_loading) model.Typed(); };
        _editor.TextArea.Caret.PositionChanged += (_, _) => UpdateStatus();
        _editor.KeyDown += OnEditorKey;
        _editor.GotFocus += (_, _) => model.Focus();

        // ---- the tool section: the inspector, folded under the editor ------------------------
        _inspector = new ToolInspector(model.Library) { MaxHeight = 280 };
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

        var statusRow = new Border { Height = 22, Padding = new Thickness(10, 0), BorderBrush = NotaPalette.Rule, BorderThickness = new Thickness(0, 1, 0, 0), Child = _status };

        _body = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,Auto,*,Auto,Auto,Auto") };
        _body.Children.Add(Row(_trust.Bar, 0));
        _body.Children.Add(Row(_draft.Bar, 1));
        _body.Children.Add(Row(_problem.Bar, 2));
        _body.Children.Add(Row(_patch.Bar, 2));
        _body.Children.Add(Row(_editor, 3));
        _body.Children.Add(Row(new Border { BorderBrush = NotaPalette.Seam, BorderThickness = new Thickness(0, 1, 0, 0), Child = inspectorPane }, 4));
        _body.Children.Add(Row(new Border { BorderBrush = NotaPalette.Seam, BorderThickness = new Thickness(0, 1, 0, 0), Child = _console }, 5));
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

        model.Text = () => _editor.Text;
        model.ListChanged += _pick.Rebuild;
        model.ItemChanged += ShowItem;
        model.HeaderChanged += UpdateHeader;
        model.ProjectTrustChanged += text =>
        {
            _projectTrust.Text.Text = text ?? "";
            _projectTrust.Bar.IsVisible = text is not null;
        };
        model.ListenersChanged += () => _inspector.Show(model.Item);
        model.Problem += text =>
        {
            _problem.Text.Text = text;
            _problem.Bar.IsVisible = true;
        };
        model.Console += _console.Add;
        model.ErrorLine += line =>
        {
            _editor.ErrorLine = line;
            if (line is { } l && l <= _editor.Document.LineCount) _editor.ScrollToLine(l);
        };
        model.Start();
    }

    // The tool section: folded at first so the editor keeps its height; it stays as the user left it
    // while the app runs.
    private static bool InspectorOpen;

    /// <summary>The user is working in this item's editor (AssistantFocus, research R21).</summary>
    public event Action<ScriptItem?>? Focused { add => _model.Focused += value; remove => _model.Focused -= value; }

    /// <summary>The item shown in the editor.</summary>
    public ScriptItem? Current => _model.Item;

    /// <summary>Whether a script is running from this panel.</summary>
    public bool Running => _model.Running;

    /// <summary>Stop a running script (it is reverted) — before the project closes or Nota quits.</summary>
    public Task StopAsync() => _model.StopAsync();

    /// <summary>Save what is typed, if anything (the project is about to be saved).</summary>
    public void SaveIfEdited() => _model.SaveIfEdited();

    public void Focus(ScriptItem item) { _model.Select(item); _editor.Focus(); }

    /// <summary>A new tool patch (US5): made in the list, opened in the Patch editor.</summary>
    public void NewPatch()
    {
        _model.NewPatch();
        OpenPatch();
    }

    private void OpenPatch()
    {
        if (_model.Item is { Kind: ScriptKind.ToolPatch } item)
            PatchEditor.Show(_model.Library, item, TopLevel.GetTopLevel(this) as Window, _ask);
    }

    public void NewScript()
    {
        _model.NewScript();
        _editor.Focus();
    }

    // ---- the item -----------------------------------------------------------------------------

    private void ShowItem(bool keepText)
    {
        // MIDI Learn maps a controller to the open tool through its Run button (T039).
        MidiLearn.SetBinding(_runBtn, _model.Item is { Tool: not null } tool ? new MidiBinding(MidiTarget.UserTool(tool.Id), tool.Name) : null);
        _body.IsVisible = _model.Item is not null;
        _empty.IsVisible = _model.Item is null;
        _inspector.Show(_model.Item);
        _picker.IsVisible = true;
        if (_model.Item is null) _title.Text = Loc.T("scripts.pick_none");
        if (_model.Item is not { } item) return;
        _inspectorTitle.Text = item.Tool is null ? Loc.T("scripts.inspector.script") : Loc.T("scripts.inspector.tool");
        if (!keepText)
        {
            _loading = true;
            if (_model.ShowingDraft) _editor.LoadDiff(_model.DraftDiff(item, item.Draft!));
            else _editor.Load(_model.Source(item), readOnly: item.Kind == ScriptKind.ToolPatch);
            _loading = false;
        }
        _trust.Text.Text = Loc.T("scripts.trust.this_script");
        _trust.Bar.IsVisible = _model.Untrusted(item);
        if (item.Draft is { } d)
        {
            _draft.Text.Text = _model.DraftText(item, d);
            ((Button)((StackPanel)_draft.Bar.Tag!).Children[0]).Content = _model.ShowingDraft ? Loc.T("scripts.draft.show_mine") : Loc.T("scripts.draft.show_draft");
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
        if (_model.Item is not { } item) return;
        _title.Text = item.Name;
        _meta.Text = _model.Meta(item);
        bool running = _model.Running;
        _runGlyph.Kind = running ? GlyphKind.Stop : GlyphKind.Play;
        _runLabel.Text = (running ? Loc.T("scripts.stop") : Loc.T("scripts.run"));
        _runBtn.IsEnabled = _model.CanRun;
        ToolTip.SetTip(_runBtn, (running ? Loc.T("scripts.stop_tip") : Loc.T("scripts.run_tip")));
    }

    private void UpdateStatus()
    {
        if (_model.Item is not { } item) return;
        var caret = _editor.TextArea.Caret;
        string version = Loc.F("scripts.status.version", item.Version);
        if (item.Draft is not null) version += " · " + Loc.T("scripts.tag.draft");
        _status.Text = $"{Loc.Plural("scripts.status.lines", _editor.Document.LineCount)} · {Loc.F("scripts.status.caret", caret.Line, caret.Column)} · {version}";
    }

    private void OnEditorKey(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.S && e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.Key == Key.S && e.KeyModifiers.HasFlag(KeyModifiers.Meta))
        {
            _model.Save();
            e.Handled = true;
        }
        else if (e.Key == Key.Enter && (e.KeyModifiers.HasFlag(KeyModifiers.Control) || e.KeyModifiers.HasFlag(KeyModifiers.Meta)))
        {
            _ = _model.RunOrStopAsync();
            e.Handled = true;
        }
    }

    // T048: each item with its text or its diff against the version last allowed here.
    private async void ReviewProjectTrust()
    {
        var items = _model.WaitingScripts();
        if (items.Count == 0 || TopLevel.GetTopLevel(this) is not Window owner) return;
        _model.Reviewed(items, await new TrustReviewWindow(_model.Library, items).ShowDialog<List<ScriptItem>?>(owner) ?? []);
    }

    // ---- building blocks -----------------------------------------------------------------------------

    private static Control Row(Control c, int row) { SetRow(c, row); return c; }
}
