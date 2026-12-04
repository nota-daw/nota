// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Nota.Application.Localization;

namespace Nota.App;

public sealed partial class PreferencesWindow
{
    private Control ConnectionsPane()
    {
        var status = Caption("", muted: true);
        var connect = Btn(Loc.T("preferences.connections.connect"));
        var disconnect = Btn(Loc.T("preferences.connections.disconnect"));
        var cancel = Btn(Loc.T("common.cancel"));
        var browser = Btn(Loc.T("preferences.connections.open_github"));
        var code = new TextBox { IsReadOnly = true, HorizontalAlignment = HorizontalAlignment.Left, Width = 130 };
        var codeRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { code, browser, cancel } };
        var pane = new StackPanel
        {
            Spacing = 10,
            Children = { RowLabel("GitHub"), status, codeRow, connect, disconnect },
            HorizontalAlignment = HorizontalAlignment.Left,
        };

        CancellationTokenSource? pending = null;
        void ShowState()
        {
            var account = GitHubThemeRegistry.ConnectedAccount;
            bool available = !string.IsNullOrEmpty(GitHubThemeRegistry.ClientId);
            connect.IsVisible = account is null && pending is null;
            connect.IsEnabled = available;
            disconnect.IsVisible = account is not null;
            codeRow.IsVisible = false;
            code.Text = "";
            status.Text = account is not null ? Loc.F("preferences.connections.signed_in", account.Login)
                : !available ? Loc.T("preferences.connections.unavailable")
                : GitHubThemeRegistry.RemembersConnection ? Loc.T("preferences.connections.permission")
                : Loc.T("preferences.connections.permission_session");
        }

        connect.Click += async (_, _) =>
        {
            using var attempt = new CancellationTokenSource();
            pending = attempt;
            ShowState();
            status.Text = Loc.T("preferences.connections.starting");
            string? feedback = null;
            try
            {
                var challenge = await GitHubThemeRegistry.StartAuthorizationAsync(attempt.Token);
                attempt.Token.ThrowIfCancellationRequested();
                code.Text = challenge.UserCode;
                codeRow.IsVisible = true;
                status.Text = Loc.T("preferences.connections.enter_code");
                var account = await GitHubThemeRegistry.FinishAuthorizationAsync(challenge, attempt.Token);
                attempt.Token.ThrowIfCancellationRequested();
                if (account is not null) GitHubThemeRegistry.Connect(account);
                else feedback = Loc.T("preferences.connections.incomplete");
            }
            catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidDataException
                or InvalidOperationException or System.Collections.Generic.KeyNotFoundException or OperationCanceledException)
            {
                if (!attempt.IsCancellationRequested) feedback = Loc.T("preferences.connections.failed");
            }
            finally
            {
                pending = null;
                ShowState();
                if (feedback is not null) status.Text = feedback;
            }
        };
        disconnect.Click += (_, _) => { GitHubThemeRegistry.Disconnect(); ShowState(); };
        browser.Click += (_, _) => _ = Launcher.LaunchUriAsync(GitHubThemeRegistry.VerificationPage);
        cancel.Click += (_, _) => pending?.Cancel();
        pane.DetachedFromVisualTree += (_, _) => pending?.Cancel();
        ShowState();
        // A connection saved in an earlier session: check it with GitHub before showing it.
        var restore = GitHubThemeRegistry.RestoreAsync();
        if (!restore.IsCompleted && GitHubThemeRegistry.ConnectedAccount is null)
        {
            connect.IsEnabled = false;
            status.Text = Loc.T("preferences.connections.checking");
            restore.ContinueWith(_ => { if (pending is null) ShowState(); }, TaskScheduler.FromCurrentSynchronizationContext());
        }
        return pane;
    }

    private async void OpenThemeSubmission(NotaColourTheme theme)
    {
        await GitHubThemeRegistry.RestoreAsync();
        if (GitHubThemeRegistry.ConnectedAccount is not { } account)
        {
            ShowPage("Connections");
            return;
        }

        var window = new ThemeSubmissionWindow();
        var details = Caption(Loc.F("preferences.theme_registry.confirm", theme.Name, account.Login), muted: true);
        var submit = Btn(Loc.T("preferences.theme_registry.open_pr"));
        var cancel = Btn(Loc.T("common.cancel"));
        var controls = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { submit, cancel } };
        window.SetContents(new StackPanel { Spacing = 16, Margin = new Thickness(24), Children = { details, controls } });
        Uri? pullRequest = null;
        using var pending = new CancellationTokenSource();
        window.Closed += (_, _) => pending.Cancel();
        cancel.Click += (_, _) => window.Close();
        submit.Click += async (_, _) =>
        {
            if (pullRequest is { } existing)
            {
                await Launcher.LaunchUriAsync(existing);
                return;
            }
            submit.IsEnabled = false;
            details.Text = Loc.T("preferences.theme_registry.submitting");
            try
            {
                // Serialize only data that Nota has validated and loaded into the theme card.
                var json = NotaThemes.ToFile(theme);
                pullRequest = await GitHubThemeRegistry.SubmitAsync(account, theme.Id, theme.Name, json, pending.Token);
                pending.Token.ThrowIfCancellationRequested();
                details.Text = pullRequest is null ? Loc.T("preferences.theme_registry.already_published")
                    : Loc.T("preferences.theme_registry.submitted");
                if (pullRequest is not null) submit.Content = Loc.T("preferences.theme_registry.view_pr");
                else submit.IsVisible = false;
            }
            catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidDataException or FormatException
                or InvalidOperationException or System.Collections.Generic.KeyNotFoundException or OperationCanceledException)
            {
                if (!pending.IsCancellationRequested) details.Text = Loc.T("preferences.theme_registry.submit_failed");
            }
            finally { submit.IsEnabled = true; }
        };
        await window.ShowDialog(this);
    }

    private sealed class ThemeSubmissionWindow : NotaWindow
    {
        internal ThemeSubmissionWindow()
        {
            Title = Loc.T("preferences.theme_registry.submit");
            Width = 440;
            SizeToContent = SizeToContent.Height;
            CanResize = false;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
        }

        internal void SetContents(Control content) => SetBody(content);
    }
}
