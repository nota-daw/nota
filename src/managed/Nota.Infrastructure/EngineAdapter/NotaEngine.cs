// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Buffers;
using System.Runtime.InteropServices;
using ManagedEngine = Nota.Engine.Engine;
using ManagedEngineException = Nota.Engine.EngineException;
using EngineTrack = Nota.Engine.Track;
using EnginePanLaw = Nota.Engine.PanLaw;
using EngineStereoMeter = Nota.Engine.StereoMeter;
using EngineClickDestination = Nota.Engine.ClickDestination;
using EngineArrangementSection = Nota.Engine.ArrangementSection;
using EngineMixGestureTarget = Nota.Engine.MixGestureTarget;
using EngineMixTargetKind = Nota.Engine.MixTargetKind;
using EngineStereoMeasure = Nota.Engine.StereoMeasureReading;
using NativeMeterMarker = Nota.Engine.Interop.NativeMeterMarker;
using NativeTrackMeter = Nota.Engine.Interop.NativeTrackMeter;

namespace Nota.Infrastructure;

/// <summary>
/// Adapts the managed engine and the remaining legacy bindings to the DAW's engine port.
/// </summary>
public sealed partial class NotaEngine : IAudioEngine
{
    private readonly ManagedEngine _engine;
    private readonly EngineHandle _handle;

    public NotaEngine()
    {
        _engine = new ManagedEngine();
        _handle = _engine.Handle;
    }

    /// <summary>Engine library version, e.g. "0.2.5" (src/native/nota.engine/VERSION).</summary>
    public static string Version => ManagedEngine.Version;

    /// <summary>
    /// Tells the native engine where its per-user data lives (audio.json, midi.json,
    /// plugin catalog). Call once at startup with <c>NotaPaths.DataDir</c>, before
    /// creating the engine handle; <c>null</c>/empty resets to auto-detect.
    /// </summary>
    public static void SetDataDir(string? path)
    {
        try { ManagedEngine.SetDataDirectory(path); }
        catch (ManagedEngineException error) { throw ToApplicationError(error); }
    }

