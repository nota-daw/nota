// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The Assistant panel in the main window (specs/098): a column on the right of the work area,
// full height beside the body (browser and main view over the Mixer and Detail panels). Opened
// and closed by the toolbar key, View ▸ Assistant and view.assistant (⌘⇧H); its width and
// whether it was open are remembered. The panel's view is built the first time it opens, and
// only then does the manual index load (on a background thread) — startup is untouched.

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Nota.Application;
using Nota.Application.Assistant;
using Nota.Application.Assistant.Model;
using Nota.Application.Localization;
using Nota.Infrastructure;

namespace Nota.App;

public partial class MainWindow
{
    private const double AssistantMinWidth = 280, AssistantMaxWidth = 560, AssistantDefaultWidth = 360;

    private AssistantView? _assistant;
    private ShowMeController? _showMe;

    private static ISettingsService AssistantSettings => App.Services.GetRequiredService<ISettingsService>();

    internal bool IsAssistantShown => AssistantPanel.IsVisible;

    /// <summary>Whether a key event comes from inside the Assistant panel.</summary>
    private bool InAssistant(object? source) =>
        source is Avalonia.Visual v && AssistantPanel.IsVisible && (ReferenceEquals(v, AssistantPanel) || Avalonia.VisualTree.VisualExtensions.IsVisualAncestorOf(AssistantPanel, v));

    private void OnToggleAssistantButton(object? sender, RoutedEventArgs e)
    {
        _commands.Run("view.assistant");
        SyncAssistantToggle();
    }

    private void OnAssistantClose(object? sender, RoutedEventArgs e) => HideAssistant();

    // ---- model picker (specs/124 US1 #7, contracts/ui.md § Panel header) ------------------------

    private static ModelConnection? AssistantConnection => App.Services.GetService<ModelConnection>();

    private void SyncAssistantModelLabel()
    {
        var conn = AssistantConnection;
        AssistantModelLabel.Text = conn is null || conn.Source == ModelSourceKind.SearchOnly
            ? Loc.T("assistant.model.search_only")
            : conn.ActiveModel ?? Loc.T("assistant.model.connect");
    }

