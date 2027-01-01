// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.Collections.Generic;
using System.Linq;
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
using Nota.Presentation.Shell;
using Nota.Application.Localization;

namespace Nota.App;

public partial class MainWindow
{
    // --- menu (M4.1-B) -----------------------------------------------------

    private void OnAbout(object? sender, EventArgs e) => ShowAbout();
    public void ShowAbout() => new AboutWindow().Show(this);

    private void OnWhatsNew(object? sender, EventArgs e) => ShowWhatsNew();

    // Help ▸ Documentation: the user manual in the browser.
    private void OnDocumentation(object? sender, EventArgs e) => NotaDocs.Open(this);

    /// <summary>The articulation map manager (specs/085, T065), on the selected track's map.</summary>
    public void ShowArticulationMaps()
    {
        if (_vm is null) return;
        ArticulationMapManager.Open(this, Engine.Tracks, Engine.History, () => Timeline.SelectedTrackId);
    }

    private void OnPreferences(object? sender, EventArgs e) => ShowPreferences();
    public void ShowPreferences()
    {
        var settings = App.Services.GetRequiredService<ISettingsService>();
        new PreferencesWindow(settings, _vm) { Generation = Generation }.Show(this);
    }

    private void OnStub(object? sender, EventArgs e)
    {
        if (_vm is not null) _vm.StatusText = Loc.T("main.menu.not_implemented_yet");
    }

    // --- undo / redo (M6-6) ------------------------------------------------

    private async void OnMenuUndo(object? sender, EventArgs e)
    {
        if (_vm is null) return;
        await StopAssistantEditsAsync();
        _editorRoll?.FlushPendingDraw();
        _editorRoll?.EndVelocityWheel();   // the burst is the step about to be undone
        if (Engine.History.Undo()) { RefreshAfterUndoRedo(); _vm.StatusText = Loc.T("common.undo"); }
        else _vm.StatusText = Loc.T("main.menu.nothing_to_undo");
    }

    private async void OnMenuRedo(object? sender, EventArgs e)
    {
        if (_vm is null) return;
        await StopAssistantEditsAsync();
        _editorRoll?.FlushPendingDraw();
        _editorRoll?.EndVelocityWheel();
        if (Engine.History.Redo()) { RefreshAfterUndoRedo(); _vm.StatusText = Loc.T("main.redo"); }
        else _vm.StatusText = Loc.T("main.menu.nothing_to_redo");
    }

    // Undo/redo swaps the whole graph snapshot, so refresh every view that reads it.
    private void RefreshAfterUndoRedo()
    {
        // A custom device whose script the step changed asks for that script's program (specs/127).
        App.Services.GetService<Nota.Scripting.Devices.CustomDeviceService>()?.Sync();
        var shown = OutsideClipMoves.Shown(Timeline);
        Engine.ServicePluginLoads();   // a step that switched a track: its cards read the new state (specs/153)
        Timeline.Refresh();
        _session?.Refresh();
        ReloadDeviceChain(keepSelection: false);
        if (_modular?.IsVisible == true) _modular.Refresh();
        // Undoing a clip move re-indexes clips: the open editors go back with it.
        if (_blockMoves.Follow(shown, Timeline.ClipStartsOf, Engine.History.SameStep) is { } map) RetargetEditors(map);
        DropDeadEditors();                               // an undone import / track takes its editor along (#537)
        _audioEditor?.Reload();                          // an undone warp (To transients…) redraws as it plays (#537)
        ReloadEditorNotes();                             // reflect clip/note edits
        FollowMasterVolume();
        if (_mixer?.IsVisible == true) _mixer.Refresh();
    }

