// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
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
using Nota.Application.Scripts;
using Nota.Scripting.Tools;
using System.Text.Json;
using System.Text.Json.Nodes;
using Nota.Presentation;
using Nota.Presentation.Scripts;
using Nota.Application.Input;
using Nota.App.Input;

namespace Nota.App;

public partial class MainWindow
{
    private ScriptsPanel? _scriptsPanel;

    private ScriptsPanel ScriptsPanelView()
    {
        if (_scriptsPanel is not null) return _scriptsPanel;
        Func<string, string, string, Task<bool>> ask = (title, message, yes) =>
            new ConfirmWindow(title, message, yes, Loc.T("common.cancel")).ShowDialog<bool>(this);
        _scriptsPanel = new ScriptsPanel(App.Services.GetRequiredService<Func<Func<string, string, string, Task<bool>>, ScriptsModel>>()(ask), ask);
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
        Side.Apply();
        RememberScripts(shown: true);
        SyncScriptsToggle();
    }

    internal void HideScripts()
    {
        _scriptsPanel?.SaveIfEdited();
        ScriptsSide.IsVisible = false;
        AssistantFocus.Script = null;
        Side.Apply();
        RememberScripts(shown: false);
        SyncScriptsToggle();
        Timeline.Focus();
    }

    private SideArea? _side;
    private SideArea Side => _side ??= new(this);

    /// <summary>The panels on the right of the main view: how wide they are and how they share the height.</summary>
    private sealed class SideArea(MainWindow window)
    {
        /// <summary>The side area's narrowest width: the Scripts panel needs more than the Assistant.</summary>
        public double MinWidth => window.ScriptsSide.IsVisible ? ScriptsMinWidth : window.GenerateSide.IsVisible ? GenerateMinWidth : AssistantMinWidth;
        private const double GenerateMinWidth = 320;

        /// <summary>Lay out the right-hand area for what is shown: nothing (the column closes), one
        /// panel (full height) or several (Scripts over the Assistant at the remembered ratio, Generate
        /// audio under them).</summary>
        public void Apply()
        {
            bool scripts = window.ScriptsSide.IsVisible, assistant = window.AssistantPanel.IsVisible;
            var col = window.WorkGrid.ColumnDefinitions[2];
            bool upper = scripts || assistant, generate = window.GenerateSide.IsVisible;
            window.SideDock.IsVisible = upper || generate;
            window.SideUpper.IsVisible = upper;
            window.GenerateSplitter.IsVisible = upper && generate;
            window.AssistantSplitter.IsVisible = window.SideDock.IsVisible;
            window.SideSplitter.IsVisible = scripts && assistant;
            if (!window.SideDock.IsVisible)
            {
                col.MinWidth = 0;
                col.Width = new GridLength(0);
                return;
            }
            col.MinWidth = MinWidth;
            col.MaxWidth = AssistantMaxWidth;
            col.Width = new GridLength(Math.Clamp(AssistantSettings.Current.AssistantWidth, MinWidth, AssistantMaxWidth));
            LayoutRows(window.SideDock.RowDefinitions, upper, generate, 0.5);
            double split = Math.Clamp(AssistantSettings.Current.ScriptsSplit, 0.2, 0.8);
            LayoutRows(window.SideUpper.RowDefinitions, scripts, assistant, split);
            window.FitAssistant();
        }

        // Two panels over each other with a splitter between; one alone takes the full height.
        private static void LayoutRows(RowDefinitions rows, bool top, bool bottom, double split)
        {
            rows[0].Height = !top ? new GridLength(0) : new GridLength(bottom ? split : 1, GridUnitType.Star);
            rows[2].Height = !bottom ? new GridLength(0) : new GridLength(top ? 1 - split : 1, GridUnitType.Star);
            rows[0].MinHeight = rows[2].MinHeight = top && bottom ? 160 : 0;
        }

        public void Restore()
        {
            window.SideSplitter.DragCompleted += (_, _) =>
            {
                var rows = window.SideUpper.RowDefinitions;
                double top = rows[0].ActualHeight, bottom = rows[2].ActualHeight;
                if (top + bottom <= 0) return;
                var settings = AssistantSettings;
                settings.Current.ScriptsSplit = Math.Round(Math.Clamp(top / (top + bottom), 0.2, 0.8), 3);
                settings.Save();
                Apply();
            };
            window.SideSplitter.DoubleTapped += (_, _) =>
            {
                var settings = AssistantSettings;
                settings.Current.ScriptsSplit = 0.55;
                settings.Save();
                Apply();
            };
        }
    }

    private void RestoreScripts()
    {
        Side.Restore();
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
        var stopped = App.Services.GetRequiredService<ScriptingService>().Host.StopAsync();
        if (_midiTools is { } midi) await midi.FinishAsync();
        if (_scriptsPanel is { Running: true } p) await p.StopAsync();
        await stopped;
    }

    private void StopScriptsOnQuit() => App.Services.GetService<ScriptingService>()?.Host.Stop();

    // ---- user tools in the command palette (T036) ------------------------------------------------

    private void InitUserToolsPalette()
    {
        var commands = new UserToolCommands(App.Services.GetRequiredService<ScriptingService>().Tools, _paletteIndex);
        commands.Fill();
        _bindings.Listen(commands.Changed, commands.Listen, commands.Unlisten);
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
        var scripts = App.Services.GetRequiredService<Func<IScriptLibrary>>()();
        if (scripts.Find(id) is not { } item || _vm is null) return false;
        JsonElement? arguments = args is null ? null : JsonSerializer.SerializeToElement(args);
        var result = await scripts.RunToolAsync(item, arguments, what =>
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
                if (Engine.Tracks.TryGetSnapshot(i, out var ti)) list.Add((ti.Id, TrackChip.Name(Engine.Tracks, ti.Id)));
            return list;
        }, v => svc.TrackNames = v);
        if (DataContext is Nota.Presentation.MainWindowViewModel vm)
            _bindings.Assign<Func<(int Numerator, int Denominator)>>(() => (vm.Transport.TimeSigNumerator, vm.Transport.TimeSigDenominator),
                v => hub.TimeSignature = v);
        _scriptEventsTick = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(16) };
        RunWhileOpen(_scriptEventsTick, hub.Tick);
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

    private void RunWhileOpen(DispatcherTimer timer, Action tick)
        => _bindings.Listen<EventHandler>((_, _) => tick(), h => { timer.Tick += h; timer.Start(); }, h => { timer.Stop(); timer.Tick -= h; });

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
            RunWhileOpen(_midiToolsTick, () => _midiTools.Poll(Environment.TickCount64));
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
