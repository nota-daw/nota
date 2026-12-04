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
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Threading;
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
        var copy = Btn(Loc.T("common.copy"));
        // The one-time code reads like any value field in Settings (the "field" box, the values face),
        // as tall as the buttons beside it.
        var code = new TextBox
        {
            IsReadOnly = true, Classes = { "field" }, FontSize = 12, FontFamily = NotaFonts.ValuesFamily,
            Height = 28, MinHeight = 28, Width = 96, HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var codeRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { code, copy, browser, cancel } };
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
            status.Text = account is not null
                    ? GitHubThemeRegistry.ConnectionSaved ? Loc.F("preferences.connections.signed_in", account.Login)
                    : Loc.F("preferences.connections.signed_in_session", account.Login)
                : !available ? Loc.T("preferences.connections.unavailable")
                : GitHubThemeRegistry.HasSecretStore ? Loc.T("preferences.connections.permission")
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
                if (account is not null) await GitHubThemeRegistry.ConnectAsync(account);   // ShowState says whether it was saved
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
        disconnect.Click += async (_, _) =>
        {
            disconnect.IsEnabled = false;
            bool forgotten = await GitHubThemeRegistry.DisconnectAsync();
            disconnect.IsEnabled = true;
            ShowState();
            if (!forgotten) status.Text = Loc.T("preferences.connections.forget_failed");
        };
        DispatcherTimer? copied = null;
        copy.Click += async (_, _) =>
        {
            if (string.IsNullOrEmpty(code.Text) || TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard) return;
            await clipboard.SetTextAsync(code.Text);
            copy.Content = Loc.T("preferences.copied");
            copied?.Stop();
            copied = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1500) };
            copied.Tick += (_, _) => { copied!.Stop(); copy.Content = Loc.T("common.copy"); };
            copied.Start();
        };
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
            catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.Unauthorized)
            {
                // GitHub no longer accepts the token (revoked or expired): forget it and ask to reconnect.
                await GitHubThemeRegistry.ForgetRevokedAsync(account);
                details.Text = Loc.T("preferences.theme_registry.reconnect");
                submit.IsVisible = false;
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
