// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Command palette (CP-24): what every catalog command does. The menu (app:Commands.Id), the
// keyboard shortcuts and the palette all run commands from this one registry by id; the
// handlers themselves are the existing menu / view methods. CanExecute answers the palette
// only — run from the menu or a key, a command explains in the status line why it did nothing.

using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Nota.Application;
using Nota.Application.Editing;
using Nota.Application.Palette;
using Nota.Presentation;
using Nota.Application.Localization;

namespace Nota.App;

public partial class MainWindow
{
    private readonly CommandRegistry _commands = new();

    /// <summary>The command registry (CP-24) — the palette and secondary windows run commands through it.</summary>
    internal ICommandRegistry CommandsRegistry => _commands;

    private void BindCommands()
    {
        var r = _commands;
        r.ContextProvider = () => SnapshotContext(null);
        void B(string id, Action run, Func<PaletteContext, Availability>? can = null) => r.Bind(id, (c, _) => EnvelopeKeys.Run(id, c, run), can);
        EnvelopeCommands.Bind(r);
        // Section edits with content (specs/073) report in the status bar; the Session view's
        // clip lists may have changed with them.
        void SectionStatus(string status) { if (_vm is not null) _vm.StatusText = status; _session?.Refresh(); }
        var e = new RoutedEventArgs();
        static Availability Need(bool ok, string why) => ok ? Availability.Yes : Availability.No(why);

        // ---- File
        B("file.new", () => OnMenuNew(this, e));
        B("file.open", () => OnMenuOpen(this, e));
        B("file.save", () => OnMenuSave(this, e));
        B("file.saveAs", () => OnMenuSaveAs(this, e));
        B("file.saveVersion", () => OnMenuSaveVersion(this, e));
        B("file.import", () => OnMenuImport(this, e));
        B("file.export", () => OnMenuExport(this, e));
        B("file.exit", Close);   // the close button's path: unsaved changes still ask first (#316)

        // ---- Edit
        B("edit.undo", () => OnMenuUndo(this, e), _ => Need(_vm?.Engine.History.CanUndo == true, Loc.T("main.commands.nothing_to_undo")));
        B("edit.redo", () => OnMenuRedo(this, e));
        B("edit.duplicate", () => OnMenuDuplicate(this, e));
        B("edit.split", () => OnMenuSplit(this, e), c => Need(c.SelectedClips > 0 || c.HasTimeSelection, Loc.T("main.commands.select_a_clip_or_a")));
        B("edit.fadeSplits", () => OnMenuFadeSplits(this, e), c => Need(c.SelectedClips > 0, Loc.T("main.commands.select_audio_clips_that")));
        B("edit.consolidate", () => OnMenuConsolidate(this, e), c => Need(c.SelectedClips > 0 || c.HasTimeSelection, Loc.T("main.commands.select_clips_or_a_range")));
        B("edit.duplicateTime", () => OnMenuDuplicateTime(this, e), c => Need(c.HasTimeSelection, Loc.T("main.commands.select_a_time_range_first")));
        B("edit.insertSilence", () => OnMenuInsertSilence(this, e), c => Need(c.HasTimeSelection, Loc.T("main.commands.select_a_time_range_first")));
        B("edit.lockEnvelopes", ToggleLockEnvelopes);
        B("edit.cut", () => OnMenuCut(this, e));
        B("edit.copy", () => OnMenuCopy(this, e));
        B("edit.paste", () => OnMenuPaste(this, e));
        B("edit.pasteBounced", () => OnMenuPasteBounced(this, e));
        B("edit.copyToOtherView", () => OnMenuCopyToOtherView(this, e));
        B("edit.delete", () => OnMenuDeleteSel(this, e));
        B("edit.selectAll", () => Timeline.SelectAllClips());
        B("edit.toggleClipActive", () => { if (Timeline.ToggleSelectedClipsActive()) { _session?.Refresh(); if (_vm is not null) _vm.StatusText = Loc.T("main.toggled_clip_s"); } },
            c => Need(c.SelectedClips > 0, Loc.T("main.commands.select_a_clip_first")));

        // ---- View
        B("view.arrangement", () => SetView(MainView.Arrangement));
        B("view.session", () => SetView(MainView.Session));
        B("view.modular", () => SetView(MainView.Modular));
        B("view.mixer", ToggleMixer);
        B("view.controller", OnScreen.Toggle);
        B("view.controllerFloat", OnScreen.ToggleFloating);
        B("view.assistant", ToggleAssistant);
        B("view.scripts", ToggleScripts);
        B("view.generateAudio", Generate.Toggle);
        B("view.mixerFloat", () => SetMixerFloating(!MixerFloating));
        B("view.midiRoutes", ToggleMidiRoutes);   // specs/115
        B("view.connectPhone", ShowConnectPhone);
        B("view.articulationMaps", ShowArticulationMaps);
        B("view.toggleBrowser", () => OnMenuToggleBrowser(this, e));
        B("view.toggleDetail", () => OnMenuToggleClip(this, e));
        B("view.maximizeDetail", ToggleDetailMaximized,
            _ => Need(_detailMaximized || CanMaximizeDetail, Loc.T("main.open_a_clip_in_the")));
        B("view.showDevices", () => { int t = Timeline.SelectedTrackId > 0 ? Timeline.SelectedTrackId : LastInstrumentTrack(); if (t > 0) ShowDevices(t); },
            c => Need(c.HasTrack, Loc.T("main.commands.select_a_track_first")));
        B("device.focusNext", () => StepControllerDevice(+1), c => Need(c.HasTrack, Loc.T("main.commands.select_a_track_first")));
        B("device.focusPrevious", () => StepControllerDevice(-1), c => Need(c.HasTrack, Loc.T("main.commands.select_a_track_first")));
        B("device.editScript", () => { if (CustomScriptTarget() is { } d) CustomDevices.CustomDeviceBody.Open(Engine.Tracks, Engine.CustomDevices, d.Track, d.Device, this, () => _deviceChain?.Refresh()); },
            _ => Need(CustomScriptTarget() is not null, Loc.T("main.commands.no_custom_device"))); SavedDeviceActions.BindImport(r, "device.importSaved");
        B("view.popOutDetail", () => OnToggleDetailWindow(this, e));
        B("view.toggleOverview", () => OnMenuToggleOverview(this, e));
        B("view.toggleSections", () => OnMenuToggleSections(this, e));
        B("view.toggleMeterTrack", () =>
        {
            Timeline.ShowMeterTrack = !Timeline.ShowMeterTrack;
            MeterTrackToggle.IsChecked = Timeline.ShowMeterTrack;
            if (_vm is not { } vm) return;
            vm.Settings.Current.ArrangementShowMeterTrack = Timeline.ShowMeterTrack;
            vm.Settings.Save();
        });
        B("edit.resetSectionName", () => { string status = Timeline.ResetSectionNameAtPlayhead(); if (_vm is not null) _vm.StatusText = status; });
        B("edit.moveSectionEarlier", () => SectionStatus(Timeline.MoveSectionAtPlayhead(later: false)));
        B("edit.moveSectionLater", () => SectionStatus(Timeline.MoveSectionAtPlayhead(later: true)));
        B("edit.duplicateSectionWithContent", () => SectionStatus(Timeline.DuplicateSectionWithContentAtPlayhead()));
        B("edit.deleteSectionWithContent", () => SectionStatus(Timeline.DeleteSectionWithContentAtPlayhead()));
        B("view.follow", () => OnMenuToggleFollow(this, e));
        B("view.showPlayhead", ShowPlayhead);
        B("view.clipNames", () => OnMenuCycleClipNames(this, e));
        B("view.headersRight", ToggleHeadersRight);
        B("view.menuBar", ToggleMenuBar);
        B("view.automation", () =>
        {
            AutomationToggle.IsChecked = !(AutomationToggle.IsChecked == true);
            OnToggleAutomation(AutomationToggle, e);
        });
        B("view.history", () => Browser.ShowHistory());
        B("view.midiLearn", ToggleMidiLearn);
        B("view.fullscreen", ToggleFullscreen);
        r.Bind(CommandCatalog.Palette, (c, _) => TogglePalette(c.Window as Avalonia.Controls.Window));

        // ---- Transport
        B("transport.playStop", () => _vm?.Transport.PlayStopCommand.Execute(null));
        B("transport.playPause", () => _vm?.Transport.PlayPauseCommand.Execute(null));
        B("transport.stop", () => _vm?.Transport.StopCommand.Execute(null));
        B("transport.record", () => OnMenuRecord(this, e));
        B("transport.retryTake", () => { _vm?.Transport.RetryTakeCommand.Execute(null); _session?.Refresh(); });
        B("transport.armOnSelect", ToggleArmOnSelect);
        B("transport.loop", () => OnMenuLoop(this, e));
        B("transport.metronome", () => OnMenuMetronome(this, e));
        B("transport.loopRecordMode", () => { if (_vm is not null) _vm.Transport.LoopRecordReplace = !_vm.Transport.LoopRecordReplace; });
        B("transport.tapTempo", TapTempoBeat);
        // One BPM a step, for a controller's − / + (or an encoder): the tempo field's own path.
        B("transport.tempoDown", () => { if (_vm is { } v) v.Transport.Bpm = Math.Clamp(Math.Round(v.Transport.Bpm) - 1, 20m, 999m); });
        B("transport.tempoUp", () => { if (_vm is { } v) v.Transport.Bpm = Math.Clamp(Math.Round(v.Transport.Bpm) + 1, 20m, 999m); });

        // ---- Track
        B("track.newInstrument", () => AddTrack(NewTrackKind.Instrument));
        B("track.newAudio", () => AddTrack(NewTrackKind.Audio));
        B("track.newReturn", () => OnAddReturnClicked(this, e));
        B("track.group", () => { if (Timeline.GroupSelection() && _vm is not null) _vm.StatusText = Loc.T("main.commands.grouped_tracks"); },
            c => Need(c.SelectedTrackCount > 0, Loc.T("main.commands.select_tracks_first")));
        B("track.ungroup", () => { if (Timeline.UngroupSelection() && _vm is not null) _vm.StatusText = Loc.T("main.commands.ungrouped"); });
        r.Bind("track.freeze", (c, m) => { if (c.TrackId > 0) _ = ToggleFreezeAsync(c.TrackId); },
            c => Need(c.HasTrack && IsFreezable(c.TrackId), c.HasTrack ? Loc.T("main.commands.this_track_cant_be_frozen") : Loc.T("main.commands.select_a_track_first")));

        // ---- Session
        B("session.launchScene", () => _session?.LaunchSelectedScene(), c => Need(c.View == "Session", Loc.T("main.commands.open_the_session_view_first")));
        B("session.stopAll", () => _session?.StopAll());
        Availability InSession(PaletteContext c) => Need(c.View == "Session" && _session is not null, Loc.T("main.commands.open_the_session_view_first"));
        B("session.selectUp", () => _session?.MoveSelection(Nota.Application.Editing.SessionStep.PrevScene), InSession);
        B("session.selectDown", () => _session?.MoveSelection(Nota.Application.Editing.SessionStep.NextScene), InSession);
        B("session.selectLeft", () => _session?.MoveSelection(Nota.Application.Editing.SessionStep.PrevTrack), InSession);
        B("session.selectRight", () => _session?.MoveSelection(Nota.Application.Editing.SessionStep.NextTrack), InSession);
        B("session.toggleSlot", () => _session?.ToggleSelection(), InSession);
        B("session.stopTrack", () => _session?.StopSelectedTrack(), InSession);
        B("session.insertScene", () => OnMenuInsertScene(this, e), c => Need(c.View == "Session", Loc.T("main.commands.scenes_live_in_the_session")));

        // ---- Grid: the editor used last (piano roll or arrangement), status line names it
        void G(string id, Func<GridSetting, GridSetting> step) => B(id, () => StepGrid(step));
        G("grid.narrower", SnapGrid.Narrower);
        G("grid.wider", SnapGrid.Wider);
        G("grid.triplets", SnapGrid.ToggleTriplets);
        G("grid.snap", SnapGrid.ToggleSnap);
        G("grid.adaptive", SnapGrid.ToggleAdaptive);

        // ---- Piano roll: the clip open in the editor
        B("roll.randomize", () => _clipEditor?.OpenRandomize(), ClipEditorView.RequireMidiClip);
        B("roll.quantize", () => { if (_editorRoll is { } roll) { roll.QuantizeSelection(); if (roll.SelectedNotes().Count > 0 && _vm is not null) _vm.StatusText = Loc.T("main.commands.quantized_notes"); } }, ClipEditorView.RequireMidiClip);
        B("roll.octaveUp", () => _editorRoll?.TransposeBy(12), ClipEditorView.RequireMidiClip);
        B("roll.octaveDown", () => _editorRoll?.TransposeBy(-12), ClipEditorView.RequireMidiClip);
        B("roll.fitNotes", () => _editorRoll?.FitToNotes(), ClipEditorView.RequireMidiClip);
        B("roll.fold", () => { if (_editorRoll is { } r) r.SetFold(!r.Folded, user: true); }, ClipEditorView.RequireMidiClip);
        B("roll.editSelected", () => EditSelectedClips(),
            _ => Need(Timeline.SelectedMidiClips().Count >= 2, Loc.T("main.commands.select_two_or_more_midi")));
        B("roll.trackMode", () => SetClipTrackMode(!ClipTrackMode));
        B("roll.removeOutOfScale", () => _editorRoll?.RemoveOutOfScaleNotes(),
            c => Need(c.HasOpenMidiClip && _editorRoll?.HasOutOfScaleNotes == true, Loc.T("main.commands.no_notes_outside_the_scale")));

        // ---- Settings
        B("prefs.open", ShowPreferences);
        foreach (var (id, page) in new[]
        {
            ("prefs.audio", "Audio"), ("prefs.outputs", "Outputs"), ("prefs.inputs", "Inputs"), ("prefs.midi", "MIDI"),
            ("prefs.gamepads", "Gamepads"), ("prefs.remote", "Remote"), ("prefs.mcp", "MCP"), ("prefs.assistant", "Assistant"),
            ("prefs.plugins", "Plug-ins"), ("prefs.downloads", "Downloads"),
            ("prefs.appearance", "Appearance"), ("prefs.layout", "Layout"), ("prefs.graphics", "Graphics"), ("prefs.connections", "Connections"), ("prefs.language", "Language"), ("prefs.editing", "Editing"),
            ("prefs.library", "Library"), ("prefs.shortcuts", "Shortcuts"), ("prefs.updates", "Updates"), ("prefs.experimental", "Experimental"),
        })
            // Settings › Experimental has a page, and so a command, only while something is being tried out.
            if (page != "Experimental" || Nota.Application.Features.FeatureFlags.All.Count > 0)
                B(id, () => ShowPreferencesPage(page));

        // ---- Help
        B("help.docs", () => OnDocumentation(this, e));
        B("help.whatsNew", ShowWhatsNew);
        B("help.checkUpdates", () => _ = CheckForUpdatesAsync());
        B("help.about", ShowAbout);

        // Every catalog command must have a handler — a missing one is a bug, not a quiet no-op.
        var unbound = r.All.Where(c => !c.IsBound).Select(c => c.Id).ToList();
        if (unbound.Count > 0) throw new InvalidOperationException("Unbound commands: " + string.Join(", ", unbound));
    }

