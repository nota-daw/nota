// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Buffers;
using ManagedEngineException = Nota.Engine.EngineException;
using EnginePanLaw = Nota.Engine.PanLaw;
using EngineStereoMeter = Nota.Engine.StereoMeter;
using EngineClickDestination = Nota.Engine.ClickDestination;
using EngineArrangementSection = Nota.Engine.ArrangementSection;
using EngineMixGestureTarget = Nota.Engine.MixGestureTarget;
using EngineMixTargetKind = Nota.Engine.MixTargetKind;
using EngineStereoMeasure = Nota.Engine.StereoMeasureReading;

namespace Nota.Infrastructure;

/// <summary>
/// Adapts the managed engine to the DAW's engine port.
/// </summary>
public sealed partial class NotaEngine : IAudioEngine
{
    private readonly Nota.Engine.Engine _engine;
    private readonly bool _ownsEngine;
    private readonly SampleProvenance _samples;

    public NotaEngine() : this(new Nota.Engine.Engine()) => _ownsEngine = true;

    public NotaEngine(Nota.Engine.Engine engine, SampleProvenance? samples = null)
    {
        _engine = engine ?? throw new ArgumentNullException(nameof(engine));
        _samples = samples ?? new SampleProvenance(engine);
    }

    public Nota.Engine.Engine RawEngine => _engine;

    /// <summary>Engine library version, e.g. "0.2.5" (src/native/nota.engine/VERSION).</summary>
    public static string Version => Nota.Engine.Engine.Version;

    /// <summary>
    /// Tells the native engine where its per-user data lives (audio.json, midi.json,
    /// plugin catalog). Call once at startup with <c>NotaPaths.DataDir</c>, before
    /// creating the engine handle; <c>null</c>/empty resets to auto-detect.
    /// </summary>
    public static void SetDataDir(string? path)
    {
        try { Nota.Engine.Engine.SetDataDirectory(path); }
        catch (ManagedEngineException error) { throw ToApplicationError(error); }
    }

    /// <summary>Effective native data dir (the override, or what auto-detect resolved).</summary>
    public static string DataDir => Nota.Engine.Engine.DataDirectory;

    /// <summary>Negotiated output sample rate, or 0 if not started.</summary>
    public double SampleRate
    {
        get
        {
            ThrowIfDisposed();
            return _engine.Audio.SampleRate;
        }
    }

    /// <summary>True while the output device is open and the audio thread runs.</summary>
    public bool IsRunning
    {
        get
        {
            ThrowIfDisposed();
            return _engine.Audio.IsRunning;
        }
    }

    /// <summary>Open the default output device and start the audio thread.</summary>
    public void Start()
    {
        InvokeEngine(_engine.Audio.Start);
    }

    /// <summary>Stop the audio thread and close the device.</summary>
    public void Stop()
    {
        InvokeEngine(_engine.Audio.Stop);
    }

    /// <summary>Enable/disable the diagnostic test tone (M0).</summary>
    public void SetTestTone(bool enabled)
    {
        InvokeEngine(() => _engine.Diagnostics.SetTestTone(enabled));
    }

    /// <summary>Set the test tone frequency in Hz (0 &lt; hz ≤ 20000).</summary>
    public void SetFrequency(float hz)
    {
        InvokeEngine(() => _engine.Diagnostics.SetTestToneFrequency(hz));
    }

    // --- Transport ---------------------------------------------------------

    public void Play()
    {
        ThrowIfDisposed();
        try { _engine.Transport.Play(); }
        catch (ManagedEngineException error) { throw ToApplicationError(error); }
    }
    public void PlayWithCountIn() => InvokeEngine(_engine.Transport.PlayWithCountIn);
    public void SetCountIn(int bars) => InvokeEngine(() => _engine.Transport.SetCountIn(Math.Max(0, bars)));
    public double CountInBeats { get { ThrowIfDisposed(); return _engine.Transport.CountInBeats; } }
    public void SetLoopRecordMode(bool replace) => InvokeEngine(() => _engine.Transport.SetLoopRecordingMode(
        replace ? Nota.Engine.LoopRecordingMode.Replace : Nota.Engine.LoopRecordingMode.Overdub));
    public bool LoopRecordReplace
    {
        get { ThrowIfDisposed(); return _engine.Transport.LoopRecordingMode == Nota.Engine.LoopRecordingMode.Replace; }
    }

