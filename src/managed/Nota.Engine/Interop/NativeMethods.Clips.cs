// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Runtime.InteropServices;

namespace Nota.Engine.Interop;

internal static partial class NativeMethods
{
    [LibraryImport(Library, EntryPoint = "nota_track_get_clip_info")]
    internal static partial int GetClipInfo(EngineHandle engine, int trackId, int clipIndex, out NativeClipInfo info);

    [LibraryImport(Library, EntryPoint = "nota_clip_move")]
    internal static partial EngineResult ClipMove(EngineHandle engine, int trackId, int clipIndex, double newStartBeat);

    [LibraryImport(Library, EntryPoint = "nota_clip_move_to_track")]
    internal static partial EngineResult ClipMoveToTrack(EngineHandle engine, int srcTrackId, int clipIndex, int destTrackId, double newStartBeat);

    [LibraryImport(Library, EntryPoint = "nota_clip_trim")]
    internal static partial EngineResult ClipTrim(EngineHandle engine, int trackId, int clipIndex, double newStartBeat, double newLengthBeats);

    [LibraryImport(Library, EntryPoint = "nota_clip_stretch_midi")]
    internal static partial EngineResult ClipStretchMidi(EngineHandle engine, int trackId, int clipIndex, double newStartBeat, double newLengthBeats);

    [LibraryImport(Library, EntryPoint = "nota_clip_stretch_audio")]
    internal static partial EngineResult ClipStretchAudio(EngineHandle engine, int trackId, int clipIndex, double newStartBeat, double newLengthBeats);

    [LibraryImport(Library, EntryPoint = "nota_clip_resize_audio")]
    internal static partial EngineResult ClipResizeAudio(EngineHandle engine, int trackId, int clipIndex, double newStartBeat, double newLengthBeats);

    [LibraryImport(Library, EntryPoint = "nota_clip_set_source_region")]
    internal static partial EngineResult ClipSetSourceRegion(EngineHandle engine, int trackId, int clipIndex, double offsetFrames, long lengthFrames);

    [LibraryImport(Library, EntryPoint = "nota_clip_set_warp_trim")]
    internal static partial EngineResult ClipSetWarpTrim(EngineHandle engine, int trackId, int clipIndex, double playStart, double playEnd);

    [LibraryImport(Library, EntryPoint = "nota_clip_set_gain")]
    internal static partial EngineResult ClipSetGain(EngineHandle engine, int trackId, int clipIndex, float gain);

    [LibraryImport(Library, EntryPoint = "nota_clip_set_active")]
    internal static partial EngineResult ClipSetActive(EngineHandle engine, int trackId, int clipIndex, int active);

    [LibraryImport(Library, EntryPoint = "nota_clip_set_pitch")]
    internal static partial EngineResult ClipSetPitch(EngineHandle engine, int trackId, int clipIndex, float semitones);

    [LibraryImport(Library, EntryPoint = "nota_clip_set_reverse")]
    internal static partial EngineResult ClipSetReverse(EngineHandle engine, int trackId, int clipIndex, int reversed);

    [LibraryImport(Library, EntryPoint = "nota_clip_set_warp")]
    internal static partial EngineResult ClipSetWarp(EngineHandle engine, int trackId, int clipIndex, int enabled, int mode);

    [LibraryImport(Library, EntryPoint = "nota_clip_set_warp_length")]
    internal static partial EngineResult ClipSetWarpLength(EngineHandle engine, int trackId, int clipIndex, double beats);

    [LibraryImport(Library, EntryPoint = "nota_clip_auto_warp")]
    internal static partial double ClipAutoWarp(EngineHandle engine, int trackId, int clipIndex);

    [LibraryImport(Library, EntryPoint = "nota_clip_beat_warp")]
    internal static partial double ClipBeatWarp(EngineHandle engine, int trackId, int clipIndex);

    [LibraryImport(Library, EntryPoint = "nota_clip_split")]
    internal static partial int ClipSplit(EngineHandle engine, int trackId, int clipIndex, double atBeat);

    [LibraryImport(Library, EntryPoint = "nota_clip_duplicate")]
    internal static partial int ClipDuplicate(EngineHandle engine, int trackId, int clipIndex);

    [LibraryImport(Library, EntryPoint = "nota_clip_delete")]
    internal static partial EngineResult ClipDelete(EngineHandle engine, int trackId, int clipIndex);

    [LibraryImport(Library, EntryPoint = "nota_clip_retained_warp_peaks")]
    internal static partial int RetainedWarpPeaks(EngineHandle engine, int trackId, int clipIndex,
        double from, double to, [Out] float[] peaks, int count, [Out] float[] rms);

    [LibraryImport(Library, EntryPoint = "nota_clips_block_move")]
    internal static partial EngineResult ClipsBlockMove(EngineHandle engine, int[] trackIds, int[] clipIndices, int[] destTrackIds, double[] newStarts, int n);

