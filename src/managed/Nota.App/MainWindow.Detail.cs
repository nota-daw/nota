// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Controls.Shapes;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Microsoft.Extensions.DependencyInjection;
using Avalonia.Threading;
using Nota.Application;
using Nota.Application.Editing;
using Nota.Presentation;
using Nota.Application.Localization;
using Nota.Engine;

namespace Nota.App;

public partial class MainWindow
{
    // Base track colour for a track id (mirrors the arrangement palette, 1e).
    private SolidColorBrush TrackBrush(int trackId)
        => ArrangementView.TrackBrush(ArrangementView.EffectiveColorIndex(Engine.Tracks, trackId));

    // Detail-header track chip (1d/1e): colour dot · name · live routing/PDC summary.
    // trackId <= 0 shows a plain mode label (e.g. the full-width Mixer).
    // The summary reads the track's real state (record input, input monitor, MIDI source,
    // reported latency) and a light poll re-renders it when any of that changes elsewhere.
    private int _chipTrackId;
    private string _chipKey = "";
    private Avalonia.Threading.DispatcherTimer? _chipTimer;

    private void SetDetailChip(int trackId, string? modeLabel = null)
    {
        UpdateFreezeButton(trackId);   // M7: header Freeze button follows the shown track
        _chipTrackId = trackId;
        _chipKey = "";
        if (trackId <= 0)
        {
            DetailChipHost.Content = new TextBlock
            {
                Text = modeLabel ?? "", Classes = { "SectionLabel" }, VerticalAlignment = VerticalAlignment.Center,
            };
            return;
        }
        if (_chipTimer is null)
        {
            _chipTimer = new Avalonia.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            _chipTimer.Tick += (_, _) => { if (_chipTrackId > 0 && DetailPanel.IsVisible) RenderDetailChip(); };
            _chipTimer.Start();
        }
        RenderDetailChip();
    }

