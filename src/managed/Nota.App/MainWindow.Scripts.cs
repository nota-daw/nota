// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The Scripts panel (specs/127 T051, FR-005a): in the right-hand area over the Assistant, each
// shown on its own (view.scripts, the title-bar key, View ▸ Scripts), split top and bottom when
// both are. The panel is built on first use. A running script is stopped (and so reverted)
// before another project opens, before Undo, and when Nota quits.

using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Threading;
using Nota.Application.Palette;
using Avalonia.Interactivity;
using Microsoft.Extensions.DependencyInjection;
using Nota.App.Scripting;
using Nota.Application.Localization;
using Nota.Scripting;

namespace Nota.App;

public partial class MainWindow
{
    private ScriptsPanel? _scriptsPanel;

    private ScriptsPanel ScriptsPanelView()
    {
        if (_scriptsPanel is not null) return _scriptsPanel;
        var svc = App.Services.GetRequiredService<ScriptingService>();
        _scriptsPanel = new ScriptsPanel(svc, (title, message, yes) =>
            new ConfirmWindow(title, message, yes, Loc.T("common.cancel")).ShowDialog<bool>(this));
        _scriptsPanel.Status += text => { if (_vm is not null) _vm.StatusText = text; };
        _scriptsPanel.Focused += item => AssistantFocus.Script = item;
        ScriptsHost.Content = _scriptsPanel;
        return _scriptsPanel;
    }

    // ---- the side area: Scripts over the Assistant (FR-005a, research R21) ----------------------

    internal bool IsScriptsShown => ScriptsSide.IsVisible;

    private void OnToggleScriptsButton(object? sender, RoutedEventArgs e)
    {
        _commands.Run("view.scripts");
        SyncScriptsToggle();
    }

    private void OnScriptsClose(object? sender, RoutedEventArgs e) => HideScripts();

    private void OnScriptsNew(object? sender, RoutedEventArgs e) => ScriptsPanelView().NewScript();

    private void SyncScriptsToggle() => ScriptsToggle.IsChecked = IsScriptsShown;

    internal void ToggleScripts()
    {
        if (IsScriptsShown) HideScripts();
        else ShowScripts();
    }

    internal void ShowScripts()
    {
        ScriptsPanelView();
        ScriptsSide.IsVisible = true;
        LayoutSide();
        RememberScripts(shown: true);
        SyncScriptsToggle();
    }

    internal void HideScripts()
    {
        _scriptsPanel?.SaveIfEdited();
        ScriptsSide.IsVisible = false;
        AssistantFocus.Script = null;
        LayoutSide();
        RememberScripts(shown: false);
        SyncScriptsToggle();
        Timeline.Focus();
    }

    /// <summary>The side area's narrowest width: the Scripts panel needs more than the Assistant.</summary>
    private double SideMinWidth => ScriptsSide.IsVisible ? ScriptsMinWidth : AssistantMinWidth;

    /// <summary>Lay out the right-hand area for what is shown: nothing (the column closes), one
    /// panel (full height) or both (split top and bottom at the remembered ratio).</summary>
    private void LayoutSide()
    {
        bool scripts = ScriptsSide.IsVisible, assistant = AssistantPanel.IsVisible;
        var col = WorkGrid.ColumnDefinitions[2];
        SideDock.IsVisible = scripts || assistant;
        AssistantSplitter.IsVisible = SideDock.IsVisible;
        SideSplitter.IsVisible = scripts && assistant;
        if (!SideDock.IsVisible)
        {
            col.MinWidth = 0;
            col.Width = new GridLength(0);
            return;
        }
        col.MinWidth = SideMinWidth;
        col.MaxWidth = AssistantMaxWidth;
        col.Width = new GridLength(Math.Clamp(AssistantSettings.Current.AssistantWidth, SideMinWidth, AssistantMaxWidth));
        var rows = SideDock.RowDefinitions;
        double split = Math.Clamp(AssistantSettings.Current.ScriptsSplit, 0.2, 0.8);
        rows[0].Height = !scripts ? new GridLength(0) : assistant ? new GridLength(split, GridUnitType.Star) : new GridLength(1, GridUnitType.Star);
        rows[2].Height = !assistant ? new GridLength(0) : scripts ? new GridLength(1 - split, GridUnitType.Star) : new GridLength(1, GridUnitType.Star);
        rows[0].MinHeight = scripts && assistant ? 160 : 0;
        rows[2].MinHeight = scripts && assistant ? 160 : 0;
        FitAssistant();
    }