    private async void OnAssistantModelPicker(object? sender, RoutedEventArgs e)
    {
        var conn = AssistantConnection;
        if (conn is null) return;
        // A server with a picked model but no list yet: fetch it, so the menu can offer the others.
        if (conn.Source != ModelSourceKind.SearchOnly && conn.State is ConnectionState.Idle && conn.BaseUri is { } uri
            && !conn.NeedsRemoteConfirmation(uri))
            await conn.ConnectAsync();

        var items = new List<Control>();
        var searchOnly = MenuKit.Item(Loc.T("assistant.model.search_only"), click: () => conn.SetSource(ModelSourceKind.SearchOnly));
        searchOnly.ToggleType = MenuItemToggleType.Radio;
        searchOnly.IsChecked = conn.Source == ModelSourceKind.SearchOnly;
        items.Add(searchOnly);

        if (conn.Source == ModelSourceKind.SearchOnly)
        {
            // Back to a server model picked before (Search only keeps each source's pick).
            foreach (var kind in new[] { ModelSourceKind.Ollama, ModelSourceKind.OpenAiCompatible })
            {
                if (!AssistantSettings.Current.AssistantModels.TryGetValue(kind.ToString(), out var model) || model.Length == 0) continue;
                var k = kind;
                items.Add(MenuKit.Item(model, click: () => conn.SetSource(k)));
            }
        }
        else if (conn.State == ConnectionState.Connected && conn.Models.Count > 0)
        {
            items.Add(new Separator());
            foreach (var m in conn.Models.Take(30))
            {
                var id = m.Id;
                var mi = MenuKit.Item(id, click: () => { conn.SelectModel(id); _ = conn.DescribeAsync(id); });
                mi.ToggleType = MenuItemToggleType.Radio;
                mi.IsChecked = conn.ActiveModel == id;
                items.Add(mi);
            }
        }
        else if (conn.ActiveModel is { } active)
        {
            var mi = MenuKit.Item(active, click: () => { });
            mi.ToggleType = MenuItemToggleType.Radio;
            mi.IsChecked = true;
            items.Add(mi);
        }

        items.Add(new Separator());
        bool configured = conn.Source != ModelSourceKind.SearchOnly || AssistantSettings.Current.AssistantModels.Count > 0;
        items.Add(MenuKit.Item(configured ? Loc.T("assistant.model.settings") : Loc.T("assistant.model.connect"),
            click: () => ShowPreferencesPage("Assistant")));

        var flyout = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedRight };
        foreach (var item in items) flyout.Items.Add(item);
        flyout.ShowAt(AssistantModelPicker);
    }

    private async void OnAssistantClear(object? sender, RoutedEventArgs e)
    {
        _showMe?.Stop();
        if (_assistant is { } assistant) await assistant.ClearAsync();
    }

    // ---- chats (specs/124 FR-025, contracts/ui.md § Panel header) -------------------------------

    private static IChatStore? Chats => App.Services.GetService<IChatStore>();

    // The key of the open project's chats: its uid, or a temporary key until its first save.
    private string? _unsavedChatKey;

    private string AssistantChatKey => _projects.ProjectUid ?? (_unsavedChatKey ??= ChatKeys.NewUnsaved());

    // Chats are kept while a model server is the source; Search only keeps 098's session-only conversation.
    private static bool KeepChats => AssistantConnection is { Source: not ModelSourceKind.SearchOnly };

    private void SyncAssistantChatsButton() => AssistantChats.IsVisible = KeepChats;

    private void SaveAssistantChat(Conversation chat)
    {
        if (KeepChats && Chats is { } store) store.Save(AssistantChatKey, chat);
    }

    /// <summary>Another project is open (or a new one): its most recent chat, or a new one. Called
    /// after open / new project, once the old turn has finished (FR-019).</summary>
    internal void AssistantProjectChanged()
    {
        _unsavedChatKey = null;
        if (_assistant is null) return;
        _showMe?.Stop();
        var recent = KeepChats ? MostRecentChat() : null;
        _assistant.Show(recent ?? new Conversation());
    }

    /// <summary>The project was saved: chats kept under a temporary key move to its uid.</summary>
    internal void AssistantProjectSaved()
    {
        if (_unsavedChatKey is not { } temp || _projects.ProjectUid is not { } uid) return;
        _unsavedChatKey = null;
        Chats?.Rekey(temp, uid);
    }

    private Conversation? MostRecentChat()
    {
        if (Chats is not { } store) return null;
        string key = AssistantChatKey;
        foreach (var c in store.List(key))
            if (store.Load(key, c.Id, FindManualSection) is { } chat) return chat;
        return null;
    }

    private static ManualSection? FindManualSection(string id) => ManualIndexSource.Cached?.Index.Find(id);

    private void OnAssistantChats(object? sender, RoutedEventArgs e)
    {
        if (Chats is not { } store || _assistant is null) return;
        string key = AssistantChatKey;
        var list = new StackPanel { Spacing = 2, Width = 300 };
        var flyout = new Flyout { Content = list, Placement = PlacementMode.BottomEdgeAlignedRight };

        var newChat = MenuKit.Item(Loc.T("assistant.chats.new"), GlyphKind.Plus, () => { flyout.Hide(); OnAssistantClear(null, new RoutedEventArgs()); });
        var chats = store.List(key);
        if (chats.Count == 0)
            list.Children.Add(new TextBlock
            {
                Text = Loc.T("assistant.chats.empty"), FontSize = 11, Margin = new Thickness(8, 6),
                Foreground = NotaPalette.TextTertiary, TextWrapping = TextWrapping.Wrap,
            });
        foreach (var c in chats) list.Children.Add(ChatRow(store, key, c, flyout));
        list.Children.Add(new Separator { Margin = new Thickness(0, 4) });
        list.Children.Add(newChat);
        flyout.ShowAt(AssistantChats);
    }

    // One chat in the list: its title and when it was last used; open, rename, delete.
    private Control ChatRow(IChatStore store, string key, ChatSummary c, Flyout flyout)
    {
        bool current = _assistant?.Conversation.Id == c.Id;
        string title = c.Title.Length > 0 ? c.Title : Loc.T("assistant.chats.untitled");
        var name = new TextBlock
        {
            Text = title, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis,
            Foreground = NotaPalette.TextPrimary, FontWeight = current ? FontWeight.SemiBold : FontWeight.Normal,
        };
        var when = new TextBlock { Text = ChatAgo(c.LastActivity), FontSize = 10, Foreground = NotaPalette.TextTertiary };
        var open = new Button
        {
            Classes = { "ghost" }, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left,
            Padding = new Thickness(8, 4), Height = double.NaN,
            Content = new StackPanel { Spacing = 1, Children = { name, when } },
        };
        Avalonia.Automation.AutomationProperties.SetName(open, title);
        open.Click += async (_, _) =>
        {
            flyout.Hide();
            if (current || _assistant is not { } assistant) return;
            _showMe?.Stop();
            await assistant.StopTurnAsync();
            if (key == AssistantChatKey && store.Load(key, c.Id, FindManualSection) is { } chat)
                assistant.Show(chat);
        };

        var rename = new Button { Classes = { "ghost" }, Height = 22, Padding = new Thickness(5, 0), Content = new Glyph(GlyphKind.Edit), Foreground = NotaPalette.TextTertiary };
        ToolTip.SetTip(rename, Loc.T("common.rename"));
        Avalonia.Automation.AutomationProperties.SetName(rename, Loc.T("common.rename"));
        var delete = new Button { Classes = { "ghost" }, Height = 22, Padding = new Thickness(5, 0), Content = new Glyph(GlyphKind.Trash), Foreground = NotaPalette.TextTertiary };
        ToolTip.SetTip(delete, Loc.T("assistant.chats.delete"));
        Avalonia.Automation.AutomationProperties.SetName(delete, Loc.T("assistant.chats.delete"));

        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto") };
        Grid.SetColumn(rename, 1);
        Grid.SetColumn(delete, 2);
        row.Children.Add(open);
        row.Children.Add(rename);
        row.Children.Add(delete);

        rename.Click += (_, _) =>
        {
            var box = new TextBox { Text = c.Title, FontSize = 12, Classes = { "field" }, Margin = new Thickness(4, 2) };
            void Commit()
            {
                var t = (box.Text ?? "").Trim();
                if (t.Length > 0)
                {
                    store.Rename(key, c.Id, t);
                    if (_assistant?.Conversation is { } shown && shown.Id == c.Id) shown.Title = Conversation.TitleFrom(t);
                    name.Text = Conversation.TitleFrom(t);
                }
                row.Children.Remove(box);
                open.IsVisible = rename.IsVisible = delete.IsVisible = true;
            }
            box.KeyDown += (_, ke) =>
            {
                if (ke.Key == Key.Enter) { Commit(); ke.Handled = true; }
                else if (ke.Key == Key.Escape) { box.Text = c.Title; Commit(); ke.Handled = true; }
            };
            box.LostFocus += (_, _) => { if (row.Children.Contains(box)) Commit(); };
            Grid.SetColumnSpan(box, 3);
            open.IsVisible = rename.IsVisible = delete.IsVisible = false;
            row.Children.Add(box);
            Dispatcher.UIThread.Post(() => { box.SelectAll(); box.Focus(); }, DispatcherPriority.Input);
        };
        delete.Click += async (_, _) =>
        {
            flyout.Hide();
            bool yes = await new ConfirmWindow(Loc.T("assistant.chats.delete_title"), Loc.F("assistant.chats.delete_body", title),
                Loc.T("common.delete"), Loc.T("common.cancel")).ShowDialog<bool>(this);
            if (!yes) return;
            if (_assistant is { } assistant && assistant.Conversation.Id == c.Id)
            {
                await assistant.StopTurnAsync();
                store.Delete(key, c.Id);
                if (key == AssistantChatKey && assistant.Conversation.Id == c.Id)
                    assistant.Show(MostRecentChat() ?? new Conversation());
            }
            else store.Delete(key, c.Id);
        };
        return row;
    }

    private static string ChatAgo(DateTime utc)
    {
        var d = DateTime.UtcNow - utc;
        if (d.TotalMinutes < 2) return Loc.T("assistant.chats.just_now");
        if (d.TotalHours < 1) return Loc.F("assistant.chats.min_ago", (int)d.TotalMinutes);
        if (d.TotalDays < 1) return Loc.F("assistant.chats.h_ago", (int)d.TotalHours);
        if (d.TotalDays < 7) return Loc.F("assistant.chats.days_ago", Math.Max(1, (int)d.TotalDays));
        return utc.ToLocalTime().ToString("d");
    }

    private void SyncAssistantToggle() => AssistantToggle.IsChecked = IsAssistantShown;

    internal void ToggleAssistant()
    {
        if (IsAssistantShown) HideAssistant();
        else ShowAssistant();
    }

    internal void ShowAssistant(bool focus = true)
    {
        EnsureAssistant();
        var col = WorkGrid.ColumnDefinitions[2];
        col.MinWidth = AssistantMinWidth;
        col.MaxWidth = AssistantMaxWidth;
        col.Width = new GridLength(Math.Clamp(AssistantSettings.Current.AssistantWidth, AssistantMinWidth, AssistantMaxWidth));
        AssistantPanel.IsVisible = true;
        AssistantSplitter.IsVisible = true;
        FitAssistant();
        RememberAssistant(shown: true);
        SyncAssistantToggle();
        if (focus) _assistant!.FocusInput();
    }

    internal void HideAssistant()
    {
        _showMe?.Stop();
        _assistant?.StopTurn();   // closing the panel stops the request (FR-019)
        // The width is remembered when the user drags the edge, not here: the column may be
        // narrowed for the moment by a narrow window (FitAssistant).
        var col = WorkGrid.ColumnDefinitions[2];
        AssistantPanel.IsVisible = false;
        AssistantSplitter.IsVisible = false;
        col.MinWidth = 0;
        col.Width = new GridLength(0);
        RememberAssistant(shown: false);
        SyncAssistantToggle();
        Timeline.Focus();
    }

    // The main view keeps a usable width (MainViewMinWidth) beside the browser: on a narrow
    // window the panel gives way first, down to its own minimum (T056). The window's own
    // minimum (1100) always leaves room for both.
    private const double MainViewMinWidth = 360;

    private void FitAssistant()
    {
        if (!AssistantPanel.IsVisible) return;
        var col = WorkGrid.ColumnDefinitions[2];
        double browser = BrowserGrid.ColumnDefinitions[0].ActualWidth;
        double room = WorkGrid.Bounds.Width - browser - MainViewMinWidth;
        if (room <= 0 || WorkGrid.Bounds.Width <= 0) return;
        double want = Math.Clamp(AssistantSettings.Current.AssistantWidth, AssistantMinWidth, AssistantMaxWidth);
        col.Width = new GridLength(Math.Max(AssistantMinWidth, Math.Min(want, room)));
    }

    private void RestoreAssistant()
    {
        if (AssistantConnection is { } conn)
            conn.Changed += () => Dispatcher.UIThread.Post(() => { SyncAssistantModelLabel(); SyncAssistantChatsButton(); });
        SyncAssistantModelLabel();
        SyncAssistantChatsButton();
        WorkGrid.SizeChanged += (_, e) => { if (e.WidthChanged) FitAssistant(); };
        AssistantSplitter.DragCompleted += (_, _) =>
        {
            var w = WorkGrid.ColumnDefinitions[2].Width;
            if (w.IsAbsolute) RememberAssistantWidth(w.Value);
        };
        AssistantSplitter.DoubleTapped += (_, _) =>
        {
            WorkGrid.ColumnDefinitions[2].Width = new GridLength(AssistantDefaultWidth);
            RememberAssistantWidth(AssistantDefaultWidth);
        };
        if (AssistantSettings.Current.AssistantShown) ShowAssistant(focus: false);
        SyncAssistantToggle();
    }

    private void EnsureAssistant()
    {
        if (_assistant is not null) return;
        var meaning = ManualMeaning.Shared(App.Services.GetRequiredService<IModelStore>());
        var engine = Engine;
        ManualMeaning.Busy = () => engine.IsRecording;   // no background embedding while recording
        var manual = new ManualResponder(
            async () => await ManualIndexSource.LoadAsync(),
            meaning,
            () => Loc.Language);
        // A connected model answers (specs/124); Search only, a failure or a recording → the manual.
        // …and acts in the project through the MCP tools, in process (US3).
        var tools = new AssistantTools(App.Services.GetRequiredService<McpService>(), engine,
            App.Services.GetRequiredService<Nota.Mcp.IEngineDispatch>(), App.Services.GetRequiredService<Nota.Mcp.IArrangementRefresh>());
        IAssistantResponder responder = AssistantConnection is { } conn
            ? new ModelResponder(conn, manual, () => engine.IsRecording, tools)
            : manual;
        _assistant = new AssistantView(responder);
        _assistant.ConversationChanged += SaveAssistantChat;
        if (KeepChats && MostRecentChat() is { } recent) _assistant.Show(recent);
        _assistant.LinkClicked += OnAssistantLink;
        _assistant.FocusOut += () => Timeline.Focus();
        _showMe = new ShowMeController(this, _assistant);
        AssistantHost.Content = _assistant;
        _ = ManualIndexSource.LoadAsync();          // warm up while the user types
        meaning.Warm();
        // Recording: the manual answers, no tool runs, and a running request stops (FR-018).
        if (_vm is { } vm)
        {
            _assistant.SetRecording(engine.IsRecording);
            vm.Transport.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName != nameof(vm.Transport.RecordOn) || _assistant is null) return;
                bool rec = engine.IsRecording;
                _assistant.SetRecording(rec);
                if (rec) _assistant.StopTurn();
            };
        }
    }

    /// <summary>Undo / Redo while the Assistant edits: stop its request first and wait until its
    /// edits are closed into one step (R6), so the undo never lands inside it.</summary>
    private async System.Threading.Tasks.Task<bool> StopAssistantEditsAsync()
    {
        await StopScriptsAsync();   // a running script is reverted first (specs/127)
        if (_assistant is not { IsBusy: true } a) return false;
        await a.StopTurnAsync();
        return true;
    }

    private void OnAssistantLink(ChatMessage message, string url)
    {
        if (url.StartsWith("nota:showme/", StringComparison.Ordinal))
        {
            if (int.TryParse(url["nota:showme/".Length..], out int n) && n >= 0 && n < message.Walkthroughs.Count)
                _showMe?.Start(message.Walkthroughs[n]);
            return;
        }
        string target = url;
        if (url.StartsWith("nota-manual:", StringComparison.Ordinal))
        {
            string rest = url["nota-manual:".Length..];
            string frag = "";
            int hash = rest.IndexOf('#');
            if (hash >= 0) { frag = rest[(hash + 1)..]; rest = rest[..hash]; }
            int slash = rest.IndexOf('/');
            string lang = slash < 0 ? rest : rest[..slash];
            string page = slash < 0 ? "" : rest[(slash + 1)..];
            target = NotaDocs.Url(lang, page, frag);
        }
        if (Uri.TryCreate(target, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https" or "mailto")
            _ = Launcher.LaunchUriAsync(uri);
    }

    private static void RememberAssistant(bool shown)
    {
        var settings = AssistantSettings;
        if (settings.Current.AssistantShown == shown) return;
        settings.Current.AssistantShown = shown;
        settings.Save();
    }

    private static void RememberAssistantWidth(double width)
    {
        var settings = AssistantSettings;
        double w = Math.Round(Math.Clamp(width, AssistantMinWidth, AssistantMaxWidth));
        if (Math.Abs(settings.Current.AssistantWidth - w) < 0.5) return;
        settings.Current.AssistantWidth = w;
        settings.Save();
    }
}
