// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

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
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Nota.Application.Tools;
using Nota.Application;
using Nota.Application.Editing;
using Nota.App.Input;
using Nota.Presentation;
using Nota.Presentation.OnScreenController;
using System.Runtime.InteropServices;
using Nota.Application.Localization;

namespace Nota.App;

public partial class MainWindow : Window
{
    private MainWindowViewModel? _vm;
    private readonly HeldKeys _heldKeys;
    private EditorKeys? _editorKeys;

    // Application ports (resolved from the DI container when the VM attaches).
    private IProjectStore _projects = default!;
    private Nota.Application.Presets.UserPresets _presets = default!;
    private IFactoryPresets _factory = default!;
    private IDrumKits _kits = default!;
    private IRecoveryStore _recovery = default!;
    private IAudioExporter _exporter = default!;

    private SessionView? _session;
    private readonly RecordPreview _recordPreview = new();   // held notes of a recording MIDI take (#56)
    private MeterBar? _masterMeter;
    private MidiLearnService? _learn;
    /// <summary>The MIDI-learn service, so secondary windows can host their own learn glass.</summary>
    internal MidiLearnService? LearnService => _learn;
    private Nota.App.Controllers.ControllerService? _controllers;
    private Nota.Application.Midi.MidiRouteResolver? _midiRoutes;   // specs/115: saved ports vs. connected ones

    // Bottom detail panel (Devices chain / Clip piano roll / Mixer).
    private DeviceChainView? _deviceChain;
    private TrackInspectorView? _trackInspector;
    private ClipEditorView? _clipEditor;
    private AudioClipEditorView? _audioEditor;
    private MixerView? _mixer;
    private ModularView? _modular;
    private int _editorTrackId = -1;
    private int _editorClipIndex = -1;
    private int _audioEditorTrackId = -1;
    private int _audioEditorClipIndex = -1;
    private PianoRollView? _editorRoll;
    // Detail · Pattern (the step grid of any MIDI clip, specs/123) — targets the same clip as the Clip tab, or the
    // open Session slot (scene >= 0, clip index unused).
    private Pattern.PatternView? _patternView;
    private int _patternTrackId = -1;
    private int _patternClipIndex = -1, _patternScene = -1;
    // The Session slot whose editor is open, so the Pattern tab can target it too.
    private int _sessionSlotTrack = -1, _sessionSlotScene = -1;

    private Action<bool> _setDetailTabText = null!;
    // True while the detail panel (Devices/Clip) was the last area the user interacted
    // with — Tab then toggles between the two tabs.
    private bool _detailWasLastFocused;
    private bool _mixerWasLastFocused;   // the docked Mixer was the last area clicked (specs/054)
    private bool _trackHeadersFocused;
    private bool _tempoRefreshPosted;

    private Nota.Engine.Engine Engine => App.Services.GetRequiredService<Nota.Engine.Engine>();

    public MainWindow()
    {
        _heldKeys = new(LetGoOfHeldInput);
        InitializeComponent();
        InitBottomPanels();    // BodyGrid rows for the docked Mixer + Detail panels (specs/054)
        InitMenuShortcuts();   // Ctrl instead of Win on Windows / Linux, and bound there
        InitRecentMenu();      // File → Open recent (#443)
        InitMenuButton();      // the Menu key in place of the menu row on Windows / Linux (#518)
        UpdateWindowTitle();   // "Nota — Untitled" until a project is opened/saved
        // Custom frameless title bar (Phase 2): extend the client area under the
        // decorations on macOS/Windows (traffic lights / caption buttons overlay it).
        // Linux desktops (GNOME/KDE) draw their own title bar and their client-side
        // decoration story is inconsistent, so keep NATIVE decorations there and hide
        // our custom bar — the doc title shows in the OS title bar instead.
        if (OperatingSystem.IsLinux())
        {
            ExtendClientAreaToDecorationsHint = false;
            TitleBar.IsVisible = false;
        }
        else
        {
            ExtendClientAreaToDecorationsHint = true;
            ExtendClientAreaTitleBarHeightHint = 32;
        }
        // The whole window sits under the interface scale (spec 027); the OS window buttons
        // stay system-size, so the room kept for them is fixed on screen: the macOS traffic
        // lights' 78px corner, and on Windows the caption buttons over the right edge
        // (3 × ~46px ≈ 142px, rounded up a touch). Linux hides the bar.
        var root = (Control)Content!;
        Content = null;
        Content = NotaUiScale.Wrap(this, root, OperatingSystem.IsLinux() ? 0 : 32);
        NotaUiScale.Track(TitleBarRow, s =>
        {
            // The title row keeps the same insets, so the title stays clear of the window buttons.
            if (OperatingSystem.IsMacOS())
            {
                TitleBarRow.ColumnDefinitions[0].Width = new GridLength(78 / s);
                DocTitleRow.LeftInset = 78 / s;
            }
            else if (OperatingSystem.IsWindows())
            {
                TitleBarRow.Margin = new Thickness(0, 0, 180 / s, 0);
                DocTitleRow.LeftInset = 0;
                DocTitleRow.RightInset = 180 / s;
            }
        });
        DataContextChanged += OnDataContextChanged;
        BuildDownloadIndicator();
        BuildUpdateIndicator();
        InitTransportFit();
        // Platform-specific window icon: Windows/Linux get the .ico bundle from
        // assets/icons/windows so the taskbar / alt-tab shows the brand mark. macOS
        // uses the .icns produced by scripts/bundle-mac.sh for the dock/Finder.
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
        {
            Icon = new WindowIcon(Avalonia.Platform.AssetLoader.Open(new Uri("avares://Nota.App/Assets/nota.ico")));
        }
    }

