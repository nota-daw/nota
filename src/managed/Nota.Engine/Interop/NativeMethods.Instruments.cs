// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Runtime.InteropServices;

namespace Nota.Engine.Interop;

internal static partial class NativeMethods
{
    [LibraryImport(Library, EntryPoint = "nota_track_mosaic_set_program", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int MosaicSetProgram(EngineHandle engine, int trackId, string text, int checkpoint);

    [LibraryImport(Library, EntryPoint = "nota_track_mosaic_program")]
    internal static unsafe partial int MosaicProgram(EngineHandle engine, int trackId, byte* output, int cap);

    [LibraryImport(Library, EntryPoint = "nota_track_mosaic_zone_sample_id")]
    internal static partial long MosaicZoneSampleId(EngineHandle engine, int trackId, int zone);

    // ---- Nota Aurora custom wavetables (specs/053) ----
    [LibraryImport(Library, EntryPoint = "nota_aurora_table_build", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int AuroraTableBuild(string path, out IntPtr table);

    [LibraryImport(Library, EntryPoint = "nota_aurora_table_from_frames", StringMarshalling = StringMarshalling.Utf8)]
    internal static unsafe partial int AuroraTableFromFrames(float* frames, int count, string name, int origin, out IntPtr table);

    [LibraryImport(Library, EntryPoint = "nota_aurora_table_frames")]
    internal static unsafe partial long AuroraTableFrames(AuroraTableHandle table, float* output, long cap);

    [LibraryImport(Library, EntryPoint = "nota_aurora_table_free")]
    internal static partial void AuroraTableFree(IntPtr table);

    [LibraryImport(Library, EntryPoint = "nota_track_aurora_set_table")]
    internal static partial int AuroraSetTable(EngineHandle engine, int trackId, int osc, AuroraTableHandle table, int checkpoint);

    [LibraryImport(Library, EntryPoint = "nota_track_aurora_clear_table")]
    internal static partial int AuroraClearTable(EngineHandle engine, int trackId, int osc);

    [LibraryImport(Library, EntryPoint = "nota_track_aurora_set_source")]
    internal static partial int AuroraSetSource(EngineHandle engine, int trackId, int osc, int useCustom, int checkpoint);

    [LibraryImport(Library, EntryPoint = "nota_track_aurora_set_missing", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int AuroraSetMissing(EngineHandle engine, int trackId, int osc, string name);

    [LibraryImport(Library, EntryPoint = "nota_track_aurora_table_read")]
    internal static unsafe partial long AuroraTableRead(EngineHandle engine, int trackId, int osc, float* output, long cap);

    [LibraryImport(Library, EntryPoint = "nota_track_aurora_table_preview")]
    internal static unsafe partial int AuroraTablePreview(EngineHandle engine, int trackId, int osc, int repFrames, int gridFrames, int points, float* output, int cap);

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct NativeLfoPreviewPosition(float Phase, float Value);

    [LibraryImport(Library, EntryPoint = "nota_instrument_mod_fx_preview")]
    private static unsafe partial int ReadInstrumentModFxPreviewNative(EngineHandle engine, int trackId, int rack,
        int chain, int part, int side, float* output, int frames);

    internal static unsafe int ReadInstrumentModFxPreview(EngineHandle engine, int trackId, int rack,
        int chain, int part, int side, Span<float> output)
    {
        int frames = output.Length / 3;
        if (frames < 2) return 0;
        fixed (float* samples = output)
            return ReadInstrumentModFxPreviewNative(engine, trackId, rack, chain, part, side, samples, frames);
    }

    [LibraryImport(Library, EntryPoint = "nota_instrument_lfo_preview")]
    private static unsafe partial int ReadInstrumentLfoPreviewNative(EngineHandle engine, int trackId, int rack, int chain,
        int part, int side, int lfo, float* output, int cap, out NativeLfoPreviewPosition position);

    internal static unsafe InstrumentLfoPreview ReadLfoPreview(EngineHandle engine, int trackId, int rack, int chain,
        int part, int side, int lfo, Span<float> output)
    {
        fixed (float* samples = output)
        {
            int count = ReadInstrumentLfoPreviewNative(engine, trackId, rack, chain, part, side, lfo, samples, output.Length, out var position);
            return count > 0 ? new(count, position.Phase, position.Value) : default;
        }
    }

    [LibraryImport(Library, EntryPoint = "nota_track_aurora_state")]
    internal static unsafe partial int AuroraState(EngineHandle engine, int trackId, int includeTables, byte* output, int cap);

    // Nota Rhythm per-voice insert chains + kit label.
    [LibraryImport(Library, EntryPoint = "nota_rhythm_voice_device_count")]
    internal static partial int RhythmVoiceDeviceCount(EngineHandle engine, int trackId, int voice);

    [LibraryImport(Library, EntryPoint = "nota_rhythm_voice_device_id")]
    internal static partial ulong RhythmVoiceDeviceId(EngineHandle engine, int trackId, int voice, int dev);

    [LibraryImport(Library, EntryPoint = "nota_rhythm_voice_device_get_state")]
    internal static partial int RhythmVoiceDeviceGetState(EngineHandle engine, int trackId, int voice, int dev, [Out] byte[]? output, int capacity);

    [LibraryImport(Library, EntryPoint = "nota_rhythm_add_voice_device")]
    internal static partial int RhythmAddVoiceDevice(EngineHandle engine, int trackId, int voice, int kind);

    [LibraryImport(Library, EntryPoint = "nota_rhythm_remove_voice_device")]
    internal static partial int RhythmRemoveVoiceDevice(EngineHandle engine, int trackId, int voice, int dev);

    [LibraryImport(Library, EntryPoint = "nota_rhythm_move_voice_device")]
    internal static partial int RhythmMoveVoiceDevice(EngineHandle engine, int trackId, int voice, int from, int to);

    [LibraryImport(Library, EntryPoint = "nota_rhythm_voice_device_name")]
    internal static partial IntPtr RhythmVoiceDeviceName(EngineHandle engine, int trackId, int voice, int dev);

    [LibraryImport(Library, EntryPoint = "nota_rhythm_voice_device_builtin_kind")]
    internal static partial int RhythmVoiceDeviceBuiltinKind(EngineHandle engine, int trackId, int voice, int dev);

    [LibraryImport(Library, EntryPoint = "nota_rhythm_voice_device_param_count")]
    internal static partial int RhythmVoiceDeviceParamCount(EngineHandle engine, int trackId, int voice, int dev);

    [LibraryImport(Library, EntryPoint = "nota_rhythm_voice_device_param_name")]
    internal static partial IntPtr RhythmVoiceDeviceParamName(EngineHandle engine, int trackId, int voice, int dev, int param);

    [LibraryImport(Library, EntryPoint = "nota_rhythm_voice_device_param_min")]
    internal static partial float RhythmVoiceDeviceParamMin(EngineHandle engine, int trackId, int voice, int dev, int param);

    [LibraryImport(Library, EntryPoint = "nota_rhythm_voice_device_param_max")]
    internal static partial float RhythmVoiceDeviceParamMax(EngineHandle engine, int trackId, int voice, int dev, int param);

    [LibraryImport(Library, EntryPoint = "nota_rhythm_voice_device_param_get")]
    internal static partial float RhythmVoiceDeviceParamGet(EngineHandle engine, int trackId, int voice, int dev, int param);

    [LibraryImport(Library, EntryPoint = "nota_rhythm_voice_device_param_set")]
    internal static partial void RhythmVoiceDeviceParamSet(EngineHandle engine, int trackId, int voice, int dev, int param, float value);

    [LibraryImport(Library, EntryPoint = "nota_rhythm_voice_device_bypassed")]
    internal static partial int RhythmVoiceDeviceBypassed(EngineHandle engine, int trackId, int voice, int dev);

    [LibraryImport(Library, EntryPoint = "nota_rhythm_voice_device_gain_reduction")]
    internal static partial float RhythmVoiceDeviceGainReduction(EngineHandle engine, int trackId, int voice, int dev);

    [LibraryImport(Library, EntryPoint = "nota_rhythm_voice_device_scope")]
    internal static partial int RhythmVoiceDeviceScope(EngineHandle engine, int trackId, int voice, int dev, [Out] float[] outSamples, int maxSamples);

    [LibraryImport(Library, EntryPoint = "nota_rhythm_voice_device_layer_wave")]
    internal static partial int RhythmVoiceDeviceLayerWave(EngineHandle engine, int trackId, int voice, int dev, int layer, [Out] float[] outSamples, int maxSamples);

    [LibraryImport(Library, EntryPoint = "nota_rhythm_voice_device_text")]
    internal static partial int RhythmVoiceDeviceText(EngineHandle engine, int trackId, int voice, int dev, int id, [Out] byte[]? outBytes, int cap);

    [LibraryImport(Library, EntryPoint = "nota_rhythm_voice_device_action")]
    internal static partial void RhythmVoiceDeviceAction(EngineHandle engine, int trackId, int voice, int dev, int id, int iarg, float farg);

    [LibraryImport(Library, EntryPoint = "nota_rhythm_voice_device_set_state")]
    internal static partial int RhythmVoiceDeviceSetState(EngineHandle engine, int trackId, int voice, int dev, byte[] data, int size);

    [LibraryImport(Library, EntryPoint = "nota_rhythm_voice_device_load_file", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int RhythmVoiceDeviceLoadFile(EngineHandle engine, int trackId, int voice, int dev, string path);

    [LibraryImport(Library, EntryPoint = "nota_rhythm_set_voice_device_bypassed")]
    internal static partial void RhythmSetVoiceDeviceBypassed(EngineHandle engine, int trackId, int voice, int dev, int bypassed);

    [LibraryImport(Library, EntryPoint = "nota_rhythm_kit_name")]
    internal static partial IntPtr RhythmKitName(EngineHandle engine, int trackId);

    [LibraryImport(Library, EntryPoint = "nota_rhythm_set_kit_name", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial void RhythmSetKitName(EngineHandle engine, int trackId, string name);

    // Nota Rhythm macros: names + mappings (the values are the macro1..8 plugin params).
    [LibraryImport(Library, EntryPoint = "nota_rhythm_macro_name")]
    internal static partial IntPtr RhythmMacroName(EngineHandle engine, int trackId, int macro);

    [LibraryImport(Library, EntryPoint = "nota_rhythm_set_macro_name", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial void RhythmSetMacroName(EngineHandle engine, int trackId, int macro, string name);

    [LibraryImport(Library, EntryPoint = "nota_rhythm_add_macro_mapping")]
    internal static partial int RhythmAddMacroMapping(EngineHandle engine, int trackId, int macro, int voice, int device, int param, float lo, float hi);

    [LibraryImport(Library, EntryPoint = "nota_rhythm_macro_mapping_count")]
    internal static partial int RhythmMacroMappingCount(EngineHandle engine, int trackId);

    [LibraryImport(Library, EntryPoint = "nota_rhythm_macro_mapping_info")]
    internal static partial int RhythmMacroMappingInfo(EngineHandle engine, int trackId, int index, out int macro, out int voice,
        out int device, out int param, out float lo, out float hi, out int curve);

    [LibraryImport(Library, EntryPoint = "nota_rhythm_remove_macro_mapping")]
    internal static partial int RhythmRemoveMacroMapping(EngineHandle engine, int trackId, int index);

    [LibraryImport(Library, EntryPoint = "nota_rhythm_set_macro_mapping_range")]
    internal static partial int RhythmSetMacroMappingRange(EngineHandle engine, int trackId, int index, float lo, float hi);

    [LibraryImport(Library, EntryPoint = "nota_rhythm_set_macro_mapping_curve")]
    internal static partial int RhythmSetMacroMappingCurve(EngineHandle engine, int trackId, int index, int curve);

    [LibraryImport(Library, EntryPoint = "nota_rhythm_clear_macros")]
    internal static partial void RhythmClearMacros(EngineHandle engine, int trackId);

    [LibraryImport(Library, EntryPoint = "nota_track_sampler_play_position")]
    internal static partial float SamplerPlayPosition(EngineHandle engine, int trackId);
}

[StructLayout(LayoutKind.Sequential)]
internal unsafe struct NotaAuroraTableInfoRaw
{
    public int Frames;
    public int Origin;
    public int TruncatedLength;
    public int TruncatedFrames;
    public int UseCustom;
    public int Missing;
    public uint Serial;
    public fixed byte Hash[16];
    public fixed byte Name[256];
}
