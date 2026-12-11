// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// M4.1-A: root view model. Owns the playhead and autosave clocks and
// exposes child VMs. As later sub-steps land, more of the window (arrangement,
// browser, device chain) moves under here; for now the arrangement/toolbar/
// keyboard stay in code-behind but drive the engine via this VM.

using CommunityToolkit.Mvvm.ComponentModel;
using Nota.Application;
using Nota.Application.Localization;
using Nota.Engine;

namespace Nota.Presentation;

public sealed partial class MainWindowViewModel : ObservableObject, IDisposable
{
    private readonly IPeriodicTimer _clock;
    private readonly IPeriodicTimer _autosave;
    private readonly ILogSink _log;
    private int _lastXrunCount;
    private readonly DropoutCounter _dropouts = new();

    public Nota.Engine.Engine LiveEngine { get; }
    public IAudioEngine Engine { get; }
    public TransportViewModel Transport { get; }
    public BrowserViewModel Browser { get; }
    public ISettingsService Settings { get; }

    /// <summary>Fired ~30 Hz with the playhead position in beats.</summary>
    public event Action<double>? PlayheadUpdated;
    /// <summary>Fired ~30 Hz only while recording (to refresh captured notes).</summary>
    public event Action? RecordingTick;
    /// <summary>Fired every ~30 s so the window can autosave a crash-recovery snapshot (M7-7).</summary>
    public event Action? AutosaveRequested;
    /// <summary>Version history was just turned off in Settings: the window erases the open
    /// project's history.</summary>
    public event Action? VersionHistoryTurnedOff;
    /// <summary>The audio driver restarted (or fell back) on its own, after a device event, or
    /// the status bar changed the buffer: an open Settings ▸ Audio pane re-reads the driver's
    /// buffer, latency and channels.</summary>
    public event Action? AudioDeviceRestarted;
    /// <summary>The backend restarted through <see cref="ApplyAudioSettings"/>, by any path (Settings,
    /// the buffer menu, a driver event): the device it opened may be another one (a new system
    /// default), so the app re-reads that device's input setup (specs/086).</summary>
    public event Action? AudioApplied;

    /// <summary>Turns version history on or off and persists it. Turning it off (the caller has
    /// confirmed) erases the open project's history; other projects lose theirs on their next save.</summary>
    public void SetKeepVersionHistory(bool on)
    {
        if (Settings.Current.KeepVersionHistory == on) return;
        Settings.Current.KeepVersionHistory = on;
        Settings.Save();
        if (!on) VersionHistoryTurnedOff?.Invoke();
    }

    [ObservableProperty] private string _engineInfo = "";
    /// <summary>The status bar's dropout count (#271): "1 dropout", "3 dropouts".</summary>
    [ObservableProperty] private string _dropoutText = DropoutCounter.Text(0);
    /// <summary>At least one dropout since the device started or the count was reset; the
    /// status bar shows the count only then.</summary>
    [ObservableProperty] private bool _hasDropouts;
    [ObservableProperty] private string _statusText = "";
    [ObservableProperty] private ToolbarSide _toolbarSide = ToolbarSide.Left;

    // Background-operation strip in the status bar (see MainWindow.RunBackgroundAsync).
    // Visible only while BackgroundBusy; Progress is 0..100, or Indeterminate when the
    // phase length isn't known yet.
    [ObservableProperty] private bool _backgroundBusy;
    [ObservableProperty] private string _backgroundLabel = "";
    [ObservableProperty] private double _backgroundProgress;
    [ObservableProperty] private bool _backgroundIndeterminate = true;

    /// <summary>
    /// When true, the playhead clock stops touching the engine. Set during
    /// offline export (M6-4) so the render thread has exclusive engine access
    /// while the audio backend is stopped. While it is true no hosted plug-in attaches
    /// (the clock services loads), so a render starts with <see cref="TryBeginRenderAsync"/>
    /// (specs/113).
    /// </summary>
    public bool SuspendEnginePolling { get; set; }