    // Reflect device-chain edits (a removed device coming back, #109) on the track the
    // chain is showing, which isn't always the selected one (a peek, the master, nothing
    // selected) — rebuilding the selected track's chain there showed the wrong devices.
    private void ReloadDeviceChain(bool keepSelection)
    {
        if (_deviceChain is not { TrackId: > 0 } chain) return;
        if (chain.TrackId == Engine.Tracks.Master.Id || TrackExists(chain.TrackId))
        {
            if (keepSelection) chain.Refresh();
            else chain.Show(chain.TrackId);
            ApplyFrozenChainDim(chain.TrackId);   // new cards of a frozen or switched-off track start dimmed too
            if (_chipTrackId > 0) RenderDetailChip();
        }
        // Its track is gone: follow the selection, or empty the chain when that track went
        // too (undoing a drop onto a new track) instead of naming a dead one.
        else if (TrackExists(Timeline.SelectedTrackId)) chain.Show(Timeline.SelectedTrackId);
        else ShowDevices(-1);
    }

    // Volume / pan / master steps (specs/009): the master volume lives on the view model
    // (MST, Master row, Mixer and Remote follow it), the track strips in the Mixer rebuild.
    private void FollowMasterVolume()
    {
        if (_vm is { } vm && Math.Abs(vm.Transport.MasterVolume - Engine.Mixer.MasterVolume) > 1e-6)
            vm.Transport.MasterVolume = Engine.Mixer.MasterVolume;
    }

    private OutsideEdits? _outsideEdits;

    private OutsideEdits Outside => _outsideEdits ??= new OutsideEdits()
        .Always(() => true, () => OutsideClipMoves.Refresh(Timeline, [.. _editorRoll?.Clips.Clips.Select(c => c.TrackId) ?? [], _audioEditorTrackId, _patternTrackId]))   // its rows feed the other views too
        .Always(() => _deviceChain is { TrackId: > 0 }, () => ReloadDeviceChain(keepSelection: true))
        .Always(() => _session?.IsVisible == true, () => _session?.Refresh())
        .OnContent(() => _modular?.IsVisible == true, () => _modular?.Refresh())
        .OnContent(() => true, () =>
        {
            FollowMasterVolume();
            DropDeadEditors();
            _audioEditor?.Reload();
            // An open tool preview plays from the engine: reading it back would keep it unasked.
            if (_editorRoll is not { Previewing: true }) ReloadEditorNotes(keepSelection: true, preserveView: true);
        });

    private void OnMenuImport(object? sender, EventArgs e) => _ = DoImportAsync();
    private void OnMenuInsertScene(object? sender, EventArgs e)
    {
        if (_vm is null || _session is null) return;
        if (!_session.IsVisible) { _vm.StatusText = Loc.T("main.menu.scenes_live_in_the_session"); return; }
        _session.InsertSceneAtSelection();
    }
    private void OnMenuExport(object? sender, EventArgs e) => _ = DoExportAsync();
    private void OnMenuDuplicate(object? sender, EventArgs e)
    {
        if (_vm is null) return;
        // The Session grid duplicates its selected clip or scene.
        if (SessionFocused && _session!.DuplicateSelection()) return;
        // While the piano roll has focus, Cmd+D duplicates the selected notes; otherwise
        // it duplicates the selected arrangement clip.
        if (_editorRoll is { GridFocused: true } roll && roll.DuplicateSelection())
        {
            _vm.StatusText = Loc.T("main.menu.duplicated_notes");
            return;
        }
        // Track headers focused: duplicate the selected tracks.
        if (_trackHeadersFocused && Timeline.DuplicateSelectedTracks()) { _vm.StatusText = Loc.T("main.duplicated_track_s"); return; }
        // In automation mode a selected range duplicates the envelope slice (chains on repeat).
        if (AutomationCommands.Run(Timeline, "edit.duplicate") is { } done) { _vm.StatusText = done; return; }
        // A time-range selection duplicates the covered slice (chains on repeat) before clips.
        if (Timeline.DuplicateTimeSelection()) { _session?.Refresh(); _vm.StatusText = Loc.T("main.menu.duplicated_range"); return; }
        if (Timeline.DuplicateSelectedClip()) { _session?.Refresh(); _vm.StatusText = Loc.T("main.menu.duplicated_clip_s"); }
        else _vm.StatusText = Loc.T("main.menu.select_a_clip_first");
    }

