// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Runtime.InteropServices;

namespace Nota.Engine.Interop;

internal static partial class NativeMethods
{
    [LibraryImport(Library, EntryPoint = "nota_engine_rack_device_selftest")]
    internal static partial int RackDeviceSelfTest(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_drum_rack_selftest")]
    internal static partial int DrumRackSelfTest(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_add_plugin_chain_device")]
    internal static partial int RackDevAddPluginChainDevice(EngineHandle engine, int trackId, int deviceIndex, int chain, int catalogIndex);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_chain_trigger_note")]
    internal static partial int RackDevChainTriggerNote(EngineHandle engine, int trackId, int deviceIndex, int chain);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_set_chain_trigger_note")]
    internal static partial void RackDevSetChainTriggerNote(EngineHandle engine, int trackId, int deviceIndex, int chain, int note);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_chain_count")]
    internal static partial int RackDevChainCount(EngineHandle engine, int trackId, int deviceIndex);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_add_chain")]
    internal static partial int RackDevAddChain(EngineHandle engine, int trackId, int deviceIndex, int instKind);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_remove_chain")]
    internal static partial int RackDevRemoveChain(EngineHandle engine, int trackId, int deviceIndex, int chain);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_set_chain_instrument")]
    internal static partial int RackDevSetChainInstrument(EngineHandle engine, int trackId, int deviceIndex, int chain, int instKind);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_chain_instrument_kind")]
    internal static partial int RackDevChainInstrumentKind(EngineHandle engine, int trackId, int deviceIndex, int chain);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_chain_instrument_name")]
    internal static partial IntPtr RackDevChainInstrumentName(EngineHandle engine, int trackId, int deviceIndex, int chain);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_chain_instrument_param_count")]
    internal static partial int RackDevChainInstrumentParamCount(EngineHandle engine, int trackId, int deviceIndex, int chain);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_chain_instrument_param_name")]
    internal static partial IntPtr RackDevChainInstrumentParamName(EngineHandle engine, int trackId, int deviceIndex, int chain, int param);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_chain_instrument_param_get")]
    internal static partial float RackDevChainInstrumentParamGet(EngineHandle engine, int trackId, int deviceIndex, int chain, int param);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_chain_instrument_param_set")]
    internal static partial void RackDevChainInstrumentParamSet(EngineHandle engine, int trackId, int deviceIndex, int chain, int param, float normalized);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_chain_device_count")]
    internal static partial int RackDevChainDeviceCount(EngineHandle engine, int trackId, int deviceIndex, int chain);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_add_chain_device")]
    internal static partial int RackDevAddChainDevice(EngineHandle engine, int trackId, int deviceIndex, int chain, int deviceKind);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_remove_chain_device")]
    internal static partial int RackDevRemoveChainDevice(EngineHandle engine, int trackId, int deviceIndex, int chain, int dev);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_move_chain_device")]
    internal static partial int RackDevMoveChainDevice(EngineHandle engine, int trackId, int deviceIndex, int chain, int fromIndex, int toIndex);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_chain_device_name")]
    internal static partial IntPtr RackDevChainDeviceName(EngineHandle engine, int trackId, int deviceIndex, int chain, int dev);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_chain_device_builtin_kind")]
    internal static partial int RackDevChainDeviceBuiltinKind(EngineHandle engine, int trackId, int deviceIndex, int chain, int dev);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_open_chain_device_editor")]
    internal static partial void RackDevOpenChainDeviceEditor(EngineHandle engine, int trackId, int deviceIndex, int chain, int dev);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_chain_device_param_count")]
    internal static partial int RackDevChainDeviceParamCount(EngineHandle engine, int trackId, int deviceIndex, int chain, int dev);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_chain_device_param_name")]
    internal static partial IntPtr RackDevChainDeviceParamName(EngineHandle engine, int trackId, int deviceIndex, int chain, int dev, int param);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_chain_device_param_min")]
    internal static partial float RackDevChainDeviceParamMin(EngineHandle engine, int trackId, int deviceIndex, int chain, int dev, int param);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_chain_device_param_max")]
    internal static partial float RackDevChainDeviceParamMax(EngineHandle engine, int trackId, int deviceIndex, int chain, int dev, int param);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_chain_device_param_get")]
    internal static partial float RackDevChainDeviceParamGet(EngineHandle engine, int trackId, int deviceIndex, int chain, int dev, int param);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_chain_device_param_set")]
    internal static partial void RackDevChainDeviceParamSet(EngineHandle engine, int trackId, int deviceIndex, int chain, int dev, int param, float value);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_chain_device_plugin_param_count")]
    internal static partial int RackDevChainDevicePluginParamCount(EngineHandle engine, int trackId, int deviceIndex, int chain, int dev);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_chain_device_plugin_param_name")]
    internal static partial IntPtr RackDevChainDevicePluginParamName(EngineHandle engine, int trackId, int deviceIndex, int chain, int dev, int param);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_chain_device_plugin_param_get")]
    internal static partial float RackDevChainDevicePluginParamGet(EngineHandle engine, int trackId, int deviceIndex, int chain, int dev, int param);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_chain_device_plugin_param_set")]
    internal static partial EngineResult RackDevChainDevicePluginParamSet(EngineHandle engine, int trackId, int deviceIndex, int chain, int dev, int param, float value);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_set_chain_device_bypassed")]
    internal static partial void RackDevSetChainDeviceBypassed(EngineHandle engine, int trackId, int deviceIndex, int chain, int dev, int bypassed);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_chain_device_bypassed")]
    internal static partial int RackDevChainDeviceBypassed(EngineHandle engine, int trackId, int deviceIndex, int chain, int dev);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_chain_device_gain_reduction")]
    internal static partial float RackDevChainDeviceGainReduction(EngineHandle engine, int trackId, int deviceIndex, int chain, int dev);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_chain_device_scope")]
    internal static partial int RackDevChainDeviceScope(EngineHandle engine, int trackId, int deviceIndex, int chain, int dev, [Out] float[] outSamples, int maxSamples);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_chain_device_layer_wave")]
    internal static partial int RackDevChainDeviceLayerWave(EngineHandle engine, int trackId, int deviceIndex, int chain, int dev, int layer, [Out] float[] outSamples, int maxSamples);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_chain_device_text")]
    internal static partial int RackDevChainDeviceText(EngineHandle engine, int trackId, int deviceIndex, int chain, int dev, int id, [Out] byte[]? outBytes, int cap);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_chain_device_get_state")]
    internal static partial int RackDevChainDeviceGetState(EngineHandle engine, int trackId, int deviceIndex, int chain, int device,
        [Out] byte[]? output, int capacity);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_chain_device_action")]
    internal static partial void RackDevChainDeviceAction(EngineHandle engine, int trackId, int deviceIndex, int chain, int dev, int id, int iarg, float farg);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_chain_device_set_state")]
    internal static partial int RackDevChainDeviceSetState(EngineHandle engine, int trackId, int deviceIndex, int chain, int dev, byte[] data, int size);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_chain_device_load_file", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int RackDevChainDeviceLoadFile(EngineHandle engine, int trackId, int deviceIndex, int chain, int dev, string path);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_set_chain_gain")]
    internal static partial void RackDevSetChainGain(EngineHandle engine, int trackId, int deviceIndex, int chain, float v);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_set_chain_pan")]
    internal static partial void RackDevSetChainPan(EngineHandle engine, int trackId, int deviceIndex, int chain, float v);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_set_chain_mute")]
    internal static partial void RackDevSetChainMute(EngineHandle engine, int trackId, int deviceIndex, int chain, int b);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_set_chain_solo")]
    internal static partial void RackDevSetChainSolo(EngineHandle engine, int trackId, int deviceIndex, int chain, int b);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_chain_gain")]
    internal static partial float RackDevChainGain(EngineHandle engine, int trackId, int deviceIndex, int chain);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_chain_pan")]
    internal static partial float RackDevChainPan(EngineHandle engine, int trackId, int deviceIndex, int chain);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_chain_mute")]
    internal static partial int RackDevChainMute(EngineHandle engine, int trackId, int deviceIndex, int chain);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_chain_solo")]
    internal static partial int RackDevChainSolo(EngineHandle engine, int trackId, int deviceIndex, int chain);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_macro_get")]
    internal static partial float RackDevMacroGet(EngineHandle engine, int trackId, int deviceIndex, int macro);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_macro_set")]
    internal static partial void RackDevMacroSet(EngineHandle engine, int trackId, int deviceIndex, int macro, float v);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_add_macro_mapping")]
    internal static partial int RackDevAddMacroMapping(EngineHandle engine, int trackId, int deviceIndex, int macro, int chain,
        int targetDevice, int paramIndex, float rangeMin, float rangeMax);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_mapping_count")]
    internal static partial int RackDevMappingCount(EngineHandle engine, int trackId, int deviceIndex);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_mapping_info")]
    internal static partial int RackDevMappingInfo(EngineHandle engine, int trackId, int deviceIndex, int index,
        out int macro, out int chain, out int targetDevice, out int paramIndex, out float rangeMin, out float rangeMax);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_remove_mapping")]
    internal static partial int RackDevRemoveMapping(EngineHandle engine, int trackId, int deviceIndex, int index);