    public void StopTransport()
    {
        ThrowIfDisposed();
        try { _engine.Transport.Stop(); }
        catch (ManagedEngineException error) { throw ToApplicationError(error); }
    }
    // While the master Tempo lane drives the tempo (specs/099) the engine refuses a transport
    // tempo: a no-op here, so a scene launch or a stale field echo never throws.
    public void SetBpm(double bpm)
    {
        if (IsTempoAutomated) return;
        try { _engine.Transport.SetBpm(bpm); }
        catch (ManagedEngineException error) { throw ToApplicationError(error); }
    }
    public double Bpm { get { ThrowIfDisposed(); return _engine.Transport.Bpm; } }
    public void SetTimeSignature(int num, int denom) => InvokeEngine(() => _engine.Transport.SetTimeSignature(num, denom));

    public bool SetMeterMarkers(ReadOnlySpan<MeterMarker> markers)
    {
        ThrowIfDisposed();
        Nota.Engine.MeterMarker[]? rented = null;
        Span<Nota.Engine.MeterMarker> mapped = markers.Length <= 64
            ? stackalloc Nota.Engine.MeterMarker[markers.Length]
            : (rented = ArrayPool<Nota.Engine.MeterMarker>.Shared.Rent(markers.Length)).AsSpan(0, markers.Length);
        try
        {
            for (int i = 0; i < markers.Length; i++)
            {
                MeterMarker m = markers[i];
                mapped[i] = new Nota.Engine.MeterMarker(m.Bar, m.Numerator, m.Denominator,
                    m.ClickCount, m.ClickAccents, m.GridCount, m.GridAccents);
            }
            return _engine.Transport.TrySetMeterMarkers(mapped);
        }
        catch (ManagedEngineException error) { throw ToApplicationError(error); }
        finally
        {
            if (rented is not null) ArrayPool<Nota.Engine.MeterMarker>.Shared.Return(rented);
        }
    }

    public MeterMarker[] GetMeterMarkers()
    {
        ThrowIfDisposed();
        try
        {
            var markers = _engine.Transport.GetMeterMarkers();
            return Array.ConvertAll(markers, static marker => new MeterMarker(marker.Bar, marker.Numerator,
                marker.Denominator, marker.ClickCount, marker.ClickAccents, marker.GridCount, marker.GridAccents));
        }
        catch (ManagedEngineException error) { throw ToApplicationError(error); }
    }

    public void SetLoop(bool enabled, double startBeat, double endBeat) =>
        InvokeEngine(() => _engine.Transport.SetLoop(enabled, startBeat, endBeat));

    public bool SetClickSound(bool strong, string? path)
    {
        ThrowIfDisposed();
        return _engine.Transport.SetClickSound(strong, path);
    }

    public async Task<bool> SetClickSoundAsync(bool strong, string? path)
    {
        ThrowIfDisposed();
        return await _engine.Transport.SetClickSoundAsync(strong, path);
    }

    public void SetMetronome(bool enabled) => InvokeEngine(() => _engine.Transport.SetMetronome(enabled));
    public void Seek(double beat)
    {
        ThrowIfDisposed();
        try { _engine.Transport.Seek(beat); }
        catch (ManagedEngineException error) { throw ToApplicationError(error); }
    }

    /// <summary>Current playhead position in beats (lock-free UI read).</summary>
    public double PositionBeats { get { ThrowIfDisposed(); return _engine.Transport.PositionBeats; } }
    public bool TryGetTransportSnapshot(out NotaTransportSnapshot snapshot)
    {
        ThrowIfDisposed();
        bool available = _engine.Transport.TryGetSnapshot(out var value);
        snapshot = new NotaTransportSnapshot
        {
            StartBeat = value.StartBeat, PositionBeats = value.PositionBeats, Bpm = value.Bpm,
            LoopStart = value.LoopStart, LoopEnd = value.LoopEnd, DurationSeconds = value.DurationSeconds,
            ElapsedSeconds = value.ElapsedSeconds, Playing = value.IsPlaying ? 1 : 0, Looping = value.IsLooping ? 1 : 0,
        };
        return available;
    }
    public bool IsPlaying { get { ThrowIfDisposed(); return _engine.Transport.IsPlaying; } }

