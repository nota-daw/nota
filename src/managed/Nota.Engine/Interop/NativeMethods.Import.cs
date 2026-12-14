// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Runtime.InteropServices;

namespace Nota.Engine.Interop;

internal static partial class NativeMethods
{
    [LibraryImport(Library, EntryPoint = "nota_audio_import_open", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial IntPtr AudioImportOpen(string path);

    [LibraryImport(Library, EntryPoint = "nota_audio_import_close")]
    internal static partial void AudioImportClose(IntPtr job);

    [LibraryImport(Library, EntryPoint = "nota_audio_import_step")]
    internal static partial int AudioImportStep(AudioImportHandle job, long maxFrames);

    [LibraryImport(Library, EntryPoint = "nota_audio_import_peaks")]
    internal static partial int AudioImportPeaks(AudioImportHandle job, [Out] float[] outMinMax, int maxPoints);

    [LibraryImport(Library, EntryPoint = "nota_audio_import_peak_table")]
    internal static partial long AudioImportPeakTable(AudioImportHandle job, [Out] float[]? outTable, long maxFloats);

    [LibraryImport(Library, EntryPoint = "nota_audio_import_seed_peak_table")]
    internal static partial int AudioImportSeedPeakTable(AudioImportHandle job, float[] table, long count);

    [LibraryImport(Library, EntryPoint = "nota_audio_import_detect_tempo")]
    internal static partial double AudioImportDetectTempo(AudioImportHandle job);

    [LibraryImport(Library, EntryPoint = "nota_track_add_imported_clip")]
    internal static partial int TrackAddImportedClip(EngineHandle engine, int trackId, AudioImportHandle job, double startBeat);

    [LibraryImport(Library, EntryPoint = "nota_clip_auto_warp_bpm")]
    internal static partial double ClipAutoWarpBpm(EngineHandle engine, int trackId, int clipIndex, double bpm);

    [StructLayout(LayoutKind.Sequential)]
    internal struct NotaAudioImportInfo
    {
        public int Channels;
        public double SampleRate;
        public long TotalFrames;
        public long DecodedFrames;
        public int Done;
    }

    [StructLayout(LayoutKind.Sequential)]
    internal unsafe struct NotaSampleAnalysis
    {
        public double DurationSec;
        public double SampleRate;
        public double Bpm;
        public int Channels;
        public int KeyTonic;
        public int KeyMode;
        public float KeyConfidence;
        public float TailRatio;
        public float PeakDb;
        public float RmsDb;
        public fixed float Timbre[16];   // NOTA_TIMBRE_DIMS
    }

    [LibraryImport(Library, EntryPoint = "nota_audio_import_info")]
    internal static partial EngineResult AudioImportInfo(AudioImportHandle job, out NotaAudioImportInfo info);

    [LibraryImport(Library, EntryPoint = "nota_audio_import_analyze")]
    internal static partial EngineResult AudioImportAnalyze(AudioImportHandle job, out NotaSampleAnalysis analysis);

    [LibraryImport(Library, EntryPoint = "nota_sample_analyze_file", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial EngineResult SampleAnalyzeFile(
        string path,
        double maxSeconds,
        out NotaSampleAnalysis analysis);
}
