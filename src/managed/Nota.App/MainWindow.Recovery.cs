// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Application.Tools;
using Nota.Engine;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Controls.Shapes;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Microsoft.Extensions.DependencyInjection;
using Nota.Application;
using Nota.Presentation;
using Nota.Application.Localization;
using Nota.Presentation.Shell;

namespace Nota.App;

public partial class MainWindow
{
    // --- crash recovery (M7-7) ---------------------------------------------
    private bool _recoveryOpenFailed;

    /// <summary>Current transport values as a persistence snapshot.</summary>
    private TransportState TransportSnapshot()
        => new((double)_vm!.Transport.Bpm, _vm.Transport.MasterVolume,
               _vm.Transport.MetronomeOn, _vm.Transport.LoopOn,
               _vm.Transport.TimeSigNumerator, _vm.Transport.TimeSigDenominator, _vm.Transport.KeyCode,
               _panLawLegacy);

    private void OnAutosaveTick()
    {
        if (_vm is null) return;
        NoteDirtySince();
        if (_recoveryOpenFailed) return;
        try { _recovery.Autosave(TransportSnapshot(), _projectPath); }
        catch { /* autosave is best-effort — never disrupt the session */ }
    }

    // Set once the user has answered the unsaved-changes prompt, so the re-issued Close()
    // goes straight through; _closePromptOpen guards against a second prompt meanwhile.
    private bool _closeConfirmed;
    private bool _closePromptOpen;

    private void OnMainWindowClosing(object? sender, WindowClosingEventArgs e)
    {
        if (!_closeConfirmed)
        {
            e.Cancel = true;
            if (!_closePromptOpen)
            {
                _closePromptOpen = true;
                Avalonia.Threading.Dispatcher.UIThread.Post(() => _ = ConfirmCloseAsync());
            }
            return;
        }

        StopScriptsOnQuit();     // a running script stops (specs/127)
        _deviceChain?.Ara.CloseEditor();   // a plug-in's window must go before the one it is in (specs/155)
        CloseFloatingDetail();   // tear down the popped-out Devices/Clip window, if any
        if (!_recoveryOpenFailed) _recovery.EndSessionClean();
    }

    // Save / Don't Save / Cancel before quitting with unsaved edits. Save that is cancelled
    // (file panel dismissed) or fails keeps the app open.
    private async Task ConfirmCloseAsync()
    {
        try
        {
            if (!await ConfirmLeaveChangesAsync(Loc.T("main.recovery.unsaved_changes"),
                    Loc.T("main.recovery.do_you_really_want_to")))
            {
                AppRestart.Cancel();   // a language restart waits on this prompt (spec 068)
                return;
            }
            var log = App.Services.GetRequiredService<ILogSink>();
            var render = _vm?.QuiesceAsync() ?? Task.CompletedTask;
            StopPlayheadFrames();
            ShutdownGamepad();
            _controllers?.ReleaseAll();
            var preview = Browser.Preview.ShutdownAsync();
            var mcp = App.Services.GetRequiredService<IToolServer>().ShutdownAsync();
            try { await Task.WhenAll(render, preview, mcp, ShutdownImportsAsync(), ShutdownRemoteAsync()); }
            catch (Exception ex) { log.Error("Couldn't finish all shutdown work", ex); }
            _closeConfirmed = true;
        }
        finally { _closePromptOpen = false; }
        Close();
    }

    // "unsaved changes · 14 min" — how long the oldest unsaved edit has waited.
    private string UnsavedAgeText()
    {
        var age = _dirtySince is { } since ? DateTime.Now - since : TimeSpan.Zero;
        string when = age.TotalMinutes < 1 ? Loc.T("main.recovery.just_now")
            : age.TotalHours < 1 ? NotaNum.F($"{(int)age.TotalMinutes}{NotaNum.Thin}min")
            : NotaNum.F($"{(int)age.TotalHours}{NotaNum.Thin}h {age.Minutes}{NotaNum.Thin}min");
        return Loc.F("main.recovery.unsaved_changes_n", when);
    }