    /// <summary>Loop region mirror (for UI display + toggling).</summary>
    public bool LoopEnabled { get { ThrowIfDisposed(); return _engine.Transport.LoopEnabled; } }
    public double LoopStart { get { ThrowIfDisposed(); return _engine.Transport.LoopStart; } }
    public double LoopEnd { get { ThrowIfDisposed(); return _engine.Transport.LoopEnd; } }

    // --- Mixer -------------------------------------------------------------

    public void SetMasterVolume(float volume)
    {
        ThrowIfDisposed();
        try { _engine.Mixer.SetMasterVolume(volume); }
        catch (ManagedEngineException error) { throw ToApplicationError(error); }
    }

    // --- Level meters (M6-2) -----------------------------------------------

    /// <summary>Post-fader peak/RMS for a track over the last block. False if unknown id.</summary>
    public bool TryGetTrackMeter(int trackId, out NotaMeter meter)
    {
        ThrowIfDisposed();
        bool available = _engine.Mixer.TryReadTrackMeter(trackId, out var value);
        meter = ToApplicationMeter(value);
        return available;
    }

    public int ReadTrackMeters(Span<TrackMeterReading> destination)
    {
        ThrowIfDisposed();
        Nota.Engine.TrackMeter[]? rented = null;
        Span<Nota.Engine.TrackMeter> readings = destination.Length <= 64
            ? stackalloc Nota.Engine.TrackMeter[destination.Length]
            : (rented = ArrayPool<Nota.Engine.TrackMeter>.Shared.Rent(destination.Length)).AsSpan(0, destination.Length);
        try
        {
            int total = _engine.Mixer.ReadTrackMeters(readings);
            int limit = Math.Min(total, destination.Length);
            for (int i = 0; i < limit; i++)
                destination[i] = new TrackMeterReading(readings[i].TrackId, ToApplicationMeter(readings[i].Meter));
            return total;
        }
        finally
        {
            if (rented is not null) ArrayPool<Nota.Engine.TrackMeter>.Shared.Return(rented);
        }
    }

    public NotaMeter MasterMeter()
    {
        ThrowIfDisposed();
        try { return ToApplicationMeter(_engine.Mixer.ReadMasterMeter()); }
        catch (ManagedEngineException error) { throw ToApplicationError(error); }
    }

    public NotaMeter CueMeter()
    {
        ThrowIfDisposed();
        try { return ToApplicationMeter(_engine.Mixer.ReadCueMeter()); }
        catch (ManagedEngineException error) { throw ToApplicationError(error); }
    }

    private static NotaMeter ToApplicationMeter(EngineStereoMeter meter) => new()
    {
        PeakL = meter.PeakLeft,
        PeakR = meter.PeakRight,
        RmsL = meter.RmsLeft,
        RmsR = meter.RmsRight,
    };

    public float CueVolume
    {
        get { ThrowIfDisposed(); return _engine.Mixer.CueVolume; }
        set
        {
            ThrowIfDisposed();
            try { _engine.Mixer.SetCueVolume(value); }
            catch (ManagedEngineException error) { throw ToApplicationError(error); }
        }
    }

    public ClickDestination ClickDestination
    {
        get { ThrowIfDisposed(); return (ClickDestination)_engine.Transport.ClickDestination; }
        set { InvokeEngine(() => _engine.Transport.SetClickDestination((EngineClickDestination)value)); }
    }

    public void SetClickVolume(float gain) => InvokeEngine(() => _engine.Transport.SetClickVolume(gain));

    // --- Live MIDI, arming & recording -------------------------------------

