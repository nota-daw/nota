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
using Nota.Scripting.Model;
using Nota.Scripting.Tools;
using System.Text.Json;
using System.Text.Json.Nodes;
using Nota.Presentation;
using Nota.Application.Input;
using Nota.App.Input;

namespace Nota.App;

public partial class MainWindow
{
    private ScriptsPanel? _scriptsPanel;

    /// <summary>Scripting is on for this run (Settings › Experimental, specs/127 FR-040).</summary>
    internal static bool ScriptingOn =>
        Nota.Application.Features.FeatureFlags.IsOn(Nota.Application.Features.FeatureFlags.Scripting);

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
        if (ScriptingOn && AssistantSettings.Current.ScriptsShown) ShowScripts();   // not when Scripting is off (FR-040)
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
        var stopped = App.Services.GetRequiredService<ScriptingService>().Host.StopAsync();
        if (_midiTools is { } midi) await midi.FinishAsync();
        if (_scriptsPanel is { Running: true } p) await p.StopAsync();
        await stopped;
    }

    private void StopScriptsOnQuit() => App.Services.GetService<ScriptingService>()?.Host.Stop();

    // ---- user tools in the command palette (T036) ------------------------------------------------

    private sealed record UserToolPick(Guid Id);

    /// <summary>The allowed, enabled user tools as palette actions under "Your tools", kept current.</summary>
    private void InitUserToolsPalette()
    {
        var svc = App.Services.GetRequiredService<ScriptingService>();
        void FillPalette() => _paletteIndex.Set("usertools", svc.Tools.Tools
            .Select(t => svc.Tools.ItemOf(t.Name) is { } item ? new PaletteItem
            {
                Kind = PaletteKind.Action, Id = "u:" + item.Id, Name = item.Name, Sub = t.Description.Replace(" (User tool)", "", StringComparison.Ordinal).TrimEnd('.'),
                Tag = Loc.T("scripts.palette.your_tools"), Aliases = ["tool", "script", t.Name], Payload = new UserToolPick(item.Id),
            } : null)
            .OfType<PaletteItem>().ToList());
        void Fill()
        {
            FillPalette();
            // Each published tool is a key action under "Your tools" in Settings › Shortcuts (T038),
            // keyed by the item's stable id so a rename keeps the user's key.
            Keys.Bindings.SetDynamic(svc.Tools.Tools
                .Select(t => svc.Tools.ItemOf(t.Name))
                .OfType<Nota.Scripting.Model.ScriptItem>()
                .Select(item => new KeyAction
                {
                    Id = Nota.Application.Input.KeyBindings.DynamicPrefix + item.Id.ToString("N"), Title = item.Name,
                    Category = Loc.T("scripts.palette.your_tools"), Scope = KeyScope.Global, Aliases = ["tool", "script"],
                }).ToList());
        }
        Fill();
        svc.Tools.Changed += () => Dispatcher.UIThread.Post(Fill);   // released by 053-external, which owns adapter wiring
    }

    /// <summary>The parameter form for a user tool that has parameters (T037); null runs it at once.</summary>
    private Control? UserToolFormFor(PaletteItem item)
    {
        if (item.Payload is not UserToolPick pick) return null;
        var svc = App.Services.GetRequiredService<ScriptingService>();
        if (svc.Find(pick.Id) is not { Tool: { Params.Count: > 0 } tool } script) return null;
        RecordUse(item.Id, fromPalette: true);
        var tracks = new TrackPaletteProvider(Engine.Tracks).Build()
            .Where(t => t.Payload is int).Select(t => ((int)t.Payload!, t.Name)).ToList();
        var form = new UserToolForm(script.Name, tool, tracks);
        form.Cancelled += () => _palette?.HideForm();
        form.Run += args => { _palette?.Close(); _ = RunUserToolAsync(pick.Id, args); };
        return form;
    }

    /// <summary>Run a user tool as one undo step, with these arguments or its defaults; the
    /// console line goes to the status bar.</summary>
    private async Task<bool> RunUserToolAsync(Guid id, JsonObject? args = null)
    {
        var svc = App.Services.GetRequiredService<ScriptingService>();
        if (svc.Find(id) is not { } item || _vm is null) return false;
        JsonElement? arguments = args is null ? null : JsonSerializer.SerializeToElement(args);
        var result = await svc.Tools.RunAsync(item, arguments, null, what =>
            Dispatcher.UIThread.InvokeAsync(() => new ConfirmWindow(Loc.T("scripts.confirm.title"),
                Loc.F("scripts.confirm.message", item.Name, what), Loc.T("scripts.confirm.allow"), Loc.T("common.cancel")).ShowDialog<bool>(this)));
        _vm.StatusText = result.Ok
            ? Loc.F("scripts.run.ran", item.Name, NotaNum.Unit(result.Elapsed.TotalMilliseconds, "0", "ms"))
            : (result.ErrorLine is { } l ? Loc.F("scripts.run.line", l) + ": " : "") + result.Error;
        return result.Ok;
    }

    // ---- events for script listeners (T060, T065) ------------------------------------------------

    private DispatcherTimer? _scriptEventsTick;

    /// <summary>Feed the scripts' event hub: the transport, bars, sections, tempo and watched values
    /// each UI frame (FR-013: late by at most one frame), and MIDI, selection and Session launches as
    /// they happen. Then start the listeners of the items that are allowed (library ones now, a
    /// project's when it opens, through the service's change).</summary>
    private void InitScriptEvents()
    {
        var svc = App.Services.GetRequiredService<ScriptingService>();
        var hub = svc.Events;
        _bindings.Assign<Func<System.Collections.Generic.IReadOnlyList<(int Id, string Name)>>>(() =>
        {
            var list = new System.Collections.Generic.List<(int, string)>();
            for (int i = 0; i < Engine.Tracks.Count; i++)
                if (Engine.Tracks.TryGetSnapshot(i, out var ti)) list.Add((ti.Id, ChipTrackName(ti.Id)));
            return list;
        }, v => svc.TrackNames = v);
        if (DataContext is Nota.Presentation.MainWindowViewModel vm)
            _bindings.Assign<Func<(int Numerator, int Denominator)>>(() => (vm.Transport.TimeSigNumerator, vm.Transport.TimeSigDenominator),
                v => hub.TimeSignature = v);
        _scriptEventsTick = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };
        _scriptEventsTick.Tick += (_, _) => hub.Tick();
        _scriptEventsTick.Start();
        if (_learn is { } learn)
            _bindings.Listen<Action<bool, int, int, int>>((isNote, channel, number, value) =>
            {
                int track = Timeline.SelectedTrackId;
                if (isNote)
                    hub.Publish("midiNote", new JsonObject
                    {
                        ["track"] = track, ["pitch"] = number, ["velocity"] = value, ["channel"] = channel + 1, ["on"] = value > 0,
                    });
                else
                    hub.Publish("midiCc", new JsonObject { ["track"] = track, ["cc"] = number, ["value"] = value, ["channel"] = channel + 1 });
            }, h => learn.Incoming += h, h => learn.Incoming -= h);
        void Selection()
        {
            if (!hub.Wants("selection")) return;
            var tracks = new JsonArray();
            foreach (int id in Timeline.SelectedTrackIds()) tracks.Add(id);
            var clips = new JsonArray();
            foreach (var (track, clip) in Timeline.SelectedMidiClips()) clips.Add(new JsonObject { ["track"] = track, ["clip"] = clip });
            hub.Publish("selection", new JsonObject { ["tracks"] = tracks, ["clips"] = clips });
        }
        Timeline.ClipSelectionChanged += Selection;
        Timeline.TrackSelected += _ => Selection();
        if (_session is { } session)
        {
            session.SlotLaunched += (track, scene) => hub.Publish("clipLaunch", new JsonObject { ["track"] = track, ["scene"] = scene });
            session.SceneLaunched += scene => hub.Publish("sceneLaunch", new JsonObject { ["scene"] = scene });
        }
        svc.SyncListening();
    }

    // ---- user tools from MIDI (T039) -----------------------------------------------------------

    private ControlRuns? _midiTools;
    private DispatcherTimer? _midiToolsTick;

    /// <summary>A mapped control moved or a mapped button was pressed: run the tool through
    /// <see cref="ControlRuns"/> (coalesced, one undo step per movement).</summary>
    private void OnMidiUserTool(MidiTarget target, double? value)
    {
        if (!Guid.TryParseExact(target.Key, "N", out var id)) return;
        _midiTools ??= new ControlRuns(RunUserToolFromControlAsync, a => Dispatcher.UIThread.Post(a, DispatcherPriority.Render),
            () => Engine.History.BeginGroup(), () => Engine.History.EndGroup(), TimeSpan.FromSeconds(1), () => Engine.History.CancelGroup());
        if (_midiToolsTick is null)
        {
            _midiToolsTick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
            _midiToolsTick.Tick += (_, _) => _midiTools.Poll(Environment.TickCount64);
            _midiToolsTick.Start();
        }
        _midiTools.Push(id, value, Environment.TickCount64);
    }

    // A value goes into the tool's first number parameter, scaled into its range.
    private async Task<bool> RunUserToolFromControlAsync(Guid id, double? norm)
    {
        var svc = App.Services.GetRequiredService<ScriptingService>();
        if (svc.Find(id) is not { Tool: { } tool }) return false;
        JsonObject? args = null;
        if (norm is { } n && tool.Params.FirstOrDefault(p => p.Type is ParamType.Number or ParamType.Int) is { } p)
        {
            double lo = p.Min ?? 0, hi = p.Max ?? 1, v = lo + n * (hi - lo);
            args = new JsonObject { [p.Name] = p.Type == ParamType.Int ? JsonValue.Create((long)Math.Round(v)) : JsonValue.Create(v) };
        }
        return await RunUserToolAsync(id, args);
    }
}