    internal void ShowPreferencesPage(string page)
    {
        foreach (var w in OwnedWindows)
            if (w is PreferencesWindow open) { open.ShowPage(page); open.Activate(); return; }
        var settings = App.Services.GetRequiredService<ISettingsService>();
        var win = new PreferencesWindow(settings, _vm) { Generation = Generation };
        win.ShowPage(page);
        win.Show(this);
    }

    // View ▸ Toggle Full Screen. The state to return to is remembered on the way in —
    // the app usually runs maximized, so leaving fullscreen must not un-maximize.
    // macOS-native entry (the green button) restores natively and never reads this.
    private WindowState? _stateBeforeFullscreen;

    private void ToggleFullscreen()
    {
        if (WindowState == WindowState.FullScreen)
        {
            WindowState = _stateBeforeFullscreen ?? WindowState.Maximized;
            _stateBeforeFullscreen = null;
        }
        else
        {
            _stateBeforeFullscreen = WindowState == WindowState.Normal ? WindowState.Normal : WindowState.Maximized;
            WindowState = WindowState.FullScreen;
        }
    }

    // Edit ▸ Lock Envelopes: the engine flag and the menu checkmark move together.
    private void ToggleLockEnvelopes()
    {
        if (_vm is null) return;
        bool locked = !_vm.Engine.Tracks.AutomationLock;
        _vm.Engine.Tracks.AutomationLock = locked;
        if (MenuItemFor("edit.lockEnvelopes") is { } mi) mi.IsChecked = locked;
        _vm.StatusText = locked ? Loc.T("main.commands.envelopes_locked_clip_moves_keep")
                                : Loc.T("main.commands.envelopes_follow_clips");
    }