    private async void OnOpenedRecoveryCheck(object? sender, EventArgs e)
    {
        if (_vm is null) return;
        // The launch workspace starts from the same template as File → New.
        Nota.Infrastructure.ProjectTemplate.ApplyDefault(Engine.Tracks, Engine.Mixer, Engine.History);
        _panLawLegacy = false;
        RefreshAfterLoad();
        MarkProjectClean();   // the fresh startup project counts as unmodified

        // A plug-in was loading when Nota last ended — it froze Nota (#979, specs/113). Say which;
        // projects now bring it up as "couldn't load" until it is tried again.
        try
        {
            if (PluginHost.TakeFrozenPluginNotice() is { Length: > 0 } froze)
                _vm.StatusText = Loc.F("main.plugin_froze_nota", froze);
        }
        catch (Exception ex) { System.Diagnostics.Debug.WriteLine(ex); }

        // The last start with custom graphics settings never drew a frame, so this one started on
        // Automatic and put the settings back (spec 121, FR-015). Say so once, and offer the page.
        if (GraphicsStartup.Current?.FellBackFrom is { } failed)
        {
            var open = await new ConfirmWindow(
                Loc.T("graphics.fallback.title"),
                Loc.F("graphics.fallback.body", PreferencesWindow.GraphicsChoiceLabel(failed)),
                Loc.T("graphics.fallback.open"), Loc.T("graphics.fallback.ok")).ShowDialog<bool>(this);
            if (open) ShowPreferencesPage("Graphics");
        }

        // Look for a newer release now and once a day (unless Settings → Updates says not to);
        // the start screen and the status bar show what it finds.
        AppUpdates.Shared.Start();
        // The stored interface language is not installed (Nota used to ship French): fetch it in
        // the background, under the same rule, and offer the restart when it is in (spec 077).
        LanguageDownloads.Shared.StartupCheck(App.Services.GetRequiredService<ILogSink>());

        // What's New shows once per new app version, ahead of the launcher.
        await ShowWhatsNewIfNeeded();

        // The welcome launcher carries the crash-recovery prompt inline (a banner), so it's
        // the single entry point on startup. When the launcher is switched off, fall back to
        // the standalone recovery dialog so a crashed session is still offered.
        var settings = App.Services.GetRequiredService<ISettingsService>();
        var offer = Recoveries.AtLaunch(settings.Current.ShowWelcomeOnStartup, PendingRecovery is not null);
        if (offer == RecoveryOffer.Welcome) await ShowWelcomeAsync();
        else if (offer == RecoveryOffer.Dialog) await OfferRecoveryDialogAsync(PendingRecovery!);
    }

    /// <summary>Prompt text shared by the welcome banner and the standalone recovery dialog.</summary>
    private static string RecoveryPromptText(RecoveryInfo info)
    {
        string when = info.SavedAt;
        if (DateTime.TryParse(info.SavedAt, out var dt)) when = dt.ToString("g");
        return Loc.F("main.recovery.nota_didnt_shut_down_cleanly", when);
    }

    /// <summary>Load the crash snapshot into the engine and point the next Save at the real
    /// bundle. Clears the snapshot so it isn't offered again.</summary>
    private async Task<bool> ApplyPendingRecoveryAsync(RecoveryInfo info)
    {
        string? previousPath = _projectPath;
        if (!await OpenProjectAsync(info.BundlePath))
        {
            _recoveryOpenFailed = true; // do not overwrite the snapshot or hide it next launch
            _projectPath = previousPath;
            UpdateWindowTitle();
            return false;
        }
        _recoveryOpenFailed = false;
        _projectPath = info.OriginalPath;   // next Save targets the real bundle (null → prompt)
        UpdateWindowTitle();
        _cleanFingerprint = null;           // recovered work is unsaved until the user saves it
        if (_vm is not null) _vm.StatusText = Loc.T("main.recovery.recovered_unsaved_work");
        try { _recovery.ClearRecovery(); } catch { }
        return true;
    }

    // Fallback path when the welcome launcher is disabled: a modal Recover / Discard dialog.
    private async Task OfferRecoveryDialogAsync(RecoveryInfo info)
    {
        bool restore = await new ConfirmWindow(Loc.T("main.recovery.recover_project"),
            RecoveryPromptText(info), Loc.T("main.recovery.recover"), Loc.T("main.recovery.discard")).ShowDialog<bool>(this);
        if (restore) await ApplyPendingRecoveryAsync(info);
        else try { _recovery.ClearRecovery(); } catch { }
    }

    // Show the changelog once per new app version: compare the running version to
    // the last one the user acknowledged (persisted in settings). Reachable any time
    // from the Help menu via ShowWhatsNew().
    private async Task ShowWhatsNewIfNeeded()
    {
        var settings = App.Services.GetRequiredService<ISettingsService>();
        var seen = settings.Current.LastSeenVersion;
        if (seen == AppInfo.Version) return; // already acknowledged this build

        var unseen = AppInfo.UnseenSince(seen);
        if (unseen.Count > 0)
            await new WhatsNewWindow(unseen).ShowDialog(this);

        // Mark this version acknowledged even when there were no notes, so a fresh
        // install with an empty changelog doesn't re-check on every launch.
        settings.Current.LastSeenVersion = AppInfo.Version;
        settings.Save();
    }

    /// <summary>Open the changelog on demand (Help ▸ What's New) — always shows the
    /// entry for the current version, regardless of what's already been seen.</summary>
    public void ShowWhatsNew()
    {
        var entries = AppInfo.UnseenSince(""); // "" → current version's entry
        new WhatsNewWindow(entries).Show(this);
    }
}
