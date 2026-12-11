// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Engine.Interop;

namespace Nota.Engine;

public sealed partial class Track
{
    public int TakeCount
    {
        get { EnsureAvailable(); return NativeMethods.TakeCount(_engine.Handle, Id); }
    }

    public bool TryGetTakeInfo(int index, out TakeInfo info)
    {
        EnsureAvailable();
        bool ok = NativeMethods.TakeInfo(_engine.Handle, Id, index, out var native) != 0;
        info = ok
            ? new TakeInfo(native.Id, native.Number, native.Group, native.Reserved, native.OriginBeat,
                native.StartBeat, native.LengthBeats, native.SourceOffsetFrames, native.LengthFrames, native.SampleId)
            : default;
        return ok;
    }

    /// <summary>Read min/max peaks over the recorded range and return the number of buckets.</summary>
    public int ReadTakePeaks(int index, float[] outMinMax, int maxPoints)
    {
        ArgumentNullException.ThrowIfNull(outMinMax);
        EnsureAvailable();
        return NativeMethods.TakePeaks(_engine.Handle, Id, index, outMinMax, maxPoints);
    }

    /// <summary>Use the take over the given beat range, clamped to the recorded range.</summary>
    public bool CompTake(int takeId, double startBeat, double endBeat)
    {
        EnsureAvailable();
        return NativeMethods.TakeComp(_engine.Handle, Id, takeId, startBeat, endBeat) == EngineResult.Ok;
    }

    /// <summary>Remove a take while preserving the audio the comp plays.</summary>
    public bool DeleteTake(int takeId)
    {
        EnsureAvailable();
        return NativeMethods.TakeDelete(_engine.Handle, Id, takeId) == EngineResult.Ok;
    }

    /// <summary>Commit the comp to clips and remove its take lanes.</summary>
    public bool FlattenTakes()
    {
        EnsureAvailable();
        return NativeMethods.TakesFlatten(_engine.Handle, Id) == EngineResult.Ok;
    }

    public int GetClipTakeId(int clipIndex)
    {
        EnsureAvailable();
        return NativeMethods.ClipTakeId(_engine.Handle, Id, clipIndex);
    }

    public void SetClipTakeId(int clipIndex, int takeId)
    {
        EnsureAvailable();
        NativeMethods.ClipSetTakeId(_engine.Handle, Id, clipIndex, takeId);
    }

    public int RestoreTake(string path, int number, int group, double originBeat, double sourceOffsetFrames, long lengthFrames)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        EnsureAvailable();
        return NativeMethods.RestoreTake(_engine.Handle, Id, path, number, group, originBeat, sourceOffsetFrames, lengthFrames);
    }

    public int GetClipJoinedEdges(int clipIndex)
    {
        EnsureAvailable();
        return NativeMethods.ClipJoinedEdges(_engine.Handle, Id, clipIndex);
    }

    public void RestoreJoinedEdges(int[] edges)
    {
        ArgumentNullException.ThrowIfNull(edges);
        EnsureAvailable();
        NativeMethods.TrackRestoreJoinedEdges(_engine.Handle, Id, edges, edges.Length);
    }

    public bool RunTakeRecordTest(float[] interleavedStereo, int frames, double startBeat)
    {
        EnsureAvailable();
        return NativeMethods.TakeRecordTest(_engine.Handle, Id, interleavedStereo, frames, startBeat) != 0;
    }

    public bool RunTakeRecordTestN(float[] interleaved, int channels, int frames, double startBeat)
    {
        EnsureAvailable();
        return NativeMethods.TakeRecordTestN(_engine.Handle, Id, interleaved, channels, frames, startBeat) != 0;
    }
}

public readonly record struct TakeInfo(int Id, int Number, int Group, int Reserved, double OriginBeat,
    double StartBeat, double LengthBeats, double SourceOffsetFrames, long LengthFrames, long SampleId);