    public void SetTrackArmed(int trackId, bool armed)
    {
        ThrowIfDisposed();
        try { TryTrack(trackId)?.SetArmed(armed); }
        catch (ManagedEngineException error) { throw ToApplicationError(error); }
    }
    public void NoteOn(int pitch, float velocity)
    {
        ThrowIfDisposed();
        try { _engine.Midi.NoteOn(pitch, velocity); }
        catch (ManagedEngineException error) { throw ToApplicationError(error); }
    }
    public void NoteOff(int pitch)
    {
        ThrowIfDisposed();
        try { _engine.Midi.NoteOff(pitch); }
        catch (ManagedEngineException error) { throw ToApplicationError(error); }
    }
    /// <summary>A live note-off with its release velocity (0..1), as a MIDI note-off carries it.</summary>
    public void NoteOffVelocity(int pitch, float releaseVelocity)
    {
        ThrowIfDisposed();
        try { _engine.Midi.NoteOff(pitch, releaseVelocity); }
        catch (ManagedEngineException error) { throw ToApplicationError(error); }
    }
    /// <summary>A note-off on one track with its release velocity (0..1).</summary>
    public void TrackNoteOffVelocity(int trackId, int pitch, float releaseVelocity)
    {
        ThrowIfDisposed();
        try { _engine.Midi.SendTrackNoteOff(trackId, pitch, releaseVelocity); }
        catch (ManagedEngineException error) { throw ToApplicationError(error); }
    }
    public void TrackNoteOn(int trackId, int pitch, float velocity)
    {
        ThrowIfDisposed();
        try { _engine.Midi.SendTrackNoteOn(trackId, pitch, velocity); }
        catch (ManagedEngineException error) { throw ToApplicationError(error); }
    }
    public void TrackNoteOff(int trackId, int pitch)
    {
        ThrowIfDisposed();
        try { _engine.Midi.SendTrackNoteOff(trackId, pitch); }
        catch (ManagedEngineException error) { throw ToApplicationError(error); }
    }
    public void NoteExpression(int pitch, NoteExpressionDim dim, float value)
    {
        ThrowIfDisposed();
        try { _engine.Midi.SendExpression(pitch, (Nota.Engine.ExpressionDimension)dim, value); }
        catch (ManagedEngineException error) { throw ToApplicationError(error); }
    }
    public void TrackNoteExpression(int trackId, int pitch, NoteExpressionDim dim, float value)
    {
        ThrowIfDisposed();
        try { _engine.Midi.SendTrackExpression(trackId, pitch, (Nota.Engine.ExpressionDimension)dim, value); }
        catch (ManagedEngineException error) { throw ToApplicationError(error); }
    }
    public void SendController(int ctl, float value)
    {
        ThrowIfDisposed();
        try { _engine.Midi.SendController(ctl, value); }
        catch (ManagedEngineException error) { throw ToApplicationError(error); }
    }
    public void SendTrackController(int trackId, int ctl, float value)
    {
        ThrowIfDisposed();
        try { _engine.Midi.SendTrackController(trackId, ctl, value); }
        catch (ManagedEngineException error) { throw ToApplicationError(error); }
    }
    public float DeliveredController(int trackId, int ctl) { ThrowIfDisposed(); return _engine.Midi.GetDeliveredController(trackId, ctl); }
    /// <summary>Device-free self-test of the clip controller curves (specs/020); 0 = pass.</summary>
    public int MidiCtlSelfTest() { ThrowIfDisposed(); return _engine.Midi.RunControllerSelfTest(); }
    public void SetAuditionTrack(int trackId) { ThrowIfDisposed(); _engine.Preview.SetAuditionTrack(trackId); }
    public void SetRecording(bool enabled) { InvokeEngine(enabled ? _engine.Recorder.Start : _engine.Recorder.Stop); }
    public bool IsRecording { get { ThrowIfDisposed(); return _engine.Recorder.IsRecording; } }
    public RetryTakeResult RetryTake() { ThrowIfDisposed(); return (RetryTakeResult)_engine.Recorder.RetryTake(); }
    /// <summary>Why the last SetRecording(true) did (not) start: 0 ok, 1 no armed track, 2 audio input failed,
    /// 3 ok — a performance-only pass (nothing armed, the Session performance alone, #971).</summary>
    public int RecordStartStatus { get { ThrowIfDisposed(); return (int)_engine.Recorder.StartStatus; } }
    /// <summary>Reserved track id for the master effect chain.</summary>
    public int MasterTrackId { get { ThrowIfDisposed(); return _engine.MasterTrackId; } }
    public (int TrackId, RecordSkipReason Reason)[] RecordSkipped()
    {
        ThrowIfDisposed();
        var skipped = _engine.Recorder.GetSkippedTracks();
        if (skipped.Length == 0) return Array.Empty<(int, RecordSkipReason)>();
        var r = new (int, RecordSkipReason)[skipped.Length];
        for (int i = 0; i < skipped.Length; i++) r[i] = (skipped[i].TrackId, (RecordSkipReason)skipped[i].Reason);
        return r;
    }
    public int TakeRecordTestArmed(float[] interleaved, int channels, int frames, double startBeat)
    { ThrowIfDisposed(); return _engine.Recorder.RunTakeRecordTestArmed(interleaved, channels, frames, startBeat); }
    /// <summary>Tests: as <see cref="TakeRecordTestArmed"/>, with one track disarmed partway (specs/086).</summary>
    public int TakeRecordTestArmedDisarm(float[] interleaved, int channels, int frames, double startBeat, int disarmTrackId, int disarmAtFrame)
    { ThrowIfDisposed(); return _engine.Recorder.RunTakeRecordTestArmedDisarm(interleaved, channels, frames, startBeat, disarmTrackId, disarmAtFrame); }
    /// <summary>Tests (#521): one device block through the input thread's path — the capture gate,
    /// then the take ring (see <see cref="SetTestInputDevice"/>); the next poll drains it.</summary>
    public void InputBlockTest(float[] interleaved, int frames, int channels)
    { ThrowIfDisposed(); _engine.Recorder.RunInputBlockTest(interleaved, frames, channels); }
    /// <summary>Message-thread pump: materialises recorded notes into clips. Call from the UI timer.</summary>
    public void Poll() { ThrowIfDisposed(); _engine.Poll(); }

