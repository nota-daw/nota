// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Engine.Interop;

namespace Nota.Engine;

public sealed partial class TrackCollection
{
    public bool SplitFades
    {
        get => NativeMethods.EngineSplitFades(_engine.Handle) != 0;
        set => NativeMethods.EngineSetSplitFades(_engine.Handle, value ? 1 : 0);
    }

    public bool AutomationLock
    {
        get => NativeMethods.AutomationLock(_engine.Handle) != 0;
        set => NativeMethods.SetAutomationLock(_engine.Handle, value ? 1 : 0);
    }

    public bool LastMoveKeptDeviceAutomation => NativeMethods.LastMoveKeptDeviceAutomation(_engine.Handle) != 0;
    public int ClipboardClipKind => NativeMethods.ClipClipboardKind(_engine.Handle);
    public int ClipboardBlockCount => NativeMethods.ClipsBlockCount(_engine.Handle);
    public long WarpBuildRemaining => NativeMethods.WarpBuildRemaining(_engine.Handle);

    public bool MoveClipBlock(ReadOnlySpan<ClipPlacementMove> moves) => EditClipBlock(moves, ClipBlockEditMode.Move);
    public bool CopyClipBlockAt(ReadOnlySpan<ClipPlacementMove> moves) => EditClipBlock(moves, ClipBlockEditMode.Copy);
    public bool LinkClipBlockAt(ReadOnlySpan<ClipPlacementMove> moves) => EditClipBlock(moves, ClipBlockEditMode.Link);

    public bool DeleteClipsInRange(int[] trackIds, double startBeat, double endBeat)
    {
        ArgumentNullException.ThrowIfNull(trackIds);
        return NativeMethods.ClipsDeleteRange(_engine.Handle, trackIds, trackIds.Length, startBeat, endBeat) == EngineResult.Ok;
    }

    public double DuplicateRange(int[] trackIds, double startBeat, double endBeat)
    {
        ArgumentNullException.ThrowIfNull(trackIds);
        double length = NativeMethods.ClipsDuplicateRange(_engine.Handle, trackIds, trackIds.Length, startBeat, endBeat);
        return length > 0 ? length : 0;
    }

    public bool InsertTime(double atBeat, double lengthBeats, bool duplicate) =>
        NativeMethods.ArrangementInsertTime(_engine.Handle, atBeat, lengthBeats, duplicate ? 1 : 0) == EngineResult.Ok;

    public bool SplitClipsInRange(int[] trackIds, double startBeat, double endBeat)
    {
        ArgumentNullException.ThrowIfNull(trackIds);
        return NativeMethods.ClipsSplitRange(_engine.Handle, trackIds, trackIds.Length, startBeat, endBeat) == EngineResult.Ok;
    }

    public bool FadeSplits(int[] trackIds, int[] clipIndices)
    {
        ArgumentNullException.ThrowIfNull(trackIds);
        ArgumentNullException.ThrowIfNull(clipIndices);
        if (trackIds.Length == 0 || trackIds.Length != clipIndices.Length)
            return false;
        return NativeMethods.ClipsFadeSplits(_engine.Handle, trackIds, clipIndices, trackIds.Length) == EngineResult.Ok;
    }

    public bool ConsolidateRange(int[] trackIds, double startBeat, double endBeat)
    {
        ArgumentNullException.ThrowIfNull(trackIds);
        return NativeMethods.ClipsConsolidateRange(_engine.Handle, trackIds, trackIds.Length, startBeat, endBeat) == EngineResult.Ok;
    }

    public bool CopyClipBlock(ReadOnlySpan<ClipRef> clips)
    {
        var (tracks, indices) = SplitRefs(clips);
        return NativeMethods.ClipsBlockCopy(_engine.Handle, tracks, indices, clips.Length) == EngineResult.Ok;
    }

    public bool CutClipBlock(ReadOnlySpan<ClipRef> clips)
    {
        var (tracks, indices) = SplitRefs(clips);
        return NativeMethods.ClipsBlockCut(_engine.Handle, tracks, indices, clips.Length) == EngineResult.Ok;
    }

    public int PasteClipBlock(double atBeat, int destTrackId = -1) =>
        NativeMethods.ClipsBlockPaste(_engine.Handle, atBeat, destTrackId);

    public double DuplicateClipBlock(ReadOnlySpan<ClipRef> clips)
    {
        var (tracks, indices) = SplitRefs(clips);
        return NativeMethods.ClipsBlockDuplicate(_engine.Handle, tracks, indices, clips.Length);
    }