    // ---- Audio Effect Rack: rack-out, routing, meter, zone, macro-name, mapping edit ----
    [LibraryImport(Library, EntryPoint = "nota_rackdev_chain_meter")]
    internal static partial float RackDevChainMeter(EngineHandle engine, int trackId, int deviceIndex, int chain);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_chain_zone")]
    internal static partial void RackDevChainZone(EngineHandle engine, int trackId, int deviceIndex, int chain, out int velLo, out int velHi);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_set_chain_zone")]
    internal static partial void RackDevSetChainZone(EngineHandle engine, int trackId, int deviceIndex, int chain, int velLo, int velHi);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_macro_name")]
    internal static partial IntPtr RackDevMacroName(EngineHandle engine, int trackId, int deviceIndex, int macro);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_set_macro_name", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial void RackDevSetMacroName(EngineHandle engine, int trackId, int deviceIndex, int macro, string name);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_set_mapping_range")]
    internal static partial int RackDevSetMappingRange(EngineHandle engine, int trackId, int deviceIndex, int index, float rangeMin, float rangeMax);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_mapping_curve")]
    internal static partial int RackDevMappingCurve(EngineHandle engine, int trackId, int deviceIndex, int index);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_set_mapping_curve")]
    internal static partial int RackDevSetMappingCurve(EngineHandle engine, int trackId, int deviceIndex, int index, int curve);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_volume")]
    internal static partial float RackDevVolume(EngineHandle engine, int trackId, int deviceIndex);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_set_volume")]
    internal static partial void RackDevSetVolume(EngineHandle engine, int trackId, int deviceIndex, float v);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_mode")]
    internal static partial int RackDevMode(EngineHandle engine, int trackId, int deviceIndex);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_set_mode")]
    internal static partial void RackDevSetMode(EngineHandle engine, int trackId, int deviceIndex, int mode);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_duplicate_chain")]
    internal static partial int RackDevDuplicateChain(EngineHandle engine, int trackId, int deviceIndex, int chain);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_chain_grain_set_sample", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int RackDevChainGrainSetSample(EngineHandle engine, int trackId, int deviceIndex, int chain, string path, int rootNote);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_chain_id")]
    internal static partial long RackDevChainId(EngineHandle engine, int trackId, int deviceIndex, int chain);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_checkpoint")]
    internal static partial int RackDevCheckpoint(EngineHandle engine, int trackId, int deviceIndex);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_chain_device_copy")]
    internal static partial int RackDevChainDeviceCopy(EngineHandle engine, int trackId, int deviceIndex, int chain, int index);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_chain_midi_copy")]
    internal static partial int RackDevChainMidiCopy(EngineHandle engine, int trackId, int deviceIndex, int chain, int index);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_chain_device_paste")]
    internal static partial int RackDevChainDevicePaste(EngineHandle engine, int trackId, int deviceIndex, int chain, int atIndex);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_chain_midi_paste")]
    internal static partial int RackDevChainMidiPaste(EngineHandle engine, int trackId, int deviceIndex, int chain, int atIndex);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_chain_paste_devices")]
    internal static partial int RackDevChainPasteDevices(EngineHandle engine, int trackId, int deviceIndex, int chain, int midiAt, int fxAt,
                                                         out int skipped, out int firstMidi, out int firstFx);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_chain_device_duplicate")]
    internal static partial int RackDevChainDeviceDuplicate(EngineHandle engine, int trackId, int deviceIndex, int chain, int index);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_chain_midi_duplicate")]
    internal static partial int RackDevChainMidiDuplicate(EngineHandle engine, int trackId, int deviceIndex, int chain, int index);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_chain_device_move_to")]
    internal static partial int RackDevChainDeviceMoveTo(EngineHandle engine, int trackId, int deviceIndex, int chain, int index, int toChain);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_chain_midi_move_to")]
    internal static partial int RackDevChainMidiMoveTo(EngineHandle engine, int trackId, int deviceIndex, int chain, int index, int toChain);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_drywet")]
    internal static partial float RackDevDryWet(EngineHandle engine, int trackId, int deviceIndex);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_set_drywet")]
    internal static partial void RackDevSetDryWet(EngineHandle engine, int trackId, int deviceIndex, float v);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_pdc")]
    internal static partial int RackDevPdc(EngineHandle engine, int trackId, int deviceIndex);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_set_pdc")]
    internal static partial void RackDevSetPdc(EngineHandle engine, int trackId, int deviceIndex, int on);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_chain_select")]
    internal static partial float RackDevChainSelect(EngineHandle engine, int trackId, int deviceIndex);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_set_chain_select")]
    internal static partial void RackDevSetChainSelect(EngineHandle engine, int trackId, int deviceIndex, float v);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_sel_follow")]
    internal static partial int RackDevSelFollow(EngineHandle engine, int trackId, int deviceIndex);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_set_sel_follow")]
    internal static partial void RackDevSetSelFollow(EngineHandle engine, int trackId, int deviceIndex, int on);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_live_selector")]
    internal static partial float RackDevLiveSelector(EngineHandle engine, int trackId, int deviceIndex);

    [LibraryImport(Library, EntryPoint = "nota_rackdev_chain_grain_info")]
    internal static partial int RackDevChainGrainInfo(
        EngineHandle engine,
        int trackId,
        int deviceIndex,
        int chain,
        out NativeSamplerInfo info);
}
