// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Buffers;
using Nota.Engine.Interop;

namespace Nota.Engine;

/// <summary>Authoring-thread controls for recording takes.</summary>
public sealed class Recorder
{
    private readonly Engine _engine;

    internal Recorder(Engine engine) => _engine = engine;

    public bool IsRecording => NativeMethods.IsRecording(_engine.Handle) != 0;
    /// <summary>Outcome of the last recording start, including a Session performance captured
    /// into Arrangement when no track was armed.</summary>
    public RecordingStartStatus StartStatus => (RecordingStartStatus)NativeMethods.RecordStartStatus(_engine.Handle);
    public int AudioRecordTrackId => NativeMethods.AudioRecordTrack(_engine.Handle);
    public double AudioRecordStartBeat => NativeMethods.AudioRecordStartBeat(_engine.Handle);
    public double AudioRecordLengthBeats => NativeMethods.AudioRecordLengthBeats(_engine.Handle);

    /// <summary>Start recording on armed tracks. From stop, recording uses the configured
    /// transport count-in. Read <see cref="StartStatus"/> for the start outcome.</summary>
    public void Start() => EngineException.Check(SetRecording(true), nameof(Start));
    public void Stop() => EngineException.Check(SetRecording(false), nameof(Stop));

    /// <summary>Discard the current take without an undo entry and start it again. Arrangement
    /// returns to its recording start and repeats its count-in. A Session slot starts at the
    /// next launch quantum while the other slots continue playing.</summary>
    public TakeRetryResult RetryTake() => (TakeRetryResult)NativeMethods.RetryTake(_engine.Handle);

    /// <summary>Record into a Session slot. <see cref="StartStatus"/> tells whether it started.</summary>
    public void RecordSlot(Track track, int scene)
    {
        ArgumentNullException.ThrowIfNull(track);
        track.EnsureOwnedBy(_engine);
        EngineException.Check(NativeMethods.SessionRecordSlot(_engine.Handle, track.Id, scene), nameof(RecordSlot));
    }

    public void StopSessionRecording() => EngineException.Check(
        NativeMethods.SessionStopRecord(_engine.Handle), nameof(StopSessionRecording));

    public int ReadAudioRecordPeaks(float[] outMinMax, int maxPoints)
    {
        ArgumentNullException.ThrowIfNull(outMinMax);
        return NativeMethods.AudioRecordPeaks(_engine.Handle, outMinMax, maxPoints);
    }

    public int[] GetRecordingTrackIds()
    {
        EngineHandle handle = _engine.Handle;
        int count = NativeMethods.RecordingTracks(handle, null, 0);
        if (count <= 0)
            return [];
        var ids = new int[count];
        int written = Math.Min(count, NativeMethods.RecordingTracks(handle, ids, count));
        return written == ids.Length ? ids : ids[..Math.Max(0, written)];
    }

    public double GetAudioRecordLengthBeats(Track track)
    {
        ArgumentNullException.ThrowIfNull(track);
        track.EnsureOwnedBy(_engine);
        return NativeMethods.AudioRecordLengthBeatsOf(_engine.Handle, track.Id);
    }

    public int ReadAudioRecordPeaks(Track track, float[] outMinMax, int maxPoints)
    {
        ArgumentNullException.ThrowIfNull(track);
        ArgumentNullException.ThrowIfNull(outMinMax);
        track.EnsureOwnedBy(_engine);
        return NativeMethods.AudioRecordPeaksOf(_engine.Handle, track.Id, outMinMax, maxPoints);
    }

    public int GetAudioRecordChannels(Track track)
    {
        ArgumentNullException.ThrowIfNull(track);
        track.EnsureOwnedBy(_engine);
        return NativeMethods.AudioRecordChannels(_engine.Handle, track.Id);
    }