    // ⌘⇧D Duplicate Time / ⌘⇧I Insert Silence: whole-arrangement time ops on the time selection.
    private void OnMenuDuplicateTime(object? sender, EventArgs e)
    {
        if (_vm is null) return;
        if (!Timeline.HasTimeSelection) { _vm.StatusText = Loc.T("main.menu.select_a_time_range_first"); return; }
        if (Timeline.DuplicateTimeInsert()) { _session?.Refresh(); _vm.StatusText = Loc.T("main.menu.duplicated_time"); }
        else _vm.StatusText = Loc.T("main.menu.nothing_to_duplicate_in_the");
    }

    private void OnMenuInsertSilence(object? sender, EventArgs e)
    {
        if (_vm is null) return;
        if (!Timeline.HasTimeSelection) { _vm.StatusText = Loc.T("main.menu.select_a_time_range_first"); return; }
        if (Timeline.InsertSilenceAtTimeSelection()) { _session?.Refresh(); _vm.StatusText = Loc.T("main.menu.inserted_silence"); }
        else _vm.StatusText = Loc.T("main.menu.nothing_after_the_selection_to");
    }

    private void OnMenuFadeSplits(object? sender, EventArgs e)
    {
        if (_vm is null) return;
        if (Timeline.FadeSelectedSplits()) _vm.StatusText = Loc.T("main.menu.faded_the_splits");
        else _vm.StatusText = Loc.T("main.menu.select_audio_clips_that");
    }

    private void OnMenuSplit(object? sender, EventArgs e)
    {
        if (_vm is null) return;
        _editorRoll?.SettlePlacement();   // lands in the clips as they are numbered now, before the split re-indexes them
        // In the piano roll Cmd+E has no note meaning; only split arrangement clips.
        // A time-range selection wins: split every covered track at the range edges.
        if (Timeline.SplitTimeSelection()) { _session?.Refresh(); _vm.StatusText = Loc.T("main.menu.split_at_selection"); return; }
        if (Timeline.SplitSelectedAtPlayhead()) { _session?.Refresh(); _vm.StatusText = Timeline.EditCursor.SplitDone; }
        else _vm.StatusText = Timeline.EditCursor.NothingToSplit;
    }

    private void OnMenuConsolidate(object? sender, EventArgs e)
    {
        if (_vm is null) return;
        // A time-range selection wins; otherwise the span of the selected clips.
        if (Timeline.ConsolidateSelection()) { _session?.Refresh(); _vm.StatusText = Loc.T("main.menu.consolidated"); }
        else _vm.StatusText = Loc.T("main.menu.select_a_range_or_clips");
    }

    // The piano roll currently on screen, or null. Edit-menu clipboard commands target it
    // (the Cmd+C/X/V keys are handled by the grid itself; these back the menu items).
    private PianoRollView? ActiveRoll()
        => DetailPanel.IsVisible && DetailBody.Content is ClipEditorView ? _editorRoll : null;

    // The roll Copy / Cut / Delete go to first: only when the detail area was clicked last.
    // After a click in the Arrangement its clips go first and the roll's notes only when no
    // clip or range is selected there — a clip just clicked is what Delete means (#646).
    private PianoRollView? EditFirstRoll()
        => _detailWasLastFocused || _detailWindow?.IsActive == true ? ActiveRoll() : null;
    private PianoRollView? EditLastRoll()
        => _detailWasLastFocused || _detailWindow?.IsActive == true ? null : ActiveRoll();