    // --- Undo / redo (M6-6) ------------------------------------------------

    /// <summary>Undo the last structural edit. Returns false if there was nothing to undo.</summary>
    public bool Undo() { ThrowIfDisposed(); return _engine.History.Undo(); }
    /// <summary>Redo the last undone edit. Returns false if there was nothing to redo.</summary>
    public bool Redo() { ThrowIfDisposed(); return _engine.History.Redo(); }
    public bool CanUndo { get { ThrowIfDisposed(); return _engine.History.CanUndo; } }
    public bool CanRedo { get { ThrowIfDisposed(); return _engine.History.CanRedo; } }
    public void BeginUndoGroup() { ThrowIfDisposed(); _engine.History.BeginGroup(); }
    public void EndUndoGroup() { ThrowIfDisposed(); _engine.History.EndGroup(); }
    public void ClearUndoHistory() { ThrowIfDisposed(); _engine.History.Clear(); }

    // --- Pan law (specs/006) -------------------------------------------------
    public PanLaw PanLaw { get { ThrowIfDisposed(); return (PanLaw)_engine.Mixer.PanLaw; } }
    public void SetPanLaw(PanLaw law, bool checkpoint = true)
    { InvokeEngine(() => _engine.Mixer.SetPanLaw((EnginePanLaw)law, checkpoint)); }

    // --- Arrangement sections (specs/016) ---------------------------------------
    public IReadOnlyList<SectionInfo> Sections
    {
        get
        {
            ThrowIfDisposed();
            var sections = _engine.Transport.GetSections();
            var list = new SectionInfo[sections.Count];
            for (int i = 0; i < sections.Count; i++)
                list[i] = new SectionInfo(sections[i].StartBeat, sections[i].LengthBeats, sections[i].Name);
            return list;
        }
    }
    public void SetSections(IReadOnlyList<SectionInfo> sections, bool checkpoint = true)
    {
        ThrowIfDisposed();
        var mapped = new EngineArrangementSection[sections.Count];
        for (int i = 0; i < mapped.Length; i++)
            mapped[i] = new EngineArrangementSection(sections[i].StartBeat, sections[i].LengthBeats, sections[i].Name);
        InvokeEngine(() => _engine.Transport.SetSections(mapped, checkpoint));
    }
    public bool MoveSection(int index, int toBoundary)
    { ThrowIfDisposed(); return _engine.Transport.MoveSection(index, toBoundary); }
    public bool DuplicateSectionWithContent(int index)
    { ThrowIfDisposed(); return _engine.Transport.DuplicateSectionWithContent(index); }
    public bool DeleteSectionWithContent(int index)
    { ThrowIfDisposed(); return _engine.Transport.DeleteSectionWithContent(index); }
    public bool SectionOverlaps(int index)
    { ThrowIfDisposed(); return _engine.Transport.SectionOverlaps(index); }

