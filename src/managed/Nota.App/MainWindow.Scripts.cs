// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The detail panel's Scripts tab (specs/127 T027/T029): the panel is built on first use and
// hosted like the clip editors. A running script is stopped (and so reverted) before another
// project opens, before Undo, and when Nota quits.

using System;
using System.Linq;
using System.Threading.Tasks;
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
        return _scriptsPanel;
    }

    private void OnDetailScripts(object? sender, RoutedEventArgs e) => ShowScriptsPanel();

    private void ShowScriptsPanel()
    {
        var panel = ScriptsPanelView();
        SetHost(ClipDetailHost, panel);
        SetDetailChip(-1, Loc.T("scripts.tab"));
        if (DetailFloating) return;
        DetailScriptsBtn.IsChecked = true;
        DetailDevicesBtn.IsChecked = false;
        DetailClipBtn.IsChecked = false;
        DetailPatternBtn.IsChecked = false;
        ShowDetail(380, honorPersist: true);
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