    private void OnMenuCopy(object? sender, EventArgs e)
    {
        if (_vm is null) return;
        if (SessionFocused && _session!.CopySelection()) return;
        if (_trackHeadersFocused && Timeline.CopySelectedTracks()) { _vm.StatusText = Loc.T("main.copied_track_s"); return; }
        if (EditFirstRoll() is { } roll && roll.CopySelection()) { _vm.StatusText = Loc.T("main.menu.copied_notes"); return; }
        if (AutomationCommands.Run(Timeline, "edit.copy") is { } done) { _vm.StatusText = done; return; }
        if (Timeline.CopyTimeSelection()) { _vm.StatusText = Loc.T("main.copied_range"); return; }
        if (Timeline.CopySelectedClip()) { _vm.StatusText = Loc.T("main.menu.copied_clip"); return; }
        if (EditLastRoll() is { } late && late.CopySelection()) _vm.StatusText = Loc.T("main.menu.copied_notes");
    }
    private void OnMenuCut(object? sender, EventArgs e)
    {
        if (_vm is null) return;
        if (SessionFocused && _session!.CutSelection()) return;
        if (_trackHeadersFocused && Timeline.CutSelectedTracks()) { _vm.StatusText = Loc.T("main.cut_track_s"); return; }
        if (EditFirstRoll() is { } roll && roll.CutSelection()) { _vm.StatusText = Loc.T("main.menu.cut_notes"); return; }
        if (AutomationCommands.Run(Timeline, "edit.cut") is { } done) { _vm.StatusText = done; return; }
        if (Timeline.CutTimeSelection()) { _session?.Refresh(); _vm.StatusText = Loc.T("main.cut_range"); return; }
        if (Timeline.CutSelectedClip()) { _session?.Refresh(); _vm.StatusText = Loc.T("main.menu.cut_clip"); return; }
        if (EditLastRoll() is { } late && late.CutSelection()) _vm.StatusText = Loc.T("main.menu.cut_notes");
    }
    private void OnMenuPaste(object? sender, EventArgs e)
    {
        if (_vm is null) return;
        if (SessionFocused && _session!.PasteSelection()) return;
        if (_trackHeadersFocused && Timeline.PasteTracks()) { _vm.StatusText = Loc.T("main.pasted_track_s"); return; }
        if (ActiveRoll() is { } roll && roll.PasteClipboard()) { _vm.StatusText = Loc.T("main.menu.pasted_notes"); return; }
        if (AutomationCommands.Run(Timeline, "edit.paste") is { } done) { _vm.StatusText = done; return; }
        if (Timeline.PasteClipboard()) { _session?.Refresh(); _vm.StatusText = Loc.T("main.menu.pasted_clip"); }
    }
    // ⌘⇧C: the Arrangement's selected clips go to session slots, the Session view's selected
    // slot / scene goes onto the timeline at the playhead — whichever view is on screen.
    private void OnMenuCopyToOtherView(object? sender, EventArgs e)
    {
        if (_vm is null) return;
        if (_session?.IsVisible == true)
        {
            if (!_session.CopySelectionToArrangement()) _vm.StatusText = Loc.T("main.menu.select_a_clip_or_a");
        }
        else if (ArrangementShown && Timeline.CopySelectionToSession() < 0)
            _vm.StatusText = Loc.T("main.menu.select_clips_to_copy_to");
    }
    private void OnMenuDeleteSel(object? sender, EventArgs e)
    {
        if (_vm is null) return;
        if (SessionFocused && _session!.DeleteSelection()) return;
        if (_trackHeadersFocused && Timeline.DeleteSelectedTracks()) { _vm.StatusText = Loc.T("main.deleted_track_s"); return; }
        if (EditFirstRoll() is { } roll && roll.DeleteSelection()) { _vm.StatusText = Loc.T("main.menu.deleted_notes"); return; }
        if (AutomationCommands.Run(Timeline, "edit.delete") is { } done) { _vm.StatusText = done; return; }
        if (Timeline.DeleteSelectedClips()) { _session?.Refresh(); _vm.StatusText = Loc.T("main.deleted_clip_s"); return; }
        if (EditLastRoll() is { } late && late.DeleteSelection()) _vm.StatusText = Loc.T("main.menu.deleted_notes");
    }
    private void OnMenuToggleBrowser(object? sender, EventArgs e)
    {
        if (_detailMaximized) { SetDetailMaximized(false); Browser.IsVisible = true; return; }
        Browser.IsVisible = !Browser.IsVisible;
    }
    private void OnMenuToggleClip(object? sender, EventArgs e)
    {
        if (DetailPanel.IsVisible || DetailFloating) { DetailPanel.IsVisible = !DetailPanel.IsVisible; return; }
        // A closed panel kept following the selection (#308): reopen it through its checked tab
        // so it comes back at that tab's height on the current selection.
        if (DetailClipBtn.IsChecked == true && DetailClipBtn.IsEnabled) ActivateClip();
        else if (DetailPatternBtn.IsChecked == true && DetailPatternBtn.IsEnabled) ActivatePattern();
        // Devices: the track the chain already shows (Modular can point it at a track without
        // moving the arrangement selection), else the arrangement's selected track.
        else if ((_deviceChain?.TrackId ?? 0) is int shown and > 0) ShowDevices(shown);
        else if (Timeline.SelectedTrackId > 0) ShowDevices(Timeline.SelectedTrackId);
        DetailPanel.IsVisible = true;
    }
    private void OnMenuToggleOverview(object? sender, EventArgs e)
    {
        Timeline.ShowOverview = !Timeline.ShowOverview;
        if (_vm is not null) _vm.StatusText = Timeline.ShowOverview ? Loc.T("main.menu.overview_strip_shown") : Loc.T("main.menu.overview_strip_hidden");
    }
    private void OnMenuToggleSections(object? sender, EventArgs e)
    {
        Timeline.ShowSections = !Timeline.ShowSections;
        if (_vm is null) return;
        _vm.Settings.Current.ArrangementShowSections = Timeline.ShowSections;
        _vm.Settings.Save();
        _vm.StatusText = Timeline.ShowSections ? Loc.T("main.menu.sections_lane_shown") : Loc.T("main.menu.sections_lane_hidden");
    }
    // Follow: mirrors the transport bar's Follow button — one state, two surfaces.
    private void OnMenuToggleFollow(object? sender, EventArgs e)
        => SetFollowPlayhead(Timeline.FollowSuspended || !Timeline.FollowPlayhead);