    /// <summary>Effective native data dir (the override, or what auto-detect resolved).</summary>
    public static string DataDir => ManagedEngine.DataDirectory;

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
        ThrowIfDisposed();
        CheckEngineResult(_engine.Audio.StartOutput());
    }

    /// <summary>Stop the audio thread and close the device.</summary>
    public void Stop()
    {
        ThrowIfDisposed();
        CheckEngineResult(_engine.Audio.StopOutput());
    }

    /// <summary>Enable/disable the diagnostic test tone (M0).</summary>
    public void SetTestTone(bool enabled)
    {
        ThrowIfDisposed();
        Check(EngineNativeMethods.SetTestTone(_handle, enabled ? 1 : 0));
    }

    /// <summary>Set the test tone frequency in Hz (0 &lt; hz ≤ 20000).</summary>
    public void SetFrequency(float hz)
    {
        ThrowIfDisposed();
        Check(EngineNativeMethods.SetFrequency(_handle, hz));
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

    public void SetMasterVolume(float volume) { ThrowIfDisposed(); CheckEngineResult(_engine.Mixer.WriteMasterVolume(volume)); }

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
        set { ThrowIfDisposed(); CheckEngineResult(_engine.Mixer.WriteCueVolume(value)); }
    }

    public ClickDestination ClickDestination
    {
        get { ThrowIfDisposed(); return (ClickDestination)_engine.Transport.ClickDestination; }
        set { InvokeEngine(() => _engine.Transport.SetClickDestination((EngineClickDestination)value)); }
    }

    public void SetClickVolume(float gain) => InvokeEngine(() => _engine.Transport.SetClickVolume(gain));

    // --- Live MIDI, arming & recording -------------------------------------

    public void SetTrackArmed(int trackId, bool armed) { ThrowIfDisposed(); CheckEngineResult(EngineTrack.WriteArmed(_engine, trackId, armed)); }
    public void NoteOn(int pitch, float velocity) { ThrowIfDisposed(); Check(EngineNativeMethods.NoteOn(_handle, pitch, velocity)); }
    public void NoteOff(int pitch) { ThrowIfDisposed(); Check(EngineNativeMethods.NoteOff(_handle, pitch)); }
    /// <summary>A live note-off with its release velocity (0..1), as a MIDI note-off carries it.</summary>
    public void NoteOffVelocity(int pitch, float releaseVelocity) { ThrowIfDisposed(); Check(EngineNativeMethods.NoteOffVelocity(_handle, pitch, releaseVelocity)); }
    /// <summary>A note-off on one track with its release velocity (0..1).</summary>
    public void TrackNoteOffVelocity(int trackId, int pitch, float releaseVelocity)
    { ThrowIfDisposed(); Check(EngineNativeMethods.TrackNoteOffVelocity(_handle, trackId, pitch, releaseVelocity)); }
    public void TrackNoteOn(int trackId, int pitch, float velocity) { ThrowIfDisposed(); Check(EngineNativeMethods.TrackNoteOn(_handle, trackId, pitch, velocity)); }
    public void TrackNoteOff(int trackId, int pitch) { ThrowIfDisposed(); Check(EngineNativeMethods.TrackNoteOff(_handle, trackId, pitch)); }
    public void NoteExpression(int pitch, NoteExpressionDim dim, float value) { ThrowIfDisposed(); Check(EngineNativeMethods.NoteExpression(_handle, pitch, (int)dim, value)); }
    public void TrackNoteExpression(int trackId, int pitch, NoteExpressionDim dim, float value) { ThrowIfDisposed(); Check(EngineNativeMethods.TrackNoteExpression(_handle, trackId, pitch, (int)dim, value)); }
    public void SendController(int ctl, float value) { ThrowIfDisposed(); Check(EngineNativeMethods.Controller(_handle, ctl, value)); }
    public void SendTrackController(int trackId, int ctl, float value) { ThrowIfDisposed(); Check(EngineNativeMethods.TrackController(_handle, trackId, ctl, value)); }
    public float DeliveredController(int trackId, int ctl) { ThrowIfDisposed(); return EngineNativeMethods.TrackDeliveredController(_handle, trackId, ctl); }
    /// <summary>Device-free self-test of the clip controller curves (specs/020); 0 = pass.</summary>
    public int MidiCtlSelfTest() { ThrowIfDisposed(); return EngineNativeMethods.MidiCtlSelfTest(_handle); }
    public void SetAuditionTrack(int trackId) { ThrowIfDisposed(); EngineNativeMethods.SetAuditionTrack(_handle, trackId); }
    public void SetRecording(bool enabled) { ThrowIfDisposed(); CheckEngineResult(_engine.Recorder.SetRecording(enabled)); }
    public bool IsRecording { get { ThrowIfDisposed(); return _engine.Recorder.IsRecording; } }
    public RetryTakeResult RetryTake() { ThrowIfDisposed(); return (RetryTakeResult)_engine.Recorder.RetryTake(); }
    /// <summary>Why the last SetRecording(true) did (not) start: 0 ok, 1 no armed track, 2 audio input failed,
    /// 3 ok — a performance-only pass (nothing armed, the Session performance alone, #971).</summary>
    public int RecordStartStatus { get { ThrowIfDisposed(); return _engine.Recorder.RecordStartStatus; } }
    /// <summary>Device-free self-test of Session-performance recording (#971): spans and MIDI unroll; 0 = pass.</summary>
    public int SessionPassSelfTest() { ThrowIfDisposed(); return _engine.Session.RunSessionPassSelfTest(); }
    public int SessionPassSpans(NotaPassSpan[] buf)
    {
        ThrowIfDisposed();
        if (buf is null || buf.Length == 0) return 0;
        Nota.Engine.SessionPassSpan[]? rented = null;
        Span<Nota.Engine.SessionPassSpan> spans = buf.Length <= 64
            ? stackalloc Nota.Engine.SessionPassSpan[buf.Length]
            : (rented = ArrayPool<Nota.Engine.SessionPassSpan>.Shared.Rent(buf.Length)).AsSpan(0, buf.Length);
        try
        {
            int count = _engine.Session.ReadPassSpans(spans);
            int limit = Math.Clamp(count, 0, buf.Length);
            for (int i = 0; i < limit; i++)
            {
                var s = spans[i];
                buf[i] = new NotaPassSpan
                {
                    TrackId = s.TrackId,
                    Slot = s.Slot,
                    StartBeat = s.StartBeat,
                    EndBeat = s.EndBeat,
                    SlotPos = s.SlotPosition,
                    Open = s.IsOpen ? 1 : 0,
                    Warped = s.IsWarped ? 1 : 0,
                };
            }
            return count;
        }
        finally
        {
            if (rented is not null) ArrayPool<Nota.Engine.SessionPassSpan>.Shared.Return(rented);
        }
    }
    /// <summary>Track id of the in-progress audio take (0 when not capturing), for drawing a growing clip.</summary>
    public int AudioRecordTrackId { get { ThrowIfDisposed(); return _engine.Recorder.AudioRecordTrackId; } }
    /// <summary>Beat where the in-progress audio take began.</summary>
    public double AudioRecordStartBeat { get { ThrowIfDisposed(); return _engine.Recorder.AudioRecordStartBeat; } }
    /// <summary>Length (beats) captured so far in the in-progress take.</summary>
    public double AudioRecordLengthBeats { get { ThrowIfDisposed(); return _engine.Recorder.AudioRecordLengthBeats; } }
    /// <summary>Reserved track id for the master effect chain.</summary>
    public int MasterTrackId { get { ThrowIfDisposed(); return _engine.MasterTrackId; } }
    /// <summary>Live min/max peaks over the in-progress capture buffer (growing-take waveform). Returns buckets written.</summary>
    public int AudioRecordPeaks(float[] outMinMax, int maxPoints) { ThrowIfDisposed(); return _engine.Recorder.ReadAudioRecordPeaks(outMinMax, maxPoints); }
    public int[] RecordingTracks() { ThrowIfDisposed(); return _engine.Recorder.GetRecordingTrackIds(); }
    public double AudioRecordLengthBeatsOf(int trackId)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? _engine.Recorder.GetAudioRecordLengthBeats(track) : 0; }
    public int AudioRecordPeaksOf(int trackId, float[] outMinMax, int maxPoints)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? _engine.Recorder.ReadAudioRecordPeaks(track, outMinMax, maxPoints) : 0; }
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
    public int RecordHeldNotes(NotaRecordHeldNote[] buffer, out int trackId, out int sessionScene, out double nowBeat)
    {
        ThrowIfDisposed();
        if (buffer is null || buffer.Length == 0)
        {
            trackId = 0; sessionScene = -1; nowBeat = 0;
            return 0;
        }
        Nota.Engine.RecordHeldNote[]? rented = null;
        Span<Nota.Engine.RecordHeldNote> notes = buffer.Length <= 64
            ? stackalloc Nota.Engine.RecordHeldNote[buffer.Length]
            : (rented = ArrayPool<Nota.Engine.RecordHeldNote>.Shared.Rent(buffer.Length)).AsSpan(0, buffer.Length);
        try
        {
            int count = _engine.Recorder.ReadHeldNotes(notes, out trackId, out sessionScene, out nowBeat);
            int limit = Math.Clamp(count, 0, buffer.Length);
            for (int i = 0; i < limit; i++)
            {
                var n = notes[i];
                buffer[i] = new NotaRecordHeldNote { Pitch = n.Pitch, Source = n.Source, StartBeat = n.StartBeat, Velocity = n.Velocity };
            }
            return count;
        }
        finally
        {
            if (rented is not null) ArrayPool<Nota.Engine.RecordHeldNote>.Shared.Return(rented);
        }
    }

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
    { ThrowIfDisposed(); CheckEngineResult(_engine.Mixer.WritePanLaw((EnginePanLaw)law, checkpoint)); }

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
        Check(EngineNativeMethods.RenderDeviceBlock(_handle, outBuffer, frames));
    }

    /// <summary>Tests: one device block into Main and the Cue bus (specs/089); both stereo.</summary>
    public void RenderDeviceBlockCue(float[] main, float[]? cue, int frames)
    {
        ThrowIfDisposed();
        Check(EngineNativeMethods.RenderDeviceBlockCue(_handle, main, cue, frames));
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
    { ThrowIfDisposed(); Check(EngineNativeMethods.PreviewFile(_handle, path)); }

    /// <summary>Auditions <paramref name="path"/> from <paramref name="startSeconds"/> in (reuses the loaded file).</summary>
    public void PreviewFileAt(string path, double startSeconds)
    { ThrowIfDisposed(); Check(EngineNativeMethods.PreviewFileAt(_handle, path, startSeconds)); }

    /// <summary>Loops the audition until stopped.</summary>
    public void SetPreviewLoop(bool on)
    { ThrowIfDisposed(); Check(EngineNativeMethods.SetPreviewLoop(_handle, on ? 1 : 0)); }

    /// <summary>Audition level, linear gain.</summary>
    public void SetPreviewGain(float gain)
    { ThrowIfDisposed(); Check(EngineNativeMethods.SetPreviewGain(_handle, gain)); }

    /// <summary>Audition playhead in seconds into the file.</summary>
    public double PreviewPosition
    { get { ThrowIfDisposed(); return EngineNativeMethods.PreviewPosition(_handle); } }

    public int ReadPreviewScope(float[] output)
    { ThrowIfDisposed(); return EngineNativeMethods.PreviewScope(_handle, output, Math.Min(output.Length, 4096)); }

    /// <summary>Stops the current audition.</summary>
    public void StopPreview()
    { ThrowIfDisposed(); Check(EngineNativeMethods.StopPreview(_handle)); }

    /// <summary>Whether an audition is currently playing.</summary>
    public bool IsPreviewActive
    { get { ThrowIfDisposed(); return EngineNativeMethods.PreviewActive(_handle) != 0; } }

    /// <summary>Device-free self-test: auditions a synthetic buffer and asserts audible output.</summary>
    public bool PreviewSelfTest()
    { ThrowIfDisposed(); return EngineNativeMethods.PreviewSelfTest(_handle) != 0; }

    // --- xrun / dropout telemetry (M7-8) ---

    /// <summary>Running count of audio-device dropouts since launch.</summary>
    public int XrunCount
    { get { ThrowIfDisposed(); return EngineNativeMethods.XrunCount(_handle); } }

    /// <summary>Device-free self-test: notifying a dropout bumps the counter by one.</summary>
    public bool XrunSelfTest()
    { ThrowIfDisposed(); return EngineNativeMethods.XrunSelfTest(_handle) != 0; }

    /// <summary>Device-free self-test: a replaced engine graph is freed two renders later,
    /// not kept for the whole session.</summary>
    public bool GraphRetireSelfTest()
    { ThrowIfDisposed(); return EngineNativeMethods.GraphRetireSelfTest(_handle) != 0; }

    /// <summary>Device-free self-test (#436): a hosted plug-in instrument renders once per block,
    /// every event at its sample offset; a built-in still renders between events.</summary>
    public bool TimedEventsSelfTest()
    { ThrowIfDisposed(); return EngineNativeMethods.TimedEventsSelfTest(_handle) != 0; }

    /// <summary>Device-free self-test (specs/085): articulation scheduling and delivery. 0 = pass,
    /// else the number of the check that failed (see Engine::articulationSelfTest).</summary>
    public int ArticulationSelfTest()
    { ThrowIfDisposed(); return EngineNativeMethods.ArticulationSelfTest(_handle); }

    /// <summary>Smoothed real-time DSP load, 0..1 (render time / block budget).</summary>
    public float CpuLoad
    { get { ThrowIfDisposed(); return EngineNativeMethods.CpuLoad(_handle); } }

    public DeviceTelemetryMode DeviceTelemetry
    {
        get { ThrowIfDisposed(); return (DeviceTelemetryMode)EngineNativeMethods.DeviceTelemetry(_handle); }
        set { ThrowIfDisposed(); Check(EngineNativeMethods.SetDeviceTelemetry(_handle, (int)value)); }
    }

    /// <summary>
    /// Dedicated parallel render threads (the audio thread helps too). Set while the device
    /// is stopped: a negative count restores the default, 0 renders on the audio thread alone.
    /// </summary>
    public int RenderThreads
    {
        get { ThrowIfDisposed(); return EngineNativeMethods.RenderThreads(_handle); }
        set { ThrowIfDisposed(); Check(EngineNativeMethods.SetRenderThreads(_handle, value)); }
    }

    /// <summary>CPU time the render threads have used, summed, in seconds (≈ constant while idle).</summary>
    public double RenderThreadsCpuSeconds
    { get { ThrowIfDisposed(); return EngineNativeMethods.RenderThreadsCpuSeconds(_handle); } }

    public long StreamThresholdBytes
    {
        get { ThrowIfDisposed(); return EngineNativeMethods.StreamThresholdBytes(_handle); }
        set { ThrowIfDisposed(); Check(EngineNativeMethods.SetStreamThresholdBytes(_handle, value)); }
    }

    public SampleLoadPolicy SampleLoadPolicy
    {
        get { ThrowIfDisposed(); return (SampleLoadPolicy)EngineNativeMethods.SampleLoadPolicy(_handle); }
        set { ThrowIfDisposed(); Check(EngineNativeMethods.SetSampleLoadPolicy(_handle, (int)value)); }
    }

    public bool IsSampleStreaming(long sampleId)
    {
        ThrowIfDisposed();
        return EngineNativeMethods.IsSampleStreaming(_handle, sampleId) != 0;
    }

    public NotaStreamingStats GetStreamingStats()
    {
        ThrowIfDisposed();
        Check(LegacyWireConversions.StreamingStats(_handle, out var st));
        return st;
    }

    public HybridBufferMode HybridBuffering
    {
        get { ThrowIfDisposed(); return (HybridBufferMode)EngineNativeMethods.HybridBuffering(_handle); }
        set { ThrowIfDisposed(); Check(EngineNativeMethods.SetHybridBuffering(_handle, (int)value)); }
    }

    public NotaHybridBufferStats GetHybridStats()
    {
        ThrowIfDisposed();
        Check(LegacyWireConversions.HybridStats(_handle, out var st));
        return st;
    }

    public void Dispose() => _engine.Dispose();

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

    private static NotaEngineException ToApplicationError(ManagedEngineException error) => new(error.Result.ToString());

    private static void CheckEngineResult(Nota.Engine.Interop.EngineResult result)
    {
        if (result != Nota.Engine.Interop.EngineResult.Ok)
            throw new NotaEngineException(result.ToString());
    }

    private static void Check(EngineResult result)
    {
        if (result != EngineResult.Ok)
            throw new NotaEngineException(result.ToString());
    }
}