    // A render (export, freeze, bounce) holds the engine from before it settles plug-in loads
    // until it finishes, so a second one can't start while the first still waits.
    private TaskCompletionSource? _activeRender;
    private bool _closing;

    /// <summary>
    /// Starts a render (export, freeze, bounce): reserves the engine, settles hosted plug-ins
    /// still loading (<see cref="SettlePluginLoadsAsync"/>), then suspends the clock. False when
    /// another render holds the engine (it may still be waiting for plug-ins, before its
    /// progress dialog opens); the caller then does nothing. Every true is paired with
    /// <see cref="EndRender"/> once the render is over.
    /// </summary>
    public async Task<bool> TryBeginRenderAsync()
    {
        if (_closing || _activeRender is not null) return false;
        _activeRender = new(TaskCreationOptions.RunContinuationsAsynchronously);
        await SettlePluginLoadsAsync();
        SuspendEnginePolling = true;
        return true;
    }

    /// <summary>Ends a render <see cref="TryBeginRenderAsync"/> started: the clock runs again.</summary>
    public void EndRender()
    {
        SuspendEnginePolling = false;
        var render = _activeRender;
        _activeRender = null;
        render?.TrySetResult();
    }

    /// <summary>Prevent new renders and wait for an existing render to release the engine.</summary>
    public Task QuiesceAsync()
    {
        _closing = true;
        Dispose();
        return _activeRender?.Task ?? Task.CompletedTask;
    }

    /// <summary>
    /// A render is about to own the engine: give hosted plug-ins still loading a bounded chance
    /// to land (up to 10 s), so the render hears them throughout. It awaits between service
    /// ticks, so the window keeps drawing and a plug-in's own licence dialog can be answered
    /// meanwhile. Any that don't make it stay as they are (pass-through / silent) for the whole
    /// render, and the status bar says so.
    /// </summary>
    private async Task SettlePluginLoadsAsync()
    {
        try
        {
            int left = LiveEngine.WaitForPluginLoads(0); // one service pass; usually nothing is loading
            if (left == 0) return;
            string before = StatusText;
            StatusText = Loc.T("main.waiting_for_plugins_render");
            var until = DateTime.UtcNow.AddSeconds(10);
            while (left > 0 && DateTime.UtcNow < until)
            {
                await Task.Delay(33);
                left = LiveEngine.WaitForPluginLoads(0);
            }
            if (left > 0)
            {
                _log.Warn($"{left} plug-in(s) still loading when a render started");
                StatusText = Loc.Plural("main.plugins_still_loading_render", left);
            }
            else if (StatusText == Loc.T("main.waiting_for_plugins_render")) StatusText = before;
        }
        catch (Exception ex) { _log.Error("Couldn't settle plug-in loads before a render", ex); }
    }

    public MainWindowViewModel(Nota.Engine.Engine liveEngine, IAudioEngine engine, TransportViewModel transport,
                               BrowserViewModel browser, ISettingsService settings,
                               IPeriodicTimerFactory timers, EngineBuildInfo build,
                               ILogSink log)
    {
        LiveEngine = liveEngine;
        Engine = engine;
        Transport = transport;
        Browser = browser;
        Settings = settings;
        _log = log;

        // No output must not stop Nota from opening (#243): the engine falls back to a silent
        // device, and if even that fails the app still starts, with audio off.
        try { LiveEngine.Audio.Start(); }
        catch (EngineException ex) { _log.Error("The audio engine couldn't start", ex); }
        LiveEngine.Transport.SetBpm(120);
        LiveEngine.Transport.SetTimeSignature(4, 4);
        UpdateEngineInfo();
        _log.Info($"Engine started · {LiveEngine.Audio.SampleRate:0}\u2009Hz");
        if (NoAudioOutput is { } why) { _log.Warn(why); StatusText = why; }
        else if (AsioFallbackStatus() is { } asio) { _log.Warn(asio); StatusText = asio; }

        Transport.Message += m => { if (m.Length > 0) StatusText = m; };

        ApplyToolbarSide();
        Settings.Changed += ApplyToolbarSide;

        _clock = timers.Create(TimeSpan.FromMilliseconds(33), OnTick);
        _clock.Start();

        // Crash-recovery autosave (M7-7): the window captures + writes a snapshot,
        // gated by a manifest diff so idle sessions don't churn the disk.
        _autosave = timers.Create(TimeSpan.FromSeconds(30), OnAutosaveTick);
        _autosave.Start();
    }