    public bool CopyRange(int[] trackIds, double startBeat, double endBeat)
    {
        ArgumentNullException.ThrowIfNull(trackIds);
        return NativeMethods.ClipsCopyRange(_engine.Handle, trackIds, trackIds.Length, startBeat, endBeat) == EngineResult.Ok;
    }

    public bool CutRange(int[] trackIds, double startBeat, double endBeat)
    {
        ArgumentNullException.ThrowIfNull(trackIds);
        return NativeMethods.ClipsCutRange(_engine.Handle, trackIds, trackIds.Length, startBeat, endBeat) == EngineResult.Ok;
    }

    public int ArrangementClipsToSession(ReadOnlySpan<ClipRef> clips, int startScene = -1)
    {
        var (tracks, indices) = SplitRefs(clips);
        return NativeMethods.ClipsToSession(_engine.Handle, tracks, indices, clips.Length, startScene);
    }

    public int PasteClipBlockToSession(int destTrackId, int startScene) =>
        NativeMethods.ClipsBlockPasteToSession(_engine.Handle, destTrackId, startScene);

    public int SessionSlotsToArrangement(ReadOnlySpan<ClipRef> slots, double atBeat, int destTrackId = -1)
    {
        var (tracks, scenes) = SplitRefs(slots);
        return NativeMethods.SessionSlotsToArrangement(_engine.Handle, tracks, scenes, slots.Length, atBeat, destTrackId);
    }

    public ClipRef[] GetLastPlacedClips()
    {
        EngineHandle handle = _engine.Handle;
        int count = NativeMethods.ClipsLastPlaced(handle, null, null, 0);
        if (count <= 0)
            return [];
        var tracks = new int[count];
        var indices = new int[count];
        int written = NativeMethods.ClipsLastPlaced(handle, tracks, indices, count);
        var result = new ClipRef[Math.Max(0, written)];
        for (int i = 0; i < result.Length; i++)
            result[i] = new ClipRef(tracks[i], indices[i]);
        return result;
    }

    public void SetDeferWarpBuild(bool defer) =>
        NativeMethods.SetDeferWarpBuild(_engine.Handle, defer ? 1 : 0);

    public long WarpBuildStep(int maxFrames) =>
        NativeMethods.WarpBuildStep(_engine.Handle, maxFrames);

    public long WarpBuildPoll() =>
        NativeMethods.WarpBuildPoll(_engine.Handle);

    public void CancelFreeze() =>
        NativeMethods.TrackFreezeCancel(_engine.Handle);

    public long TakeFreezeCapture(float[] outFrames)
    {
        ArgumentNullException.ThrowIfNull(outFrames);
        return NativeMethods.TrackFreezeTake(_engine.Handle, outFrames, outFrames.Length / 2);
    }

    private enum ClipBlockEditMode { Move, Copy, Link }

    private bool EditClipBlock(ReadOnlySpan<ClipPlacementMove> moves, ClipBlockEditMode mode)
    {
        EngineHandle handle = _engine.Handle;
        if (moves.IsEmpty)
            return false;
        var tracks = new int[moves.Length];
        var clips = new int[moves.Length];
        var dests = new int[moves.Length];
        var starts = new double[moves.Length];
        for (int i = 0; i < moves.Length; i++)
        {
            ClipPlacementMove move = moves[i];
            tracks[i] = move.TrackId;
            clips[i] = move.ClipIndex;
            dests[i] = move.DestinationTrackId;
            starts[i] = move.NewStartBeat;
        }
        EngineResult result = mode switch
        {
            ClipBlockEditMode.Copy => NativeMethods.ClipsBlockCopyAt(handle, tracks, clips, dests, starts, moves.Length),
            ClipBlockEditMode.Link => NativeMethods.ClipsBlockLinkAt(handle, tracks, clips, dests, starts, moves.Length),
            _ => NativeMethods.ClipsBlockMove(handle, tracks, clips, dests, starts, moves.Length),
        };
        return result == EngineResult.Ok;
    }

    private static (int[] Tracks, int[] Indices) SplitRefs(ReadOnlySpan<ClipRef> refs)
    {
        var tracks = new int[refs.Length];
        var indices = new int[refs.Length];
        for (int i = 0; i < refs.Length; i++)
        {
            tracks[i] = refs[i].TrackId;
            indices[i] = refs[i].Index;
        }
        return (tracks, indices);
    }
}

public readonly record struct ClipRef(int TrackId, int Index);
public readonly record struct ClipPlacementMove(int TrackId, int ClipIndex, int DestinationTrackId, double NewStartBeat);