    private void RenderDetailChip()
    {
        int trackId = _chipTrackId;
        string name = ChipTrackName(trackId);
        string summary = ChipSummary(trackId);
        string key = string.Concat(name, "\n", summary, "\n", (TrackOrMaster(trackId)?.ColorIndex ?? -1).ToString(NotaNum.Culture));
        if (key == _chipKey) return;
        _chipKey = key;

        var dot = new Rectangle { Width = 8, Height = 8, RadiusX = 2, RadiusY = 2, Fill = TrackBrush(trackId), VerticalAlignment = VerticalAlignment.Center };
        var nameText = new TextBlock { Text = name, FontSize = 11, FontWeight = FontWeight.SemiBold, Foreground = NotaPalette.TextPrimary, VerticalAlignment = VerticalAlignment.Center };
        var sumText = new TextBlock { Text = summary, Classes = { "Caption" }, VerticalAlignment = VerticalAlignment.Center };
        DetailChipHost.Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center, Children = { dot, nameText, sumText } };
    }

    private bool ChipTrackInfo(int trackId, out Nota.Engine.TrackSnapshot info)
    {
        if (Engine.Tracks.FindById(trackId) is { } track && track.TryGetSnapshot(out info)) return true;
        info = default;
        return false;
    }

    private string ChipTrackName(int trackId)
    {
        if (trackId == Engine.Tracks.Master.Id) return Engine.Tracks.Master.Name is { Length: > 0 } m ? m : Loc.T("common.master");
        string stored = Engine.Tracks.FindById(trackId)?.Name ?? "";
        if (stored.Length > 0) return stored;
        ChipTrackInfo(trackId, out var ti);
        return ti.Kind == Nota.Engine.TrackKind.Return ? Loc.F("common.return_n", Engine.Tracks.GetReturnIndex(trackId) + 1)
             : ti.Kind == Nota.Engine.TrackKind.Group ? Loc.F("main.detail.group", trackId)
             : (ti.Kind == Nota.Engine.TrackKind.Instrument ? Loc.T("main.detail.inst") : Loc.T("main.detail.audio")) + trackId;
    }

    // "· instrument · MIDI from Inst 1 · PDC 2.7 ms" / "· audio · In Ext · Monitor In · PDC 0.0 ms".
    private string ChipSummary(int trackId)
    {
        var parts = new List<string>();
        if (trackId == Engine.Tracks.Master.Id) parts.Add("master");
        else if (ChipTrackInfo(trackId, out var ti))
        {
            if (ti.Kind == Nota.Engine.TrackKind.Return) parts.Add("return");
            else if (ti.Kind == Nota.Engine.TrackKind.Group) parts.Add("group");
            else if (ti.Kind == Nota.Engine.TrackKind.Instrument)
            {
                parts.Add("instrument");
                var sources = Engine.Tracks.FindById(trackId)?.GetMidiSources() ?? [];
                if (sources.Length > 0) parts.Add(Loc.T("main.detail.midi_from") + string.Join(", ", sources.Select(src =>
                    ChipTrackInfo(src, out _) ? ChipTrackName(src) : Loc.T("common.removed_track"))));
            }
            else
            {
                parts.Add("audio");
                var engine = Engine;
                var input = RecordInputPick.Of(engine.Tracks, trackId);
                string source = input.Source switch
                {
                    0 => RecordInputPick.ShortLabel(engine.Audio, input.Input),
                    -1 => Loc.T("common.master"),
                    _ => ChipTrackName(input.Source),
                };
                parts.Add(Loc.T("main.detail.in") + source);
                // A Master source stays silent while monitored (it would feed back).
                if (input.Source != -1 && engine.Tracks.FindById(trackId)?.Monitor == true)
                    parts.Add(Loc.T("main.detail.monitor_in"));
            }
        }
        double sr = Engine.Audio.SampleRate;
        int lat = TrackOrMaster(trackId)?.Devices.LatencySamples ?? 0;
        double ms = sr > 0 ? lat / sr * 1000.0 : 0;
        parts.Add(string.Format(NotaNum.Culture, Loc.T("main.detail.pdc_ms"), ms));
        return "· " + string.Join(" · ", parts);
    }

    // --- bottom detail panel (M4.1-D) --------------------------------------

    // Open the detail panel at the given height (its row is user-resizable via the
    // GridSplitter above it, so this just sets the initial/default height per mode).
    // honorPersist: the Clip tab restores the user's dragged height; the Devices tab always
    // snaps back to its natural card-fitting height, so switching to Devices resets it and
    // switching back to Clip restores the persisted size. The Devices tab also can't be
    // resized at all (no splitter): its cards have a fixed layout, so extra height is wasted
    // and less clips them.
    // MIDI needs both headers, the roll's lane controls and a usable note viewport,
    // including the multi-clip strip and horizontal scrollbar at the smallest size.
    private double DetailMinimumHeight => DetailBody.Content is ClipEditorView ? 300 : 120;

    private void ShowDetail(double height, bool honorPersist, bool resizable = true)
    {
        // A selection only follows the panel; it opens a closed one only with the
        // "Open Detail panel on select" preference (#308). Hosts and tabs are already updated,
        // so the panel shows the current selection when it is opened later.
        if (_followOnly > 0 && !DetailPanel.IsVisible && !OpenDetailOnSelect) return;
        _detailDefault = Math.Max(height, DetailMinimumHeight);
        // Filling the window, a clip tab keeps it; Devices goes back to the split.
        if (_detailMaximized && resizable)
        {
            DetailPanel.IsVisible = true;
            return;
        }
        SetDetailMaximized(false);
        DetailMaximizeBtn.IsVisible = resizable;
        var row = _detailRow;
        row.MinHeight = DetailMinimumHeight;
        double h = Math.Max(row.MinHeight, honorPersist && _detailHeight > 120 ? _detailHeight : height);
        row.Height = new GridLength(h);
        DetailSplitter.IsVisible = resizable;
        DetailPanel.IsVisible = true;
        _detailWanted = h;
        FitBottomPanels();   // under a docked Mixer in a short window it may not fit as asked
    }

    // Inside a FollowOnly scope a selection updates the panel's content but doesn't open it
    // (see ShowDetail). Explicit "show me" paths — a double-click, the View menu, the tabs,
    // a browser drop — run outside it and open the panel.
    private int _followOnly;

    private bool OpenDetailOnSelect => _vm?.Settings.Current.OpenDetailOnSelect == true;

    private void FollowOnly(Action follow)
    {
        _followOnly++;
        try { follow(); }
        finally { _followOnly--; }
    }

    private void OnTrackSelected(int trackId) => FollowOnly(() => FollowTrack(trackId));

    private void FollowTrack(int trackId)
    {
        TrackArming.FollowSelection(Engine.Tracks, Engine.Recorder, trackId);   // arm-on-select (#332)
        if (_editorRoll is not null && _clipEditor is { } editor && TopLevel.GetTopLevel(editor) is not null
            && Timeline.SelectedMidiClips().Count > 1) return;

        // Switching to a different track abandons the previously edited clip. Reset the clip
        // editor to empty so a stale editor from the old track doesn't linger — most visible
        // in the popped-out Devices/Clip window, whose top pane isn't touched by ShowDevices.
        bool session = _session?.IsVisible == true;
        if (_editorTrackId != trackId && _audioEditorTrackId != trackId && !(session && _sessionSlotTrack == trackId))
            ResetClipEditor();

        // Selecting a clip in the arrangement also selects its track — including the select
        // that an edge-drag does before it trims. That must not pull a user who is working in
        // the Clip tab over to Devices, so refresh the chain underneath and re-point the Clip
        // tab at the newly selected clip. With no clip to show, Devices takes the panel as before.
        // In Session the clip is the slot the editor already holds (OnSessionSlotSelected).
        // The docked panel keeps the tab that is open when the track changes: Devices stays
        // Devices (the chain follows the track); the Clip / Pattern tab stays too — on the new
        // track's selected clip, its clips in Track mode, or empty until a clip is picked.
        bool clipTabOpen = ClipTabOpen;
        bool keepClipTab = clipTabOpen && (session ? SessionEditorTrack == trackId : SelectedClip(out _, out _, out _));
        bool wasPattern = keepClipTab && DetailBody.Content is Pattern.PatternView;

        ShowDevices(trackId, takeOverPanel: !clipTabOpen);
        if (_modular?.IsVisible == true) _modular.Show(trackId);   // keep the graph on the selected track
        SyncClipTab();
        // The new selection may hold no MIDI clip to step, so a pattern user falls back to
        // the clip editor rather than to Devices.
        if (wasPattern && DetailPatternBtn.IsEnabled) OnDetailPattern(this, new RoutedEventArgs());
        else if (keepClipTab) OnDetailClip(this, new RoutedEventArgs());
        else if (clipTabOpen && !session && EditorOnScreenFor(trackId)) { }   // its own clip stays open
        else if (clipTabOpen && session) ShowEmptyClipTab(Loc.T("main.detail.empty_slot"));   // the slot may still bring a clip (FollowSessionSlot)
        else if (clipTabOpen && ClipTrackMode && MidiClipsOf(trackId) is { Count: > 0 } clips)
        {
            BuildClipEditor(clips[0].TrackId, clips[0].ClipIndex);
            ShowClipPanel();
        }
        else if (clipTabOpen) ShowEmptyClipTab(Loc.T("main.detail.no_clip_selected"));
    }

    // The docked Clip / Pattern tab already shows an arrangement clip of this track.
    private bool EditorOnScreenFor(int trackId) => DetailBody.Content switch
    {
        ClipEditorView => _editorTrackId == trackId,
        AudioClipEditorView => _audioEditorTrackId == trackId,
        Pattern.PatternView => _patternTrackId == trackId,
        _ => false,
    };

    // The docked panel shows the Clip or Pattern tab (a clip editor, or the tab left empty).
    private bool ClipTabOpen => !DetailFloating && DetailPanel.IsVisible
                                && (DetailClipBtn.IsChecked == true || DetailPatternBtn.IsChecked == true);

    // Clear all clip-editor state and blank the clip pane (placeholder while floating, so the
    // popped-out window shows "select a clip" instead of the previous track's editor).
    private void ResetClipEditor()
    {
        _editorRoll = null;
        _clipEditor = null;
        _audioEditor = null;
        _lastClipEditor = null;
        _editorTrackId = -1;
        _editorClipIndex = -1;
        _audioEditorTrackId = -1;
        _audioEditorClipIndex = -1;
        _patternView = null;
        _patternTrackId = -1;
        _patternClipIndex = -1;
        _patternScene = -1;
        _sessionSlotTrack = -1;
        _sessionSlotScene = -1;
        if (DetailFloating) SetHost(_detailWindow!.ClipHost, ClipPlaceholder());
    }

    // The Clip tab targets the *currently selected* arrangement clip (MIDI or audio),
    // so it never opens a stale clip from a previously edited track.
    private bool SelectedClip(out int trackId, out int clipIndex, out bool isMidi)
    {
        trackId = Timeline.SelectedTrackId;
        clipIndex = Timeline.SelectedClipIndex;
        isMidi = false;
        if (trackId > 0 && clipIndex >= 0 && Engine.Tracks.TryGetClipSnapshot(trackId, clipIndex, out var ci))
        { isMidi = ci.Kind == Nota.Engine.ClipKind.Midi; return true; }
        return false;
    }

    // The Session slot selected in the grid, when it holds a clip.
    private bool SelectedSessionClip(out int trackId, out int scene)
    {
        (trackId, scene) = _session?.SelectedSlot ?? (-1, -1);
        return trackId > 0 && scene >= 0 && Engine.Tracks.FindById(trackId) is { } tr
               && Engine.Session.GetSlotState(tr, scene) != Nota.Engine.SlotState.Empty;
    }

    // The track of the Session slot whose editor the Clip / Pattern tab last showed, or -1.
    private int SessionEditorTrack =>
        _lastClipEditor is null ? -1
        : ReferenceEquals(_lastClipEditor, _audioEditor) ? (SessionAudioEditorOpen ? _audioEditorTrackId : -1)
        : ReferenceEquals(_lastClipEditor, _clipEditor) && _editorTrackId < 0 ? _sessionSlotTrack
        : ReferenceEquals(_lastClipEditor, _patternView) && _patternScene >= 0 ? _patternTrackId
        : -1;

    // A Session MIDI roll keeps _editorTrackId at -1; an arrangement one sets it.
    private bool SessionMidiEditorOpen(int trackId, int scene)
        => _clipEditor is not null && _editorTrackId < 0 && _sessionSlotTrack == trackId && _sessionSlotScene == scene;

    private bool SessionAudioEditorOn(int trackId, int scene)
        => SessionAudioEditorOpen && _audioEditorTrackId == trackId && _audioEditorClipIndex == Nota.Engine.Session.AudioClipIndex(scene);

    // Selecting a Session slot selects its track everywhere (devices below, the arrangement
    // header); a slot holding a clip opens it in the Clip tab, and the tab follows the
    // selection from clip to clip (#334). A Pattern grid stays a Pattern grid on a MIDI track.
    // The docked panel keeps the tab that is open: on Devices, picking a clip (or another
    // track) leaves Devices up — the clip's editor waits behind the Clip tab; on the Clip tab,
    // a slot without a clip keeps the tab, empty, instead of dropping to Devices.
    private void OnSessionSlotSelected(int trackId, int scene) => FollowOnly(() => FollowSessionSlot(trackId, scene));

    private void FollowSessionSlot(int trackId, int scene)
    {
        bool docked = !DetailFloating && DetailPanel.IsVisible;
        bool onDevices = docked && DetailDevicesBtn.IsChecked == true;
        bool onClip = ClipTabOpen;
        if (scene >= 0 && Engine.Tracks.FindById(trackId) is { } tr && Engine.Session.GetSlotState(tr, scene) != Nota.Engine.SlotState.Empty)
        {
            bool pattern = docked && DetailBody.Content is Pattern.PatternView;
            if (onDevices)
            {
                if (!SessionAudioEditorOn(trackId, scene) && !SessionMidiEditorOpen(trackId, scene))
                    OpenSessionClipEditor(trackId, scene, show: false);
                SyncClipTab();
            }
            else ShowSessionSlot(trackId, scene);
            if (Timeline.SelectedTrackId != trackId) Timeline.Select(trackId, -1);
            if (pattern && DetailPatternBtn.IsEnabled) OnDetailPattern(this, new RoutedEventArgs());
        }
        else
        {
            if (Timeline.SelectedTrackId != trackId) Timeline.Select(trackId, -1);
            if (onClip)
            {
                // Nothing of the previous slot stays behind the empty tab: the Clip tab can't
                // bring its editor back, and Pattern doesn't target it any more.
                ResetClipEditor();
                SyncClipTab();
                ShowEmptyClipTab(Loc.T("main.detail.empty_slot"));
            }
        }
    }

    // The Clip tab stays up with nothing to edit (an empty slot, a track with no clip picked).
    private void ShowEmptyClipTab(string message)
    {
        SetHost(DetailBody, new Border
        {
            Child = new TextBlock
            {
                Text = message,
                FontSize = NotaType.Body,
                Foreground = NotaPalette.TextTertiary,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            },
        });
        DetailClipBtn.IsEnabled = true;
        DetailClipBtn.IsChecked = true;
        DetailDevicesBtn.IsChecked = false;
        DetailPatternBtn.IsChecked = false;
        ShowDetail(250, honorPersist: true);
    }

    private void ShowSessionSlot(int trackId, int scene)
    {
        if (SessionAudioEditorOn(trackId, scene)) ShowAudioClipPanel();
        else if (SessionMidiEditorOpen(trackId, scene)) ShowClipPanel();
        else OpenSessionClipEditor(trackId, scene);
    }

    // Enable the Clip tab for the current context: in the arrangement, whenever a
    // clip is selected; in Session, when a filled slot is selected or a slot editor is open.
    // The Pattern tab rides along on the same target, narrowed to MIDI clips.
    internal void SyncClipTab()
    {
        DetailClipBtn.IsEnabled = _session?.IsVisible == true
            ? _clipEditor is not null || SessionAudioEditorOpen || SelectedSessionClip(out _, out _)
            : SelectedClip(out _, out _, out _);
        DetailPatternBtn.IsEnabled = PatternTarget(out _, out _, out _);
        // Pattern steps any MIDI clip (specs/123), so the tab shows on every track that holds
        // MIDI clips and is hidden on audio, return and group tracks. A step grid left on screen
        // by a selection that moved to one of those hands the panel back to Devices.
        int contextTrack = _session?.IsVisible == true && _sessionSlotTrack > 0 ? _sessionSlotTrack
                         : _deviceChain is { TrackId: > 0 } dc ? dc.TrackId
                         : Timeline.SelectedTrackId;
        bool midi = IsMidiTrack(contextTrack);
        DetailPatternBtn.IsVisible = midi;
        if (!midi && !DetailFloating && DetailPanel.IsVisible && DetailBody.Content is Pattern.PatternView)
            ShowDevices(contextTrack);
    }

    // --- Detail · Pattern (the step grid, specs/123) -------------------------

    // The Pattern tab edits the same notes as the Clip tab, so it targets the same MIDI clip
    // (or Session slot). On a Drum Rack its rows are the pads; elsewhere the track's own rows.
    private bool PatternTarget(out int trackId, out int clipIndex, out int scene)
    {
        trackId = -1; clipIndex = -1; scene = -1;
        if (_session?.IsVisible == true)
        {
            if (_sessionSlotTrack <= 0 || _sessionSlotScene < 0 || !IsMidiTrack(_sessionSlotTrack)) return false;
            trackId = _sessionSlotTrack; scene = _sessionSlotScene;
            return true;
        }
        if (!SelectedClip(out int tid, out int ci, out bool isMidi) || !isMidi) return false;
        trackId = tid; clipIndex = ci;
        return true;
    }

    // The audio clip editor is open on a Session slot's take.
    private bool SessionAudioEditorOpen => _audioEditor is not null && Nota.Engine.Session.AudioClipScene(_audioEditorClipIndex) >= 0;

    // A Session slot's loop-local playback position in beats, or -1 (hidden) unless that
    // slot is the one playing on its track — the slot loops on its own clock, not the song's.
    private double SessionSlotPlayhead(int trackId, int scene) =>
        Engine.Tracks.FindById(trackId) is { } tr
        && Engine.Session.GetSlotState(tr, scene) == Nota.Engine.SlotState.Playing
            ? Engine.Session.GetSlotPosition(tr) : -1;

    private bool IsDrumRackTrack(int trackId) => trackId > 0
        && Engine.Tracks.FindById(trackId)?.Devices.InstrumentKind == (int)InstrumentKind.DrumRack;

    // Instrument tracks can hold MIDI clips even before an instrument is assigned.
    private bool IsMidiTrack(int trackId) => trackId > 0 && Engine.Tracks.FindById(trackId) is { } track
        && track.TryGetSnapshot(out var info) && info.Kind == TrackKind.Instrument;

    // Row names, pitches and resolutions the Pattern tab keeps per track; saved in the bundle.
    private readonly Nota.Presentation.Pattern.PatternRowStore _patternRows = new();

    // Build the step grid over one clip (scene >= 0: a Session slot). Both note sources are
    // wrapped here rather than inside the view, so the view stays a plain editor of "some
    // notes over some beats" and the staleness guard lives with the other editors.
    private void BuildPatternView(int trackId, int clipIndex, int scene)
    {
        var engine = Engine;
        if (engine.Tracks.FindById(trackId) is not { } track) return;
        Func<MidiNote[]> get;
        Action<MidiNote[]> set;
        Action<MidiNote[]>? setLive = null;
        Func<double> length;
        string title;
        if (scene >= 0)
        {
            var session = engine.Session;
            title = session.GetClipName(track, scene) is { Length: > 0 } sn ? sn : Loc.F("main.detail.track_scene", trackId, scene + 1);
            get = () => track.IsAvailable ? session.GetNotes(track, scene) : [];
            set = notes =>
            {
                if (!track.IsAvailable || !IsMidiSlot(session, track, scene)) { InvalidatePatternView(); return; }
                session.SetNotes(track, scene, notes.ToArray());
                _session?.Refresh();
            };
            length = () =>
            {
                double beats = track.IsAvailable ? session.GetSlotLength(track, scene) : 0;
                return beats > 0 ? beats : 4;
            };
        }
        else
        {
            var clip = track.Clips;
            title = clip.GetName(clipIndex) is { Length: > 0 } cn ? cn : Loc.F("main.detail.track_clip", trackId);
            get = () => track.IsAvailable ? clip.GetNotes(clipIndex) : [];
            void Write(MidiNote[] notes, bool live)
            {
                if (!track.IsAvailable || !clip.TryGetSnapshot(clipIndex, out var current) || current.Kind != ClipKind.Midi)
                {
                    InvalidatePatternView();
                    return;
                }
                clip.SetNotes(clipIndex, notes.ToArray(), live);
            }
            set = notes => Write(notes, live: false);
            setLive = notes => Write(notes, live: true);
            length = () => track.IsAvailable && clip.TryGetSnapshot(clipIndex, out var ci) && ci.LengthBeats > 0 ? ci.LengthBeats : 4;
        }

        var view = new Pattern.PatternView(engine.Midi, track, title, get, set, length, setLive, _patternRows, _vm?.Settings,
                                           ArrangementView.EffectiveColorIndex(Engine.Tracks, trackId));
        view.Status += msg => { if (_vm is not null) _vm.StatusText = msg; };
        // A step written here is a note written to the clip: show it on the timeline and in
        // the piano roll straight away, the same way a roll edit shows up in the grid.
        view.Changed += () => { Timeline.Refresh(rebuildHeaders: false); ReloadEditorNotes(); };
        _patternView = view;
        _patternTrackId = trackId;
        _patternClipIndex = clipIndex;
        _patternScene = scene;
    }

    private void ShowPatternPanel()
    {
        _lastClipEditor = _patternView;
        SetHost(ClipDetailHost, _patternView);
        SetDetailChip(_patternTrackId);
        if (DetailFloating) return;   // floating: top pane only
        DetailPatternBtn.IsEnabled = true;
        DetailPatternBtn.IsChecked = true;
        DetailDevicesBtn.IsChecked = false;
        DetailClipBtn.IsChecked = false;
        ShowDetail(260, honorPersist: true);
    }

    private void OnDetailPattern(object? sender, RoutedEventArgs e)
    {
        if (!PatternTarget(out int tid, out int ci, out int scene))
        {
            DetailPatternBtn.IsChecked = false;
            if (_vm is not null) _vm.StatusText = Loc.T("main.detail.select_a_midi_clip_to_step");
            return;
        }
        if (_patternView is null || _patternTrackId != tid || _patternClipIndex != ci || _patternScene != scene)
            BuildPatternView(tid, ci, scene);
        else
            _patternView.Reload();   // follow anything the piano roll / arrangement changed
        ShowPatternPanel();
    }

    // Drop a pattern grid whose clip no longer exists, mirroring InvalidateClipEditor.
    private void InvalidatePatternView()
    {
        bool onScreen = DetailBody.Content is Pattern.PatternView;
        _patternView = null;
        _patternTrackId = -1;
        _patternClipIndex = -1;
        _patternScene = -1;
        DetailPatternBtn.IsEnabled = false;
        DetailPatternBtn.IsChecked = false;
        if (onScreen) DetailPanel.IsVisible = false;
    }

    // takeOverPanel: false shows the chain without claiming the docked panel, for callers that
    // only follow the selection (see OnTrackSelected). Explicit "show me the devices" callers
    // — a browser drop, Convert, the Devices tab — leave it true.
    private void ShowDevices(int trackId, bool takeOverPanel = true)
    {
        _trackInspector?.Show(trackId);
        if (_vm is null || _deviceChain is null) return;
        // No track (the selected one was just deleted): empty the chain instead of leaving the
        // dead track's instrument/effect cards on screen — they'd still edit a removed track.
        // Don't pop the panel open for it; just clear whatever is already showing.
        if (trackId <= 0)
        {
            _deviceChain.Show(-1);
            SetDetailChip(-1, Loc.T("main.devices"));
            ApplyFrozenChainDim(-1);
            return;
        }
        _deviceChain.Show(trackId);
        SetDetailChip(trackId);
        ApplyFrozenChainDim(trackId);      // M7: dim the chain while frozen
        // Docked, both tabs share one host, so hosting the chain *is* the switch to Devices —
        // skip it when we're only following the selection. Floating has its own pane, so the
        // chain always goes there and no tab is at stake.
        if (DetailFloating || takeOverPanel) SetHost(DeviceHost, _deviceChain);
        if (DetailFloating || !takeOverPanel) return;   // floating: bottom pane only, don't touch the docked row/tabs
        DetailDevicesBtn.IsChecked = true;
        DetailPatternBtn.IsChecked = false;
        DetailClipBtn.IsChecked = false;
        // Devices: exactly the cards' height — the 1px seam, the 32px toolbar, the chain inset
        // above and below a card, and the XL panel over the chain when one is open (specs/085).
        // Nothing floats under the chain.
        ShowDetail(DevicesPanelHeight, honorPersist: false, resizable: XlResizable);
    }

    // With a device in XL the Devices panel gets its splitter: the XL panel takes what it gives
    // (specs/085, #540). Without one the cards have a fixed height and the panel no splitter.
    private bool XlResizable => _deviceChain?.XlOpen == true;

    // The splitter was dragged on the Devices tab with XL open: the XL panel keeps the new height.
    private void OnDevicesSplitterDragged()
    {
        if (_deviceChain is not { XlOpen: true } chain || DetailFloating || DetailDevicesBtn.IsChecked != true
            || !ReferenceEquals(DeviceHost.Content, chain)) return;
        chain.XlPanelHeight = _detailRow.ActualHeight - 1 - 32 - DeviceChainView.XlChainPart;
        if (_vm is null) return;
        _vm.Settings.Current.XlPanelHeight = chain.XlPanelHeight;
        _vm.Settings.Save();
    }

    private double DevicesPanelHeight => 1 + 32 + (_deviceChain?.PreferredHeight ?? 2 * DeviceChainView.ChainInset + DeviceCardKit.CardH);

    // The chain's height changed (XL opened or closed, a track with or without an XL device
    // shown): refit the docked Devices panel while it is the one showing. It is not opened for it.
    private void FitDevicesPanel()
    {
        if (DetailFloating || !DetailPanel.IsVisible || !ReferenceEquals(DeviceHost.Content, _deviceChain) || DetailDevicesBtn.IsChecked != true) return;
        ShowDetail(DevicesPanelHeight, honorPersist: false, resizable: XlResizable);
    }

    // Double-click explicitly opens a clip for editing, including an already selected set.
    // Track mode opens the clip's whole track.
    private void OpenClipEditor(int trackId, int clipIndex)
    {
        if (!FocusTrackClip(trackId, clipIndex))
        {
            var sel = Timeline.SelectedMidiClips();
            if (!ClipTrackMode && sel.Count >= 2 && sel.Contains((trackId, clipIndex))) BuildClipEditor(sel, trackId, clipIndex);
            else BuildClipEditor(trackId, clipIndex);
        }
        ShowClipPanel();
    }

    /// <summary>"Edit selected clips": every selected MIDI clip in one editor, the first in time
    /// active. False with fewer than two selected. Asking for the selection leaves track mode.</summary>
    internal bool EditSelectedClips()
    {
        var sel = Timeline.SelectedMidiClips();
        if (sel.Count < 2) return false;
        SetClipTrackMode(false, reopen: false);
        BuildClipEditor(sel, sel[0].TrackId, sel[0].ClipIndex);
        ShowClipPanel();
        return true;
    }

    // --- track mode (specs/059-clip-editor-track-mode, #49) ------------------------------------

    private bool ClipTrackMode => _vm?.Settings.Current.ClipEditorTrackMode == true;

    /// <summary>The Clip | Track switch: saves the mode and reopens an arrangement clip editor in
    /// it on the clip it has active (clip mode shows that clip alone).</summary>
    internal void SetClipTrackMode(bool on, bool reopen = true)
    {
        if (_vm is null || ClipTrackMode == on) return;
        _vm.Settings.Current.ClipEditorTrackMode = on;
        _vm.Settings.Save();
        _vm.StatusText = on ? Loc.T("main.detail.clip_editor_every_clip_on") : Loc.T("main.detail.clip_editor_one_clip");
        if (!reopen || _editorRoll is not { } roll || _clipEditor is null || _editorTrackId <= 0) return;
        bool shown = ClipEditorShown(_clipEditor);
        var a = roll.ActiveClip;
        BuildClipEditor(a.TrackId, a.ClipIndex);
        if (shown) ShowClipPanel();
    }

    // The track's MIDI clips in index order.
    private List<(int TrackId, int ClipIndex)> MidiClipsOf(int trackId)
    {
        var list = new List<(int, int)>();
        if (Engine.Tracks.FindById(trackId) is not { } track || !track.TryGetSnapshot(out var info)) return list;
        for (int c = 0; c < info.ClipCount; c++)
            if (track.Clips.TryGetSnapshot(c, out var clip) && clip.Kind == ClipKind.Midi) list.Add((trackId, c));
        return list;
    }

    /// <summary>A track-mode editor already open on this clip's track makes the clip active and
    /// brings it into view instead of being rebuilt. False when there is no such editor.</summary>
    private bool FocusTrackClip(int trackId, int clipIndex)
    {
        if (!ClipTrackMode || _editorRoll is not { Clips.TrackMode: true } roll || _clipEditor is null
            || roll.ActiveClip.TrackId != trackId) return false;
        SyncTrackClips(roll);   // an arrangement edit may have added or re-indexed clips
        int slot = roll.Clips.IndexOf(trackId, clipIndex);
        if (slot < 0) return false;
        roll.SetActiveClip(slot);
        roll.RevealClip(slot);
        return true;
    }

    /// <summary>Reopens a track-mode editor's clips from the engine when they no longer match the
    /// track's MIDI clips: one appeared (drawn, pasted, recorded) or an edit re-indexed them (a
    /// split puts the right half after the left, so the later clips shift). The roll keeps its
    /// zoom, scroll and note selection; the active clip is the one still at its start beat.
    /// Whether the roll was reloaded.</summary>
    private bool SyncTrackClips(PianoRollView roll)
    {
        var old = roll.Clips;
        if (!old.TrackMode) return false;
        var a = roll.ActiveClip;
        var now = MidiClipsOf(a.TrackId);
        if (now.Count == 0 || (now.Count == old.Count && now.All(x => old.IndexOf(x.TrackId, x.ClipIndex) >= 0))) return false;
        var items = new List<OpenClip>();
        foreach (var (t, c) in now)
            if (TryGetMidiClip(t, c, out var info))
                items.Add(new OpenClip(t, c, info.StartBeat, info.LengthBeats > 0 ? info.LengthBeats : 4));
        if (items.Count == 0) return false;
        var sameStart = items.Where(i => Math.Abs(i.StartBeat - a.StartBeat) < 1e-6).ToList();
        var active = sameStart.FirstOrDefault(i => i.ClipIndex == a.ClipIndex) ?? sameStart.FirstOrDefault() ?? items[0];
        var set = new ClipSet(items, a.TrackId, active.ClipIndex, Timeline.BeatsPerBar, trackMode: true);
        // Reference locks stay on the clips that are still where they were.
        foreach (var o in old.Clips)
        {
            if (!o.IsReference) continue;
            int slot = set.IndexOf(o.TrackId, o.ClipIndex);
            if (slot >= 0 && Math.Abs(set.Clips[slot].StartBeat - o.StartBeat) < 1e-6) set.SetReference(slot, true);
        }
        roll.SetClips(set, ClipNotesOf(set), TrackBrush);
        return true;
    }

    // An arrangement edit that re-indexes the track's clips (a split) while no clip is selected.
    private void SyncTrackModeClips()
    {
        if (_editorRoll is { Clips.TrackMode: true } roll && _clipEditor is not null && _editorTrackId > 0)
            SyncTrackClips(roll);
    }

    /// <summary>A Clip editor with several arrangement clips open.</summary>
    private bool MultiClipEditorOpen => _editorRoll is { Clips.IsMulti: true } && _clipEditor is not null && _editorTrackId > 0;

    // The Clip editor follows a single Arrangement target while multi-selection provides
    // references. EditSelectedClips explicitly opens an editable set.
    private void FollowClipSelection() => FollowOnly(FollowClips);

    private void FollowClips()
    {
        if (_session?.IsVisible == true || _vm is null) return;
        // The Clip tab left empty by a track change: the first clip picked opens in it.
        // Several clips selected at once go on to the multi-clip editor below.
        if (ClipTabOpen && DetailBody.Content is not (ClipEditorView or AudioClipEditorView or Pattern.PatternView))
        {
            if (!SelectedClip(out _, out _, out _)) return;
            OnDetailClip(this, new RoutedEventArgs());
        }
        bool shown = DetailFloating
            ? _clipEditor is not null && ReferenceEquals(_lastClipEditor, _clipEditor)
            : DetailPanel.IsVisible && DetailBody.Content is ClipEditorView;
        if (!shown) return;
        if (_editorRoll is not null && Timeline.SelectedMidiClips().Count > 1) return;
        // Track mode follows the clicked clip: its track, with it active.
        if (ClipTrackMode)
        {
            if (!SelectedClip(out int t, out int c, out bool isMidi) || !isMidi)
            {
                SyncTrackModeClips();   // e.g. a split cleared the selection: the editor still follows the track
                return;
            }
            if (FocusTrackClip(t, c)) return;
            BuildClipEditor(t, c);
            ShowClipPanel();
            return;
        }
        var midi = Timeline.SelectedMidiClips();
        if (midi.Count == 1 && MultiClipEditorOpen)
        {
            BuildClipEditor(midi[0].TrackId, midi[0].ClipIndex);
            ShowClipPanel();
        }
    }

    // --- audio clip editor (M-audio-editor) --------------------------------
    private void OpenAudioClipEditor(int trackId, int clipIndex)
    {
        BuildAudioClipEditor(trackId, clipIndex);
        ShowAudioClipPanel();
    }

    private void BuildAudioClipEditor(int trackId, int clipIndex)
    {
        if (_vm is not { } vm || vm.Engine.Tracks.FindById(trackId) is not { } track) return;
        // A Session slot's take edits through the same clip API (SessionClip index); its
        // edits repaint the Session grid instead of the timeline.
        bool slot = Nota.Engine.Session.AudioClipScene(clipIndex) >= 0;
        _audioEditor = new AudioClipEditorView(vm.Engine, track, clipIndex,
            TrackBrush(trackId), slot ? () => _session?.Refresh() : () => Timeline.Refresh());
        _audioEditor.WarpBuildRequested = () => _ = PollWarpBuildAsync();
        // The ruler and the playhead line move the transport (#278); a slot plays on its own clock.
        if (!slot)
            _audioEditor.Seek = beat =>
            {
                vm.Engine.Transport.Seek(Math.Max(0, beat));
                Timeline.SetPlayhead(Math.Max(0, beat));
            };
        _audioEditorTrackId = trackId;
        _audioEditorClipIndex = clipIndex;
    }

    private void ShowAudioClipPanel()
    {
        _lastClipEditor = _audioEditor;
        SetHost(ClipDetailHost, _audioEditor);
        SetDetailChip(_audioEditorTrackId);
        if (DetailFloating) return;   // floating: top pane only
        DetailClipBtn.IsEnabled = true;
        DetailClipBtn.IsChecked = true;
        DetailDevicesBtn.IsChecked = false;
        DetailPatternBtn.IsChecked = false;
        ShowDetail(250, honorPersist: true);
    }

    // Piano-roll audition (#46/#47) plays into the clip's own track, armed or not. Not while
    // a take is recording: a track's live notes are recorded, and a tap on a key mid-take
    // must not land in the clip.
    private void AuditionNoteOn(int trackId, int pitch, float velocity)
    {
        var engine = Engine;
        if (!engine.Recorder.IsRecording && engine.Tracks.FindById(trackId) is { } track)
            engine.Midi.NoteOn(track, pitch, velocity);
    }

    // Build the piano-roll editor for a specific arrangement clip (no panel switch).
    private void BuildClipEditor(int trackId, int clipIndex)
        => BuildClipEditor(new[] { (trackId, clipIndex) }, trackId, clipIndex);

    // Build the piano-roll editor for a set of arrangement MIDI clips, (activeTrack, activeClip)
    // active (no panel switch). One clip is the classic single-clip editor. In track mode the set
    // is every MIDI clip of the active clip's track.
    private void BuildClipEditor(IReadOnlyList<(int TrackId, int ClipIndex)> clips, int activeTrack, int activeClip)
    {
        if (_vm is not { } vm) return;
        var engine = vm.Engine;
        long projectGeneration = engine.ProjectGeneration;
        bool CurrentProject() => !engine.IsDisposed && engine.ProjectGeneration == projectGeneration;
        bool trackMode = ClipTrackMode;
        if (trackMode && MidiClipsOf(activeTrack) is { Count: > 0 } all) clips = all;
        var open = new List<OpenClip>();
        foreach (var (t, c) in clips)
            if (TryGetMidiClip(t, c, out var info))
                open.Add(new OpenClip(t, c, info.StartBeat, info.LengthBeats > 0 ? info.LengthBeats : 4));
        if (open.Count == 0) return;
        // The editor being replaced lets its pending placement go into its own clips first (it
        // may never have had focus to lose, e.g. after a menu paste).
        _editorRoll?.SettlePlacement();
        _editorRoll?.StopAudition();   // its note ends on its own track (#649)
        var set = new ClipSet(open, activeTrack, activeClip, Timeline.BeatsPerBar, trackMode);
        int heardOn = -1;   // the track the roll's sounding note went to
        var previewOriginals = new List<(int Track, int Clip, ulong Source, MidiNote[] Original, MidiNote[] Preview)>();
        void RestorePreview()
        {
            if (previewOriginals.Count == 0) return;
            if (!CurrentProject()) { previewOriginals.Clear(); return; }
            foreach (var (track, clip, source, original, preview) in previewOriginals)
            {
                if (!TryGetMidiClip(track, clip, out _) || MidiClipSourceId(track, clip) != source) continue;
                var current = ReadArrangementNotes(track, clip);
                WriteArrangementNotes(track, clip, RestorePreviewNotes(original, preview, current), live: true);
            }
            previewOriginals.Clear();
            Timeline.Refresh(rebuildHeaders: false);
        }
        PianoRollView roll = null!;
        roll = new PianoRollView
        {
            LaneSettings = _vm.Settings,
            FollowTimeline = Timeline,
            BeatsPerBar = Timeline.BeatsPerBar,   // bar lines and bar steps match the arrangement
            ProjectMeterGrid = Timeline.ProjectMeterGrid,
            // Each clip whose notes changed, as one undo step. The roll can outlive a clip: the
            // track/clip may have been removed, shifted by a lower-index delete, undone, or
            // replaced by a project load while this editor stayed on screen. Pushing a stale
            // (trackId, clipIndex) throws InvalidArg — verify each is still a live MIDI clip
            // first, drop the dead ones, and drop the editor when none is left.
            CommitBoundaryTrim = (clip, start, length) =>
            {
                if (!CurrentProject() || !ReferenceEquals(roll, _editorRoll) ||
                    !TryGetMidiClip(clip.TrackId, clip.ClipIndex, out var current) ||
                    Math.Abs(current.StartBeat - clip.StartBeat) > 1e-8 ||
                    Math.Abs(current.LengthBeats - clip.LengthBeats) > 1e-8) return;
                roll.CancelPreview();
                engine.Tracks.FindById(clip.TrackId)?.Clips.Trim(clip.ClipIndex, start, length);
                Timeline.Refresh();
                ReloadEditorNotes();
            },
            HasOpenLinkedCopies = () => roll.Clips.Count > 1 && OpenLinkedSources(roll).Count > 0,
            RestoreLinkedPreview = RestorePreview,
            ForgetLinkedPreview = previewOriginals.Clear,
            PreviewLinkedClips = (changed, baseline) =>
            {
                RestorePreview();
                if (!CurrentProject()) return;
                var live = LiveClips(roll, changed);
                if (live is null) return;
                foreach (var clip in CombineLinkedNoteEdits(roll, live, baseline, OpenLinkedSources(roll)))
                {
                    var original = ReadArrangementNotes(clip.TrackId, clip.ClipIndex);
                    var source = MidiClipSourceId(clip.TrackId, clip.ClipIndex);
                    WriteArrangementNotes(clip.TrackId, clip.ClipIndex, clip.Notes, live: true);
                    previewOriginals.Add((clip.TrackId, clip.ClipIndex, source, original,
                        ReadArrangementNotes(clip.TrackId, clip.ClipIndex)));
                }
                Timeline.Refresh(rebuildHeaders: false);
            },
            CommitClips = (changed, drawBaseline) =>
            {
                if (!CurrentProject()) return;
                var live = LiveClips(roll, changed);
                if (live is null) return;
                var linked = drawBaseline is null || roll.Clips.Count < 2 ? null : OpenLinkedSources(roll);
                bool reloadLinked = linked is { Count: > 0 };
                if (reloadLinked)
                    live = CombineLinkedNoteEdits(roll, live, drawBaseline!, linked!);
                bool reload = false;
                engine.History.BeginGroup();
                try
                {
                    foreach (var cn in live)
                    {
                        var notes = cn.Notes.ToArray();
                        if (TryGetMidiClip(cn.TrackId, cn.ClipIndex, out var info) &&
                            (roll.AutoExpand || drawBaseline is not null))
                        {
                            var current = ReadArrangementNotes(cn.TrackId, cn.ClipIndex);
                            if (drawBaseline is not null && linked?.Contains(MidiClipSourceId(cn.TrackId, cn.ClipIndex)) != true)
                            {
                                var baseline = drawBaseline.First(c => c.TrackId == cn.TrackId && c.ClipIndex == cn.ClipIndex);
                                int slot = roll.Clips.IndexOf(cn.TrackId, cn.ClipIndex);
                                double offset = roll.Clips.Clips[slot].StartBeat - info.StartBeat;
                                var merged = MergePendingNoteEdit(baseline.Notes, notes, current, offset);
                                reload |= !merged.SequenceEqual(notes);
                                notes = merged;
                            }
                            // Count timing pairs so value edits keep a trim, while a new
                            // note at the same timing as a retained one can still expand.
                            var prior = current.CountBy(note => (note.StartBeat, note.LengthBeats)).ToDictionary();
                            double start = 0, end = info.LengthBeats;
                            foreach (var note in notes)
                            {
                                var timing = (note.StartBeat, note.LengthBeats);
                                if (prior.TryGetValue(timing, out int count) && count > 0)
                                {
                                    prior[timing] = count - 1;
                                    continue;
                                }
                                start = Math.Min(start, note.StartBeat);
                                end = Math.Max(end, note.StartBeat + note.LengthBeats);
                            }
                            start = Math.Max(-info.StartBeat, start);
                            if (roll.AutoExpand && (start < -1e-9 || end > info.LengthBeats + 1e-9))
                            {
                                engine.Tracks.FindById(cn.TrackId)?.Clips.Trim(cn.ClipIndex, info.StartBeat + start, end - start);
                                for (int i = 0; i < notes.Length; i++) notes[i] = notes[i] with { StartBeat = notes[i].StartBeat - start };
                                reload = true;
                            }
                        }
                        WriteArrangementNotes(cn.TrackId, cn.ClipIndex, notes);
                    }
                }
                finally { engine.History.EndGroup(); }
                Timeline.Refresh();
                if ((reloadLinked || reload && drawBaseline is not null) && ReferenceEquals(roll, _editorRoll))
                    ReloadEditorNotes(keepSelection: true, keepPlacement: true);
                else if (reload) Dispatcher.UIThread.Post(() =>
                {
                    if (ReferenceEquals(roll, _editorRoll)) ReloadEditorNotes();
                });
            },
            // Live drag stream: push every frame with no undo checkpoint so playback follows the
            // note instantly (the roll seeds one undo step at the gesture start).
            CommitClipsLive = changed =>
            {
                if (!CurrentProject()) return;
                var live = LiveClips(roll, changed);
                if (live is null) return;
                foreach (var cn in live) WriteArrangementNotes(cn.TrackId, cn.ClipIndex, cn.Notes, live: true);
                Timeline.Refresh(rebuildHeaders: false);
            },
            // Light up the key being played (computer keyboard S–K / MIDI), regardless of routing.
            PollHeldNotes = engine.Midi.ReadLiveHeldNotes,
            ExpressionOf = id => engine.Midi.GetNoteExpression(id),
            CreateExpression = pts => CurrentProject() ? engine.Midi.CreateNoteExpression(pts) : 0,
            ArticulationMapOf = t => Nota.Application.Articulations.ArticulationMapAssignment.Read(engine.Tracks.FindById(t)),   // specs/085
            // The controller lane edits the active clip (specs/063); a clip gone since is left alone.
            ControllersInClip = () => engine.Tracks.FindById(roll.ActiveClip.TrackId)?.Clips.GetMidiControllers(roll.ActiveClip.ClipIndex) ?? [],
            GetController = ctl => engine.Tracks.FindById(roll.ActiveClip.TrackId) is { } track
                ? track.Clips.GetMidiController(roll.ActiveClip.ClipIndex, ctl) : [],
            SetController = (ctl, pts) =>
            {
                var c = roll.ActiveClip;
                if (!CurrentProject()) return;
                if (!TryGetMidiClip(c.TrackId, c.ClipIndex, out _) || engine.Tracks.FindById(c.TrackId) is not { } track)
                { PruneDeadClips(roll); return; }
                track.Clips.SetMidiController(c.ClipIndex, ctl, pts);
                Timeline.Refresh(rebuildHeaders: false);
            },
            ControllerAutomated = ctl => ControllerLaneHasPoints(roll.ActiveClip.TrackId, ctl),
            // A note sounds on its own clip's track; the keys column on the active clip's.
            // The note-off goes where its note-on went: the roll stops its note as it leaves the
            // screen, after another clip (another track) is already the editor's (#649).
            AuditionOn = (pitch, vel) =>
            {
                if (CurrentProject()) AuditionNoteOn(heardOn = roll.AuditionTrackId > 0 ? roll.AuditionTrackId : _editorTrackId, pitch, vel);
            },
            AuditionOff = pitch =>
            {
                int id = heardOn > 0 ? heardOn : roll.AuditionTrackId > 0 ? roll.AuditionTrackId : _editorTrackId;
                if (CurrentProject() && engine.Tracks.FindById(id) is { } track) engine.Midi.NoteOff(track, pitch);
            },
            ClipNameOf = (t, c) => Timeline.ClipDisplayName(t, c)
                ?? (engine.Tracks.FindById(t)?.Clips.GetName(c) is { Length: > 0 } name ? name
                    : ChipTrackInfo(t, out var info) ? TrackNames.Of(engine.Tracks, info) : Loc.F("main.detail.track_clip", t)),
            Bpm = () => engine.Transport.Bpm,   // the ruler's time display (#275)
            // The ruler moves the transport (#50): editor beat → arrangement beat.
            Seek = local =>
            {
                double beat = Math.Max(0, roll.Origin + local);
                engine.Transport.Seek(beat);
                Timeline.SetPlayhead(beat);
            },
        };
        roll.SetTrackColor(TrackBrush(set.ActiveClip.TrackId));
        if (!set.IsMulti) roll.SetClipIdentity(set.ActiveClip.TrackId, set.ActiveClip.ClipIndex);
        roll.SetClips(set, ClipNotesOf(set), TrackBrush);
        WireFold(roll, () => roll.ActiveClip.TrackId);

        _editorTrackId = set.ActiveClip.TrackId;
        _editorClipIndex = set.ActiveClip.ClipIndex;
        _editorRoll = roll;
        _clipEditor = new ClipEditorView(roll, Loc.F("main.detail.track_clip", _editorTrackId), set.ActiveClip.StartBeat, engine.Tracks,
                                         _editorTrackId, _editorClipIndex, set.ActiveClip.LengthBeats,
                                         on => SetClipTrackMode(on), ArrangementGeometry(roll, CurrentProject));
        _clipEditor.ConfigureReferences(Timeline);
        // The active clip drives the detail chip, the playhead's live check and the envelopes.
        roll.ActiveClipChanged += () =>
        {
            if (!ReferenceEquals(_editorRoll, roll)) return;
            _editorTrackId = roll.ActiveClip.TrackId;
            _editorClipIndex = roll.ActiveClip.ClipIndex;
            SetDetailChip(_editorTrackId);
        };
    }

    // Fold (specs/045) follows the track: its pads on a Drum Rack, and the switch is saved on
    // the track, so every clip of a folded drum track opens folded.
    private void WireFold(PianoRollView roll, Func<int> track)
    {
        // The rows are laid out for one track at a time: the one whose Fold the editor shows.
        // It follows the active clip only when the switch lands, so a press that makes another
        // track's clip active doesn't re-read pads under the note it grabbed.
        var engine = Engine;
        long projectGeneration = engine.ProjectGeneration;
        bool CurrentProject() => !engine.IsDisposed && engine.ProjectGeneration == projectGeneration;
        int shown = track();
        roll.FoldPads = () => CurrentProject() && engine.Tracks.FindById(shown) is { } padsTrack
            && padsTrack.Devices.InstrumentKind == (int)InstrumentKind.DrumRack
                ? DrumPads.ByNote(DrumPads.Scan(padsTrack.Rack)) : null;
        roll.FoldToggled += on => { if (CurrentProject() && engine.Tracks.FindById(shown) is { } foldedTrack) foldedTrack.IsPianoFolded = on; };
        if (engine.Tracks.FindById(shown)?.IsPianoFolded == true)
        {
            roll.SetFold(true);
            roll.EnsureNotesVisible();
        }
        // A multi-clip editor's active clip can move to another track: take that track's
        // Fold, and its pads. Raised from inside a press on another track's note, before its
        // drag starts: switch once the press is handled, so the roll sees the drag and waits
        // for the release instead of moving the rows under the grabbed note.
        roll.ActiveClipChanged += () =>
        {
            if (track() == shown) return;
            Dispatcher.UIThread.Post(() =>
            {
                int t = track();
                if (CurrentProject() && t != shown) roll.SwitchFoldTrack(() => shown = t, engine.Tracks.FindById(t)?.IsPianoFolded == true);
            }, DispatcherPriority.Input);
        };
    }

    private bool TryGetMidiClip(int trackId, int clipIndex, out ClipSnapshot snapshot)
        => Engine.Tracks.TryGetClipSnapshot(trackId, clipIndex, out snapshot) && snapshot.Kind == ClipKind.Midi;

    private static bool IsMidiSlot(Session session, Nota.Engine.Track track, int scene)
        => session.GetSlotState(track, scene) != SlotState.Empty && !session.TryGetAudioSlot(track, scene, out _);

    private MidiNote[] ReadArrangementNotes(int trackId, int clipIndex)
        => Engine.Tracks.FindById(trackId) is { } track ? track.Clips.GetNotes(clipIndex) : [];

    private void WriteArrangementNotes(int trackId, int clipIndex, IReadOnlyList<MidiNote> notes, bool live = false)
        => Engine.Tracks.FindById(trackId)?.Clips.SetNotes(clipIndex, notes.ToArray(), live);

    private ulong MidiClipSourceId(int trackId, int clipIndex)
        => Engine.Tracks.FindById(trackId)?.Clips.GetSourceId(clipIndex) ?? 0;

    // Every open clip's notes, as the engine holds them.
    private List<ClipNotes> ClipNotesOf(ClipSet set)
        => set.Clips.Select(c => new ClipNotes(c.TrackId, c.ClipIndex, ReadArrangementNotes(c.TrackId, c.ClipIndex))).ToList();

    private HashSet<ulong> OpenLinkedSources(PianoRollView roll)
        => roll.Clips.Clips.Select(c => MidiClipSourceId(c.TrackId, c.ClipIndex))
            .Where(id => id != 0).CountBy(id => id).Where(pair => pair.Value > 1)
            .Select(pair => pair.Key).ToHashSet();

    private List<ClipNotes> CombineLinkedNoteEdits(PianoRollView roll, List<ClipNotes> changed,
        IReadOnlyList<ClipNotes> baseline, HashSet<ulong> linked)
    {
        var combined = new List<ClipNotes>(changed.Count);
        foreach (var group in changed.GroupBy(c =>
        {
            ulong id = MidiClipSourceId(c.TrackId, c.ClipIndex);
            return linked.Contains(id) ? (id, 0, 0) : (0UL, c.TrackId, c.ClipIndex);
        }))
        {
            var first = group.First();
            if (group.Key.Item1 == 0)
            {
                combined.Add(first);
                continue;
            }

            var edits = group.Select(c =>
            {
                var prior = baseline.First(b => b.TrackId == c.TrackId && b.ClipIndex == c.ClipIndex);
                int slot = roll.Clips.IndexOf(c.TrackId, c.ClipIndex);
                TryGetMidiClip(c.TrackId, c.ClipIndex, out var info);
                double offset = roll.Clips.Clips[slot].StartBeat - info.StartBeat;
                return (prior.Notes, c.Notes, offset);
            });
            var notes = MergeLinkedNoteEdits(ReadArrangementNotes(first.TrackId, first.ClipIndex), edits);
            combined.Add(new ClipNotes(first.TrackId, first.ClipIndex, notes));
        }
        return combined;
    }

    internal static MidiNote[] MergeLinkedNoteEdits(IReadOnlyList<MidiNote> current,
        IEnumerable<(IReadOnlyList<MidiNote> Before, IReadOnlyList<MidiNote> After, double Offset)> edits)
    {
        var removals = new Dictionary<MidiNote, int>();
        var additions = new Dictionary<MidiNote, int>();
        foreach (var (before, after, offset) in edits)
        {
            var delta = after.CountBy(n => n).ToDictionary();
            foreach (var note in before) delta[note] = delta.GetValueOrDefault(note) - 1;
            foreach (var (sourceNote, count) in delta)
            {
                if (count == 0) continue;
                var note = sourceNote;
                note = note with { StartBeat = note.StartBeat + (offset) };
                var counts = count < 0 ? removals : additions;
                // Editing the same source occurrence on two copies counts once.
                counts[note] = Math.Max(counts.GetValueOrDefault(note), Math.Abs(count));
            }
        }
        var result = new List<MidiNote>(current.Count);
        foreach (var note in current)
        {
            int count = removals.GetValueOrDefault(note);
            if (count > 0) removals[note] = count - 1;
            else result.Add(note);
        }
        foreach (var (note, count) in additions)
            for (int i = 0; i < count; i++) result.Add(note);
        return result.ToArray();
    }

    // Undo only the preview's delta. A recording tick may have appended notes since it played.
    internal static MidiNote[] RestorePreviewNotes(MidiNote[] original, MidiNote[] preview, MidiNote[] current)
        => current.SequenceEqual(preview) ? original : MergePendingNoteEdit(preview, original, current, 0);

    private static MidiNote[] MergePendingNoteEdit(IReadOnlyList<MidiNote> baseline,
        IReadOnlyList<MidiNote> edited, IReadOnlyList<MidiNote> current, double offset)
    {
        // Keep occurrences separate: recording can add another note identical to an old one.
        var remaining = baseline.CountBy(note => note).ToDictionary();
        var added = new List<MidiNote>();
        foreach (var note in edited)
        {
            if (remaining.TryGetValue(note, out int count) && count > 0)
                remaining[note] = count - 1;
            else
                added.Add(Rebase(note));
        }

        var removed = new Dictionary<MidiNote, int>();
        foreach (var (note, count) in remaining)
        {
            if (count == 0) continue;
            var rebased = Rebase(note);
            removed[rebased] = removed.GetValueOrDefault(rebased) + count;
        }
        var merged = new List<MidiNote>(current.Count + added.Count);
        foreach (var note in current)
        {
            if (removed.TryGetValue(note, out int count) && count > 0)
                removed[note] = count - 1;
            else
                merged.Add(note);
        }
        merged.AddRange(added);
        return merged.ToArray();

        MidiNote Rebase(MidiNote note)
        {
            note = note with { StartBeat = note.StartBeat + (offset) };
            return note;
        }
    }

    // The entries whose clip is still a live MIDI clip; dead clips leave the editor (reloaded
    // without them), and null — after dropping the editor — when none of its clips is left.
    private List<ClipNotes>? LiveClips(PianoRollView roll, IReadOnlyList<ClipNotes> changed)
    {
        var live = new List<ClipNotes>(changed.Count);
        bool lost = false;
        foreach (var cn in changed)
        {
            if (TryGetMidiClip(cn.TrackId, cn.ClipIndex, out _)) live.Add(cn);
            else lost = true;
        }
        if (lost && !PruneDeadClips(roll)) return null;
        return live;
    }

    // Removes clips that no longer exist from the open set. False (and the editor dropped)
    // when none is left.
    // A track automation lane with points drives the controller instead of the clip (specs/020).
    private bool ControllerLaneHasPoints(int trackId, int ctl)
    {
        if (Engine.Tracks.FindById(trackId) is not { } track) return false;
        var lanes = track.Automation;
        int n = lanes.Count;
        for (int i = 0; i < n; i++)
            if (lanes.TryGetInfo(i, out var lane) && lane.Target == Nota.Engine.AutomationTarget.MidiController
                && lane.PointCount > 0 && lane.ParameterIndex == ctl)
                return true;
        return false;
    }

    private bool PruneDeadClips(PianoRollView roll)
    {
        var set = roll.Clips;
        bool removed = false;
        foreach (var c in set.Clips.ToList())
            if (!TryGetMidiClip(c.TrackId, c.ClipIndex, out _))
            { set.Remove(c.TrackId, c.ClipIndex); removed = true; }
        if (set.IsEmpty)
        {
            if (ReferenceEquals(roll, _editorRoll)) InvalidateClipEditor();
            return false;
        }
        if (removed && ReferenceEquals(roll, _editorRoll))
            Dispatcher.UIThread.Post(() => { if (ReferenceEquals(roll, _editorRoll)) roll.SetClips(set, ClipNotesOf(set), TrackBrush); });
        return true;
    }

    // Drop a clip editor whose target no longer exists (removed/undone/reloaded) and
    // hide the Clip tab if it's the one on screen, so no further gesture pushes stale ids.
    private void InvalidateClipEditor()
    {
        bool shown = _clipEditor is not null && ClipEditorShown(_clipEditor);
        if (shown && DetailFloating) SetHost(_detailWindow!.ClipHost, ClipPlaceholder());
        _editorRoll = null;
        _clipEditor = null;
        _editorTrackId = -1;
        _editorClipIndex = -1;
        DetailClipBtn.IsEnabled = false;
        DetailClipBtn.IsChecked = false;
        if (DetailBody.Content is ClipEditorView) DetailPanel.IsVisible = false;
    }

    // Show whatever _clipEditor currently holds in the Clip tab (or the floating top pane).
    private void ShowClipPanel()
    {
        _lastClipEditor = _clipEditor;
        SetHost(ClipDetailHost, _clipEditor);
        SetDetailChip(EditedTrack());   // a Session roll keeps _editorTrackId at -1
        if (DetailFloating) return;   // floating: top pane only
        DetailClipBtn.IsEnabled = true;
        DetailClipBtn.IsChecked = true;
        DetailDevicesBtn.IsChecked = false;
        DetailPatternBtn.IsChecked = false;
        ShowDetail(250, honorPersist: true);
    }

    // The time signature's numerator changed (typed, a project load, a launched scene): every
    // view that counts bars re-counts (#405). The roll takes its bar length as a property; the
    // audio editor, the step grid and the readouts read Meter as they draw, so a reload repaints
    // them.
    private void ApplyMeter(int numerator)
    {
        int was = Meter.BeatsPerBar;
        Meter.Set(numerator);
        int bpb = Meter.BeatsPerBar;
        if (bpb != was) _session?.Refresh();   // its slot lengths and inspector fields count bars
        if (Timeline.BeatsPerBar != bpb) Timeline.BeatsPerBar = bpb;
        _patternView?.Reload();
        _audioEditor?.Reload();
        if (_editorRoll is not { } roll) return;
        roll.BeatsPerBar = bpb;
        _clipEditor?.RecountBars(roll.ActiveClip.StartBeat);   // its Start / Length read-outs
    }

    // The Clip section's Start, Length and Loop on the editor's active arrangement clip
    // (specs/125, US10). Each change is one undo step and goes the way the arrangement's own
    // gestures go: Start lands like a drag (the editors follow the move), Length trims the
    // clip's end or, on a looping clip, sets how long it repeats, never past the next clip.
    private ClipGeometry ArrangementGeometry(PianoRollView roll, Func<bool> currentProject)
    {
        (int Track, int Clip) Active() => (roll.ActiveClip.TrackId, roll.ActiveClip.ClipIndex);
        bool Info(out ClipSnapshot info) { var (t, c) = Active(); return TryGetMidiClip(t, c, out info); }
        double Length() => Info(out var i) && i.LengthBeats > 0 ? i.LengthBeats : roll.ActiveLengthBeats;
        // Room to the next clip on the track: a longer clip would run into it.
        double Room(double start)
        {
            var (t, _) = Active();
            double next = double.PositiveInfinity;
            if (Engine.Tracks.FindById(t) is not { } track) return 0;
            for (int c = 0; track.Clips.TryGetSnapshot(c, out var other); c++)
                if (other.StartBeat > start + 1e-9) next = Math.Min(next, other.StartBeat);
            return next - start;
        }
        bool Changed(bool ok)
        {
            if (!ok) return false;
            var (t, c) = Active();
            Timeline.Refresh();
            Timeline.RaiseClipGeometryChanged(t, c);
            return true;
        }
        return new ClipGeometry
        {
            Start = () => Info(out var i) ? i.StartBeat : roll.ActiveClip.StartBeat,
            MoveTo = beat =>
            {
                if (!currentProject()) return false;
                var (t, c) = Active();
                roll.CancelPreview();
                return Timeline.MoveClipTo(t, c, beat);
            },
            Length = Length,
            Resize = length =>
            {
                if (!currentProject()) return false;
                var (t, c) = Active();
                if (Engine.Tracks.FindById(t) is not { } track || !Info(out var info)
                    || length <= 0 || length > Room(info.StartBeat) + 1e-9) return false;
                roll.CancelPreview();
                if (track.Clips.GetArrangementLoop(c) is { } loop)
                    return Changed(track.Clips.SetArrangementLoop(c, loop.Begin, loop.End, loop.Offset, length, checkpoint: true));
                try { track.Clips.Trim(c, info.StartBeat, length); }
                catch (EngineException) { return false; }
                return Changed(true);
            },
            Loop = () =>
            {
                var (t, c) = Active();
                return Engine.Tracks.FindById(t)?.Clips.GetArrangementLoop(c) is { } loop ? loop.End - loop.Begin : null;
            },
            SetLoop = loopLength =>
            {
                if (!currentProject()) return false;
                var (t, c) = Active();
                roll.CancelPreview();
                if (Engine.Tracks.FindById(t) is not { } track || !Info(out _)) return false;
                if (loopLength is not { } period) return Changed(track.Clips.ClearArrangementLoop(c, checkpoint: true));
                if (period <= 0) return false;
                var current = track.Clips.GetArrangementLoop(c);
                double begin = current?.Begin ?? 0, offset = current?.Offset ?? 0;
                return Changed(track.Clips.SetArrangementLoop(c, begin, begin + period, offset, Length(), checkpoint: true));
            },
        };
    }

    // A Session slot has no Start and always loops; its Length is the slot's loop length.
    private ClipGeometry SessionGeometry(PianoRollView roll, Session session, Nota.Engine.Track track, int scene) => new()
    {
        Length = () =>
        {
            double length = track.IsAvailable ? session.GetSlotLength(track, scene) : 0;
            return length > 0 ? length : roll.LengthBeats;
        },
        Resize = length =>
        {
            if (length <= 0 || !track.IsAvailable || !IsMidiSlot(session, track, scene)) return false;
            try { session.SetSlotLength(track, scene, length); }
            catch (EngineException) { return false; }
            roll.SetNotes(session.GetNotes(track, scene), length);
            _session?.Refresh();
            return true;
        },
    };

    // A clip was trimmed / stretched / moved in the arrangement. Both clip editors snapshot the
    // clip's geometry when they're built, so push the new start+length into whichever one is
    // open on that clip — otherwise the editor keeps drawing the pre-drag length until it's
    // rebuilt (double-click, track switch, undo).
    private void OnClipGeometryChanged(int trackId, int clipIndex)
    {
        if (trackId <= 0 || clipIndex < 0 || !Engine.Tracks.TryGetClipSnapshot(trackId, clipIndex, out var ci)) return;

        // The step grid snapshots the clip length too — a trim adds or drops steps.
        if (_patternView is not null && _patternTrackId == trackId && _patternClipIndex == clipIndex && _patternScene < 0)
            _patternView.Reload();

        if (_editorRoll is { Clips.TrackMode: true } trackRoll && trackRoll.ActiveClip.TrackId == trackId
            && trackRoll.Clips.IndexOf(trackId, clipIndex) < 0 && ci.Kind == Nota.Engine.ClipKind.Midi)
        {
            trackRoll.CancelPreview();   // as below (#648)
            SyncTrackClips(trackRoll);
        }
        else if (_editorRoll is { } roll && _editorTrackId > 0 && roll.Clips.IndexOf(trackId, clipIndex) >= 0)
        {
            double len = ci.LengthBeats > 0 ? ci.LengthBeats : 4;
            var set = roll.Clips;
            var before = set.Clips[set.IndexOf(trackId, clipIndex)];
            set.UpdateGeometry(trackId, clipIndex, ci.StartBeat, len);
            // A reload resets the roll's selection, so only re-seed it when the clips really
            // moved on the editor's axis; a lone clip's pure move leaves its notes untouched.
            bool lengthChanged = Math.Abs(len - before.LengthBeats) > 1e-9;
            bool axisMoved = set.IsMulti && Math.Abs(ci.StartBeat - before.StartBeat) > 1e-9;
            if (lengthChanged || axisMoved)
            {
                // A clip tool's preview is in the engine with no undo step: re-read now, the
                // preview would become the clip's notes, and the rail's working set would be
                // for the old length. It is dropped first, so the clip comes back as it was;
                // the next tool change previews over the new length (#648).
                roll.CancelPreview();
                roll.SetClips(set, ClipNotesOf(set), TrackBrush);
            }
            if (set.ActiveClip.TrackId == trackId && set.ActiveClip.ClipIndex == clipIndex)
                _clipEditor?.SetClipBounds(ci.StartBeat, len);
        }
        else if (_audioEditor is not null && _audioEditorTrackId == trackId && _audioEditorClipIndex == clipIndex)
        {
            _audioEditor.Reload();
        }
    }

    // A block of clips moved in the arrangement (drag, ←/→, ⌥↑/⌥↓, a drop onto new tracks). The
    // editors address clips by index, and a move can re-index them: a landing that carves away a
    // clip in front shifts the ones after it, and a cross-track move appends. The open editors
    // follow their clips (RetargetEditors); the move is kept so an undo / redo of exactly it
    // takes them along (FollowMoveThroughHistory).
    private void OnClipsMoved(ClipBlockMove move)
    {
        _blockMoves.RemoveRange(_blockMovesDone, _blockMoves.Count - _blockMovesDone);   // a new step drops the redo side
        _blockMoves.Add(move);
        if (_blockMoves.Count > 64) _blockMoves.RemoveAt(0);
        _blockMovesDone = _blockMoves.Count;
        RetargetEditors(move.Map);
    }

    // Recent block moves, oldest first; the first _blockMovesDone are done, the rest undone.
    private readonly List<ClipBlockMove> _blockMoves = new();
    private int _blockMovesDone;

    // After an undo / redo: when it took back the latest done block move (redid the earliest
    // undone one) — the touched tracks' clips are exactly as before (after) it — the editors'
    // indices go back (forward) with it. Any other step leaves those tracks otherwise and the
    // editors alone.
    private void FollowMoveThroughHistory()
    {
        if (_blockMovesDone > 0 && _blockMoves[_blockMovesDone - 1] is var undo
            && ArrangementMoves.SameStarts(Timeline.ClipStartsOf(undo.StartsBefore.Keys), undo.StartsBefore))
        {
            _blockMovesDone--;
            RetargetEditors(ArrangementMoves.Invert(undo.Map, undo.StartsAfter));
        }
        else if (_blockMovesDone < _blockMoves.Count && _blockMoves[_blockMovesDone] is var redo
                 && ArrangementMoves.SameStarts(Timeline.ClipStartsOf(redo.StartsAfter.Keys), redo.StartsAfter))
        {
            _blockMovesDone++;
            RetargetEditors(redo.Map);
        }
    }

    // An editor whose clips kept their indices only re-reads their geometry; one whose clips
    // changed index is rebuilt on the new indices (dropping clips that no longer exist), so a
    // later note edit never lands in another clip.
    private void RetargetEditors(IReadOnlyDictionary<(int Track, int Clip), (int Track, int Clip)?> map)
    {
        (int Track, int Clip)? Where(int t, int c) => map.TryGetValue((t, c), out var to) ? to : (t, c);

        if (_editorRoll is { } roll && _clipEditor is not null && _editorTrackId > 0)
        {
            var open = roll.Clips.Clips;
            if (open.All(c => Where(c.TrackId, c.ClipIndex) == (c.TrackId, c.ClipIndex)))
                foreach (var c in open.Where(c => map.ContainsKey((c.TrackId, c.ClipIndex))).ToList())
                    OnClipGeometryChanged(c.TrackId, c.ClipIndex);
            else
            {
                var now = open.Select(c => Where(c.TrackId, c.ClipIndex)).OfType<(int Track, int Clip)>().ToList();
                if (now.Count == 0) InvalidateClipEditor();
                else
                {
                    var active = Where(roll.ActiveClip.TrackId, roll.ActiveClip.ClipIndex) ?? now[0];
                    bool shown = ClipEditorShown(_clipEditor);
                    BuildClipEditor(now, active.Track, active.Clip);
                    if (shown) ShowClipPanel();
                }
            }
        }

        if (_audioEditor is { } audio && _audioEditorTrackId > 0 && Nota.Engine.Session.AudioClipScene(_audioEditorClipIndex) < 0)
        {
            var to = Where(_audioEditorTrackId, _audioEditorClipIndex);
            if (to == (_audioEditorTrackId, _audioEditorClipIndex))
            {
                if (map.ContainsKey((_audioEditorTrackId, _audioEditorClipIndex))) audio.Reload();
            }
            else
            {
                bool shown = ClipEditorShown(audio);
                if (to is { } a)
                {
                    BuildAudioClipEditor(a.Track, a.Clip);
                    if (shown) ShowAudioClipPanel();
                }
                else
                {
                    _audioEditor = null;
                    _audioEditorTrackId = -1;
                    _audioEditorClipIndex = -1;
                    if (shown && DetailFloating) SetHost(_detailWindow!.ClipHost, ClipPlaceholder());
                    else if (shown) DetailPanel.IsVisible = false;
                }
            }
        }

        if (_patternView is not null && _patternTrackId > 0 && _patternScene < 0)
        {
            var to = Where(_patternTrackId, _patternClipIndex);
            if (to is not { } p) InvalidatePatternView();
            else if (p == (_patternTrackId, _patternClipIndex))
            {
                if (map.ContainsKey(p)) _patternView.Reload();   // a carve can shorten it
            }
            else
            {
                bool shown = ClipEditorShown(_patternView);
                BuildPatternView(p.Track, p.Clip, -1);
                if (shown) ShowPatternPanel();
            }
        }
    }

    // Drops every clip editor whose clip is gone (its track removed, an import undone, #530 /
    // #537): the piano roll loses its dead clips (and goes when none is left), the audio
    // editor and the step grid go with theirs, so nothing keeps drawing — or editing — a clip
    // that no longer exists.
    private void DropDeadEditors()
    {
        if (_editorRoll is { } roll && _editorTrackId > 0) PruneDeadClips(roll);
        if (_audioEditor is { } audio && _audioEditorTrackId > 0 && Nota.Engine.Session.AudioClipScene(_audioEditorClipIndex) < 0
            && !(Engine.Tracks.TryGetClipSnapshot(_audioEditorTrackId, _audioEditorClipIndex, out var ai) && ai.Kind != Nota.Engine.ClipKind.Midi))
        {
            bool shown = ClipEditorShown(audio);
            _audioEditor = null;
            _audioEditorTrackId = -1;
            _audioEditorClipIndex = -1;
            if (shown && DetailFloating) SetHost(_detailWindow!.ClipHost, ClipPlaceholder());
            else if (shown) DetailPanel.IsVisible = false;
            SyncClipTab();
        }
        if (_patternView is not null && _patternTrackId > 0 && _patternScene < 0
            && !(Engine.Tracks.TryGetClipSnapshot(_patternTrackId, _patternClipIndex, out var pi) && pi.Kind == Nota.Engine.ClipKind.Midi))
            InvalidatePatternView();
    }

    // Whether this editor is the one on screen (the docked detail panel, or the floating window's top pane).
    private bool ClipEditorShown(Control editor)
        => ReferenceEquals(ClipDetailHost.Content, editor) && (DetailFloating || DetailPanel.IsVisible);

    private void ReloadEditorNotes(bool keepSelection = false, bool recordingRefresh = false, bool keepPlacement = false,
        bool preserveView = false)
    {
        _patternView?.Reload();   // the step grid is a second view of the same notes
        if (_vm is null || _editorRoll is null) return;
        if (_editorTrackId < 0)
        {
            // A Session slot's piano roll follows a take recorded into it the same way (#156).
            if (_sessionSlotTrack <= 0 || _sessionSlotScene < 0
                || Engine.Tracks.FindById(_sessionSlotTrack) is not { } track) return;
            var session = Engine.Session;
            double slotLen = session.GetSlotLength(track, _sessionSlotScene);
            _editorRoll.SetNotes(session.GetNotes(track, _sessionSlotScene),
                slotLen > 0 ? slotLen : _editorRoll.LengthBeats, recordingRefresh);
            return;
        }
        // Every open clip, as the engine now holds it (undo/redo, recording); clips that are
        // gone leave the set, and their lengths/starts are re-read.
        var roll = _editorRoll;
        // The first click and any shaping drag share a commit. Keep the preview
        // until that gesture ends so a recording refresh cannot replace it.
        if (roll.HasPendingDraw) return;
        // Recording reloads reset the tool UI. Remove its temporary engine edits before
        // reading the take back, so the reload cannot adopt an unapplied preview.
        if (recordingRefresh) roll.RestoreLinkedPreview?.Invoke();
        SyncTrackClips(roll);   // a track-mode editor takes clips that appeared or were re-indexed (undo, record)
        if (!PruneDeadClips(roll)) return;
        var set = roll.Clips;
        foreach (var c in set.Clips.ToList())
            if (TryGetMidiClip(c.TrackId, c.ClipIndex, out var info))
                set.UpdateGeometry(c.TrackId, c.ClipIndex, info.StartBeat, info.LengthBeats > 0 ? info.LengthBeats : c.LengthBeats);
        roll.SetClips(set, ClipNotesOf(set), TrackBrush, keepSelection, recordingRefresh, keepPlacement, preserveView);
        // The roll shows the recording take: draw its held notes too (#56).
        bool take = _recordPreview is { Active: true, SessionScene: < 0 } rp
                    && set.IndexOf(rp.TrackId, rp.TakeClipIndex) >= 0;
        roll.SetRecordTake(take ? _recordPreview : null, roll.Origin);
    }

    // Tab (when the detail panel was last used) flips between Devices and Clip.
    private void ToggleDetailTab()
    {
        var e = new RoutedEventArgs();
        // Devices → Pattern → Clip → Devices on a Drum Rack (as before); elsewhere Devices ↔ Clip,
        // so the key doesn't stop on the step grid every melodic track now has (specs/123).
        if (DetailBody.Content is DeviceChainView)
        {
            bool rack = PatternTarget(out int pt, out _, out _) && IsDrumRackTrack(pt);
            if (rack && DetailPatternBtn.IsEnabled) OnDetailPattern(this, e);
            else if (DetailClipBtn.IsEnabled) OnDetailClip(this, e);
        }
        else if (DetailBody.Content is Pattern.PatternView)
        {
            if (DetailClipBtn.IsEnabled) OnDetailClip(this, e);
            else OnDetailDevices(this, e);
        }
        else
        {
            OnDetailDevices(this, e);
        }
    }

    private void OnDetailDevices(object? sender, RoutedEventArgs e)
    {
        int t = Timeline.SelectedTrackId > 0 ? Timeline.SelectedTrackId : LastInstrumentTrack();
        if (t > 0) ShowDevices(t);
        else { DetailDevicesBtn.IsChecked = false; if (_vm is not null) _vm.StatusText = Loc.T("common.select_a_track_first"); }
    }

    private void OnDetailClip(object? sender, RoutedEventArgs e)
    {
        // Session: the selected slot's clip, else the slot editor already open. Arrangement:
        // always target the currently selected clip, rebuilding if the selection moved tracks.
        if (_session?.IsVisible == true)
        {
            if (SelectedSessionClip(out int st, out int ss)) ShowSessionSlot(st, ss);
            else if (_clipEditor is not null) ShowClipPanel();
            else if (SessionAudioEditorOpen) ShowAudioClipPanel();
            else if (_session.SelectedSlot is { TrackId: > 0, Scene: >= 0 }) ShowEmptyClipTab(Loc.T("main.detail.empty_slot"));   // stays on the empty slot
            else RejectClipTab(Loc.T("main.detail.select_a_clip_to_edit"));
            return;
        }
        if (!SelectedClip(out int tid, out int ci, out bool isMidi))
        {
            if (ClipTabOpen) ShowEmptyClipTab(Loc.T("main.detail.no_clip_selected"));   // the tab left empty stays empty
            else RejectClipTab(Loc.T("main.detail.select_a_clip_to_edit"));
            return;
        }
        if (isMidi)
        {
            if (!FocusTrackClip(tid, ci) && (_clipEditor is null || _editorTrackId != tid || _editorClipIndex != ci))
                BuildClipEditor(tid, ci);
            ShowClipPanel();
        }
        else
        {
            if (_audioEditor is null || _audioEditorTrackId != tid || _audioEditorClipIndex != ci)
                BuildAudioClipEditor(tid, ci);
            ShowAudioClipPanel();
        }
    }

    private void RejectClipTab(string message)
    {
        DetailClipBtn.IsChecked = false;
        if (_vm is not null) _vm.StatusText = message;
    }

    private void OnCloseDetail(object? sender, RoutedEventArgs e) => CloseDetail();

    // --- bottom panels: docked Mixer over Detail (specs/054) ----------------------------------
    //
    // BodyGrid is [main *] [mixer splitter, mixer]? [detail splitter, detail]. The Mixer rows
    // are only in the grid while it is docked, so each splitter always has the right neighbour
    // above it: the Mixer's trades with the main view, the Detail one with the Mixer when it's
    // there and the main view otherwise. The row objects persist; the Detail rows are the
    // ones declared in XAML, so everything that sizes them keeps working unchanged.

    private RowDefinition _mainRow = null!, _detailSplitRow = null!, _detailRow = null!;
    private readonly RowDefinition _mixerSplitRow = new(GridLength.Auto);
    private readonly RowDefinition _mixerRow = new(new GridLength(0));
    private bool _mixerDocked;      // the Mixer is shown in MixerPanel
    private double _mixerWanted;    // its height before fitting into the window
    private double _detailWanted;   // the Detail panel's, likewise
    private double _baseWindowMinHeight;
    private double _edgeStartY, _edgeStartH;   // a DetailEdge drag in progress

    private void InitBottomPanels()
    {
        _baseWindowMinHeight = MinHeight;
        var rows = BodyGrid.RowDefinitions;
        _mainRow = rows[0];
        _detailSplitRow = rows[1];
        _detailRow = rows[2];
        LayoutBottomPanels();
        BodyGrid.SizeChanged += (_, e) => { if (e.HeightChanged) FitBottomPanels(); };
        MixerSplitter.DragCompleted += (_, _) => OnMixerHeightDragged();
        DetailSplitter.DragCompleted += (_, _) => { if (!_mixerDocked) _detailWanted = _detailRow.ActualHeight; OnDevicesSplitterDragged(); };
        // However the Detail panel is hidden or shown (close, pop-out, a tab, a menu), the
        // Mixer takes back or gives up the room; and the edge follows the splitter.
        DetailPanel.PropertyChanged += (_, e) =>
        {
            if (e.Property != IsVisibleProperty) return;
            if (!DetailPanel.IsVisible) SetDetailMaximized(false);
            FollowDetailVisibility(DetailPanel.IsVisible);
            SyncDetailEdge();
            Dispatcher.UIThread.Post(FitBottomPanels);
        };
        DetailSplitter.PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty) SyncDetailEdge(); };
        DetailEdge.PointerPressed += OnDetailEdgePressed;
        DetailEdge.PointerMoved += OnDetailEdgeMoved;
        DetailEdge.PointerReleased += OnDetailEdgeReleased;
        OnDoubleClick(DetailSplitter, ResetDetailHeight);
        OnDoubleClick(DetailEdge, ResetDetailHeight);
        OnDoubleClick(MixerSplitter, ResetMixerHeight);
        OnDoubleClick(BrowserSplitter, ResetBrowserWidth);
    }

    // Double-click a panel edge: the panel goes back to its default size (#305). Taken in the
    // tunnel and handled, so the splitter never starts the drag that would record the old size.
    private static void OnDoubleClick(Control edge, Action reset)
        => edge.AddHandler(PointerPressedEvent, (_, e) =>
        {
            if (e.ClickCount != 2 || !e.GetCurrentPoint(edge).Properties.IsLeftButtonPressed) return;
            reset();
            e.Handled = true;
        }, RoutingStrategies.Tunnel);

    // The tab's own height (ShowDetail's), forgetting the one the Clip tab remembered.
    private void ResetDetailHeight()
    {
        if (_detailMaximized || !DetailPanel.IsVisible) return;
        _detailHeight = 0;
        _detailWanted = _detailDefault;
        _detailRow.Height = new GridLength(_detailDefault);
        FitBottomPanels();
    }

    // --- the clip editor filling the window (#304) --------------------------------------------
    //
    // The main view (browser and all) and a docked Mixer fold away and the Detail row takes the
    // whole body; back, everything returns to the split it had (_detailWanted, _mixerWanted).
    // Not saved: a new launch opens on the split.

    private bool _detailMaximized;
    private double _detailDefault = 250;   // the shown tab's default height (ShowDetail)

    private bool CanMaximizeDetail => !DetailFloating && DetailPanel.IsVisible
                                      && DetailBody.Content is ClipEditorView or AudioClipEditorView or Pattern.PatternView;

    private void OnDetailMaximize(object? sender, RoutedEventArgs e) => ToggleDetailMaximized();

    private void ToggleDetailMaximized()
    {
        if (!_detailMaximized && !CanMaximizeDetail)
        {
            if (_vm is not null) _vm.StatusText = DetailFloating ? Loc.T("main.detail.the_clip_editor_is_in") : Loc.T("main.open_a_clip_in_the");
            return;
        }
        SetDetailMaximized(!_detailMaximized);
    }

    private void SetDetailMaximized(bool on)
    {
        if (on == _detailMaximized) return;
        _detailMaximized = on;
        BrowserGrid.IsVisible = !on;
        _mainRow.MinHeight = on ? 0 : 120;
        _mainRow.Height = on ? new GridLength(0) : new GridLength(1, GridUnitType.Star);
        _detailRow.Height = on ? new GridLength(1, GridUnitType.Star) : new GridLength(_detailWanted > 120 ? _detailWanted : _detailDefault);
        DetailSplitter.IsVisible = !on;
        DetailMaximizeGlyph.Kind = on ? GlyphKind.Shrink : GlyphKind.Expand;
        Nota.App.Input.Keys.SetTip(DetailMaximizeBtn, on ? Loc.T("main.detail.back_to_the_split_f") : Loc.T("main.fill_the_window_with_the"), "view.maximizeDetail");
        if (MenuItemFor("view.maximizeDetail") is { } mi) mi.IsChecked = on;
        LayoutBottomPanels();
        SyncMixerToggle();   // a docked Mixer folds away while the editor fills the window
    }

    // Some paths only flip the panel's visibility (View ▸ Toggle detail panel, a closed clip):
    // the row follows, so a hidden panel leaves no empty band (under the Mixer either), and
    // showing it again brings back its height and splitter.
    private bool _detailSplitterWasVisible;
    private void FollowDetailVisibility(bool shown)
    {
        if (!shown)
        {
            if (Height(_detailRow) <= 0) return;
            _detailSplitterWasVisible = DetailSplitter.IsVisible;
            DetailSplitter.IsVisible = false;
            _detailRow.MinHeight = 0;
            _detailRow.Height = new GridLength(0);
            return;
        }
        if (Height(_detailRow) > 0) return;   // ShowDetail sized it already
        _detailRow.MinHeight = DetailMinimumHeight;
        _detailRow.Height = new GridLength(Math.Max(_detailRow.MinHeight, _detailWanted > 120 ? _detailWanted : 240));
        DetailSplitter.IsVisible = _detailSplitterWasVisible;
    }

    private static double Height(RowDefinition r) => r.Height.IsAbsolute ? r.Height.Value : r.ActualHeight;

    // The Detail panel's top edge while the Mixer is docked above it: only the Detail panel
    // changes height, taking room from the main view down to its minimum; the Mixer keeps its.
    private void SyncDetailEdge()
    {
        DetailEdge.IsVisible = _mixerDocked && DetailSplitter.IsVisible && DetailPanel.IsVisible;
        DetailSplitter.IsHitTestVisible = !_mixerDocked;
    }

    private void OnDetailEdgePressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(DetailEdge).Properties.IsLeftButtonPressed) return;
        _edgeStartY = e.GetPosition(BodyGrid).Y;
        _edgeStartH = _detailRow.ActualHeight;
        e.Pointer.Capture(DetailEdge);
        e.Handled = true;
    }

    private void OnDetailEdgeMoved(object? sender, PointerEventArgs e)
    {
        if (!ReferenceEquals(e.Pointer.Captured, DetailEdge)) return;
        double max = BodyGrid.Bounds.Height - _mainRow.MinHeight - _mixerRow.ActualHeight;
        double h = Math.Clamp(_edgeStartH - (e.GetPosition(BodyGrid).Y - _edgeStartY), _detailRow.MinHeight, Math.Max(_detailRow.MinHeight, max));
        _detailRow.Height = new GridLength(Math.Round(h));
        e.Handled = true;
    }

    private void OnDetailEdgeReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (!ReferenceEquals(e.Pointer.Captured, DetailEdge)) return;
        e.Pointer.Capture(null);
        e.Handled = true;
        double h = _detailRow.Height.IsAbsolute ? _detailRow.Height.Value : _detailRow.ActualHeight;
        _detailWanted = h;
        // As the splitter's drag does: only the Clip tab remembers its height (#53).
        bool clipActive = DetailBody.Content is ClipEditorView or AudioClipEditorView or Pattern.PatternView;
        if (clipActive && h > 120) _detailHeight = h;
    }

    private void LayoutBottomPanels()
    {
        var rows = BodyGrid.RowDefinitions;
        rows.Clear();
        rows.Add(_mainRow);
        int detail = 1;
        bool mixer = _mixerDocked && !_detailMaximized;
        if (mixer)
        {
            _mixerRow.MinHeight = MixerPanelMin;
            rows.Add(_mixerSplitRow);
            rows.Add(_mixerRow);
            Grid.SetRow(MixerSplitter, 1);
            Grid.SetRow(MixerPanel, 2);
            detail = 3;
        }
        else
        {
            _mixerRow.MinHeight = 0;
            _mixerRow.Height = new GridLength(0);
        }
        rows.Add(_detailSplitRow);
        rows.Add(_detailRow);
        Grid.SetRow(DetailSplitter, detail);
        Grid.SetRow(DetailPanel, detail + 1);
        Grid.SetRow(DetailEdge, detail);
        MixerSplitter.IsVisible = mixer;
        MixerPanel.IsVisible = mixer;
        SyncDetailEdge();
        FitBottomPanels();
    }

    // Keep the main view at its minimum height: when the window is too short for both bottom
    // panels, the Mixer gives way first (its strips fit any height down to their core), then
    // the Detail panel (device cards have a fixed height, so it clips), each down to its
    // minimum. The Mixer grows back toward the height the user chose; a fit never changes it.
    private void FitBottomPanels()
    {
        if (_detailMaximized) { SetWindowDesignMinHeight(_baseWindowMinHeight); return; }   // the Detail row is all there is
        double total = BodyGrid.Bounds.Height;
        double mixer = _mixerDocked ? Math.Max(_mixerWanted, _mixerRow.MinHeight) : 0;
        if (total > 0)
        {
            // The visible panels' minima must fit as a whole. In particular, the MIDI
            // editor must not be pushed below the window by a docked Mixer.
            double minimumBody = _mainRow.MinHeight
                + (DetailPanel.IsVisible ? _detailRow.MinHeight + _detailSplitRow.ActualHeight : 0)
                + (_mixerDocked ? _mixerRow.MinHeight + _mixerSplitRow.ActualHeight : 0);
            // BodyGrid and its rows measure in design units, the window's frame in screen units:
            // bring the frame back to design units and let NotaUiScale scale the minimum, so
            // it stays right at any interface scale and after the scale changes.
            double chrome = ClientSize.Height / NotaUiScale.Factor - total;
            SetWindowDesignMinHeight(Math.Max(_baseWindowMinHeight, chrome + minimumBody));
            double room = total - _mainRow.MinHeight;
            double detail = !DetailPanel.IsVisible ? 0 : _detailWanted > 0 ? Math.Max(_detailWanted, _detailRow.MinHeight) : Height(_detailRow);
            double over = mixer + detail - room;
            if (over > 0 && mixer > 0)
            {
                double cut = Math.Min(over, Math.Max(0, mixer - _mixerRow.MinHeight));
                mixer -= cut;
                over -= cut;
            }
            if (over > 0 && detail > 0) detail -= Math.Min(over, Math.Max(0, detail - _detailRow.MinHeight));
            // The Detail panel shrinks with the window and grows back to what it was asked for.
            if (detail > 0 && Math.Abs(Height(_detailRow) - detail) >= 0.5) _detailRow.Height = new GridLength(Math.Round(detail));
        }
        if (_mixerDocked) _mixerRow.Height = new GridLength(Math.Round(mixer));

    }

    // The window's minimum height in design units; applied only when it changes, since the
    // panels refit on every resize.
    private double _windowDesignMinHeight = double.NaN;
    private void SetWindowDesignMinHeight(double height)
    {
        height = Math.Round(height);
        if (height == _windowDesignMinHeight) return;
        _windowDesignMinHeight = height;
        NotaUiScale.SetDesignMinHeight(this, height);
    }

    private void CloseDetail()
    {
        DetailPanel.IsVisible = false;
        DetailSplitter.IsVisible = false;
        var row = _detailRow;
        row.MinHeight = 0;
        row.Height = new GridLength(0);
    }

    // show: false builds the editor behind the Devices tab without switching to it.
    private void OpenSessionClipEditor(int trackId, int scene, bool show = true)
    {
        if (_vm is not { } vm || vm.Engine.Tracks.FindById(trackId) is not { } track) return;
        var engine = vm.Engine;
        var session = engine.Session;

        // An audio slot opens the waveform editor; a MIDI slot opens the piano roll.
        if (session.TryGetAudioSlot(track, scene, out _))
        {
            // Audio slot: the full audio clip editor (region, warp, pitch, envelopes, ADSR).
            _sessionSlotTrack = -1; _sessionSlotScene = -1;   // audio slot: no pattern to step
            _editorRoll = null; _clipEditor = null;
            _editorTrackId = -1; _editorClipIndex = -1;
            BuildAudioClipEditor(trackId, Nota.Engine.Session.AudioClipIndex(scene));
            SyncClipTab();
            if (show) ShowAudioClipPanel();
            else { _lastClipEditor = _audioEditor; if (DetailFloating) SetHost(ClipDetailHost, _audioEditor); }
            return;
        }

        _sessionSlotTrack = trackId;   // so the Pattern tab can target this slot
        _sessionSlotScene = scene;
        SyncClipTab();                 // a MIDI slot lights the Pattern tab up
        // The editor being replaced lets its pending placement go into its own clip first (it
        // may never have had focus to lose, e.g. after a menu paste).
        _editorRoll?.SettlePlacement();
        var roll = new PianoRollView
        {
            LaneSettings = vm.Settings,
            BeatsPerBar = Timeline.BeatsPerBar,   // bar lines and bar steps match the arrangement
            Commit = notes =>
            {
                if (!track.IsAvailable || !IsMidiSlot(session, track, scene)) return;
                session.SetNotes(track, scene, notes.ToArray());
                _session?.Refresh();
                _patternView?.Reload();
            },
            PollHeldNotes = engine.Midi.ReadLiveHeldNotes,
            ExpressionOf = id => engine.Midi.GetNoteExpression(id),
            CreateExpression = pts => track.IsAvailable ? engine.Midi.CreateNoteExpression(pts) : 0,
            // A Session slot keeps its notes' articulations; they play in the slot from T042 on (specs/085).
            ArticulationMapOf = _ => track.IsAvailable ? Nota.Application.Articulations.ArticulationMapAssignment.Read(track) : null,
            ControllersInClip = () => track.IsAvailable ? session.GetControllers(track, scene) : [],
            GetController = ctl => track.IsAvailable ? session.GetController(track, scene, ctl) : [],
            SetController = (ctl, pts) =>
            {
                if (!track.IsAvailable || !IsMidiSlot(session, track, scene)) return;
                session.SetController(track, scene, ctl, pts);
                _session?.Refresh();
            },
            ControllerAutomated = ctl => ControllerLaneHasPoints(trackId, ctl),
            AuditionOn = (pitch, vel) => { if (track.IsAvailable) AuditionNoteOn(trackId, pitch, vel); },
            AuditionOff = pitch => { if (track.IsAvailable) engine.Midi.NoteOff(track, pitch); },
            IsSessionSlot = true,   // no Seek: the slot plays on its own loop clock
            Bpm = () => engine.Transport.Bpm,
        };
        double slotLen = session.GetSlotLength(track, scene);
        roll.SetTrackColor(TrackBrush(trackId));
        roll.SetClipIdentity(trackId, Nota.Engine.Session.AudioClipIndex(scene));   // distinct key from arrangement clips
        roll.SetNotes(session.GetNotes(track, scene), slotLen > 0 ? slotLen : 4);
        WireFold(roll, () => trackId);

        _editorRoll = roll;
        _editorTrackId = -1;  // session slot: recording-tick reload N/A
        _editorClipIndex = -1;
        _clipEditor = new ClipEditorView(roll, Loc.F("main.detail.track_scene", trackId, scene + 1), 0,
                                         geometry: SessionGeometry(roll, session, track, scene));
        _lastClipEditor = _clipEditor;
        if (show || DetailFloating) SetHost(ClipDetailHost, _clipEditor);   // docked, hosting it is the switch to Clip
        SetDetailChip(trackId);
        if (DetailFloating) return;   // floating: top pane only
        DetailClipBtn.IsEnabled = true;   // a clip is now available to edit
        if (!show) return;
        DetailClipBtn.IsChecked = true;
        DetailDevicesBtn.IsChecked = false;
        DetailPatternBtn.IsChecked = false;
        ShowDetail(250, honorPersist: true);
    }
}