    private void ApplyToolbarSide() => ToolbarSide = Settings.Current.ToolbarSide;

    private void OnTick()
    {
        if (SuspendEnginePolling) return; // export in progress — render thread owns the engine
        // Hosted plug-ins load their binary off the UI thread (#979, specs/113); this attaches the
        // loaded ones and flags overdue ones. Device cards follow the state themselves.
        try { LiveEngine.ServicePluginLoads(); }
        catch (Exception ex) { _log.Error("Plug-in load service failed", ex); }
        LiveEngine.Poll(); // materialise recorded notes
        Transport.Tick();
        PlayheadUpdated?.Invoke(LiveEngine.Transport.PositionBeats);
        if (LiveEngine.Recorder.IsRecording) RecordingTick?.Invoke();
        ReportDropouts();
        if (_applyAfterPanel && !LiveEngine.Audio.IsAsioControlPanelOpen) { _applyAfterPanel = false; ApplyAudioSettings(); AudioDeviceRestarted?.Invoke(); }
        PollAudioDevice();
    }

    // A settings change made while the ASIO driver's panel was open, applied once it closes.
    private bool _applyAfterPanel;

    /// <summary>The sample rate the ASIO driver refused at the last apply (0 = none).</summary>
    public double RefusedSampleRate { get; private set; }

    // The ASIO driver asked for a restart (its buffer size, rate or latencies changed in its
    // own panel) or stopped calling back (specs/049, FR-009/FR-011). Restart through the one
    // apply path — which falls back to WASAPI if the driver won't start — and carry on
    // playing from the same spot. Never restarted from inside a driver callback.
    private void PollAudioDevice()
    {
        var ev = LiveEngine.Audio.PollDeviceEvent();
        if (ev == AudioIoEvent.None) return;
        bool wasPlaying = LiveEngine.Transport.IsPlaying && !LiveEngine.Recorder.IsRecording;
        double position = LiveEngine.Transport.PositionBeats;
        _log.Info(ev == AudioIoEvent.ResetRequested ? "Audio driver asked for a reset" : "Audio driver stopped responding");
        ApplyAudioSettings();
        if (ev == AudioIoEvent.ResetRequested && LiveEngine.Audio.ActiveBackend == AudioBackend.Asio)
            StatusText = Loc.F("main.audio_driver_settings_changed_frames", LiveEngine.Audio.NegotiatedBufferFrames);
        if (wasPlaying && LiveEngine.Audio.IsRunning)
        {
            LiveEngine.Transport.Seek(position);
            LiveEngine.Transport.Play();
        }
        AudioDeviceRestarted?.Invoke();
    }

    private void OnAutosaveTick()
    {
        if (!SuspendEnginePolling && LiveEngine.Tracks.Count > 0) AutosaveRequested?.Invoke();
    }

    // Surface any new audio dropouts (M7-8): log to stderr, count them in the status bar
    // (#271) and show a non-fatal status message. Playback is never interrupted — the
    // counter is passive.
    private void ReportDropouts()
    {
        int count = LiveEngine.Diagnostics.XrunCount;
        if (count <= _lastXrunCount) return;
        _lastXrunCount = count;
        Console.Error.WriteLine($"[xrun] audio dropout #{count} at {DateTime.Now:o}");
        _log.Warn($"Audio dropout #{count}");
        if (!_dropouts.Observe(count)) return;   // all from before the last reset: logged only
        ShowDropouts();
        StatusText = Loc.F("main.audio_dropout", _dropouts.Count);
    }

