// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Runtime.InteropServices;

namespace Nota.Engine.Interop;

internal static partial class NativeMethods
{
    [LibraryImport(Library, EntryPoint = "nota_audition_create")]
    internal static partial IntPtr AuditionCreate(double sampleRate);

    [LibraryImport(Library, EntryPoint = "nota_audition_destroy")]
    internal static partial void AuditionDestroy(IntPtr rig);

    [LibraryImport(Library, EntryPoint = "nota_audition_set_instrument")]
    internal static partial int AuditionSetInstrument(AuditionHandle rig, int kind);

    [LibraryImport(Library, EntryPoint = "nota_audition_instrument_param", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int AuditionInstrumentParam(AuditionHandle rig, string id, float value);

    [LibraryImport(Library, EntryPoint = "nota_audition_add_device")]
    internal static partial int AuditionAddDevice(AuditionHandle rig, int kind);

    [LibraryImport(Library, EntryPoint = "nota_audition_device_param", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int AuditionDeviceParam(AuditionHandle rig, int index, string name, float value);

    [LibraryImport(Library, EntryPoint = "nota_audition_add_midi_effect")]
    internal static partial int AuditionAddMidiEffect(AuditionHandle rig, int kind);

    [LibraryImport(Library, EntryPoint = "nota_audition_midi_param", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int AuditionMidiParam(AuditionHandle rig, int index, string name, float value);

    [LibraryImport(Library, EntryPoint = "nota_audition_set_sampler_sample", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int AuditionSetSamplerSample(AuditionHandle rig, string? path, int rootNote);

    [LibraryImport(Library, EntryPoint = "nota_audition_set_mosaic_program", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int AuditionSetMosaicProgram(AuditionHandle rig, string text);

    [LibraryImport(Library, EntryPoint = "nota_audition_instrument_state")]
    internal static partial int AuditionInstrumentState(AuditionHandle rig, byte[] data, int size);

    [LibraryImport(Library, EntryPoint = "nota_audition_add_source_from")]
    internal static partial int AuditionAddSourceFrom(AuditionHandle rig, AuditionHandle part, float gain);

    [LibraryImport(Library, EntryPoint = "nota_audition_use_cached_source", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int AuditionUseCachedSource(AuditionHandle rig, string key);

    [LibraryImport(Library, EntryPoint = "nota_audition_cache_source", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int AuditionCacheSource(AuditionHandle rig, string key, float targetPeak);

    [LibraryImport(Library, EntryPoint = "nota_audition_use_kit")]
    internal static partial int AuditionUseKit(AuditionHandle rig);

    [LibraryImport(Library, EntryPoint = "nota_audition_kit_add_pad", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int AuditionKitAddPad(AuditionHandle rig, int note, string path, float gain, float pan, int choke);

    [LibraryImport(Library, EntryPoint = "nota_audition_kit_pad_add_device")]
    internal static partial int AuditionKitPadAddDevice(AuditionHandle rig, int pad, int kind);

    [LibraryImport(Library, EntryPoint = "nota_audition_kit_pad_device_param", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int AuditionKitPadDeviceParam(AuditionHandle rig, int pad, int device, string name, float value);

    [LibraryImport(Library, EntryPoint = "nota_audition_set_source_file", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int AuditionSetSourceFile(AuditionHandle rig, string path, double maxSeconds);

    [LibraryImport(Library, EntryPoint = "nota_audition_cancel")]
    internal static partial void AuditionCancel(AuditionHandle rig);

    [LibraryImport(Library, EntryPoint = "nota_audition_peaks")]
    internal static partial int AuditionPeaks(AuditionHandle rig, [Out] float[] outMinMax, int maxPoints);

    [LibraryImport(Library, EntryPoint = "nota_audition_seconds")]
    internal static partial double AuditionSeconds(AuditionHandle rig);

    [LibraryImport(Library, EntryPoint = "nota_engine_audition_store", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial EngineResult AuditionStore(EngineHandle engine, AuditionHandle rig, string key);

    [LibraryImport(Library, EntryPoint = "nota_engine_audition_cached", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int AuditionCached(EngineHandle engine, string key);

    [LibraryImport(Library, EntryPoint = "nota_engine_preview_cached_at", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int PreviewCachedAt(EngineHandle engine, string key, double startSeconds);

    [LibraryImport(Library, EntryPoint = "nota_engine_preview_scope")]
    internal static partial int PreviewScope(EngineHandle engine, [Out] float[] output, int n);

    [StructLayout(LayoutKind.Sequential)]
    internal struct NotaAuditionNote
    {
        public double StartBeat;
        public double LengthBeats;
        public int Pitch;
        public float Velocity;
    }

    [LibraryImport(Library, EntryPoint = "nota_audition_render")]
    internal static unsafe partial long AuditionRender(
        AuditionHandle rig,
        NotaAuditionNote* notes,
        int count,
        double bpm,
        double phraseBeats,
        double maxTailSeconds,
        int flags);
}