    // Fullscreen hides the custom bar: the 32-px band and its separator vanish and the
    // workspace fills the top edge; leaving fullscreen restores them. A pure function
    // of the current state — never of transitions — so rapid toggles converge. Maximized
    // keeps the bar (the app launches maximized); Linux never shows it (native frame).
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        // XAML sets WindowState before the named controls exist (InitializeComponent),
        // hence the null guard; the default bar visibility already matches non-fullscreen.
        if (change.Property == WindowStateProperty && TitleBar is { } bar)
            bar.IsVisible = !OperatingSystem.IsLinux() && WindowState != WindowState.FullScreen;
    }

    // Custom frameless title bar (Phase 2): drag the window by its top bar; a
    // The factory drum kits ship as recipes, not audio: synthesize whatever is missing
    // (first run, or after an update changed a kit) off the UI thread, then refresh the
    // Files tab so the new folders appear. Cheap enough to do on every launch — when
    // everything is current it is a handful of file-existence checks.
    private void EnsureFactoryKits() => Task.Run(() =>
    {
        try
        {
            int n = _kits.EnsureRendered();
            if (n > 0) Dispatcher.UIThread.Post(() => _vm?.Browser.RebuildSamples());
        }
        catch (Exception ex)
        {
            App.Services.GetRequiredService<ILogSink>().Error("Rendering the factory drum kits failed", ex);
        }
    });

    // double-click toggles maximise/restore (standard title-bar behaviour).
    private void OnTitleBarPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        if (e.ClickCount == 2)
        {
            WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
            return;
        }
        BeginMoveDrag(e);
    }

    private readonly WindowBindings _bindings = new();   // what this window attached to longer-lived services

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (DataContext is not MainWindowViewModel vm || _vm is not null) return;
        _vm = vm;

        _learn = App.Services.GetRequiredService<MidiLearnService>();
        // Hardware values land through one applier (specs/051): a Select button picks the track
        // like a header click, and Rewind / Forward step the arrangement's bar.
        var applier = App.Services.GetRequiredService<Nota.App.Controllers.ControlApplier>();
        _bindings.Listen<Action<int>>(id => Timeline.SelectTrackFromOutside(id), h => applier.TrackSelectRequested += h, h => applier.TrackSelectRequested -= h);
        _bindings.Provide<Func<double>>(() => Timeline.BeatsPerBar, () => applier.BeatsPerBar, v => applier.BeatsPerBar = v!, applier.BeatsPerBar);
        _bindings.Provide<Action>(() => vm.Transport.LoopOn = !vm.Transport.LoopOn, () => applier.ToggleLoop, v => applier.ToggleLoop = v);
        _bindings.Provide<Action<MidiTarget, double?>>(OnMidiUserTool, () => applier.RunUserTool, v => applier.RunUserTool = v);
        _controllers = App.Services.GetRequiredService<Nota.App.Controllers.ControllerService>();
        _midiRoutes = App.Services.GetRequiredService<Nota.Application.Midi.MidiRouteResolver>();
        _controllers.AttachLearn(_learn);
        _bindings.Listen<Action>(() =>
        {
            var bank = _controllers!.TracksUnderBanks();
            Timeline.SetControllerBank(bank);
            _mixer?.SetControllerBank(bank);
        }, h => _controllers!.BankChanged += h, h => _controllers!.BankChanged -= h);
        _bindings.Listen<Action<Nota.App.Controllers.ConnectedController>>(c =>
        {
            if (_vm is not null) _vm.StatusText = Loc.F("controllers.connected_notice", c.Name, c.Profile?.Name);
        }, h => _controllers!.Connected += h, h => _controllers!.Connected -= h);
        LearnOverlay.Service = _learn;
        _bindings.Listen<Action>(() => LearnOverlay.Refresh(), h => _learn!.PendingChanged += h, h => _learn!.PendingChanged -= h);
        Browser.SetMidiLearn(_learn, vm.Engine.Tracks, () => vm.SuspendEnginePolling);
        MidiLearn.Bind(PlayBtn, MidiTarget.TransportPlay, "Play");
        MidiLearn.Bind(StopBtn, MidiTarget.TransportStop, "Stop");
        MidiLearn.Bind(RecordBtn, MidiTarget.TransportRecord, "Record");

        _projects = App.Services.GetRequiredService<IProjectStore>();
        _history = App.Services.GetRequiredService<IProjectHistory>();
        SetUpHistoryTab();
        var versions = App.Services.GetRequiredService<ProjectVersionsBridge>();
        _bindings.Provide(this, () => versions.Target as MainWindow, v => versions.Target = v);   // MCP version tools
        _presets = App.Services.GetRequiredService<Nota.Application.Presets.UserPresets>();
        _factory = App.Services.GetRequiredService<IFactoryPresets>();
        _kits = App.Services.GetRequiredService<IDrumKits>();
        EnsureFactoryKits();
        _recovery = App.Services.GetRequiredService<IRecoveryStore>();
        _exporter = App.Services.GetRequiredService<IAudioExporter>();

        Timeline.AttachEngine(vm.Engine);
        StrataDeviceBody.StartTempoScan(vm.Engine.Tracks, vm.Engine.Transport);   // Set tempo from loop, on any track
        ValueEntry.UndoGroup = (vm.Engine.History.BeginGroup, vm.Engine.History.EndGroup);   // a handle's reset is one step
        Timeline.GetMasterVolume = () => (float)vm.Transport.MasterVolume;   // Master row fader
        Timeline.SetMasterVolume = v => vm.Transport.MasterVolume = v;
        Timeline.FreezeRole = FreezeRoleOf;   // live-freeze (v1.1) header badges
        Timeline.FreezeMenuItems = BuildTrackFreezeMenu;   // track context menu: Freeze / Live Freeze
        Timeline.FreezeTracksMenuItems = BuildTracksFreezeMenu;   // multi-track menu: Freeze / Unfreeze all
        Timeline.RefreshStarting = FreezeMix.Wire(PruneFreezeLinks, _bindings, vm.Engine.Tracks, _links.Values);   // keep live-freeze Mix fresh & prune dead links
        _trackInspector = new TrackInspectorView(vm.Engine.Tracks, vm.Engine.Audio, vm.Engine.Midi, vm.Engine.Recorder, Timeline, TrackFreezeEntries, () => vm.SuspendEnginePolling);   // browser's Track inspector tab (specs/060)
        Browser.SetTrackInspector(_trackInspector);
        Timeline.MidiClipActivated += OpenClipEditor;
        Timeline.EditSelectedClipsRequested += () => EditSelectedClips();
        Timeline.ClipSelectionChanged += FollowClipSelection;
        Timeline.AudioClipActivated += OpenAudioClipEditor;
        Timeline.ItemDropped += OnArrangementDrop;   // browser drag & drop (M7-5)
        Timeline.SampleToInstrument += (item, t) => { DropBrowserItem(item, t); Timeline.Select(t, -1); };   // audio clip → Grain / Drum Rack / Sampler… (that track becomes the selection)
        Timeline.DevicesPeekRequested += t => { if (_deviceChain?.TrackId != t) ShowDevices(t); };
        Timeline.PasteBouncedRequested += (track, beat) => _ = PasteBouncedAsync(track, beat);
        Timeline.ConvertClipRequested += OnConvertClip;   // audio clip → MIDI (Convert / Slice)
        Timeline.SeparateStemsRequested += OnSeparateStems;   // audio clip → stem tracks (AI model)
        _ara = new(this);   // ARA plug-ins (specs/155)
        Timeline.CanTranscribe = () => Ai.CanTranscribe;
        Timeline.TranscriptionModelRequested += async () =>
        {
            if (await EnsureModelAsync(AiModels.Transcription, Loc.T("main.convert_to_midi")) && _vm is not null)
                _vm.StatusText = Loc.T("main.convert_melody_and_convert_harmony");
        };
        // Arrangement context menus add tracks through the toolbar's own path, so the two
        // routes seed, refresh and report identically; the menu's row places the new track.
        Timeline.AddTrackRequested += (kind, anchor) =>
        {
            if (kind == NewTrackKind.Return) OnAddReturnClicked(this, new RoutedEventArgs());
            else AddTrack(kind, anchor);
        };

        _masterMeter = new MeterBar(horizontal: true);
        MasterMeterHost.Children.Add(_masterMeter);

        // The master slider: a flat bar over the master meter, its gain in dB written inside.
        var masterVol = CreateMasterFader(vm);
        MasterVolHost.Children.Add(masterVol);
        MidiLearn.Bind(masterVol, MidiTarget.MasterVolume, "Master Volume");

        BpmHost.Children.Add(TempoField.Create(vm.Transport));
        vm.Transport.WarpBuildNeeded += new SingleRun(() => PollWarpBuildAsync()).Start;

        // Time signature: numerator drags 1–16; denominator snaps to a power of two.
        var tsNum = new DragNumber(vm.Transport.TimeSigNumerator, 1, 32, 0.5, "0", fontSize: NotaType.Readout);
        tsNum.ValueChanged += v =>
        {
            int n = Math.Min(16, (int)Math.Round(v));
            tsNum.Value = n;
            vm.Transport.TimeSigNumerator = n;
        };
        TimeSigNumHost.Children.Add(tsNum);
        var tsDen = new DragNumber(vm.Transport.TimeSigDenominator, 1, 32, 0.5, "0", fontSize: NotaType.Readout);
        tsDen.ValueChanged += v =>
        {
            int d = NearestPow2(v);
            tsDen.Value = d;                              // snap the readout (setter doesn't re-raise)
            vm.Transport.TimeSigDenominator = d;
        };
        TimeSigDenHost.Children.Add(tsDen);

        void ShowActiveMeter()
        {
            var active = Timeline.ProjectMeterGrid?.AtBeat(Timeline.PlayheadBeats).Marker;
            bool editable = !active.HasValue;
            if (tsNum.IsEnabled != editable)
            {
                tsNum.IsEnabled = tsDen.IsEnabled = editable;
                ToolTip.SetTip(TimeSigCell, editable ? Loc.T("main.set_the_time_signature_drag")
                    : Loc.T("arrangement.meter.transport_owned"));
            }
            int numerator = active?.Numerator ?? vm.Transport.TimeSigNumerator;
            int denominator = active?.Denominator ?? vm.Transport.TimeSigDenominator;
            if (tsNum.Value != numerator) tsNum.Value = numerator;
            if (tsDen.Value != denominator) tsDen.Value = denominator;
        }
        vm.Transport.ProjectMeterGrid = Timeline.ProjectMeterGrid;
        Timeline.MeterGridChanged += () =>
        {
            vm.Transport.ProjectMeterGrid = Timeline.ProjectMeterGrid;
            ShowActiveMeter();
        };

        vm.Transport.PropertyChanged += (_, e) =>
        {
            // The time axis follows whoever leads, and un-warped audio clips change beat length with the tempo.
            if (e.PropertyName is nameof(vm.Transport.TempoAutomated) or nameof(vm.Transport.Bpm)) RequestTempoRefresh();
            // Opening a project restores the master gain on the view model; move the fader
            // with it so the handle and the dB readout beside it never disagree. Skipped
            // mid-drag, where the fader is the one driving.
            else if (e.PropertyName == nameof(vm.Transport.MasterVolume) && !masterVol.Dragging)
                masterVol.Value = vm.Transport.MasterVolume;
            else if (e.PropertyName == nameof(vm.Transport.TimeSigNumerator))
            {
                ShowActiveMeter();
                ApplyMeter(vm.Transport.TimeSigNumerator);   // bar lines and bar numbers follow (#405)
            }
            else if (e.PropertyName == nameof(vm.Transport.TimeSigDenominator))
            { ShowActiveMeter(); Timeline.TimeSignatureDenominator = vm.Transport.TimeSigDenominator; Timeline.Refresh(); }
            else if (e.PropertyName == nameof(vm.Transport.KeyCode)) ShowProjectKey();
            // Every ruler reads in the read-out's unit, bars or time (#275).
            else if (e.PropertyName == nameof(vm.Transport.ShowTimeDisplay)) RulerDisplay.Set(vm.Transport.ShowTimeDisplay);
        };
        RulerDisplay.Set(vm.Transport.ShowTimeDisplay);
        ApplyMeter(vm.Transport.TimeSigNumerator);
        Timeline.TimeSignatureDenominator = vm.Transport.TimeSigDenominator;

        var cpuGreen = (IBrush?)NotaPalette.Success;
        var cpuAmber = (IBrush?)NotaPalette.Warning;
        var cpuRed = (IBrush?)NotaPalette.Danger;
        int cpuShown = -1;   // the CPU read-out's last percentage, so an unchanged one isn't re-laid-out
        vm.PlayheadUpdated += beats =>
        {
            _controllers?.Tick();    // connected controllers' roles (specs/051) — before Learn, which may take the message
            _midiRoutes?.Refresh();  // MIDI routes follow devices coming and going (specs/115), after the port set is applied
            _learn?.Tick();          // apply incoming MIDI mappings / capture a learn message
            SyncSceneTempo();        // a launched scene set tempo / signature
            EnsurePlayheadFrames();
            // Nothing of the window can be seen: keep servicing MIDI and scenes, skip the
            // meters, playheads and live knobs — they'd redraw ~30×/s for nobody (#55).
            if (WindowState == WindowState.Minimized && !VisibleViews.Has(_detailWindow)) { VisibleViews.Tick(_mixer, _modular, vm.Engine.Transport.IsPlaying); return; }
            LearnOverlay.Refresh();  // keep highlights over rebuilt cards while armed
            Timeline.SetPlayhead(beats, preserveDisplay: _playheadFrameOwner is not null);
            if (Timeline.ProjectMeterGrid is not null) ShowActiveMeter();
            _masterMeter?.Push(vm.Engine.Mixer.ReadMasterMeter());
            Timeline.UpdateMeters();                                   // per-track headers (M6-2)
            Timeline.RefreshAutomationLive();                          // show writes live (M9-C)
            SyncReenableAutomation();                                  // "a control is overriding its lane"
            if (_session?.IsVisible == true) _session.UpdateStates(); // live launch/queue/play
            VisibleViews.Tick(_mixer, _modular, vm.Engine.Transport.IsPlaying);   // docked or in their windows
            // Detail contents update wherever they're shown — docked panel or the floating
            // Devices/Clip window — so key off IsEffectivelyVisible, not the docked panel.
            if (_deviceChain is { IsEffectivelyVisible: true }) _deviceChain.RefreshSynthLive(() => ShowDevices(-1, takeOverPanel: false)); // synth graphs follow automation
            KeepChainDim();                                            // what the cards just painted over
            if (_audioEditor is { IsEffectivelyVisible: true } && _playheadFrameOwner is null)
                _audioEditor.OnPlayhead(beats, vm.Engine.Transport.IsPlaying);       // live clip playback cursor
            // Piano-roll playback cursor: map the global beat to clip-local time for the
            // open arrangement MIDI clip, shown stopped too, where play will start (#50); a
            // session slot runs its own loop clock, so follow the slot's position instead (#137).
            if (_clipEditor is { IsEffectivelyVisible: true } && _editorRoll is not null)
            {
                if (_editorTrackId > 0)
                {
                    if (_playheadFrameOwner is null
                        && Engine.Tracks.TryGetClipSnapshot(_editorTrackId, _editorClipIndex, out var pci) && pci.Kind == Nota.Engine.ClipKind.Midi)
                        UpdateArrangementRollPlayhead(beats, vm.Engine.Transport.IsPlaying);
                }
                else if (_sessionSlotTrack > 0 && _sessionSlotScene >= 0)
                    _editorRoll.SetPlayhead(SessionSlotPlayhead(_sessionSlotTrack, _sessionSlotScene), true);
            }
            // Same for the Pattern step grid.
            if (_patternView is { IsEffectivelyVisible: true } && _patternTrackId > 0)
            {
                if (_patternScene >= 0)
                    _patternView.SetPlayhead(SessionSlotPlayhead(_patternTrackId, _patternScene), true);
                else if (Engine.Tracks.TryGetClipSnapshot(_patternTrackId, _patternClipIndex, out var ppi) && ppi.Kind == Nota.Engine.ClipKind.Midi)
                    _patternView.SetPlayhead(beats - ppi.StartBeat, vm.Engine.Transport.IsPlaying);
            }

            double load = Math.Clamp(vm.Engine.Diagnostics.CpuLoad, 0, 1);         // live DSP load (Phase 11)
            int pct = (int)Math.Round(load * 100);
            if (pct != cpuShown)
            {
                cpuShown = pct;
                CpuFill.Width = pct * 0.52;
                CpuFill.Background = pct > 90 ? cpuRed : pct > 70 ? cpuAmber : cpuGreen;
                CpuText.Text = Loc.F("main.dsp_caps", pct);
            }
            _cpuTipTick?.Invoke();
            SyncMidiDot();
        };
        // Recording tick fires ~60 Hz: refresh clip data + lane drawing only, WITHOUT
        // rebuilding the header cards — otherwise the input combobox and any open track/
        // clip context menu are torn down every frame and can't be used while recording.
        // The live-recording preview (#56) reads the held notes first, so the lanes, the piano
        // roll and the Session slot all draw the same frame of the growing take.
        Timeline.RecordPreview = _recordPreview;
        vm.RecordingTick += () =>
        {
            _recordPreview.Update(vm.Engine.Recorder, vm.Engine.Tracks, vm.Engine.Session);
            Timeline.Refresh(rebuildHeaders: false);
            ReloadEditorNotes(recordingRefresh: true);
        };
        // The take ended: drop the preview and redraw once so no growing note lingers.
        vm.PlayheadUpdated += _ =>
        {
            if (!_recordPreview.Active || vm.Engine.Recorder.IsRecording) return;
            _recordPreview.Clear();
            Timeline.Refresh(rebuildHeaders: false);
            ReloadEditorNotes(recordingRefresh: true);
        };
        // Hit Record with nothing armed → auto-arm the selected/last track (M-fix).
        vm.Transport.RecordArmTarget = () => Timeline.RecordArmTarget();
        vm.Transport.SelectionLoopRange = () => Timeline.SelectionLoopRange();
        vm.Transport.TracksChanged += () => { Timeline.Refresh(); ReloadEditorNotes(preserveView: true); };
        _bindings.Listen<Action>(OnArmsChanged, h => TrackArming.OthersChanged += h, h => TrackArming.OthersChanged -= h);   // an exclusive arm disarmed other tracks (#332)
        _bindings.Listen<Action>(OnArmsChanged, h => InputSetups.Changed += h, h => InputSetups.Changed -= h);   // inputs renamed / switched off (specs/086): pickers relabel
        _cueKeysShown = CueKey.Shown(vm.Engine.Audio, vm.Engine.Tracks);       // the views below are built with this
        _bindings.Listen<Action>(OnOutputSetupChanged, h => OutputSetups.Changed += h, h => OutputSetups.Changed -= h);   // a Cue output set or cleared (specs/089): Cue keys come or go
        Timeline.FollowSuspendedChanged -= OnFollowSuspendedChanged;
        Timeline.FollowSuspendedChanged += OnFollowSuspendedChanged;
        Timeline.LoopChanged += () => vm.Transport.SyncLoop();   // ruler drag / "Loop selection" → transport bar

        Browser.SetSettings(vm.Settings);   // the ⋮ view options persist (and the folded state)
        // Arrangement view options (View menu) persist the same way.
        Timeline.ClipLabels = (ClipLabelMode)Math.Clamp(vm.Settings.Current.ArrangementClipLabels, 0, 2);
        Timeline.ShowSections = vm.Settings.Current.ArrangementShowSections;
        Timeline.ShowMeterTrack = vm.Settings.Current.ArrangementShowMeterTrack;
        MeterTrackToggle.IsChecked = Timeline.ShowMeterTrack;
        Timeline.MeterGridChanged += () =>
        {
            if (_editorRoll is { IsSessionSlot: false } roll) roll.ProjectMeterGrid = Timeline.ProjectMeterGrid;
        };
        void UpdateDetailTabs() => _setDetailTabText(vm.Settings.Current.DetailTabText);
        UpdateDetailTabs();
        _bindings.Listen<Action>(UpdateDetailTabs, h => vm.Settings.Changed += h, h => vm.Settings.Changed -= h);
        // The clip editor's side panel: its side, and per editor kind shown and picked section.
        ClipPanelPrefs.Load(vm.Settings.Current);
        _bindings.Listen<Action>(OnClipPanelPrefsChanged, h => ClipPanelPrefs.Changed += h, h => ClipPanelPrefs.Changed -= h);
        ClipToolPrefs.Load(vm.Settings.Current);
        _bindings.Listen<Action>(OnClipPanelPrefsChanged, h => ClipToolPrefs.Persist += h, h => ClipToolPrefs.Persist -= h);
        // A tap of the secondary-tool key in a clip editor (no gesture during it) still cycles
        // the detail tabs; a hold never outlives the window's focus.
        _bindings.Provide<Action>(ToggleDetailTab, () => ClipToolKeys.TapHoldKey, v => ClipToolKeys.TapHoldKey = v);
        Deactivated -= OnDeactivatedReleaseTools;
        Deactivated += OnDeactivatedReleaseTools;
        // The piano roll's note audition (speaker chip) persists too.
        PianoRollView.AuditionEnabled = vm.Settings.Current.PianoRollAudition;
        _bindings.Listen<Action>(OnAuditionToggled, h => PianoRollView.AuditionToggled += h, h => PianoRollView.AuditionToggled -= h);
        // …and whether notes take their articulation's colour (specs/085, FR-015).
        PianoRollView.NoteColorByArticulation = vm.Settings.Current.PianoRollNoteColorByArticulation;
        _bindings.Listen<Action>(OnNoteColorModeChanged, h => PianoRollView.NoteColorModeChanged += h, h => PianoRollView.NoteColorModeChanged -= h);
        PianoRollView.VelocityWheelReversed = vm.Settings.Current.PianoRollVelocityWheelReversed;
        PianoRollView.VelocityWheelMultiplier = Nota.Application.Editing.VelocityWheel.ClampMultiplier(vm.Settings.Current.PianoRollVelocityWheelMultiplier);
        // The piano roll's key labels (every note, not just C) persist the same way.
        PianoRollView.SetLabelAllNotes(vm.Settings.Current.PianoRollLabelAllNotes);
        PianoRollView.SingleClickAddsNote = vm.Settings.Current.PianoRollSingleClickAddsNote;
        _bindings.Listen<Action>(() => PianoRollView.SingleClickAddsNote = vm.Settings.Current.PianoRollSingleClickAddsNote, h => vm.Settings.Changed += h, h => vm.Settings.Changed -= h);
        _bindings.Listen<Action>(() => PianoRollView.SetLabelAllNotes(vm.Settings.Current.PianoRollLabelAllNotes), h => vm.Settings.Changed += h, h => vm.Settings.Changed -= h);
        _ = vm.Engine.Transport.SetClickSoundAsync(false, vm.Settings.Current.MetronomeSounds.Normal);
        _ = vm.Engine.Transport.SetClickSoundAsync(true, vm.Settings.Current.MetronomeSounds.Strong);
        vm.Transport.CountInBars = Math.Clamp(vm.Settings.Current.CountInBars, 0, 4);
        vm.Transport.LoopRecordReplace = vm.Settings.Current.LoopRecordReplace;
        SetArmOnSelect(vm.Settings.Current.ArmOnSelect);
        vm.Transport.PropertyChanged += (_, e) =>
        {
            // The loop record mode is an app preference: every switch (toggle, ⌘⇧R, menu, MCP) persists.
            if (e.PropertyName != nameof(vm.Transport.LoopRecordReplace)
                || vm.Settings.Current.LoopRecordReplace == vm.Transport.LoopRecordReplace) return;
            vm.Settings.Current.LoopRecordReplace = vm.Transport.LoopRecordReplace;
            vm.Settings.Save();
        };
        Timeline.Waveform = (WaveformStyle)Math.Clamp(vm.Settings.Current.ArrangementWaveform, 0, 2);
        Timeline.ClipStyle = Looks.ClipStyleOf(vm.Settings.Current);
        // Groups in the track headers follow the worn look (specs/094); a theme or accent
        // change leaves them be — the setter rebuilds only when the look itself moved.
        Timeline.HeaderLook = NotaThemeService.Look;
        _bindings.Listen<Action>(() => Timeline.HeaderLook = NotaThemeService.Look, h => NotaThemeService.Changed += h, h => NotaThemeService.Changed -= h);
        Timeline.PhraseBars = vm.Settings.Current.ArrangementPhraseBars;
        vm.Engine.Tracks.SplitFades = vm.Settings.Current.SplitFades;
        ApplyHeadersRight(vm.Settings.Current.ArrangementHeadersRight);
        Body.Listen(vm.Settings);   // the browser fold and the Detail placement (specs/138)
        InitSnapGrid();
        // Settings → Appearance can switch the waveform style, the phrase lines and the header side while the arrangement is open.
        _bindings.Listen<Action>(() =>
        {
            Timeline.Waveform = (WaveformStyle)Math.Clamp(vm.Settings.Current.ArrangementWaveform, 0, 2);
            Timeline.ClipStyle = Looks.ClipStyleOf(vm.Settings.Current);   // a pick, or the look's default
            Timeline.PhraseBars = vm.Settings.Current.ArrangementPhraseBars;
            vm.Engine.Tracks.SplitFades = vm.Settings.Current.SplitFades;
            ApplyHeadersRight(vm.Settings.Current.ArrangementHeadersRight);
            ApplyMenuBar(vm.Settings.Current.ShowMenuBar);
        }, h => vm.Settings.Changed += h, h => vm.Settings.Changed -= h);
        Browser.SetViewModel(vm.Browser);
        InitPalette();   // the command palette (⌘⇧P) indexes the library and the registry
        Browser.ProjectTempo = () => (double)vm.Transport.Bpm;   // the Files filter's "project" shortcuts
        Browser.ProjectKey = () => vm.Transport.Key;
        // The library index analyses on worker threads; rows pick up their tempo / key tags on the UI thread.
        var index = App.Services.GetRequiredService<ISampleIndex>();
        _bindings.Listen(() => Avalonia.Threading.Dispatcher.UIThread.Post(vm.Browser.OnSampleIndexChanged, Avalonia.Threading.DispatcherPriority.Background),
            h => index.Changed += h, h => index.Changed -= h);
        Browser.ItemActivated += OnBrowserItemActivated;
        Browser.Preview.Attach(App.Services.GetRequiredService<Nota.Engine.Preview>(), App.Services.GetRequiredService<Nota.Engine.AudioIo>(), vm.Settings, App.Services.GetRequiredService<IPresetAudition>());
        Browser.Preview.StatusChanged += msg => { if (_vm is not null) _vm.StatusText = msg; };
        Browser.StatusMessage += msg => { if (_vm is not null) _vm.StatusText = msg; };   // Files: path copied, folder not added (spec 092)
        Browser.RevealRequested += OnBrowserReveal;
        Browser.CreateMultisampleRequested += item => OpenMosaicCreate(new[] { item.Path }, -1);
        Browser.DeleteProjectRequested += OnBrowserDeleteProject;
        Browser.DeletePresetRequested += OnBrowserDeletePreset; SavedDeviceActions.Attach(this, vm.Browser, s => vm.StatusText = s, MoveToTrash);
        Browser.OpenPresetsFolderRequested += OnBrowserOpenPresetsFolder;
        Browser.EditTagsRequested += OnBrowserEditTags;

        _deviceChain = new DeviceChainView(vm.Engine.Tracks, _factory, vm.Engine.Audio, App.Services.GetService<IPluginCatalog>(), _kits, App.Services.GetService<IMosaicPacks>(), vm.Engine.Midi, vm.Engine.Transport, vm.Engine.Mixer, vm.Engine.History, App.Services.GetRequiredService<Nota.Application.Samples.SampleProvenance>(), () => _ = vm.Engine.ServicePluginLoads()) { UserPresets = _presets };
        _deviceChain.EditBeat = () => Timeline.PlayheadBeats;
        InitMosaic();
        // A pad added / removed / renamed in the Drum Rack card changes the pattern grid's rows.
        _deviceChain.Changed += () => { Timeline.Refresh(); _patternView?.Reload(); _editorRoll?.RefreshFold(); SyncClipTab(); if (_modular?.IsVisible == true) _modular.Refresh(); };
        _deviceChain.DevicesRemapped += Timeline.RemapAutoTargets;
        _deviceChain.PresetSaveRequested += OnSavePreset;
        _deviceChain.RackPresetSaveRequested += OnSaveRackChainPreset;
        _deviceChain.ItemDropped += OnDevicePanelDrop;   // browser drag onto the device panel
        _deviceChain.StatusMessage += msg => { if (_vm is not null) _vm.StatusText = msg; };
        _deviceChain.PreferredHeightChanged += FitDevicesPanel;   // the XL panel opened, closed or resized (specs/085)
        if (_vm?.Settings.Current.XlPanelHeight is > 0 and var xlh) _deviceChain.XlPanelHeight = xlh;
        _deviceChain.AddDeviceRequested += Browser.FocusEffectSearch;   // the chain's "+" (#97)
        _deviceChain.AddInstrumentRequested += () => FindInstrumentFor(_deviceChain.TrackId);   // empty instrument placeholder (#451)
        HookDeviceMoves();   // Replace… / Delete track on the instrument, Move to track (specs/043)
        Timeline.TrackSelected += OnTrackSelected;
        // A controller's knobs follow the selected device (specs/051, FR-016): the Devices panel's
        // selection on its track, else the selected track's instrument / first device.
        Timeline.TrackSelected += id => _controllers?.SetSelectedTrack(id);
        _deviceChain.ControllerFocusChanged += (track, device) => _controllers?.SetPanelFocus(track, device);
        // Show / Re-enable / Delete automation on any automatable control, markers, the chip (specs/138).
        (_automationUi = new AutomationUi(Engine.Tracks, Engine.Automation, Engine.Mixer, Timeline, () => SetView(MainView.Arrangement),
            ReenableAutoBtn, RequestTransportFit, t => _controllerMenu?.Submenu(t))).Attach(this);
        InitControllerUi();
        Timeline.TrackDevicesRequested += id => ShowDevices(id, keepCards: true);   // header double-click (#308)
        Timeline.ClipGeometryChanged += OnClipGeometryChanged;   // clip trimmed/moved → follow it in the open editor
        Timeline.ClipsSplit += SyncTrackModeClips;   // a split re-indexes the track's later clips
        Timeline.ClipSourcesChanging += () => _editorRoll?.CancelPreview();
        DragHistory.Attach(_bindings, Engine.Tracks, Engine.Automation, Engine.History, Engine.Transport, Engine.Recorder, () => Engine.IsDisposed, RefreshAfterUndoRedo);
        Timeline.ClipsMoved += OnClipsMoved;   // a block move can re-index the open editor's clips
        Timeline.StatusMessage += msg => { if (_vm is not null) _vm.StatusText = msg; };   // automation-follow hints etc.

        _session = new SessionView(vm.Engine)
        {
            IsVisible = false,
            GetMasterVolume = () => (float)vm.Transport.MasterVolume,
            SetMasterVolume = v => vm.Transport.MasterVolume = v,
            GetTempo = () => ((double)vm.Transport.Bpm, vm.Transport.TimeSigNumerator, vm.Transport.TimeSigDenominator),
            RecordPreview = _recordPreview,
        };
        _session.TrackDevicesRequested += id => ShowDevices(id, keepCards: true);
        _session.SlotEditRequested += (t, s) => OpenSessionClipEditor(t, s);
        _session.SlotLengthChanged += OnSlotLengthChanged;
        _session.Launches.RowsMoved += map => { _learn?.RowsMoved(map); _controllers?.RowsMoved(map); };
        _session.ShowInModularRequested += id => ShowInModular(id);   // specs/095
        InitScriptEvents();   // script listeners (specs/127 step 2)
        _session.ItemDropped += OnSessionDrop;                        // browser drag & drop (M7-5)
        HookSessionDeviceMoves(_session);                             // a device card dropped on a column (specs/043)
        _session.ArrangementChanged += () => Timeline.Refresh();      // M5-6
        // specs/153: the cards show the state, and the chain dims, whichever view switched a track.
        _session.TrackActivityChanged += () => ReloadDeviceChain(keepSelection: true);
        Timeline.Activity.Changed += () => ReloadDeviceChain(keepSelection: true);
        _session.Status += msg => vm.StatusText = msg;
        // Session context menus add tracks through the same path as the arrangement's.
        _session.AddTrackRequested += (kind, anchor) => { if (kind == NewTrackKind.Return) OnAddReturnClicked(this, new RoutedEventArgs()); else AddTrack(kind, anchor); };
        HookRecentInstruments();   // "Add track ▸ Recent" in both views' menus
        _session.SlotSelected += OnSessionSlotSelected;
        InitLocate();   // clip menus' Locate ▸ and the Files highlight (spec 092)
        Timeline.SessionChanged += () => { _session?.Refresh(); DropDeadEditors(); };   // M5-6; a removed track takes its editors (#530)
        MainContent.Children.Add(_session);

        // The Mixer is created here once and hosted docked under the main view or in its own
        // window while shown (see MainWindow.Mixer.cs, specs/054).
        _mixer = new MixerView(vm.Engine, new MidiRoutesPanel(vm.Engine.Tracks, vm.Engine.Midi))
        {
            IsVisible = false,
            GetMasterVolume = () => (float)vm.Transport.MasterVolume,
            SetMasterVolume = v => vm.Transport.MasterVolume = v,
            IsOlderProject = () => _panLawLegacy,
            // The Stereo Map (specs/008) selects through the arrangement and follows its selection.
            MapCreated = map =>
            {
                map.SelectedTrackId = () => Timeline.SelectedTrackId;
                map.SelectTrack = id => Timeline.SelectTrackFromOutside(id);
            },
        };
        _mixer.MinContentHeightChanged += OnMixerMinHeightChanged;
        _mixer.TrackActivityChanged += () => { Timeline.Refresh(); _session?.Refresh(); ReloadDeviceChain(keepSelection: true); };   // specs/153
        _mixer.GroupLinkChanged += () => { Timeline.Refresh(); _session?.Refresh(); };   // a group's Link key (specs/076)

        // Modular: signal-graph view of the selected track (mockup 1a). Follows track
        // selection like the Detail device chain does.
        // Docked like the arrangement it replaces in MainContent: no margin, it meets the browser on the seam.
        _modular = new ModularView(vm.Engine.Tracks, vm.Engine.Audio, vm.Engine.Midi, vm.Engine.Mixer, vm.Engine.Transport, vm.Engine.History, App.Services.GetRequiredService<Nota.Application.Samples.SampleProvenance>(), () => _ = vm.Engine.ServicePluginLoads()) { IsVisible = false, Factory = _factory };
        _modular.Changed += () => { Timeline.Refresh(); if (_deviceChain is { } dc && dc.TrackId > 0) dc.Refresh(); };
        _modular.TrackActivated += OnTrackSelected;   // Global-view island → select that track
        _modular.ItemDropped += OnModularDrop;        // browser drag onto the modular canvas
        // The track column beside the canvas is the arrangement's header column (specs/095).
        _modular.TrackAtPoint = p => Timeline.TrackAtHeaderPoint(p);
        _modular.ConnectHintChanged += on => Timeline.SetColumnHint(on);
        _modular.StatusRequested += msg => { if (_vm is not null) _vm.StatusText = msg; };
        Timeline.ModularTrackId = () => _modular?.TrackId ?? -1;
        Timeline.HeaderColumnWidthChanged += FitModularBesideHeaders;
        _modular.WindowRequested += ToggleModularWindow;
        _modular.GlobalChanged += _ => FitModularBesideHeaders();   // Global hides the column
        Timeline.ShowInModularRequested += ShowInModular;
        MainContent.Children.Add(_modular);
        ModularTimelineWiring.Attach(_modular.Lanes, Timeline, MixerSettings, _automationUi);
        WireMixerGroups();   // fold state, selection and compact strips (specs/070)

        vm.AutosaveRequested += OnAutosaveTick;
        vm.VersionHistoryTurnedOff += OnVersionHistoryTurnedOff;
        InitGamepad();   // poll pad buttons on each UI tick (live note source)
        var editorKeys = _editorKeys = new(TypedNotes, ShiftTypingOctave, ShiftTypingVelocity);   // over a plug-in's window (#221)
        editorKeys.Claim();
        _bindings.Listen(editorKeys.Claim, h => Keys.Bindings.Changed += h, h => Keys.Bindings.Changed -= h);   // a re-bound key follows (specs/096)
        vm.PlayheadUpdated += _ => editorKeys.Drain();
        InitRemote();    // Nota Remote: phones as controllers (ticked on the same clock)
        Closing += OnMainWindowClosing;   // clean-shutdown marker (M7-7)
        Opened += OnOpenedRecoveryCheck;  // offer recovery snapshot (M7-7)
        // macOS's application menu is set again whenever a window is activated; its Hide / Quit items
        // are English until retitled (MacAppMenu), so do it just after Avalonia has.
        Activated += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(MacAppMenu.Translate, Avalonia.Threading.DispatcherPriority.Background);
        Opened += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(MacAppMenu.Translate, Avalonia.Threading.DispatcherPriority.Background);

        // Losing window focus mid-drag (alt-tab) cancels the gesture with no model change
        // (req 2.11). We use Deactivated rather than PointerCaptureLost because the latter fires
        // on every normal button-up on macOS, which would abort commits.
        Deactivated += (_, _) => Timeline.CancelActiveGesture();
        FollowHeldKeys(this);
        // macOS composes the global menu bar from the app menu (App.axaml) plus the
        // *active* window's NativeMenu (MainWindow.axaml). Launched via `dotnet run`
        // (not a .app bundle) the window doesn't reliably become key on show, so the
        // window menu — File/Edit/View/… — intermittently never installs and only the
        // "Nota" app menu appears. Force activation once shown so it always lands.
        Opened += (_, _) => Activate();
        // Bring the Mixer back docked / in its window / hidden as the user left it (specs/054).
        Opened += (_, _) => RestoreMixer();
        Opened += (_, _) => RestoreAssistant();

        // Track whether the detail panel was the last area the user clicked into, so Tab
        // can cycle its Devices/Pattern/Clip tabs (see OnKeyDown). Tunnel + handledEventsToo so it
        // sees every press regardless of what consumes it.
        AddHandler(PointerPressedEvent, (_, e) =>
        {
            // The in-window menu bar is how Edit → Delete is reached on Windows / Linux: a press
            // there must not move "last used" off the area the command is meant for (#646).
            if (e.Source is Visual v && v.FindAncestorOfType<Menu>(includeSelf: true) is null)
            {
                _detailWasLastFocused = DetailPanel.IsVisible && v.GetSelfAndVisualAncestors().Contains(DetailPanel);
                // The roll's grid keeps the keyboard after a click elsewhere (the arrangement and
                // the other custom-drawn views take no focus), so Delete / ⌘C / ⌘X still reached
                // its selected notes after a clip was clicked. A press outside the detail area
                // lets it go; a focusable control pressed there still takes focus as usual (#646).
                if (!_detailWasLastFocused && _editorRoll is { GridFocused: true } roll
                    && TopLevel.GetTopLevel(roll) == this)
                    FocusManager?.Focus(null);
                // Likewise the docked Mixer, so the palette opens with its context (specs/054).
                _mixerWasLastFocused = _mixerDocked && v.GetSelfAndVisualAncestors().Contains(MixerPanel);
            }
            // Likewise the track-header column: while it has focus, Cmd+A/C/X/V/D and Delete act on tracks.
            _trackHeadersFocused = Timeline.IsVisible && Timeline.IsInTrackHeaders(e);
        }, RoutingStrategies.Tunnel, handledEventsToo: true);

        // Global transport keys (Space = Play/Stop, Return = Stop) must win over whatever
        // control currently holds focus. A focused Slider/CheckBox/ComboBox/plugin knob
        // consumes Space/Enter in its own bubbling handler *before* the event reaches the
        // window, which made Play/Stop "randomly" toggle some other control instead. Handle
        // them in the tunnel phase so the transport always gets first dibs (text inputs are
        // exempted inside the handler so typing still works). See OnGlobalTransportKey.
        AddHandler(KeyDownEvent, OnGlobalTransportKey, RoutingStrategies.Tunnel);

        // Launch keys end in the tunnel too (#1102): a KeyUp bubbles, so a focused control — a
        // slot's Stop button after a pointer launch, a Slider, a plugin knob — consumes the
        // release before the window sees it and _heldKeys keeps the key down, letting the next
        // launch fire on its key-down alone. Watch the release here, before any of them.
        AddHandler(KeyUpEvent, (_, e) => _session.Launches.KeyUp(e.Key, _heldKeys), RoutingStrategies.Tunnel);

        // Clicking away from a text field (browser search, rename boxes…) hands the keyboard back.
        ReleaseTextFocusOnOutsidePress(this);

        // Status bar: the installed version opens its release notes (#127).
        VersionText.Text = $"v{AppInfo.Version}";
        VersionButton.Click += (_, _) => ShowWhatsNew();
        SetUpAudioFormatButton();
        DropoutButton.Click += (_, _) => vm.ResetDropouts();   // count again from zero (#271)

        Closed += (_, _) =>
        {
            _playheadFramesClosed = true;
            StopPlayheadFrames();
            _bindings.Dispose();   // before the view model, which they may reach
            _remote = null;        // its news may still be queued
            vm.Dispose();
        };
        SetUpCpuTip(vm.Engine);

        // MCP server: MCP tool edits redraw the arrangement + device panel; start the server if
        // enabled in Preferences (loopback only). Runs off the settings toggle thereafter.
        var refresh = App.Services.GetRequiredService<ArrangementRefresh>();
        _bindings.Provide<Action>(Outside.ContentChanged, () => refresh.OnRefresh, v => refresh.OnRefresh = v);
        App.Services.GetRequiredService<Nota.Scripting.ScriptingService>();   // user tools before the server lists tools
        App.Services.GetRequiredService<Nota.Scripting.Devices.CustomDeviceService>();
        _ = App.Services.GetRequiredService<IToolServer>().ApplyAsync();

        // TEMP visual-check hook (NOTA_DEBUG_SESSION) — Amplifier card on an audio track.
        if (Environment.GetEnvironmentVariable("NOTA_DEBUG_SESSION") is not null)
        {
            var dbg = new Avalonia.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(2.5) };
            dbg.Tick += (_, _) =>
            {
                dbg.Stop();
                var tr = Engine.Tracks.AddAudio();
                int ad = tr.Devices.AddAudioEffectIndex(6);
                tr.Devices.SetAudioEffectParameter(ad, 0, 3f);   // Rock model
                tr.Devices.SetAudioEffectParameter(ad, 1, 6f);   // Gain
                tr.Devices.SetAudioEffectParameter(ad, 12, 0.4f);// Gate on (visible)
                Timeline.Refresh();
                ShowDevices(tr.Id);
            };
            dbg.Start();
        }

        // TEMP (modular editor visual check): seed an instrument track with a MIDI FX
        // and two insert effects, then open the Modular view. Remove before committing.
        if (Environment.GetEnvironmentVariable("NOTA_MODULAR_SHOT") is not null)
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                var bass = Engine.Tracks.AddInstrument((Nota.Engine.InstrumentKind)6);   // Nota Volt
                bass.Devices.AddMidiEffect(0);                    // Arpeggiator (MIDI FX)
                bass.Devices.AddAudioEffectIndex(16);             // Nota EQ-3
                bass.Devices.AddAudioEffectIndex(3);              // Nota Delay
                bass.Name = Loc.T("main.bass");
                int mod = bass.Modulation.AddId((Nota.Engine.ModulatorKind)0);      // LFO
                bass.Modulation.SetFieldById(mod, 1, 1f);         // tempo sync
                bass.Modulation.AddCvLink(mod, 0, 0);             // LFO → EQ-3 param 0
                int envm = bass.Modulation.AddId((Nota.Engine.ModulatorKind)1);     // envelope follower
                bass.Modulation.AddCvLink(envm, 1, 0);            // Env → Delay param 0
                int midm = bass.Modulation.AddId((Nota.Engine.ModulatorKind)2);     // MIDI→CV (velocity)
                bass.Modulation.AddCvLink(midm, 0, 1);            // MIDI → EQ-3 param 1
                int adsr = bass.Modulation.AddId((Nota.Engine.ModulatorKind)3);     // ADSR
                bass.Modulation.AddCvLink(adsr, 1, 1);            // ADSR → Delay param 1
                int math = bass.Modulation.AddId((Nota.Engine.ModulatorKind)5);     // Math (LFO + Env)
                bass.Modulation.SetFieldById(math, 10, mod);      // input A = LFO
                bass.Modulation.SetFieldById(math, 11, envm);     // input B = Env
                bass.Modulation.AddCvLink(math, 0, 2);            // Math → EQ-3 param 2
                int scope = bass.Modulation.AddId((Nota.Engine.ModulatorKind)6);    // Scope (monitors the LFO)
                bass.Modulation.SetFieldById(scope, 10, mod);     // input = LFO
                // A couple more tracks so the Global view has several islands.
                var dr = Engine.Tracks.AddInstrument((Nota.Engine.InstrumentKind)1); dr.Devices.AddAudioEffectIndex(0); dr.Name = Loc.T("main.drums");
                var pad = Engine.Tracks.AddInstrument((Nota.Engine.InstrumentKind)5); pad.Devices.AddAudioEffectIndex(2); pad.Devices.AddAudioEffectIndex(7); pad.Name = Loc.T("main.pad");
                bass.Modulation.AddCvLinkTo(mod, pad.Id, 1, 0);   // Bass LFO → Pad's Auto Filter (cross-track CV)
                Timeline.Refresh();
                SetView(MainView.Modular);
                _modular!.Show(bass.Id);
                if (Environment.GetEnvironmentVariable("NOTA_MODULAR_GLOBAL") is not null) _modular!.ShowGlobal();
            }, Avalonia.Threading.DispatcherPriority.Background);
        }

    }

    /// <summary>A tempo change moves the beat length of every un-warped audio clip (its
    /// seconds are fixed), but the arrangement only re-reads clip lengths on Refresh. A
    /// BPM drag raises many changes a second, so coalesce them to one live refresh (clip
    /// data + lanes, headers untouched) after the current batch.</summary>
    private void RequestTempoRefresh()
    {
        if (_tempoRefreshPosted) return;
        _tempoRefreshPosted = true;
        Dispatcher.UIThread.Post(() => { _tempoRefreshPosted = false; Timeline.Refresh(rebuildHeaders: false); }, DispatcherPriority.Background);
    }

    private void OnAddInstrumentClicked(object? sender, RoutedEventArgs e) => AddTrack(NewTrackKind.Instrument);
    private void OnAddAudioClicked(object? sender, RoutedEventArgs e) => AddTrack(NewTrackKind.Audio);

    // Adds an instrument (with a seed MIDI clip) or audio track. From a track's context menu
    // the new track lands after that row — or inside it, for a group; the toolbar appends.
    // Creation + placement are one undo step.
    private void AddTrack(NewTrackKind kind, int anchorTrackId = -1)
    {
        if (_vm is null) return;
        bool isInstrument = kind == NewTrackKind.Instrument;
        bool emptyInstrument = isInstrument && string.Equals(_vm.Settings.Current.DefaultNewInstrument, "none", StringComparison.OrdinalIgnoreCase);
        int trackId;
        Engine.History.BeginGroup();
        try
        {
            Nota.Engine.Track tr = !isInstrument
                ? Engine.Tracks.AddAudio()
                : emptyInstrument
                    ? Engine.Tracks.AddEmptyInstrument()
                    : Engine.Tracks.AddInstrument(Nota.Engine.InstrumentKind.VoltSynth);
            trackId = tr.Id;
            if (isInstrument) tr.Clips.AddMidi(0.0, 4.0);
            Timeline.PlaceNewTrack(trackId, anchorTrackId);
        }
        finally { Engine.History.EndGroup(); }
        if (isInstrument && !emptyInstrument) RecordTrackInstrument(trackId);
        Timeline.Refresh();
        Timeline.RevealTrack(trackId);   // scrolled into view, not left below the pinned returns
        if (anchorTrackId > 0) Timeline.Select(trackId, -1);   // show where it landed
        _session?.Refresh();
        if (_modular?.IsVisible == true) _modular.Refresh();   // new track shows in the graph/sidebar
        _vm.StatusText = emptyInstrument
            ? Loc.F("main.empty_instrument_track", trackId)
            : isInstrument
                ? Loc.F("main.instrument_track_synth", trackId)
                : Loc.F("main.audio_track_arm_it_and", trackId);
    }

    private void OnAddReturnClicked(object? sender, RoutedEventArgs e)
    {
        if (_vm is null) return;
        var ret = Engine.Tracks.AddReturn();
        if (ret is null) { _vm.StatusText = Loc.T("main.all_return_buses_are_in"); return; }
        int trackId = ret.Id;
        Timeline.Refresh();
        if (DetailBody.Content == _deviceChain) _deviceChain?.Refresh(); // new bus -> Sends section
        _session?.Refresh();   // mini-mixer send controls follow the return count
        if (_modular?.IsVisible == true) _modular.Refresh();
        int bus = Engine.Tracks.GetReturnIndex(trackId);
        _vm.StatusText = Loc.F("main.return_added_add_an_effect", bus + 1);
    }

    // --- Session view (M5) --------------------------------------------------

    private enum MainView { Arrangement, Session, Modular }

    private void OnShowArrangement(object? sender, RoutedEventArgs e) => SetView(MainView.Arrangement);
    private void OnShowSession(object? sender, RoutedEventArgs e) => SetView(MainView.Session);
    private void OnShowModular(object? sender, RoutedEventArgs e) => SetView(MainView.Modular);

    private void SetView(MainView view)
    {
        if (_session is null || _modular is null) return;
        if (view == MainView.Modular && _modularWindow is { } floating) { floating.Activate(); _modular.Focus(); return; }
        SetDetailMaximized(false);   // a view picked is a view to see
        bool session = view == MainView.Session, modular = view == MainView.Modular;
        // Modular keeps the arrangement's header column beside its canvas (specs/095).
        Timeline.HeadersOnly = modular;
        Timeline.IsVisible = view == MainView.Arrangement;
        FitModularBesideHeaders();   // in Modular: the column, unless Global view is up
        Browser.SetModularContext(modular);
        _session.IsVisible = session;
        _modular.IsVisible = modular || _modularWindow is not null;
        ArrangeBtn.IsChecked = view == MainView.Arrangement;
        SessionBtn.IsChecked = session;
        ModularBtn.IsChecked = modular;
        PlayBtn.Classes.Set("session", session);   // play button turns green in Session (1c)
        if (session) _session.Refresh();
        if (modular)
        {
            int t = Timeline.SelectedTrackId > 0 ? Timeline.SelectedTrackId : LastInstrumentTrack();
            if (t <= 0 || t == Engine.Tracks.Master.Id) t = _modular.FirstPatchableTrack();   // after opening a project nothing is selected (F3)
            _modular.Show(t);                                   // Show(-1) still shows the empty state
        }
        SyncClipTab();   // Clip tab availability is per-context (arrangement vs session)
    }

    /// <summary>The arrangement is the shown view — not just its header column in Modular.</summary>
    private bool ArrangementShown => Timeline.IsVisible && !Timeline.HeadersOnly;

    // Modular's canvas sits beside the header column, on the side the column takes.
    private void FitModularBesideHeaders()
    {
        if (_modular is null) return;
        // Track view shows the header column beside the canvas; Global view hides it (the
        // islands are the tracks) and gives the canvas the whole width.
        bool column = _modularWindow is null && Timeline.HeadersOnly && !_modular.IsGlobal;
        if (Timeline.HeadersOnly) Timeline.IsVisible = column;
        double w = column ? Timeline.HeaderColumnWidth : 0;
        _modular.Margin = Timeline.HeadersOnRight ? new Thickness(0, 0, w, 0) : new Thickness(w, 0, 0, 0);
    }

    // Show in Modular (a track menu, specs/095): Modular, Track view, that track's graph.
    private void ShowInModular(int trackId)
    {
        if (_modular is null || trackId <= 0) return;
        SetView(MainView.Modular);
        if (Timeline.SelectedTrackId != trackId) Timeline.SelectTrackFromOutside(trackId);
        _modular.ShowTrack(trackId);
    }

    private void OnPickProjectKey(object? sender, RoutedEventArgs e) => PickProjectKey(KeyChip);

    /// <summary>The project-key picker, under the KEY cell — or under ⋯ when the cell is shed (#520).</summary>
    private void PickProjectKey(Control anchor)
    {
        if (_vm is null) return;
        KeyPicker.Show(anchor, _vm.Transport.Key, Loc.T("main.no_key"), k =>
        {
            _vm.Transport.KeyCode = k?.Code ?? -1;
            _vm.StatusText = k is { } key ? Loc.F("main.project_key", key.Long) : Loc.T("main.no_project_key");
        });
    }

    // The KEY cell reads "—" in tertiary ink until a key is set.
    private void ShowProjectKey()
    {
        var k = _vm?.Transport.Key;
        KeyLabel.Text = k?.Short ?? "\u2014";
        KeyLabel.BindResource(TextBlock.ForegroundProperty, k is null ? "Brush.TextTertiary" : "Brush.TextPrimary");
    }

    private void OnMetronomeContext(object? sender, ContextRequestedEventArgs e)
    {
        e.Handled = true;
        ShowMetronomeEditor();
    }

    // The transport meter shows DSP load (what predicts dropouts); its tooltip adds the whole
    // process's CPU in the platform monitor's own scale (issue #54). Refreshed from the
    // transport tick, at most once a second.
    private Action? _cpuTipTick;
    private Func<DspMonitor>? _createMonitor;

    private void SetUpCpuTip(Nota.Engine.Engine engine)
    {
        var services = App.Services;
        var cpu = services.GetRequiredService<IProcessCpu>();
        _createMonitor = () => new DspMonitor(engine.Diagnostics, engine.Audio, cpu,
            services.GetRequiredService<ISystemUsageReader>(), () => _commands.Run("prefs.audio"));
        bool wholeMachine = ProcessCpuScale.WholeMachine;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var next = TimeSpan.Zero;
        string? shown = null;
        _cpuTipTick = () =>
        {
            if (clock.Elapsed < next) return;
            next = clock.Elapsed + TimeSpan.FromSeconds(1);
            double dsp = Math.Clamp(engine.Diagnostics.CpuLoad, 0, 1) * 100;
            string proc = cpu.CorePercent() is { } core
                ? NotaNum.Unit(ProcessCpuScale.ToDisplay(core, cpu.LogicalCpus, wholeMachine), "0", "%")
                  + " " + ProcessCpuScale.Unit(wholeMachine)
                : Loc.T("main.measuring");
            string tip = Loc.F("main.dsp_load_of_the_audio", NotaNum.Unit(dsp, "0", "%")) + "\n"
                + Loc.F("main.nota_process_cpu_audio_interface", proc);
            if (tip != shown) ToolTip.SetTip(CpuMeter, shown = tip);   // re-set only when it changed (#66)
        };
        _cpuTipTick();
    }

    /// <summary>A master-gain fader: the transport bar's, and the one in the ⋯ menu while the
    /// master strip is shed (#520). One undo step per drag (specs/009); double-click the dB
    /// written in it (or ⌥-click anywhere) to type the gain, elsewhere to reset to 0 dB.</summary>
    private static MiniFader CreateMasterFader(MainWindowViewModel vm)
    {
        var fader = new MiniFader((double)vm.Transport.MasterVolume) { Volume = true, Default = 1.0, Text = v => NotaNum.GainDb(v) };
        var undo = new MixGesture(vm.Engine.Mixer, Nota.Engine.MixGestureTarget.Master);
        fader.GestureBegin += undo.Begin;
        fader.GestureEnd += undo.End;
        Action<double> set = v => vm.Transport.MasterVolume = v;
        fader.ValueChanged += v => undo.Change(v, set);
        ValueEntry.Attach(fader, fader.EntryField(Loc.T("main.master_volume"), v => NotaNum.GainDb(v)));
        return fader;
    }

    private readonly TapTempo _tap = new();
    private readonly System.Diagnostics.Stopwatch _tapClock = System.Diagnostics.Stopwatch.StartNew();
    private DispatcherTimer? _tapIdle;

    private void OnTapTempo(object? sender, RoutedEventArgs e) => TapTempoBeat();

    // One beat of tap tempo, from the TAP cell or the palette. The tempo follows from the
    // second tap on; the dots fill 1–4 and wrap, and clear once the series times out.
    private void TapTempoBeat()
    {
        if (_vm is null) return;
        double? bpm = _tap.Tap(_tapClock.Elapsed.TotalMilliseconds);
        if (bpm is { } b)
        {
            _vm.Transport.Bpm = (decimal)b;
            _vm.StatusText = Loc.F("main.tempo_bpm_tapped", NotaNum.Bpm(b));
        }
        ShowTapDots(_tap.Count);
        _tapIdle ??= new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        _tapIdle.Tick -= OnTapIdle;
        _tapIdle.Tick += OnTapIdle;
        _tapIdle.Stop();
        _tapIdle.Start();
    }

    private void OnTapIdle(object? sender, EventArgs e)
    {
        _tapIdle?.Stop();
        _tap.Reset();
        ShowTapDots(0);
    }

    private void ShowTapDots(int taps)
    {
        int lit = taps == 0 ? 0 : (taps - 1) % TapDots.Children.Count + 1;
        for (int i = 0; i < TapDots.Children.Count; i++)
            ((Ellipse)TapDots.Children[i]).BindResource(Shape.FillProperty, i < lit ? "Brush.Accent" : "Brush.BorderStrong");
    }

    // A launched scene may carry its own tempo / signature; the engine applies it on the
    // scene's start boundary and the transport follows here.
    private void SyncSceneTempo()
    {
        if (_vm is null || !Engine.Session.TakeSceneTempoChange(out double bpm, out int num, out int den)) return;
        if (bpm > 0) _vm.Transport.SetSceneBpm(bpm);
        if (num > 0 && den > 0) { _vm.Transport.TimeSigNumerator = num; _vm.Transport.TimeSigDenominator = den; }
    }

    // Snap a dragged denominator to the nearest musical power of two (1/2/4/8/16).
    private static int NearestPow2(double v)
    {
        int best = 4; double bd = double.MaxValue;
        foreach (int o in new[] { 1, 2, 4, 8, 16 })
        { double d = System.Math.Abs(o - v); if (d < bd) { bd = d; best = o; } }
        return best;
    }

    // Click the position readout to flip bars.beats ↔ minutes:seconds.
    private void OnTogglePositionDisplay(object? sender, Avalonia.Input.PointerPressedEventArgs e)
    {
        _vm?.Transport.ToggleTimeDisplay();
        e.Handled = true;
    }

    // Follow: keep the Arrangement and Piano Roll scrolling with the playhead. The bar
    // button and View ▸ Follow playhead are two faces of one state, so both land here.
    // A click on a paused Follow picks it up again rather than turning it off.
    private void OnToggleFollow(object? sender, RoutedEventArgs e)
    {
        if (Timeline.FollowSuspended && FollowBtn.IsChecked != true) FollowBtn.IsChecked = true;
        SetFollowPlayhead(FollowBtn.IsChecked == true);
    }

    internal void SetFollowPlayhead(bool on)
    {
        Timeline.FollowPlayhead = on;
        if (FollowBtn.IsChecked != on) FollowBtn.IsChecked = on;
        // The View-menu twin lives in the native menu, which has no generated field —
        // look it up once by the header declared in MainWindow.axaml.
        _followMenuItem ??= MenuItemFor("view.follow");
        if (_followMenuItem is not null) _followMenuItem.IsChecked = on;
        if (on) Timeline.RecenterOnPlayhead();   // jump to the cursor now
        if (_vm is { } vm)
        {
            UpdateArrangementRollPlayhead(vm.Engine.Transport.PositionBeats, vm.Engine.Transport.IsPlaying, reveal: on);
            vm.StatusText = on ? Loc.T("main.following_the_playhead") : Loc.T("main.follow_playhead_off");
        }
    }

    private NativeMenuItem? _followMenuItem;

    private void OnNoteColorModeChanged()
    {
        if (_vm is null) return;
        _vm.Settings.Current.PianoRollNoteColorByArticulation = PianoRollView.NoteColorByArticulation;
        _vm.Settings.Save();
    }

    private static void OnDeactivatedReleaseTools(object? sender, EventArgs e) => ClipToolKeys.Release();

    private void OnClipPanelPrefsChanged()
    {
        if (_vm is null) return;
        ClipPanelPrefs.Store(_vm.Settings.Current);
        ClipToolPrefs.Store(_vm.Settings.Current);
        _vm.Settings.Save();
    }

    private void OnAuditionToggled()
    {
        if (_vm is null) return;
        _vm.Settings.Current.PianoRollAudition = PianoRollView.AuditionEnabled;
        _vm.Settings.Save();
        _vm.StatusText = PianoRollView.AuditionEnabled ? Loc.T("main.note_audition_on") : Loc.T("main.note_audition_off");
    }

    // Show playhead (#105, P / View menu / the ruler's off-screen arrow): a one-shot scroll
    // to the playhead that also picks up a paused Follow.
    private void ShowPlayhead()
    {
        bool resumed = Timeline.FollowPlayhead && Timeline.FollowSuspended;
        Timeline.RevealPlayhead();
        if (_vm is { } vm && Timeline.FollowPlayhead)
        {
            UpdateArrangementRollPlayhead(vm.Engine.Transport.PositionBeats, vm.Engine.Transport.IsPlaying, reveal: true);
            if (resumed) vm.StatusText = Loc.T("main.following_the_playhead");
        }
    }

    // Follow pauses when the lanes are scrolled away during playback (#105); the Follow
    // button dims to say so and the status bar says how to pick it up again.
    // Repaint every arm button once the click that disarmed the others has finished (the
    // views rebuild the very header the click landed on).
    private void OnArmsChanged() => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
    {
        Timeline.Refresh();
        _session?.Refresh();
        _mixer?.Refresh();
    });

    // Cue keys show only while a Cue output is set (or a track is in Cue). The setup is pushed
    // on every audio restart, so rebuild the views only when that actually changes.
    private bool _cueKeysShown;
    private void OnOutputSetupChanged() => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
    {
        if (_vm is null) return;
        bool shown = CueKey.Shown(_vm.Engine.Audio, _vm.Engine.Tracks);
        if (_cueKeysShown == shown) return;
        _cueKeysShown = shown;
        Timeline.Refresh();
        _session?.Refresh();
        _mixer?.Refresh();
        _trackInspector?.Reload();
    });

    private void OnFollowSuspendedChanged()
    {
        bool paused = Timeline.FollowSuspended;
        FollowBtn.Classes.Set("paused", paused);
        ToolTip.SetTip(FollowBtn, paused
            ? Loc.T("main.follow_is_paused_while_you")
            : Loc.T("main.follow_playhead_in_arrangement_and_piano_roll"));
        if (paused && _vm is not null) _vm.StatusText = Loc.T("main.follow_paused_press_p_to");
    }

    private static NativeMenuItem? FindMenuItem(NativeMenu? menu, string header)
    {
        if (menu is null) return null;
        foreach (var item in menu.Items)
        {
            if (item is not NativeMenuItem mi) continue;
            if (mi.Header == header) return mi;
            if (FindMenuItem(mi.Menu, header) is { } found) return found;
        }
        return null;
    }

    // Snap on/off: the latch you reach for to nudge something off-grid for a while. The
    // same switch as ⌘4 and the grid menu's "Snap to grid" (EditorGrids.Arrangement.SnapOn).
    private void OnToggleSnapEnabled(object? sender, RoutedEventArgs e) => SetSnapEnabled(SnapToggle.IsChecked == true);

    /// <summary>Snap on/off — the magnet, and its entry in the ⋯ menu while the magnet is shed.</summary>
    private void SetSnapEnabled(bool on)
    {
        var grids = EditorGrids.Shared;
        grids.Set(EditorKind.Arrangement, grids.Get(EditorKind.Arrangement) with { SnapOn = on });
        if (_vm is not null) _vm.StatusText = on ? Loc.T("main.snap_on") : Loc.T("main.snap_off_clips_position_freely");
    }

    // The toolbar GRID cell and the magnet follow the arrangement's grid wherever it changes
    // (zoom, the menu, ⌘1–⌘5).
    private void InitSnapGrid()
    {
        var chip = _snapChip = Nota.App.SnapChip.Attach(SnapChip, SnapLabel, SnapCaption, EditorKind.Arrangement, () => Timeline.SnapGridState);
        Timeline.GridChanged += chip.Refresh;
        void SyncLatch() => SnapToggle.IsChecked = EditorGrids.Shared.Get(EditorKind.Arrangement).SnapOn;
        var grids = EditorGrids.Shared;
        _bindings.Listen<Action<EditorKind>>(k => { if (k == EditorKind.Arrangement) SyncLatch(); }, h => grids.Changed += h, h => grids.Changed -= h);
        SyncLatch();
    }

    /// <summary>Whether MIDI Learn is armed — device cards with their own Learn button
    /// (Nota Arp) mirror it.</summary>
    internal bool MidiLearnArmed => _learn?.Armed == true;

    /// <summary>Flip MIDI Learn exactly as the transport-bar button does.</summary>
    internal void ToggleMidiLearn()
    {
        MidiLearnBtn.IsChecked = MidiLearnBtn.IsChecked != true;
        OnToggleMidiLearn(MidiLearnBtn, new RoutedEventArgs());
    }

    // MIDI Learn: arm/disarm the overlay and reveal the mappings tab so the user
    // can see what they're binding.
    private void OnToggleMidiLearn(object? sender, RoutedEventArgs e)
    {
        if (_learn is null) return;
        bool on = MidiLearnBtn.IsChecked == true;
        _learn.Armed = on;
        if (on) Browser.ShowMidiMap();
    }

    // The Automation button only shows/edits the lanes: there are no record modes.
    // Recording is contextual — with the transport record engaged, moving a control
    // writes its lane (a mouse gesture stops on release, a hardware control latches).
    private void OnToggleMeterTrackButton(object? sender, RoutedEventArgs e) =>
        _commands.Run("view.toggleMeterTrack");

    private void OnToggleAutomation(object? sender, RoutedEventArgs e)
        => Timeline.AutomationMode = AutomationToggle.IsChecked == true;

    /// <summary>Hand every lane a hand-moved control took over back to playback (M9-C).</summary>
    private void OnReenableAutomation(object? sender, RoutedEventArgs e) => _automationUi?.ReenableAll();

    // MIDI input activity: the dot on the MIDI button lights for ~250ms whenever the
    // learn service drains a control event, so a controller that is connected but silent
    // (wrong port, wrong channel) is visible without opening the mappings tab.
    private long _midiSeenCount;
    private DateTime _midiLastSeen = DateTime.MinValue;

    private void SyncMidiDot()
    {
        if (_learn is null) return;
        long n = _learn.EventCount;
        if (n != _midiSeenCount) { _midiSeenCount = n; _midiLastSeen = DateTime.UtcNow; }
        bool lit = (DateTime.UtcNow - _midiLastSeen).TotalMilliseconds < 250;
        var want = lit ? NotaPalette.Success : NotaPalette.BorderStrong;
        if (!ReferenceEquals(MidiDot.Fill, want)) MidiDot.Fill = want;
    }

    /// <summary>Show the "Re-enable Automation" chip while any lane is overridden. Called
    /// from the ~30 Hz tick; the engine query is a cheap flag read.</summary>
    internal void SyncReenableAutomation() => _automationUi?.Sync();
}