    /// <summary>Count dropouts from zero again (#271): a click on the status bar's counter,
    /// and every device (re)start — a new device, rate or buffer is a fresh measurement.
    /// The log still gets every dropout.</summary>
    public void ResetDropouts()
    {
        _dropouts.Reset(LiveEngine.Diagnostics.XrunCount);
        ShowDropouts();
    }

    private void ShowDropouts()
    {
        DropoutText = DropoutCounter.Text(_dropouts.Count);
        HasDropouts = _dropouts.Count > 0;
    }

    /// <summary>
    /// Applies staged audio-device settings (M7-1): stops the playhead clock
    /// touching the engine, restarts the backend on the new device/rate/buffer,
    /// then resumes. Returns the negotiated status text; sets StatusText too.
    /// </summary>
    public string ApplyAudioSettings()
    {
        // The driver's thread is inside its own (modal) panel: restarting now would wait on it
        // and freeze the UI. Apply when the panel closes; the tick picks it up.
        if (LiveEngine.Audio.IsAsioControlPanelOpen)
        {
            _applyAfterPanel = true;
            RefusedSampleRate = 0;   // the old refusal no longer answers this new request
            StatusText = Loc.T("main.close_the_drivers_settings_window");
            return StatusText;
        }

        // Don't restart the backend mid-playback.
        if (LiveEngine.Transport.IsPlaying) Transport.PlayStopCommand.Execute(null);

        double askedRate = LiveEngine.Audio.GetConfiguration().SampleRate;
        SuspendEnginePolling = true;
        try
        {
            LiveEngine.Audio.ApplySettings();
        }
        catch (EngineException ex)
        {
            _log.Error("Audio device apply failed", ex);
            StatusText = Loc.F("main.audio_device_error", ex.Message);
            return StatusText;
        }
        finally
        {
            SuspendEnginePolling = false;
        }
        AudioApplied?.Invoke();

        // The engine drops a rate the ASIO driver refused (back to device default). Remember
        // it here, so Settings can say why — also when the apply waited for the driver's panel.
        RefusedSampleRate = askedRate > 0 && LiveEngine.Audio.ActiveBackend == AudioBackend.Asio
                            && LiveEngine.Audio.GetConfiguration().SampleRate == 0 ? askedRate : 0;
        UpdateEngineInfo();
        ResetDropouts();
        int buf = LiveEngine.Audio.NegotiatedBufferFrames;
        _log.Info($"Audio applied · {LiveEngine.Audio.NegotiatedSampleRate:0}\u2009Hz · {buf} frames");
        if (NoAudioOutput is { } why)
        {
            _log.Warn(why);
            StatusText = why;
            return StatusText;
        }
        if (AsioFallbackStatus() is { } asio)
        {
            _log.Warn(asio);
            StatusText = asio;
            return StatusText;
        }
        if (LiveEngine.Audio.ActiveBackend == AudioBackend.Asio)
        {
            StatusText = Loc.F("main.audio_asio_hz_frames", AsioDriverName(), LiveEngine.Audio.NegotiatedSampleRate, buf);
            return StatusText;
        }
        bool fallback = LiveEngine.Audio.ExclusiveFallback;
        if (fallback)
        {
            _log.Warn("WASAPI exclusive mode refused — fell back to shared");
            StatusText = Loc.T("main.wasapi_exclusive_unavailable_using_shared");
            return StatusText;
        }
        StatusText = buf > 0
            ? Loc.F("main.audio_hz_frames", LiveEngine.Audio.NegotiatedSampleRate, buf)
            : Loc.F("main.audio_hz", LiveEngine.Audio.NegotiatedSampleRate);
        return StatusText;
    }

    private void UpdateEngineInfo()
    {
        double sr = LiveEngine.Audio.NegotiatedSampleRate > 0 ? LiveEngine.Audio.NegotiatedSampleRate : LiveEngine.Audio.SampleRate;
        // The silent stand-in (no output opened) is "running" but negotiated nothing.
        EngineInfo = AudioFormatStatus.Text(sr, LiveEngine.Audio.IsRunning && !LiveEngine.Audio.SilentFallback ? LiveEngine.Audio.NegotiatedBufferFrames : 0);
    }