    // Transport ▸ Auto-arm selected track (#332): arm-on-select, a saved preference, off by default.
    private void ToggleArmOnSelect()
    {
        if (_vm is null) return;
        bool on = !TrackArming.ArmOnSelect;
        SetArmOnSelect(on);
        _vm.Settings.Current.ArmOnSelect = on;
        _vm.Settings.Save();
        _vm.StatusText = on ? Loc.T("main.commands.selecting_an_instrument_track_arms") : Loc.T("main.commands.selecting_a_track_leaves_the");
    }

    private void SetArmOnSelect(bool on)
    {
        TrackArming.ArmOnSelect = on;
        if (MenuItemFor("transport.armOnSelect") is { } mi) mi.IsChecked = on;
    }

    // View ▸ Track headers on the right (#72): a saved preference, shared with Settings →
    // Appearance; Settings.Changed moves the column (ApplyHeadersRight).
    private void ToggleHeadersRight()
    {
        if (_vm is null) return;
        bool on = !Timeline.HeadersOnRight;
        _vm.Settings.Current.ArrangementHeadersRight = on;
        _vm.Settings.Save();
        _vm.StatusText = on ? Loc.T("main.track_headers_on_the_right") : Loc.T("main.commands.track_headers_on_the_left");
    }

    private void ApplyHeadersRight(bool on)
    {
        Timeline.HeadersOnRight = on;
        if (MenuItemFor("view.headersRight") is { } mi) mi.IsChecked = on;
    }

