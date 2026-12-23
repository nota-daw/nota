// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Settings → Assistant model (specs/124 US1, contracts/ui.md § Preferences ▸ Assistant): where
// the Assistant's answers come from — search only, the user's Ollama, or any OpenAI-compatible
// server — with the server's address, an optional key (kept in the system's secret store),
// Connect / Refresh, and the models the server lists to pick from. The panel's model picker
// shows the same ModelConnection, so a pick here shows there.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Nota.Application.Assistant.Model;
using Nota.Application.Localization;

namespace Nota.App;

public sealed partial class PreferencesWindow
{
    private static readonly ModelSourceKind[] AssistantSources =
        [ModelSourceKind.SearchOnly, ModelSourceKind.Ollama, ModelSourceKind.OpenAiCompatible];

    private Control AssistantPane()
    {
        var conn = App.Services.GetService<ModelConnection>();
        if (conn is null) return Caption(Loc.T("preferences.assistant.search_only_note"));

        // ---- source --------------------------------------------------------------------------
        var source = Combo(220);
        source.Items.Add(Loc.T("preferences.assistant.source_search_only"));
        source.Items.Add("Ollama");
        source.Items.Add(Loc.T("preferences.assistant.source_openai"));
        source.SelectedIndex = Array.IndexOf(AssistantSources, conn.Source) is var i and >= 0 ? i : 0;
        var searchOnlyNote = Caption(Loc.T("preferences.assistant.search_only_note"), muted: true);

        // ---- server --------------------------------------------------------------------------
        var address = new TextBox
        {
            Classes = { "field" }, Width = 300, FontSize = 11, FontFamily = NotaFonts.ValuesFamily,
            HorizontalAlignment = HorizontalAlignment.Left, Text = conn.Address,
        };
        Avalonia.Automation.AutomationProperties.SetName(address, Loc.T("preferences.assistant.address"));
        var badge = new TextBlock { FontSize = 10, VerticalAlignment = VerticalAlignment.Center };
        var examples = Caption(Loc.T("preferences.assistant.openai_examples"));

        var key = new TextBox
        {
            Classes = { "field" }, Width = 220, FontSize = 11, FontFamily = NotaFonts.ValuesFamily, PasswordChar = '•',
            HorizontalAlignment = HorizontalAlignment.Left, PlaceholderText = Loc.T("preferences.assistant.key_optional"),
        };
        Avalonia.Automation.AutomationProperties.SetName(key, Loc.T("preferences.assistant.key"));
        var saveKey = Btn(Loc.T("preferences.assistant.key_save"));
        var forgetKey = Btn(Loc.T("preferences.assistant.key_forget"));
        var keyNote = Caption("");

        var connect = Btn(Loc.T("preferences.assistant.connect"));
        var statusDot = Dot(BorderStrong);
        var status = new TextBlock
        {
            FontSize = 10, Foreground = TextSecondary, VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap, MaxWidth = 420,
        };

        var keyRow = Row(Loc.T("preferences.assistant.key"), new StackPanel
        {
            Spacing = 6,
            Children =
            {
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { key, saveKey, forgetKey } },
                keyNote,
            },
        });
        var server = Section(Loc.T("preferences.assistant.section_server"), 10,
            Row(Loc.T("preferences.assistant.address"), new StackPanel
            {
                Spacing = 6,
                Children =
                {
                    new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { address, badge } },
                    examples,
                },
            }),
            keyRow,
            Row("", new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, Children = { connect, statusDot, status } }));

        // ---- models --------------------------------------------------------------------------
        var filter = new TextBox { Classes = { "search" }, PlaceholderText = Loc.T("preferences.assistant.filter"), FontSize = 11 };
        Avalonia.Automation.AutomationProperties.SetName(filter, Loc.T("preferences.assistant.filter"));
        var filterField = SearchField(filter, 320);
        var listHost = new StackPanel { Spacing = 8 };
        var manualName = new TextBox
        {
            Classes = { "field" }, Width = 300, FontSize = 11, FontFamily = NotaFonts.ValuesFamily,
            HorizontalAlignment = HorizontalAlignment.Left, Text = conn.ActiveModel ?? "",
        };
        Avalonia.Automation.AutomationProperties.SetName(manualName, Loc.T("preferences.assistant.model_name"));
        var manualRow = Row(Loc.T("preferences.assistant.model_name"), new StackPanel
        {
            Spacing = 6, Children = { manualName, Caption(Loc.T("preferences.assistant.model_name_hint")) },
        });
        var models = Section(Loc.T("preferences.assistant.section_models"), 10, filterField, listHost, manualRow);

        // ---- behaviour -----------------------------------------------------------------------
        string? storedKey = null;

        void ShowKey()
        {
            var hint = ModelConnection.Hint(storedKey);
            keyNote.Text = hint is null
                ? (conn.KeysPersistent ? "" : Loc.T("preferences.assistant.key_session_only"))
                : Loc.F("preferences.assistant.key_stored", hint) + (conn.KeysPersistent ? "" : " " + Loc.T("preferences.assistant.key_session_only"));
            keyNote.IsVisible = keyNote.Text.Length > 0;
            forgetKey.IsEnabled = hint is not null;
        }

        async void LoadKey()
        {
            storedKey = await Task.Run(() => conn.Key);
            ShowKey();
        }

        void ShowBadge()
        {
            var uri = conn.BaseUri;
            if (uri is null) { badge.Text = ""; return; }
            bool local = RemoteHost.IsOnThisComputer(uri);
            badge.Text = local ? Loc.T("preferences.assistant.on_this_computer")
                : Loc.T("preferences.assistant.not_on_this_computer")
                  + (uri.Scheme == Uri.UriSchemeHttp ? " · " + Loc.T("preferences.assistant.unencrypted") : "");
            badge.Foreground = local ? TextTertiary : NotaPalette.Warning;
        }

        void ShowStatus()
        {
            var host = conn.BaseUri?.Authority ?? conn.Address;
            (status.Text, statusDot.Fill) = conn.State switch
            {
                ConnectionState.Connecting => (Loc.T("preferences.assistant.connecting"), (IBrush)BorderStrong),
                ConnectionState.Connected => (Loc.F("preferences.assistant.connected", conn.Models.Count), NotaPalette.SuccessDim),
                ConnectionState.Failed => (ErrorText(conn, host), NotaPalette.Warning),
                _ => ("", BorderStrong),
            };
            connect.Content = conn.State == ConnectionState.Connected ? Loc.T("preferences.assistant.refresh") : Loc.T("preferences.assistant.connect");
            connect.IsEnabled = conn.State != ConnectionState.Connecting;
        }

        void ShowModels()
        {
            var focusedModel = (TopLevel.GetTopLevel(listHost)?.FocusManager?.GetFocusedElement() as Button)?.Tag as ModelInfo;
            listHost.Children.Clear();
            bool connected = conn.State == ConnectionState.Connected;
            filterField.IsVisible = connected && conn.Models.Count > 8;
            manualRow.IsVisible = conn.State == ConnectionState.Failed && conn.ErrorKind is ModelServerError.NotFound or ModelServerError.BadResponse
                                  || conn.State == ConnectionState.Idle && conn.ActiveModel is not null;
            if (!connected) return;
            if (conn.Models.Count == 0)
            {
                listHost.Children.Add(EmptyBox(Loc.T("preferences.assistant.no_models")));
                if (conn.Source == ModelSourceKind.Ollama) listHost.Children.Add(Caption(Loc.T("preferences.assistant.ollama_pull_hint")));
                return;
            }
            var q = (filter.Text ?? "").Trim();
            var shown = conn.Models.Where(m => q.Length == 0 || m.Id.Contains(q, StringComparison.OrdinalIgnoreCase)).ToList();
            var rows = shown.Select(m => ModelRow(conn, m)).ToList();
            listHost.Children.Add(Table(rows));
            if (focusedModel is not null)
                rows.FirstOrDefault(row => row.Tag is ModelInfo info && info.Id == focusedModel.Id)?.Focus(NavigationMethod.Tab);
        }

        void Refresh()
        {
            bool isServer = conn.Source is ModelSourceKind.Ollama or ModelSourceKind.OpenAiCompatible;
            searchOnlyNote.IsVisible = !isServer;
            Shown(server, isServer);
            examples.IsVisible = conn.Source == ModelSourceKind.OpenAiCompatible;
            keyRow.IsVisible = conn.Source == ModelSourceKind.OpenAiCompatible
                               || conn.BaseUri is { } u && !RemoteHost.IsOnThisComputer(u);
            ShowBadge();
            ShowStatus();
            ShowModels();
            // An empty Models section (not connected, nothing to type) is left out with its divider.
            Shown(models, isServer && (conn.State == ConnectionState.Connected || manualRow.IsVisible));
        }

        // Sections() wraps every section after the first in a bordered divider: hide that too.
        static void Shown(Control section, bool visible) =>
            ((section.Parent as Border) ?? section).IsVisible = visible;

        async Task ConnectNow(bool refresh)
        {
            conn.SetAddress(address.Text ?? "");
            if (conn.BaseUri is { } uri && conn.NeedsRemoteConfirmation(uri))
            {
                if (!await ConfirmRemoteHost(uri)) return;
                conn.ConfirmRemote(uri);
            }
            if (await conn.ConnectAsync(refresh) && conn.ActiveModel is { } picked)
                _ = conn.DescribeAsync(picked);
        }

        source.SelectionChanged += (_, _) =>
        {
            if (source.SelectedIndex < 0) return;
            conn.SetSource(AssistantSources[source.SelectedIndex]);
            address.Text = conn.Address;
            manualName.Text = conn.ActiveModel ?? "";
            LoadKey();
            if (conn.Source != ModelSourceKind.SearchOnly && conn.Address.Length > 0) _ = ConnectNow(refresh: false);
        };
        address.LostFocus += (_, _) =>
        {
            if ((address.Text ?? "").Trim() == conn.Address) return;
            conn.SetAddress(address.Text ?? "");
            LoadKey();
        };
        address.KeyDown += (_, e) => { if (e.Key == Key.Enter) { _ = ConnectNow(refresh: false); e.Handled = true; } };
        saveKey.Click += async (_, _) =>
        {
            var text = key.Text ?? "";
            if (text.Length == 0) return;
            conn.SetAddress(address.Text ?? "");
            await Task.Run(() => conn.SetKey(text));
            key.Text = "";
            storedKey = text;
            ShowKey();
            _ = ConnectNow(refresh: false);
        };
        forgetKey.Click += async (_, _) =>
        {
            await Task.Run(() => conn.SetKey(null));
            storedKey = null;
            ShowKey();
        };
        connect.Click += (_, _) => _ = ConnectNow(refresh: conn.State == ConnectionState.Connected);
        filter.TextChanged += (_, _) => ShowModels();
        manualName.LostFocus += (_, _) =>
        {
            var name = (manualName.Text ?? "").Trim();
            if (name != (conn.ActiveModel ?? "")) conn.SelectModel(name.Length == 0 ? null : name);
        };

        void OnChanged() => Dispatcher.UIThread.Post(Refresh);
        conn.Changed += OnChanged;
        var root = Sections(
            Section(Loc.T("preferences.assistant.section_source"), 10, Row(Loc.T("preferences.assistant.source"), source), searchOnlyNote),
            server,
            models);
        root.DetachedFromVisualTree += (_, _) => conn.Changed -= OnChanged;
        root.AttachedToVisualTree += (_, _) =>
        {
            Refresh();
            LoadKey();
            if (conn.Source != ModelSourceKind.SearchOnly && conn.State == ConnectionState.Idle && conn.Address.Length > 0)
                _ = ConnectNow(refresh: false);
        };

        Refresh();
        return root;
    }

    // One model in the list: a radio mark, the name, its details, size, context and tool tag.
    private Control ModelRow(ModelConnection conn, ModelInfo m)
    {
        bool active = conn.ActiveModel == m.Id;
        var mark = new Ellipse
        {
            Width = 10, Height = 10, StrokeThickness = active ? 3 : 1,
            Stroke = active ? NotaPalette.Accent : BorderStrong, Fill = Brushes.Transparent, VerticalAlignment = VerticalAlignment.Center,
        };
        var name = new TextBlock
        {
            Text = m.Id, FontSize = 11, Foreground = TextPrimary, VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis, FontWeight = active ? FontWeight.SemiBold : FontWeight.Normal,
        };
        var bits = new List<string>();
        if (m.Details.Length > 0) bits.Add(m.Details);
        if (m.SizeBytes is { } size) bits.Add(NotaNum.Bytes(size));
        if (m.ContextLength is { } ctx) bits.Add(Loc.F("preferences.assistant.context", ctx >= 1024 ? $"{ctx / 1024}K" : ctx.ToString()));
        var details = new TextBlock
        {
            Text = string.Join(" · ", bits), FontSize = 10, FontFamily = NotaFonts.ValuesFamily, Foreground = TextTertiary,
            VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis,
        };
        var tools = new TextBlock
        {
            Text = m.Tools switch
            {
                ToolSupport.Yes => Loc.T("preferences.assistant.tools_yes"),
                ToolSupport.No => Loc.T("preferences.assistant.tools_no"),
                _ => "",
            },
            FontSize = 10, Foreground = m.Tools == ToolSupport.Yes ? TextSecondary : TextMuted, VerticalAlignment = VerticalAlignment.Center,
        };
        var row = ListRow(34, "Auto,Auto,*,Auto", mark, name, details, tools);
        var select = new Button
        {
            Classes = { "ghost" },
            Focusable = true,
            IsTabStop = true,
            Content = row,
            Tag = m,
            Padding = new Thickness(0),
            Height = double.NaN,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
        };
        Avalonia.Automation.AutomationProperties.SetName(select, m.Id);
        select.Click += (_, _) =>
        {
            conn.SelectModel(m.Id);
            _ = conn.DescribeAsync(m.Id);
        };
        return select;
    }

    private static string ErrorText(ModelConnection conn, string host) => conn.ErrorKind switch
    {
        _ when conn.Address.Length == 0 => Loc.T("preferences.assistant.err_no_address"),
        ModelServerError.Unauthorized => Loc.F("preferences.assistant.err_unauthorized", host),
        ModelServerError.NotFound => Loc.F("preferences.assistant.err_not_found", host),
        ModelServerError.BadResponse => Loc.F("preferences.assistant.err_bad", host),
        ModelServerError.Timeout => Loc.F("preferences.assistant.err_timeout", host),
        _ => Loc.F("preferences.assistant.err_unreachable", host),
    };

    /// <summary>FR-006: before Nota first talks to a server that isn't on this computer.</summary>
    private Task<bool> ConfirmRemoteHost(Uri uri) => ConfirmRemoteHost(this, uri);

    internal static Task<bool> ConfirmRemoteHost(Window owner, Uri uri)
    {
        var text = Loc.F("preferences.assistant.remote_body", uri.Authority);
        if (uri.Scheme == Uri.UriSchemeHttp) text += " " + Loc.T("preferences.assistant.remote_unencrypted");
        return new ConfirmWindow(Loc.T("preferences.assistant.remote_title"), text,
            Loc.T("preferences.assistant.remote_allow"), Loc.T("common.cancel")).ShowDialog<bool>(owner);
    }
}
