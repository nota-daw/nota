// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Buffers;
using Nota.Engine.Interop;

namespace Nota.Engine;

/// <summary>Authoring-thread controls for recording takes.</summary>
public sealed class Recorder
{
    private readonly Engine _engine;

    internal Recorder(Engine engine) => _engine = engine;

    public bool IsRecording => NativeMethods.IsRecording(_engine.Handle) != 0;
    public int RecordStartStatus => NativeMethods.RecordStartStatus(_engine.Handle);
    public int AudioRecordTrackId => NativeMethods.AudioRecordTrack(_engine.Handle);
    public double AudioRecordStartBeat => NativeMethods.AudioRecordStartBeat(_engine.Handle);
    public double AudioRecordLengthBeats => NativeMethods.AudioRecordLengthBeats(_engine.Handle);

    public void Start() => EngineException.Check(SetRecording(true), nameof(Start));
    public void Stop() => EngineException.Check(SetRecording(false), nameof(Stop));

    public int RetryTake() => NativeMethods.RetryTake(_engine.Handle);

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

    public (int TrackId, int Reason)[] GetSkippedTracks()
    {
        EngineHandle handle = _engine.Handle;
        int count = NativeMethods.RecordSkipped(handle, null, null, 0);
        if (count <= 0)
            return [];
        var ids = new int[count];
        var reasons = new int[count];
        int written = Math.Min(count, NativeMethods.RecordSkipped(handle, ids, reasons, count));
        var result = new (int, int)[Math.Max(0, written)];
        for (int i = 0; i < result.Length; i++)
            result[i] = (ids[i], reasons[i]);
        return result;
    }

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

    internal EngineResult SetRecording(bool enabled) => NativeMethods.SetRecording(_engine.Handle, enabled ? 1 : 0);

    internal int RunTakeRecordTestArmed(float[] interleaved, int channels, int frames, double startBeat) =>
        NativeMethods.TakeRecordTestArmed(_engine.Handle, interleaved, channels, frames, startBeat);

    internal int RunTakeRecordTestArmedDisarm(float[] interleaved, int channels, int frames, double startBeat, int disarmTrackId, int disarmAtFrame) =>
        NativeMethods.TakeRecordTestArmedDisarm(_engine.Handle, interleaved, channels, frames, startBeat, disarmTrackId, disarmAtFrame);

    internal void RunInputBlockTest(float[] interleaved, int frames, int channels) =>
        NativeMethods.InputBlockTest(_engine.Handle, interleaved, frames, channels);
}

public readonly record struct RecordHeldNote(int Pitch, int Source, double StartBeat, float Velocity);