    // The grid shortcuts act on the clip editor (piano roll or audio — they share one setting)
    // when the detail area (docked or floating) was used last and one is open in it; otherwise
    // on the arrangement. An audio editor whose current view follows no grid (ADSR, or an
    // unwarped clip) passes them on to the arrangement, where the change can be seen (#114).
    private EditorKind GridTarget()
    {
        bool clipOpen = (_editorRoll is { } roll && _clipEditor is not null && roll.IsEffectivelyVisible)
                        || _audioEditor is { IsEffectivelyVisible: true, GridInert: false };
        bool detailLast = _detailWasLastFocused || _detailWindow?.IsActive == true;
        return clipOpen && detailLast ? EditorKind.PianoRoll : EditorKind.Arrangement;
    }

    private void StepGrid(Func<GridSetting, GridSetting> step)
    {
        // Typing in a field: the macOS menu would still fire ⌘1–⌘5 — leave the grid alone.
        // The command palette's own field is the exception: running the command from there is
        // the point.
        var focused = (_detailWindow?.IsActive == true ? _detailWindow.FocusManager : FocusManager)?.GetFocusedElement() as Visual;
        bool typing = focused?.FindAncestorOfType<TextBox>(includeSelf: true) is not null
                      || focused?.FindAncestorOfType<NumericUpDown>(includeSelf: true) is not null;
        if (typing && focused?.FindAncestorOfType<CommandPaletteView>() is null) return;
        var kind = GridTarget();
        var grids = EditorGrids.Shared;
        grids.Set(kind, step(grids.Get(kind)));
        var r = kind == EditorKind.Arrangement ? Timeline.SnapGridState
            : _audioEditor is { IsEffectivelyVisible: true, GridInert: false } audio ? audio.SnapGridState
            : _editorRoll?.SnapGridState ?? Timeline.SnapGridState;
        string label = r.SnapOn ? SnapGrid.Label(grids.Get(kind), r) : Loc.T("main.commands.snap_off");
        if (_vm is not null) _vm.StatusText = kind == EditorKind.PianoRoll ? Loc.F("main.commands.clip_editor_grid", label) : Loc.F("main.commands.arrangement_grid", label);
    }
}