    // --- Value undo (specs/009, specs/016) -------------------------------------
    public int BeginMixGesture(params MixTarget[] targets)
    {
        ThrowIfDisposed();
        if (targets.Length == 0) return 0;
        EngineMixGestureTarget[]? rented = null;
        Span<EngineMixGestureTarget> mapped = targets.Length <= 64
            ? stackalloc EngineMixGestureTarget[targets.Length]
            : (rented = ArrayPool<EngineMixGestureTarget>.Shared.Rent(targets.Length)).AsSpan(0, targets.Length);
        try
        {
            for (int i = 0; i < targets.Length; i++)
            {
                MixTarget t = targets[i];
                mapped[i] = new EngineMixGestureTarget((EngineMixTargetKind)t.Kind, t.TrackId, t.DeviceIndex, t.ParamIndex);
            }
            return _engine.Mixer.BeginMixGesture(mapped);
        }
        finally
        {
            if (rented is not null) ArrayPool<EngineMixGestureTarget>.Shared.Return(rented);
        }
    }
    public void EndMixGesture(int handle) { ThrowIfDisposed(); _engine.Mixer.EndMixGesture(handle); }
    public float MasterVolume { get { ThrowIfDisposed(); return _engine.Mixer.MasterVolume; } }
    public int GetStereoMeasures(StereoMeasure[] buffer)
    {
        ThrowIfDisposed();
        if (buffer is null || buffer.Length == 0) return 0;
        EngineStereoMeasure[]? rented = null;
        Span<EngineStereoMeasure> readings = buffer.Length <= 64
            ? stackalloc EngineStereoMeasure[buffer.Length]
            : (rented = ArrayPool<EngineStereoMeasure>.Shared.Rent(buffer.Length)).AsSpan(0, buffer.Length);
        try
        {
            int count = _engine.Mixer.ReadStereoMeasures(readings);
            int limit = Math.Clamp(count, 0, buffer.Length);
            for (int i = 0; i < limit; i++)
            {
                EngineStereoMeasure r = readings[i];
                buffer[i] = new StereoMeasure
                {
                    TrackId = r.TrackId,
                    LevelDb = r.LevelDb,
                    Balance = r.Balance,
                    Width = r.Width,
                    Correlation = r.Correlation,
                };
            }
            return count;
        }
        finally
        {
            if (rented is not null) ArrayPool<EngineStereoMeasure>.Shared.Return(rented);
        }
    }
    /// <summary>Device-free: undo/redo pass over a step whose track is gone. Clears the history.</summary>
    public bool MixUndoSelfTest() { ThrowIfDisposed(); return _engine.Mixer.RunMixUndoSelfTest(); }

    // --- Project load (M7-6) -----------------------------------------------

    /// <summary>Clears the session to an empty project (used by File → New / Open).</summary>
    public void Reset() { ThrowIfDisposed(); _engine.Reset(); }

    // --- Offline render (tests / export) -----------------------------------

    /// <summary>Renders `frames` of interleaved stereo into `outBuffer` (length &gt;= 2*frames).</summary>
    public void RenderOffline(float[] outBuffer, int frames)
    {
        ThrowIfDisposed();
        try { _engine.RenderOffline(outBuffer, frames, null); }
        catch (ManagedEngineException error) { throw ToApplicationError(error); }
    }

    /// <summary>
    /// Renders one block the way the audio device callback does (real-time deadline), without
    /// a device — for tests that pace blocks like a callback. Device must be stopped.
    /// </summary>
    public void RenderDeviceBlock(float[] outBuffer, int frames)
    {
        ThrowIfDisposed();
        try { _engine.Diagnostics.RenderDeviceBlock(outBuffer, frames); }
        catch (ManagedEngineException error) { throw ToApplicationError(error); }
    }