    [LibraryImport(Library, EntryPoint = "nota_clips_block_copy_at")]
    internal static partial EngineResult ClipsBlockCopyAt(EngineHandle engine, int[] trackIds, int[] clipIndices, int[] destTrackIds, double[] newStarts, int n);

    [LibraryImport(Library, EntryPoint = "nota_clips_block_link_at")]
    internal static partial EngineResult ClipsBlockLinkAt(EngineHandle engine, int[] trackIds, int[] clipIndices, int[] destTrackIds, double[] newStarts, int n);

    [LibraryImport(Library, EntryPoint = "nota_midi_clip_ctl_list")]
    internal static partial int MidiClipCtlList(EngineHandle engine, int trackId, int clipIndex, [Out] int[]? outCtls, int cap);

    [LibraryImport(Library, EntryPoint = "nota_clip_set_warp_markers")]
    internal static partial EngineResult ClipSetWarpMarkers(EngineHandle engine, int trackId, int clipIndex, [In] double[] srcFrames, [In] double[] beats, int count);

    [LibraryImport(Library, EntryPoint = "nota_clip_get_warp_markers")]
    internal static partial int ClipGetWarpMarkers(EngineHandle engine, int trackId, int clipIndex, [Out] double[]? outSrc, [Out] double[]? outBeat, int maxCount);

    [LibraryImport(Library, EntryPoint = "nota_clips_fade_splits")]
    internal static partial EngineResult ClipsFadeSplits(EngineHandle engine, [In] int[] trackIds, [In] int[] clipIndices, int count);

    [LibraryImport(Library, EntryPoint = "nota_clip_copy")]
    internal static partial EngineResult ClipCopy(EngineHandle engine, int trackId, int clipIndex);

    [LibraryImport(Library, EntryPoint = "nota_clip_cut")]
    internal static partial EngineResult ClipCut(EngineHandle engine, int trackId, int clipIndex);

    [LibraryImport(Library, EntryPoint = "nota_clip_paste")]
    internal static partial int ClipPaste(EngineHandle engine, int destTrackId, double atBeat);