    private void RestoreScripts()
    {
        SideSplitter.DragCompleted += (_, _) =>
        {
            var rows = SideDock.RowDefinitions;
            double top = rows[0].ActualHeight, bottom = rows[2].ActualHeight;
            if (top + bottom <= 0) return;
            var settings = AssistantSettings;
            settings.Current.ScriptsSplit = Math.Round(Math.Clamp(top / (top + bottom), 0.2, 0.8), 3);
            settings.Save();
            LayoutSide();
        };
        SideSplitter.DoubleTapped += (_, _) =>
        {
            var settings = AssistantSettings;
            settings.Current.ScriptsSplit = 0.55;
            settings.Save();
            LayoutSide();
        };
        if (AssistantSettings.Current.ScriptsShown) ShowScripts();
        SyncScriptsToggle();
    }

    private static void RememberScripts(bool shown)
    {
        var settings = AssistantSettings;
        if (settings.Current.ScriptsShown == shown) return;
        settings.Current.ScriptsShown = shown;
        settings.Save();
    }

    private async Task StopScriptsAsync()
    {
        if (_scriptsPanel is { Running: true } p) await p.StopAsync();
    }

    private void StopScriptsOnQuit() => App.Services.GetService<ScriptingService>()?.Host.Stop();

    // ---- user tools in the command palette (T036) ------------------------------------------------

    private sealed record UserToolPick(Guid Id);

    /// <summary>The allowed, enabled user tools as palette actions under "Your tools", kept current.</summary>
    private void InitUserToolsPalette()
    {
        var svc = App.Services.GetRequiredService<ScriptingService>();
        void Fill() => _paletteIndex.Set("usertools", svc.Tools.Tools
            .Select(t => svc.Tools.ItemOf(t.Name) is { } item ? new PaletteItem
            {
                Kind = PaletteKind.Action, Id = "u:" + item.Id, Name = item.Name, Sub = t.Description.Replace(" (User tool)", "", StringComparison.Ordinal).TrimEnd('.'),
                Tag = Loc.T("scripts.palette.your_tools"), Aliases = ["tool", "script", t.Name], Payload = new UserToolPick(item.Id),
            } : null)
            .OfType<PaletteItem>().ToList());
        Fill();
        svc.Tools.Changed += () => Dispatcher.UIThread.Post(Fill);
    }

    /// <summary>Run a user tool with its defaults, as one undo step; the console line goes to the status bar.</summary>
    private async Task RunUserToolAsync(Guid id)
    {
        var svc = App.Services.GetRequiredService<ScriptingService>();
        if (svc.Find(id) is not { } item || _vm is null) return;
        var result = await svc.Tools.RunAsync(item, null, null, what =>
            Dispatcher.UIThread.InvokeAsync(() => new ConfirmWindow(Loc.T("scripts.confirm.title"),
                Loc.F("scripts.confirm.message", item.Name, what), Loc.T("scripts.confirm.allow"), Loc.T("common.cancel")).ShowDialog<bool>(this)));
        _vm.StatusText = result.Ok
            ? Loc.F("scripts.run.ran", item.Name, NotaNum.Unit(result.Elapsed.TotalMilliseconds, "0", "ms"))
            : (result.ErrorLine is { } l ? Loc.F("scripts.run.line", l) + ": " : "") + result.Error;
    }
}