    /// <summary>Tests: one device block into Main and the Cue bus (specs/089); both stereo.</summary>
    public void RenderDeviceBlockCue(float[] main, float[]? cue, int frames)
    {
        ThrowIfDisposed();
        try { _engine.Diagnostics.RenderDeviceBlock(main, cue, frames); }
        catch (ManagedEngineException error) { throw ToApplicationError(error); }
    }

    /// <summary>
    /// Renders `frames` of interleaved stereo at <paramref name="sampleRate"/> (WAV export, M6-4).
    /// Stop the audio backend first — this mutates transport state the audio thread reads.
    /// </summary>
    public void RenderOffline(float[] outBuffer, int frames, double sampleRate)
    {
        ThrowIfDisposed();
        try { _engine.RenderOffline(outBuffer, frames, sampleRate); }
        catch (ManagedEngineException error) { throw ToApplicationError(error); }
    }

    // --- audio preview / audition (M7-4a) ---

    /// <summary>Decodes and auditions <paramref name="path"/> through the live output (one at a time).</summary>
    public void PreviewFile(string path)
    { InvokeEngine(() => _engine.Preview.PlayFile(path)); }

    /// <summary>Auditions <paramref name="path"/> from <paramref name="startSeconds"/> in (reuses the loaded file).</summary>
    public void PreviewFileAt(string path, double startSeconds)
    { InvokeEngine(() => _engine.Preview.PlayFile(path, startSeconds)); }

    /// <summary>Loops the audition until stopped.</summary>
    public void SetPreviewLoop(bool on)
    { InvokeEngine(() => _engine.Preview.SetLoop(on)); }

    /// <summary>Audition level, linear gain.</summary>
    public void SetPreviewGain(float gain)
    { InvokeEngine(() => _engine.Preview.SetGain(gain)); }

    /// <summary>Audition playhead in seconds into the file.</summary>
    public double PreviewPosition
    { get { ThrowIfDisposed(); return _engine.Preview.PositionSeconds; } }

    public int ReadPreviewScope(float[] output)
    { ThrowIfDisposed(); return _engine.Preview.ReadScope(output); }

    /// <summary>Stops the current audition.</summary>
    public void StopPreview()
    { InvokeEngine(() => _engine.Preview.Stop()); }

    /// <summary>Whether an audition is currently playing.</summary>
    public bool IsPreviewActive
    { get { ThrowIfDisposed(); return _engine.Preview.IsPlaying; } }

    /// <summary>Device-free self-test: auditions a synthetic buffer and asserts audible output.</summary>
    public bool PreviewSelfTest()
    { ThrowIfDisposed(); return _engine.Preview.RunSelfTest(); }

    // --- xrun / dropout telemetry (M7-8) ---

    /// <summary>Running count of audio-device dropouts since launch.</summary>
    public int XrunCount
    { get { ThrowIfDisposed(); return _engine.Diagnostics.XrunCount; } }

    /// <summary>Device-free self-test: notifying a dropout bumps the counter by one.</summary>
    public bool XrunSelfTest()
    { ThrowIfDisposed(); return _engine.Diagnostics.RunXrunSelfTest(); }

    /// <summary>Device-free self-test: a replaced engine graph is freed two renders later,
    /// not kept for the whole session.</summary>
    public bool GraphRetireSelfTest()
    { ThrowIfDisposed(); return _engine.Diagnostics.RunGraphRetireSelfTest(); }

    /// <summary>Device-free self-test (#436): a hosted plug-in instrument renders once per block,
    /// every event at its sample offset; a built-in still renders between events.</summary>
    public bool TimedEventsSelfTest()
    { ThrowIfDisposed(); return _engine.Diagnostics.RunTimedEventsSelfTest(); }

    /// <summary>Device-free self-test (specs/085): articulation scheduling and delivery. 0 = pass,
    /// else the number of the check that failed (see Engine::articulationSelfTest).</summary>
    public int ArticulationSelfTest()
    { ThrowIfDisposed(); return _engine.Diagnostics.RunArticulationSelfTest(); }

    /// <summary>Smoothed real-time DSP load, 0..1 (render time / block budget).</summary>
    public float CpuLoad
    { get { ThrowIfDisposed(); return _engine.Diagnostics.CpuLoad; } }

