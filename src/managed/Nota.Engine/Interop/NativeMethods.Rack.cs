// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Runtime.InteropServices;

namespace Nota.Engine.Interop;

internal static partial class NativeMethods
{
    [LibraryImport(Library, EntryPoint = "nota_engine_add_instrument_rack_track")]
    internal static partial int AddInstrumentRackTrack(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_add_drum_rack_track")]
    internal static partial int AddDrumRackTrack(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_rack_add_sampler_chain", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int RackAddSamplerChain(EngineHandle engine, int trackId, string path, int rootNote, int loop);

    [LibraryImport(Library, EntryPoint = "nota_rack_set_chain_sampler_sample", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int RackSetChainSamplerSample(EngineHandle engine, int trackId, int chain, string path, int rootNote);

    [LibraryImport(Library, EntryPoint = "nota_rack_open_chain_instrument_editor")]
    internal static partial void RackOpenChainInstrumentEditor(EngineHandle engine, int trackId, int chain);

    [LibraryImport(Library, EntryPoint = "nota_rack_open_chain_device_editor")]
    internal static partial void RackOpenChainDeviceEditor(EngineHandle engine, int trackId, int chain, int dev);

    [LibraryImport(Library, EntryPoint = "nota_rack_chain_instrument_plugin_id")]
    internal static partial IntPtr RackChainInstrumentPluginId(EngineHandle engine, int trackId, int chain);

    [LibraryImport(Library, EntryPoint = "nota_rack_chain_instrument_get_state")]
    internal static partial int RackChainInstrumentGetState(EngineHandle engine, int trackId, int chain, [Out] byte[]? outBuffer, int capacity);

    [LibraryImport(Library, EntryPoint = "nota_rack_chain_instrument_param_default")]
    internal static partial float RackChainInstrumentParamDefault(EngineHandle engine, int trackId, int chain, int param);

    [LibraryImport(Library, EntryPoint = "nota_rack_chain_instrument_scope")]
    internal static partial int RackChainInstrumentScope(EngineHandle engine, int trackId, int chain, [Out] float[] outv, int maxN);

    [LibraryImport(Library, EntryPoint = "nota_rack_chain_instrument_voice_count")]
    internal static partial int RackChainInstrumentVoiceCount(EngineHandle engine, int trackId, int chain);

    [LibraryImport(Library, EntryPoint = "nota_rack_chain_instrument_held_notes")]
    internal static partial int RackChainInstrumentHeldNotes(EngineHandle engine, int trackId, int chain, [Out] int[] outNotes, int maxN);

    [LibraryImport(Library, EntryPoint = "nota_rack_chain_instrument_action")]
    internal static partial void RackChainInstrumentAction(EngineHandle engine, int trackId, int chain, int id, int iarg, float farg);

    [LibraryImport(Library, EntryPoint = "nota_rack_chain_instrument_record_state_undo")]
    internal static partial int RackChainInstrumentRecordStateUndo(EngineHandle engine, int trackId, int chain, byte[] before, int size);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_chain_instrument_record_state_undo")]
    internal static partial int RackDevChainInstrumentRecordStateUndo(EngineHandle engine, int trackId, int deviceIndex, int chain, byte[] before, int size);

    [LibraryImport(Library, EntryPoint = "nota_rack_chain_instrument_set_state_undoable")]
    internal static partial int RackChainInstrumentSetStateUndoable(EngineHandle engine, int trackId, int chain, byte[] data, int size);

    [LibraryImport(Library, EntryPoint = "nota_rack_set_chain_sampler_root")]
    internal static partial int RackSetChainSamplerRoot(EngineHandle engine, int trackId, int chain, int rootNote);

    [LibraryImport(Library, EntryPoint = "nota_rack_chain_sampler_play_position")]
    internal static partial float RackChainSamplerPlayPosition(EngineHandle engine, int trackId, int chain);

    [LibraryImport(Library, EntryPoint = "nota_rack_add_plugin_instrument_chain")]
    internal static partial int RackAddPluginInstrumentChain(EngineHandle engine, int trackId, int catalogIndex);

    [LibraryImport(Library, EntryPoint = "nota_rack_add_plugin_chain_device")]
    internal static partial int RackAddPluginChainDevice(EngineHandle engine, int trackId, int chain, int catalogIndex);

    [LibraryImport(Library, EntryPoint = "nota_rack_chain_trigger_note")]
    internal static partial int RackChainTriggerNote(EngineHandle engine, int trackId, int chain);

    [LibraryImport(Library, EntryPoint = "nota_rack_set_chain_trigger_note")]
    internal static partial void RackSetChainTriggerNote(EngineHandle engine, int trackId, int chain, int note);

    [LibraryImport(Library, EntryPoint = "nota_rack_chain_name")]
    internal static partial IntPtr RackChainName(EngineHandle engine, int trackId, int chain);

    [LibraryImport(Library, EntryPoint = "nota_rack_set_chain_name", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial void RackSetChainName(EngineHandle engine, int trackId, int chain, string name);

    [LibraryImport(Library, EntryPoint = "nota_rack_chain_count")]
    internal static partial int RackChainCount(EngineHandle engine, int trackId);

    [LibraryImport(Library, EntryPoint = "nota_rack_add_chain")]
    internal static partial int RackAddChain(EngineHandle engine, int trackId, int instKind);

    [LibraryImport(Library, EntryPoint = "nota_rack_remove_chain")]
    internal static partial int RackRemoveChain(EngineHandle engine, int trackId, int chain);

    [LibraryImport(Library, EntryPoint = "nota_rack_set_chain_instrument")]
    internal static partial int RackSetChainInstrument(EngineHandle engine, int trackId, int chain, int instKind);

    [LibraryImport(Library, EntryPoint = "nota_rack_chain_instrument_kind")]
    internal static partial int RackChainInstrumentKind(EngineHandle engine, int trackId, int chain);

    [LibraryImport(Library, EntryPoint = "nota_rack_chain_instrument_name")]
    internal static partial IntPtr RackChainInstrumentName(EngineHandle engine, int trackId, int chain);

    [LibraryImport(Library, EntryPoint = "nota_rack_chain_instrument_param_count")]
    internal static partial int RackChainInstrumentParamCount(EngineHandle engine, int trackId, int chain);

    [LibraryImport(Library, EntryPoint = "nota_rack_chain_instrument_param_name")]
    internal static partial IntPtr RackChainInstrumentParamName(EngineHandle engine, int trackId, int chain, int param);

    [LibraryImport(Library, EntryPoint = "nota_rack_chain_instrument_param_id")]
    internal static partial IntPtr RackChainInstrumentParamId(EngineHandle engine, int trackId, int chain, int param);

    [LibraryImport(Library, EntryPoint = "nota_rack_chain_instrument_param_get")]
    internal static partial float RackChainInstrumentParamGet(EngineHandle engine, int trackId, int chain, int param);

    [LibraryImport(Library, EntryPoint = "nota_rack_chain_instrument_param_set")]
    internal static partial void RackChainInstrumentParamSet(EngineHandle engine, int trackId, int chain, int param, float normalized);

    [LibraryImport(Library, EntryPoint = "nota_rack_chain_device_count")]
    internal static partial int RackChainDeviceCount(EngineHandle engine, int trackId, int chain);

    [LibraryImport(Library, EntryPoint = "nota_rack_add_chain_device")]
    internal static partial int RackAddChainDevice(EngineHandle engine, int trackId, int chain, int deviceKind);

    [LibraryImport(Library, EntryPoint = "nota_rack_remove_chain_device")]
    internal static partial int RackRemoveChainDevice(EngineHandle engine, int trackId, int chain, int dev);

    [LibraryImport(Library, EntryPoint = "nota_rack_move_chain_device")]
    internal static partial int RackMoveChainDevice(EngineHandle engine, int trackId, int chain, int fromIndex, int toIndex);

    [LibraryImport(Library, EntryPoint = "nota_rack_chain_device_name")]
    internal static partial IntPtr RackChainDeviceName(EngineHandle engine, int trackId, int chain, int dev);

    [LibraryImport(Library, EntryPoint = "nota_rack_chain_device_builtin_kind")]
    internal static partial int RackChainDeviceBuiltinKind(EngineHandle engine, int trackId, int chain, int dev);

    [LibraryImport(Library, EntryPoint = "nota_rack_chain_device_param_count")]
    internal static partial int RackChainDeviceParamCount(EngineHandle engine, int trackId, int chain, int dev);

    [LibraryImport(Library, EntryPoint = "nota_rack_chain_device_param_name")]
    internal static partial IntPtr RackChainDeviceParamName(EngineHandle engine, int trackId, int chain, int dev, int param);

    [LibraryImport(Library, EntryPoint = "nota_rack_chain_device_param_min")]
    internal static partial float RackChainDeviceParamMin(EngineHandle engine, int trackId, int chain, int dev, int param);

    [LibraryImport(Library, EntryPoint = "nota_rack_chain_device_param_max")]
    internal static partial float RackChainDeviceParamMax(EngineHandle engine, int trackId, int chain, int dev, int param);

    [LibraryImport(Library, EntryPoint = "nota_rack_chain_device_param_get")]
    internal static partial float RackChainDeviceParamGet(EngineHandle engine, int trackId, int chain, int dev, int param);

    [LibraryImport(Library, EntryPoint = "nota_rack_chain_device_param_set")]
    internal static partial void RackChainDeviceParamSet(EngineHandle engine, int trackId, int chain, int dev, int param, float value);

    [LibraryImport(Library, EntryPoint = "nota_rack_set_chain_device_bypassed")]
    internal static partial void RackSetChainDeviceBypassed(EngineHandle engine, int trackId, int chain, int dev, int bypassed);

    [LibraryImport(Library, EntryPoint = "nota_rack_chain_device_bypassed")]
    internal static partial int RackChainDeviceBypassed(EngineHandle engine, int trackId, int chain, int dev);

    [LibraryImport(Library, EntryPoint = "nota_rack_set_chain_gain")]
    internal static partial void RackSetChainGain(EngineHandle engine, int trackId, int chain, float v);

    [LibraryImport(Library, EntryPoint = "nota_rack_set_chain_pan")]
    internal static partial void RackSetChainPan(EngineHandle engine, int trackId, int chain, float v);

    [LibraryImport(Library, EntryPoint = "nota_rack_set_chain_mute")]
    internal static partial void RackSetChainMute(EngineHandle engine, int trackId, int chain, int b);

    [LibraryImport(Library, EntryPoint = "nota_rack_set_chain_solo")]
    internal static partial void RackSetChainSolo(EngineHandle engine, int trackId, int chain, int b);

    [LibraryImport(Library, EntryPoint = "nota_rack_chain_gain")]
    internal static partial float RackChainGain(EngineHandle engine, int trackId, int chain);

    [LibraryImport(Library, EntryPoint = "nota_rack_chain_pan")]
    internal static partial float RackChainPan(EngineHandle engine, int trackId, int chain);

    [LibraryImport(Library, EntryPoint = "nota_rack_chain_mute")]
    internal static partial int RackChainMute(EngineHandle engine, int trackId, int chain);

    [LibraryImport(Library, EntryPoint = "nota_rack_chain_solo")]
    internal static partial int RackChainSolo(EngineHandle engine, int trackId, int chain);

    [LibraryImport(Library, EntryPoint = "nota_rack_macro_get")]
    internal static partial float RackMacroGet(EngineHandle engine, int trackId, int macro);

    [LibraryImport(Library, EntryPoint = "nota_rack_macro_set")]
    internal static partial void RackMacroSet(EngineHandle engine, int trackId, int macro, float v);

    [LibraryImport(Library, EntryPoint = "nota_rack_add_macro_mapping")]
    internal static partial int RackAddMacroMapping(EngineHandle engine, int trackId, int macro, int chain,
        int deviceIndex, int paramIndex, float rangeMin, float rangeMax);

    [LibraryImport(Library, EntryPoint = "nota_rack_mapping_count")]
    internal static partial int RackMappingCount(EngineHandle engine, int trackId);

    [LibraryImport(Library, EntryPoint = "nota_rack_mapping_info")]
    internal static partial int RackMappingInfo(EngineHandle engine, int trackId, int index,
        out int macro, out int chain, out int deviceIndex, out int paramIndex, out float rangeMin, out float rangeMax);

    [LibraryImport(Library, EntryPoint = "nota_rack_remove_mapping")]
    internal static partial int RackRemoveMapping(EngineHandle engine, int trackId, int index);

    // Instrument-Rack extras (mockup 2p).
    [LibraryImport(Library, EntryPoint = "nota_rack_chain_zone")]
    internal static partial void RackChainZone(EngineHandle engine, int trackId, int chain, out int keyLo, out int keyHi, out int velLo, out int velHi);

    [LibraryImport(Library, EntryPoint = "nota_rack_set_chain_zone")]
    internal static partial void RackSetChainZone(EngineHandle engine, int trackId, int chain, int keyLo, int keyHi, int velLo, int velHi);

    [LibraryImport(Library, EntryPoint = "nota_rack_chain_meter")]
    internal static partial float RackChainMeter(EngineHandle engine, int trackId, int chain);

    [LibraryImport(Library, EntryPoint = "nota_rack_macro_name")]
    internal static partial IntPtr RackMacroName(EngineHandle engine, int trackId, int macro);

    [LibraryImport(Library, EntryPoint = "nota_rack_set_macro_name", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial void RackSetMacroName(EngineHandle engine, int trackId, int macro, string name);

    [LibraryImport(Library, EntryPoint = "nota_rack_volume")]
    internal static partial float RackVolume(EngineHandle engine, int trackId);

    [LibraryImport(Library, EntryPoint = "nota_rack_set_volume")]
    internal static partial void RackSetVolume(EngineHandle engine, int trackId, float v);

    [LibraryImport(Library, EntryPoint = "nota_rack_glide")]
    internal static partial float RackGlide(EngineHandle engine, int trackId);

    [LibraryImport(Library, EntryPoint = "nota_rack_set_glide")]
    internal static partial void RackSetGlide(EngineHandle engine, int trackId, float v);

    [LibraryImport(Library, EntryPoint = "nota_rack_duplicate_chain")]
    internal static partial int RackDuplicateChain(EngineHandle engine, int trackId, int chain);

    [LibraryImport(Library, EntryPoint = "nota_rack_set_mono")]
    internal static partial void RackSetMono(EngineHandle engine, int trackId, int on);

    [LibraryImport(Library, EntryPoint = "nota_rack_mono")]
    internal static partial int RackMono(EngineHandle engine, int trackId);

    [LibraryImport(Library, EntryPoint = "nota_rack_set_mapping_range")]
    internal static partial int RackSetMappingRange(EngineHandle engine, int trackId, int index, float rangeMin, float rangeMax);

    [LibraryImport(Library, EntryPoint = "nota_rack_mapping_curve")]
    internal static partial int RackMappingCurve(EngineHandle engine, int trackId, int index);

    [LibraryImport(Library, EntryPoint = "nota_rack_set_mapping_curve")]
    internal static partial int RackSetMappingCurve(EngineHandle engine, int trackId, int index, int curve);

    // ---- Drum Rack per-pad shaping + kit-level swing/humanize ----
    [LibraryImport(Library, EntryPoint = "nota_rack_set_chain_choke")]
    internal static partial void RackSetChainChoke(EngineHandle engine, int trackId, int chain, int group);

    [LibraryImport(Library, EntryPoint = "nota_rack_chain_choke")]
    internal static partial int RackChainChoke(EngineHandle engine, int trackId, int chain);

    [LibraryImport(Library, EntryPoint = "nota_rack_set_chain_tune")]
    internal static partial void RackSetChainTune(EngineHandle engine, int trackId, int chain, int semitones);

    [LibraryImport(Library, EntryPoint = "nota_rack_chain_tune")]
    internal static partial int RackChainTune(EngineHandle engine, int trackId, int chain);

    [LibraryImport(Library, EntryPoint = "nota_rack_set_chain_decay")]
    internal static partial void RackSetChainDecay(EngineHandle engine, int trackId, int chain, float v);

    [LibraryImport(Library, EntryPoint = "nota_rack_chain_decay")]
    internal static partial float RackChainDecay(EngineHandle engine, int trackId, int chain);

    [LibraryImport(Library, EntryPoint = "nota_rack_set_swing")]
    internal static partial void RackSetSwing(EngineHandle engine, int trackId, float v);

    [LibraryImport(Library, EntryPoint = "nota_rack_swing")]
    internal static partial float RackSwing(EngineHandle engine, int trackId);

    [LibraryImport(Library, EntryPoint = "nota_rack_set_humanize")]
    internal static partial void RackSetHumanize(EngineHandle engine, int trackId, float v);

    [LibraryImport(Library, EntryPoint = "nota_rack_humanize")]
    internal static partial float RackHumanize(EngineHandle engine, int trackId);

    // specs/041: the Drum Rack card's nota_rack_* surface for any rack address (a nested Drum Rack too).
    [LibraryImport(Library, EntryPoint = "nota_rackdev_add_sampler_chain", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int RackDevAddSamplerChain(EngineHandle engine, int trackId, int deviceIndex, string path, int rootNote, int loop);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_set_chain_sampler_sample", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int RackDevSetChainSamplerSample(EngineHandle engine, int trackId, int deviceIndex, int chain, string path, int rootNote);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_add_plugin_instrument_chain")]
    internal static partial int RackDevAddPluginInstrumentChain(EngineHandle engine, int trackId, int deviceIndex, int catalogIndex);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_chain_name")]
    internal static partial IntPtr RackDevChainName(EngineHandle engine, int trackId, int deviceIndex, int chain);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_set_chain_name", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial void RackDevSetChainName(EngineHandle engine, int trackId, int deviceIndex, int chain, string name);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_chain_choke")]
    internal static partial int RackDevChainChoke(EngineHandle engine, int trackId, int deviceIndex, int chain);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_set_chain_choke")]
    internal static partial void RackDevSetChainChoke(EngineHandle engine, int trackId, int deviceIndex, int chain, int group);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_chain_tune")]
    internal static partial int RackDevChainTune(EngineHandle engine, int trackId, int deviceIndex, int chain);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_set_chain_tune")]
    internal static partial void RackDevSetChainTune(EngineHandle engine, int trackId, int deviceIndex, int chain, int semitones);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_chain_decay")]
    internal static partial float RackDevChainDecay(EngineHandle engine, int trackId, int deviceIndex, int chain);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_set_chain_decay")]
    internal static partial void RackDevSetChainDecay(EngineHandle engine, int trackId, int deviceIndex, int chain, float v);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_swing")]
    internal static partial float RackDevSwing(EngineHandle engine, int trackId, int deviceIndex);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_set_swing")]
    internal static partial void RackDevSetSwing(EngineHandle engine, int trackId, int deviceIndex, float v);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_humanize")]
    internal static partial float RackDevHumanize(EngineHandle engine, int trackId, int deviceIndex);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_set_humanize")]
    internal static partial void RackDevSetHumanize(EngineHandle engine, int trackId, int deviceIndex, float v);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_set_chain_sampler_root")]
    internal static partial int RackDevSetChainSamplerRoot(EngineHandle engine, int trackId, int deviceIndex, int chain, int rootNote);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_chain_sampler_play_position")]
    internal static partial float RackDevChainSamplerPlayPosition(EngineHandle engine, int trackId, int deviceIndex, int chain);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_chain_instrument_param_id")]
    internal static partial IntPtr RackDevChainInstrumentParamId(EngineHandle engine, int trackId, int deviceIndex, int chain, int param);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_chain_instrument_param_default")]
    internal static partial float RackDevChainInstrumentParamDefault(EngineHandle engine, int trackId, int deviceIndex, int chain, int param);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_chain_instrument_scope")]
    internal static partial int RackDevChainInstrumentScope(EngineHandle engine, int trackId, int deviceIndex, int chain, [Out] float[] outv, int maxN);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_chain_instrument_voice_count")]
    internal static partial int RackDevChainInstrumentVoiceCount(EngineHandle engine, int trackId, int deviceIndex, int chain);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_chain_instrument_held_notes")]
    internal static partial int RackDevChainInstrumentHeldNotes(EngineHandle engine, int trackId, int deviceIndex, int chain, [Out] int[] outNotes, int maxN);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_chain_instrument_action")]
    internal static partial void RackDevChainInstrumentAction(EngineHandle engine, int trackId, int deviceIndex, int chain, int id, int iarg, float farg);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_chain_instrument_set_state_undoable")]
    internal static partial int RackDevChainInstrumentSetStateUndoable(EngineHandle engine, int trackId, int deviceIndex, int chain, byte[] data, int size);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_open_chain_instrument_editor")]
    internal static partial void RackDevOpenChainInstrumentEditor(EngineHandle engine, int trackId, int deviceIndex, int chain);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_chain_instrument_plugin_id")]
    internal static partial IntPtr RackDevChainInstrumentPluginId(EngineHandle engine, int trackId, int deviceIndex, int chain);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_chain_instrument_get_state")]
    internal static partial int RackDevChainInstrumentGetState(EngineHandle engine, int trackId, int deviceIndex, int chain, [Out] byte[]? outBuffer, int capacity);

    // Nota Mosaic as a chain instrument (specs/041).
    [LibraryImport(Library, EntryPoint = "nota_rackdev_chain_mosaic_set_program", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int RackDevChainMosaicSetProgram(EngineHandle engine, int trackId, int deviceIndex, int chain, string text, int undoable);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_chain_mosaic_program")]
    internal static unsafe partial int RackDevChainMosaicProgram(EngineHandle engine, int trackId, int deviceIndex, int chain, byte* output, int cap);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_chain_mosaic_zone_sample_id")]
    internal static partial long RackDevChainMosaicZoneSampleId(EngineHandle engine, int trackId, int deviceIndex, int chain, int zone);

    [LibraryImport(Library, EntryPoint = "nota_rack_chain_sampler_info")]
    internal static partial int RackChainSamplerInfo(
        EngineHandle engine,
        int trackId,
        int chain,
        out NativeSamplerInfo info);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_chain_sampler_info")]
    internal static partial int RackDevChainSamplerInfo(
        EngineHandle engine,
        int trackId,
        int deviceIndex,
        int chain,
        out NativeSamplerInfo info);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_chain_mosaic_status")]
    internal static partial int RackDevChainMosaicStatus(
        EngineHandle engine,
        int trackId,
        int deviceIndex,
        int chain,
        out NativeMosaicStatus status);
}
