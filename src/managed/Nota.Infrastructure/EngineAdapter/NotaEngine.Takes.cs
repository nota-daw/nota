// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

namespace Nota.Infrastructure;

public sealed partial class NotaEngine
{
    // --- take lanes (specs/067) ---

    public int TakeCount(int trackId)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? track.TakeCount : 0; }

    public bool TryGetTakeInfo(int trackId, int index, out NotaTakeInfo info)
    {
        ThrowIfDisposed();
        if (TryTrack(trackId) is { } track && track.TryGetTakeInfo(index, out var take))
        {
            info = new NotaTakeInfo
            {
                Id = take.Id,
                Number = take.Number,
                Group = take.Group,
                Reserved = take.Reserved,
                OriginBeat = take.OriginBeat,
                StartBeat = take.StartBeat,
                LengthBeats = take.LengthBeats,
                SourceOffsetFrames = take.SourceOffsetFrames,
                LengthFrames = take.LengthFrames,
                SampleId = take.SampleId,
            };
            return true;
        }
        info = default;
        return false;
    }

    public int GetTakePeaks(int trackId, int index, float[] outMinMax, int maxPoints)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? track.ReadTakePeaks(index, outMinMax, maxPoints) : 0; }

    public bool CompTake(int trackId, int takeId, double startBeat, double endBeat)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track && track.CompTake(takeId, startBeat, endBeat); }

    public bool DeleteTake(int trackId, int takeId)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track && track.DeleteTake(takeId); }

    public bool FlattenTakes(int trackId)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track && track.FlattenTakes(); }

    public int ClipTakeId(int trackId, int clipIndex)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? track.GetClipTakeId(clipIndex) : 0; }

    public int RestoreTake(int trackId, string path, int number, int group, double originBeat, double sourceOffsetFrames, long lengthFrames)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? track.RestoreTake(path, number, group, originBeat, sourceOffsetFrames, lengthFrames) : -1; }

    public void SetClipTakeId(int trackId, int clipIndex, int takeId)
    { ThrowIfDisposed(); if (TryTrack(trackId) is { } track) track.SetClipTakeId(clipIndex, takeId); }

    public int ClipJoinedEdges(int trackId, int clipIndex)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? track.GetClipJoinedEdges(clipIndex) : 0; }

    public void RestoreJoinedEdges(int trackId, int[] edges)
    { ThrowIfDisposed(); if (TryTrack(trackId) is { } track) track.RestoreJoinedEdges(edges); }

    /// <summary>Smoke-test hook: record interleaved stereo into an audio track as a take started at
    /// <paramref name="startBeat"/> under the current loop, through the real capture path, no device.</summary>
    public bool TakeRecordTest(int trackId, float[] interleavedStereo, int frames, double startBeat)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track && track.RunTakeRecordTest(interleavedStereo, frames, startBeat); }

    public bool TakeRecordTestN(int trackId, float[] interleaved, int channels, int frames, double startBeat)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track && track.RunTakeRecordTestN(interleaved, channels, frames, startBeat); }
}