    public DeviceTelemetryMode DeviceTelemetry
    {
        get { ThrowIfDisposed(); return (DeviceTelemetryMode)_engine.Diagnostics.DeviceTelemetry; }
        set { InvokeEngine(() => _engine.Diagnostics.DeviceTelemetry = (Nota.Engine.TelemetryMode)value); }
    }

    /// <summary>
    /// Dedicated parallel render threads (the audio thread helps too). Set while the device
    /// is stopped: a negative count restores the default, 0 renders on the audio thread alone.
    /// </summary>
    public int RenderThreads
    {
        get { ThrowIfDisposed(); return _engine.Diagnostics.RenderThreads; }
        set { InvokeEngine(() => _engine.Diagnostics.RenderThreads = value); }
    }

    /// <summary>CPU time the render threads have used, summed, in seconds (≈ constant while idle).</summary>
    public double RenderThreadsCpuSeconds
    { get { ThrowIfDisposed(); return _engine.Diagnostics.RenderThreadsCpuSeconds; } }

    public long StreamThresholdBytes
    {
        get { ThrowIfDisposed(); return _engine.Samples.ThresholdBytes; }
        set { InvokeEngine(() => _engine.Samples.ThresholdBytes = value); }
    }

    public SampleLoadPolicy SampleLoadPolicy
    {
        get { ThrowIfDisposed(); return (SampleLoadPolicy)_engine.Samples.LoadingPolicy; }
        set { InvokeEngine(() => _engine.Samples.LoadingPolicy = (Nota.Engine.SampleLoadingPolicy)value); }
    }

    public bool IsSampleStreaming(long sampleId)
    {
        ThrowIfDisposed();
        return _engine.Samples.IsStreaming(sampleId);
    }

    public NotaStreamingStats GetStreamingStats()
    {
        ThrowIfDisposed();
        try
        {
            var stats = _engine.Samples.ReadStatistics();
            return new NotaStreamingStats
            {
                ActiveStreams = stats.ActiveStreams,
                StreamThresholdBytes = stats.StreamThresholdBytes,
                StreamCacheBytes = stats.StreamCacheBytes,
                ResidentSampleBytes = stats.ResidentSampleBytes,
                PagesFaulted = stats.PagesFaulted,
                PagesServedAsync = stats.PagesServedAsync,
                PagesServedSync = stats.PagesServedSync,
                RtUnderruns = stats.RtUnderruns,
            };
        }
        catch (ManagedEngineException error)
        {
            throw ToApplicationError(error);
        }
    }

    public HybridBufferMode HybridBuffering
    {
        get { ThrowIfDisposed(); return (HybridBufferMode)_engine.Diagnostics.Lookahead; }
        set { InvokeEngine(() => _engine.Diagnostics.Lookahead = (Nota.Engine.LookaheadMode)value); }
    }

    public NotaHybridBufferStats GetHybridStats()
    {
        ThrowIfDisposed();
        try
        {
            var stats = _engine.Diagnostics.ReadLookaheadStatistics();
            return new NotaHybridBufferStats
            {
                Active = stats.Active ? 1 : 0,
                LiveTracks = stats.LiveTracks,
                AnticipativeTracks = stats.AnticipativeTracks,
                LookaheadFrames = stats.LookaheadFrames,
                ChunkFrames = stats.ChunkFrames,
                CacheHits = stats.CacheHits,
                CacheMisses = stats.CacheMisses,
                Invalidations = stats.Invalidations,
            };
        }
        catch (ManagedEngineException error)
        {
            throw ToApplicationError(error);
        }
    }

    public void Dispose()
    {
        if (_ownsEngine) _engine.Dispose();
    }

    private void ThrowIfDisposed()
    {
        if (_engine.IsDisposed)
            throw new ObjectDisposedException(nameof(NotaEngine));
    }

    private void InvokeEngine(Action operation)
    {
        ThrowIfDisposed();
        try { operation(); }
        catch (ManagedEngineException error) { throw ToApplicationError(error); }
    }

    private static NotaEngineException ToApplicationError(ManagedEngineException error) => new(error.ErrorName);

}