    /// <summary>Who sets the running device's buffer: Nota, the ASIO driver, or the device
    /// itself in WASAPI exclusive mode. An ASIO start that fell back to WASAPI is shared mode,
    /// even when exclusive is still saved.</summary>
    public BufferOwner BufferOwner => AudioFormatStatus.Owner(
        LiveEngine.Audio.ActiveBackend == AudioBackend.Asio,
        AudioFormatStatus.ExclusiveIsRunning(
            OperatingSystem.IsWindows(),
            LiveEngine.Audio.Backend == AudioBackend.Asio,
            LiveEngine.Audio.ActiveBackend == AudioBackend.Asio,
            LiveEngine.Audio.GetConfiguration().WasapiExclusive,
            LiveEngine.Audio.ExclusiveFallback));

    /// <summary>The status bar's buffer menu (#373): stage the size (0 = device default), restart
    /// the backend on it, carry on playing from the same spot, and let an open Settings ▸ Audio
    /// pane re-read it. A no-op while recording — the menu disables the sizes, and this guards a
    /// take that started from elsewhere while the menu stayed open.</summary>
    public void SetAudioBufferFrames(int frames)
    {
        if (LiveEngine.Recorder.IsRecording) return;
        bool wasPlaying = LiveEngine.Transport.IsPlaying;
        double position = LiveEngine.Transport.PositionBeats;
        LiveEngine.Audio.SetBufferFrames(frames);
        ApplyAudioSettings();
        if (wasPlaying && LiveEngine.Audio.IsRunning)
        {
            LiveEngine.Transport.Seek(position);
            LiveEngine.Transport.Play();
        }
        AudioDeviceRestarted?.Invoke();
    }

    /// <summary>The ASIO driver chosen in Settings couldn't start and WASAPI runs instead
    /// (FR-011): the status line naming the driver and the reason, else null.</summary>
    public string? AsioFallbackStatus()
    {
        if (LiveEngine.Audio.Backend != AudioBackend.Asio || LiveEngine.Audio.ActiveBackend == AudioBackend.Asio) return null;
        string reason = LiveEngine.Audio.FallbackReason;
        if (reason.Length > 0) reason = char.ToUpperInvariant(reason[0]) + reason[1..] + ".";
        return Loc.F("main.asio_driver_couldnt_start_using", AsioDriverName(), reason).TrimEnd();
    }

    /// <summary>Display name of the staged ASIO driver (the first installed when none is staged).</summary>
    public string AsioDriverName()
    {
        var drivers = AudioIo.GetAsioDrivers();
        string id = LiveEngine.Audio.AsioDriver;
        foreach (var d in drivers)
            if (string.Equals(d.Uid, id, StringComparison.OrdinalIgnoreCase)) return d.Name;
        return id.Length == 0 && drivers.Count > 0 ? drivers[0].Name : "ASIO";
    }

    /// <summary>Why nothing is heard when no output device opened (the engine runs silently
    /// or not at all), else null.</summary>
    public string? NoAudioOutput
        => !LiveEngine.Audio.IsRunning ? Loc.T("main.no_audio_output_could_be_opened_outputs")
         : LiveEngine.Audio.SilentFallback ? Loc.T("main.no_audio_output_device_opened_outputs")
         : null;

    /// <summary>
    /// Applies staged MIDI-input settings (M7-2). Lighter than audio: only the
    /// CoreMIDI port is reconnected, the audio backend keeps running, so no
    /// polling suspension is needed.
    /// </summary>
    public void ApplyMidiSettings()
    {
        try
        {
            LiveEngine.Midi.ApplySettings();
            _log.Info("MIDI inputs updated");
            StatusText = Loc.T("main.midi_inputs_updated");
        }
        catch (EngineException ex)
        {
            _log.Error("MIDI apply failed", ex);
            StatusText = Loc.F("main.midi_error", ex.Message);
        }
    }

    public void Dispose()
    {
        _clock.Stop();
        _autosave.Stop();
        Settings.Changed -= ApplyToolbarSide;
    }
}