    public int ReadAudioRecordPeaksRange(Track track, float[] outMinMax, int maxPoints, double fromBeat, double toBeat,
        PeakChannel channel = PeakChannel.Mix)
    {
        ArgumentNullException.ThrowIfNull(track);
        ArgumentNullException.ThrowIfNull(outMinMax);
        track.EnsureOwnedBy(_engine);
        if (maxPoints <= 0 || outMinMax.Length < maxPoints * 2 || !(toBeat > fromBeat))
            return 0;
        if (channel == PeakChannel.Mix)
            return NativeMethods.AudioRecordPeaksRange(_engine.Handle, track.Id, outMinMax, maxPoints, fromBeat, toBeat);
        return NativeMethods.AudioRecordPeaksRangeCh(_engine.Handle, track.Id, (int)channel, outMinMax, maxPoints, fromBeat, toBeat);
    }

    /// <summary>Armed tracks that the last start skipped, with their reasons.</summary>
    public (int TrackId, RecordingSkipReason Reason)[] GetSkippedTracks()
    {
        EngineHandle handle = _engine.Handle;
        int count = NativeMethods.RecordSkipped(handle, null, null, 0);
        if (count <= 0)
            return [];
        var ids = new int[count];
        var reasons = new int[count];
        int written = Math.Min(count, NativeMethods.RecordSkipped(handle, ids, reasons, count));
        var result = new (int, RecordingSkipReason)[Math.Max(0, written)];
        for (int i = 0; i < result.Length; i++)
            result[i] = (ids[i], (RecordingSkipReason)reasons[i]);
        return result;
    }

    /// <summary>Read held notes for the active MIDI take. Returns the total count, which may
    /// exceed the destination length. The capture clock runs through the count-in.</summary>
    public unsafe int ReadHeldNotes(Span<RecordHeldNote> destination, out int trackId, out int sessionScene, out double nowBeat)
    {
        EngineHandle handle = _engine.Handle;
        NativeRecordHeldNote[]? rented = null;
        Span<NativeRecordHeldNote> native = destination.Length <= 64
            ? stackalloc NativeRecordHeldNote[destination.Length]
            : (rented = ArrayPool<NativeRecordHeldNote>.Shared.Rent(destination.Length)).AsSpan(0, destination.Length);
        try
        {
            int count;
            fixed (NativeRecordHeldNote* pointer = native)
                count = NativeMethods.RecordHeldNotes(handle, pointer, native.Length, out trackId, out sessionScene, out nowBeat);
            int limit = Math.Clamp(count, 0, destination.Length);
            for (int i = 0; i < limit; i++)
            {
                NativeRecordHeldNote note = native[i];
                destination[i] = new RecordHeldNote(note.Pitch, note.Source, note.StartBeat, note.Velocity);
            }
            return count;
        }
        finally
        {
            if (rented is not null)
                ArrayPool<NativeRecordHeldNote>.Shared.Return(rented);
        }
    }

    private EngineResult SetRecording(bool enabled) => NativeMethods.SetRecording(_engine.Handle, enabled ? 1 : 0);

    public int RunTakeRecordTestArmed(float[] interleaved, int channels, int frames, double startBeat) =>
        NativeMethods.TakeRecordTestArmed(_engine.Handle, interleaved, channels, frames, startBeat);

    public int RunTakeRecordTestArmedDisarm(float[] interleaved, int channels, int frames, double startBeat, int disarmTrackId, int disarmAtFrame) =>
        NativeMethods.TakeRecordTestArmedDisarm(_engine.Handle, interleaved, channels, frames, startBeat, disarmTrackId, disarmAtFrame);

    public void RunInputBlockTest(float[] interleaved, int frames, int channels) =>
        NativeMethods.InputBlockTest(_engine.Handle, interleaved, frames, channels);
}

/// <summary>A held note started by live input (source 0) or routed MIDI (source 1).
/// Its start is in timeline beats for Arrangement or slot-local beats for Session.</summary>
public readonly record struct RecordHeldNote(int Pitch, int Source, double StartBeat, float Velocity);

public enum RecordingStartStatus
{
    Started = 0,
    NoArmedTrack = 1,
    AudioInputFailed = 2,
    SessionPerformance = 3,
    /// <summary>A Session audio slot can't record while an Arrangement audio take runs; that take goes on.</summary>
    ArrangementTakeRunning = 4,
}
public enum RecordingSkipReason { InputUnavailable = 1, TooMany = 2, SwitchedOff = 3, MixedSources = 4 }
public enum TakeRetryResult { Failed = -1, None = 0, Arrangement = 1, Session = 2 }