    // Cycles how much of the arrangement prints clip names: every clip → the head of each run
    // (the default, so a repeated pattern reads as one block) → none.
    private void OnMenuCycleClipNames(object? sender, EventArgs e)
    {
        Timeline.ClipLabels = Timeline.ClipLabels switch
        {
            ClipLabelMode.Every => ClipLabelMode.RunStart,
            ClipLabelMode.RunStart => ClipLabelMode.None,
            _ => ClipLabelMode.Every,
        };
        if (_vm is not null)
        {
            _vm.Settings.Current.ArrangementClipLabels = (int)Timeline.ClipLabels;
            _vm.Settings.Save();
        }
        if (_vm is not null)
            _vm.StatusText = Timeline.ClipLabels switch
            {
                ClipLabelMode.Every => Loc.T("main.menu.clip_names_every_clip"),
                ClipLabelMode.RunStart => Loc.T("main.menu.clip_names_first_of_a"),
                _ => Loc.T("main.menu.clip_names_none"),
            };
    }
    private void OnMenuPlayStop(object? sender, EventArgs e) => _vm?.Transport.PlayStopCommand.Execute(null);
    private void OnMenuRecord(object? sender, EventArgs e) { if (_vm is not null) _vm.Transport.RecordOn = !_vm.Transport.RecordOn; }
    private void OnMenuLoop(object? sender, EventArgs e)
    {
        if (_vm is null) return;
        // A selection (time range, else selected clips) sets the loop to exactly that
        // range and enables it; pressing again once it already loops it turns looping off.
        var t = _vm.Transport;
        if (Timeline.SelectionLoopRange() is { } r
            && !(t.LoopOn && Engine.Transport.LoopStart == r.Start && Engine.Transport.LoopEnd == r.End))
        {
            Timeline.SetLoopRegion(r.Start, r.End);
            _vm.StatusText = Loc.T("main.menu.loop_set_to_selection");
            return;
        }
        t.LoopOn = !t.LoopOn;
    }
    private void OnMenuMetronome(object? sender, EventArgs e) { if (_vm is not null) _vm.Transport.MetronomeOn = !_vm.Transport.MetronomeOn; }
}
