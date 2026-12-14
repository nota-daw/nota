// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Runtime.InteropServices;

namespace Nota.Engine.Interop;

internal static partial class NativeMethods
{
    [LibraryImport(Library, EntryPoint = "nota_track_take_count")]
    internal static partial int TakeCount(EngineHandle engine, int trackId);

    [LibraryImport(Library, EntryPoint = "nota_track_take_peaks")]
    internal static partial int TakePeaks(EngineHandle engine, int trackId, int index, [Out] float[] outMinMax, int maxPoints);

    [LibraryImport(Library, EntryPoint = "nota_track_take_comp")]
    internal static partial EngineResult TakeComp(EngineHandle engine, int trackId, int takeId, double startBeat, double endBeat);

    [LibraryImport(Library, EntryPoint = "nota_track_take_delete")]
    internal static partial EngineResult TakeDelete(EngineHandle engine, int trackId, int takeId);

    [LibraryImport(Library, EntryPoint = "nota_track_takes_flatten")]
    internal static partial EngineResult TakesFlatten(EngineHandle engine, int trackId);

    [LibraryImport(Library, EntryPoint = "nota_clip_take_id")]
    internal static partial int ClipTakeId(EngineHandle engine, int trackId, int clipIndex);

    [LibraryImport(Library, EntryPoint = "nota_track_restore_take", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int RestoreTake(EngineHandle engine, int trackId, string path, int number, int group,
                                            double originBeat, double sourceOffsetFrames, long lengthFrames);

    [LibraryImport(Library, EntryPoint = "nota_clip_set_take_id")]
    internal static partial EngineResult ClipSetTakeId(EngineHandle engine, int trackId, int clipIndex, int takeId);

    [LibraryImport(Library, EntryPoint = "nota_clip_joined_edges")]
    internal static partial int ClipJoinedEdges(EngineHandle engine, int trackId, int clipIndex);

    [LibraryImport(Library, EntryPoint = "nota_track_restore_joined_edges")]
    internal static partial EngineResult TrackRestoreJoinedEdges(EngineHandle engine, int trackId, int[] edges, int count);

    [LibraryImport(Library, EntryPoint = "nota_take_record_test")]
    internal static partial int TakeRecordTest(EngineHandle engine, int trackId, float[] interleavedStereo, int frames, double startBeat);

    [LibraryImport(Library, EntryPoint = "nota_track_take_info")]
    internal static partial int TakeInfo(EngineHandle engine, int trackId, int index, out NativeTakeInfo info);
}