    [LibraryImport(Library, EntryPoint = "nota_clip_clipboard_kind")]
    internal static partial int ClipClipboardKind(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_clips_block_copy")]
    internal static partial EngineResult ClipsBlockCopy(EngineHandle engine, [In] int[] trackIds, [In] int[] clipIndices, int count);

    [LibraryImport(Library, EntryPoint = "nota_clips_block_cut")]
    internal static partial EngineResult ClipsBlockCut(EngineHandle engine, [In] int[] trackIds, [In] int[] clipIndices, int count);

    [LibraryImport(Library, EntryPoint = "nota_clips_block_paste")]
    internal static partial int ClipsBlockPaste(EngineHandle engine, double atBeat, int destTrackId);

    [LibraryImport(Library, EntryPoint = "nota_clips_to_session")]
    internal static partial int ClipsToSession(EngineHandle engine, [In] int[] trackIds, [In] int[] clipIndices, int count, int startScene);

    [LibraryImport(Library, EntryPoint = "nota_clips_block_paste_to_session")]
    internal static partial int ClipsBlockPasteToSession(EngineHandle engine, int destTrackId, int startScene);

    [LibraryImport(Library, EntryPoint = "nota_clips_block_duplicate")]
    internal static partial double ClipsBlockDuplicate(EngineHandle engine, [In] int[] trackIds, [In] int[] clipIndices, int count);

    [LibraryImport(Library, EntryPoint = "nota_clips_block_count")]
    internal static partial int ClipsBlockCount(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_clips_copy_range")]
    internal static partial EngineResult ClipsCopyRange(EngineHandle engine, [In] int[] trackIds, int n, double start, double end);

    [LibraryImport(Library, EntryPoint = "nota_clips_cut_range")]
    internal static partial EngineResult ClipsCutRange(EngineHandle engine, [In] int[] trackIds, int n, double start, double end);

    [LibraryImport(Library, EntryPoint = "nota_clips_delete_range")]
    internal static partial EngineResult ClipsDeleteRange(EngineHandle engine, [In] int[] trackIds, int n, double start, double end);

    [LibraryImport(Library, EntryPoint = "nota_clips_duplicate_range")]
    internal static partial double ClipsDuplicateRange(EngineHandle engine, [In] int[] trackIds, int n, double start, double end);

    [LibraryImport(Library, EntryPoint = "nota_arrangement_insert_time")]
    internal static partial EngineResult ArrangementInsertTime(EngineHandle engine, double at, double len, int duplicate);

    [LibraryImport(Library, EntryPoint = "nota_clips_split_range")]
    internal static partial EngineResult ClipsSplitRange(EngineHandle engine, [In] int[] trackIds, int n, double start, double end);

    [LibraryImport(Library, EntryPoint = "nota_clips_consolidate_range")]
    internal static partial EngineResult ClipsConsolidateRange(EngineHandle engine, [In] int[] trackIds, int n, double start, double end);

    [LibraryImport(Library, EntryPoint = "nota_clips_last_placed")]
    internal static partial int ClipsLastPlaced(EngineHandle engine, [Out] int[]? outTrackIds, [Out] int[]? outClipIndices, int cap);

    [LibraryImport(Library, EntryPoint = "nota_clip_set_name", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial EngineResult ClipSetName(EngineHandle engine, int trackId, int clipIndex, string name);

    [LibraryImport(Library, EntryPoint = "nota_clip_get_name")]
    internal static partial int ClipGetName(EngineHandle engine, int trackId, int clipIndex, [Out] byte[] outBuf, int cap);

    [LibraryImport(Library, EntryPoint = "nota_clip_source_id")]
    internal static partial ulong ClipSourceId(EngineHandle engine, int trackId, int clipIndex);

    [LibraryImport(Library, EntryPoint = "nota_clip_get_arrangement_loop")]
    internal static partial int ClipGetArrangementLoop(EngineHandle engine, int trackId, int clipIndex, out double begin, out double end, out double offset);

    [LibraryImport(Library, EntryPoint = "nota_clip_set_arrangement_loop")]
    internal static partial EngineResult ClipSetArrangementLoop(EngineHandle engine, int trackId, int clipIndex, double begin, double end,
        double offset, double duration, int checkpoint);

    [LibraryImport(Library, EntryPoint = "nota_clip_clear_arrangement_loop")]
    internal static partial EngineResult ClipClearArrangementLoop(EngineHandle engine, int trackId, int clipIndex, int checkpoint);

    [LibraryImport(Library, EntryPoint = "nota_clip_restore_source_id")]
    internal static partial EngineResult ClipRestoreSourceId(EngineHandle engine, int trackId, int clipIndex, ulong sourceId);

    [LibraryImport(Library, EntryPoint = "nota_clip_audio_loop_timing")]
    internal static partial int ClipAudioLoopTiming(EngineHandle engine, int trackId, int clipIndex,
        out double offset, out double duration, out int fades);

    [LibraryImport(Library, EntryPoint = "nota_clip_restore_audio_loop_timing")]
    internal static partial EngineResult ClipRestoreAudioLoopTiming(EngineHandle engine, int trackId, int clipIndex,
        double offset, double duration, int fades);

    [LibraryImport(Library, EntryPoint = "nota_clip_make_loop_occurrence_unique")]
    internal static partial int ClipMakeLoopOccurrenceUnique(EngineHandle engine, int trackId, int clipIndex, double beat);

    [LibraryImport(Library, EntryPoint = "nota_clip_make_unique")]
    internal static partial EngineResult ClipMakeUnique(EngineHandle engine, int trackId, int clipIndex);

    [LibraryImport(Library, EntryPoint = "nota_clip_get_peaks")]
    internal static partial int ClipGetPeaks(EngineHandle engine, int trackId, int clipIndex,
                                             [Out] float[] outMinMax, int maxPoints);

    [LibraryImport(Library, EntryPoint = "nota_clip_get_source_peaks")]
    internal static partial int ClipGetSourcePeaks(EngineHandle engine, int trackId, int clipIndex,
                                                   [Out] float[] outMinMax, int maxPoints);

    [LibraryImport(Library, EntryPoint = "nota_clip_get_warp_full_peaks")]
    internal static partial int ClipGetWarpFullPeaks(EngineHandle engine, int trackId, int clipIndex,
                                                     [Out] float[] outMinMax, int maxPoints);

    [LibraryImport(Library, EntryPoint = "nota_clip_get_warp_peaks_range")]
    internal static partial int ClipGetWarpPeaksRange(EngineHandle engine, int trackId, int clipIndex, double beat0, double beat1,
                                                      [Out] float[] outMinMax, int maxPoints);

    [LibraryImport(Library, EntryPoint = "nota_clip_get_source_peaks_range")]
    internal static partial int ClipGetSourcePeaksRange(EngineHandle engine, int trackId, int clipIndex, double frame0, double frame1,
                                                        [Out] float[] outMinMax, int maxPoints);

    [LibraryImport(Library, EntryPoint = "nota_clip_get_levels")]
    internal static partial int ClipGetLevels(EngineHandle engine, int trackId, int clipIndex, int view, double a, double b,
                                              [Out] float[] outMinMax, [Out] float[]? outRms, int maxPoints);

    internal const int ClipLevelsPlayed = 0, ClipLevelsSource = 1, ClipLevelsWarpFull = 2,
                       ClipLevelsWarpRange = 3, ClipLevelsSourceRange = 4,
                       ClipLevelsOverview = 0x100, ClipLevelsLeft = 0x200, ClipLevelsRight = 0x400;   // NOTA_CLIP_LEVELS_*
}

[StructLayout(LayoutKind.Sequential)]
internal struct NativeClipInfo
{
    public double StartBeat;
    public double LengthBeats;
    public int Kind;
    public int Active;
}
