// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Runtime.InteropServices;

namespace Nota.Infrastructure;

/// <summary>Hosted plugins & device chain: load, params, bypass, editor, state, PDC, kind/id introspection.</summary>
/// <remarks>Part of <see cref="NotaEngine"/>'s P/Invoke surface; see nota_engine.h.</remarks>
internal static partial class NativeMethods
{
    [LibraryImport(Lib, EntryPoint = "nota_engine_add_plugin_instrument_track")]
    internal static partial int AddPluginInstrumentTrack(EngineHandle engine, int catalogIndex);

    [LibraryImport(Lib, EntryPoint = "nota_track_set_instrument_plugin")]
    internal static partial NotaResult SetTrackInstrumentPlugin(EngineHandle engine, int trackId, int catalogIndex);

    [LibraryImport(Lib, EntryPoint = "nota_track_set_builtin_instrument")]
    internal static partial NotaResult SetTrackBuiltinInstrument(EngineHandle engine, int trackId, int kind);

    [LibraryImport(Lib, EntryPoint = "nota_track_add_effect_plugin")]
    internal static partial int AddTrackEffectPlugin(EngineHandle engine, int trackId, int catalogIndex);

    // Hosted plug-ins load after they are inserted (#979, specs/113).
    [LibraryImport(Lib, EntryPoint = "nota_engine_plugin_loads_service")]
    internal static partial int PluginLoadsService(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_plugin_loads_wait")]
    internal static partial int PluginLoadsWait(EngineHandle engine, int timeoutMs);

    [LibraryImport(Lib, EntryPoint = "nota_device_plugin_load_state")]
    internal static partial int DevicePluginLoadState(EngineHandle engine, int trackId, int deviceIndex);

    [LibraryImport(Lib, EntryPoint = "nota_device_plugin_load_reason_code")]
    internal static partial int DevicePluginLoadReasonCode(EngineHandle engine, int trackId, int deviceIndex);

    [LibraryImport(Lib, EntryPoint = "nota_device_plugin_load_reason_arg")]
    internal static partial IntPtr DevicePluginLoadReasonArg(EngineHandle engine, int trackId, int deviceIndex);

    [LibraryImport(Lib, EntryPoint = "nota_device_plugin_load_action")]
    internal static partial NotaResult DevicePluginLoadAction(EngineHandle engine, int trackId, int deviceIndex, int action);

    [LibraryImport(Lib, EntryPoint = "nota_pluginhost_autoload_scope")]
    internal static partial void PluginHostAutoloadScope(int on);

    [LibraryImport(Lib, EntryPoint = "nota_pluginhost_frozen_notice")]
    internal static partial IntPtr PluginHostFrozenNotice();

    [LibraryImport(Lib, EntryPoint = "nota_track_device_count")]
    internal static partial int TrackDeviceCount(EngineHandle engine, int trackId);

    [LibraryImport(Lib, EntryPoint = "nota_clip_audio_mono")]
    internal static partial int ClipAudioMono(EngineHandle engine, int trackId, int clipIndex,
        [Out] float[]? outBuf, int maxFrames, out double outSr);

    [LibraryImport(Lib, EntryPoint = "nota_track_add_builtin_device")]
    internal static partial int AddBuiltinDevice(EngineHandle engine, int trackId, int kind);

    [LibraryImport(Lib, EntryPoint = "nota_track_move_device")]
    internal static partial NotaResult MoveDevice(EngineHandle engine, int trackId, int fromIndex, int toIndex);

    [LibraryImport(Lib, EntryPoint = "nota_track_remove_device")]
    internal static partial NotaResult RemoveDevice(EngineHandle engine, int trackId, int deviceIndex);

    [LibraryImport(Lib, EntryPoint = "nota_track_copy_device")]
    internal static partial NotaResult CopyDevice(EngineHandle engine, int trackId, int deviceIndex);

    [LibraryImport(Lib, EntryPoint = "nota_track_copy_midi_effect")]
    internal static partial NotaResult CopyMidiEffect(EngineHandle engine, int trackId, int index);

    [LibraryImport(Lib, EntryPoint = "nota_device_clipboard_kind")]
    internal static partial int DeviceClipboardKind(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_device_clipboard_sidechain")]
    internal static partial int DeviceClipboardSidechain(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_track_paste_device")]
    internal static partial int PasteDevice(EngineHandle engine, int trackId, int atIndex);

    [LibraryImport(Lib, EntryPoint = "nota_track_paste_midi_effect")]
    internal static partial int PasteMidiEffect(EngineHandle engine, int trackId, int atIndex);

    [LibraryImport(Lib, EntryPoint = "nota_track_duplicate_device")]
    internal static partial int DuplicateDevice(EngineHandle engine, int trackId, int deviceIndex);

    [LibraryImport(Lib, EntryPoint = "nota_track_duplicate_midi_effect")]
    internal static partial int DuplicateMidiEffect(EngineHandle engine, int trackId, int index);

    [LibraryImport(Lib, EntryPoint = "nota_track_copy_instrument")]
    internal static partial int CopyInstrument(EngineHandle engine, int trackId);

    [LibraryImport(Lib, EntryPoint = "nota_track_paste_instrument")]
    internal static partial int PasteInstrument(EngineHandle engine, int trackId);

    [LibraryImport(Lib, EntryPoint = "nota_track_transfer_device")]
    internal static partial int TransferDevice(EngineHandle engine, int srcTrackId, int family, int index, int dstTrackId,
                                               int atIndex, int keepSource, out int flags);

    [LibraryImport(Lib, EntryPoint = "nota_track_wrap_device_in_rack")]
    internal static partial int WrapDeviceInRack(EngineHandle engine, int trackId, int deviceIndex);

    [LibraryImport(Lib, EntryPoint = "nota_track_unwrap_rack")]
    internal static partial int UnwrapRack(EngineHandle engine, int trackId, int deviceIndex);

    [LibraryImport(Lib, EntryPoint = "nota_track_group_devices")]
    internal static partial int GroupDevices(EngineHandle engine, int trackId, int midiFirst, int midiCount, int withInstrument,
                                             int fxFirst, int fxCount);

    [LibraryImport(Lib, EntryPoint = "nota_track_ungroup_rack")]
    internal static partial int UngroupRack(EngineHandle engine, int trackId, int family, int index, out int dropped);

    [LibraryImport(Lib, EntryPoint = "nota_track_copy_devices")]
    internal static partial int CopyDevices(EngineHandle engine, int trackId, int[] midiIdx, int midiN, int withInstrument,
                                            int[] fxIdx, int fxN);

    [LibraryImport(Lib, EntryPoint = "nota_device_clipboard_count")]
    internal static partial int DeviceClipboardCount(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_track_paste_devices")]
    internal static partial int PasteDevices(EngineHandle engine, int trackId, int midiAt, int fxAt, out int skipped);

    [LibraryImport(Lib, EntryPoint = "nota_midi_effect_cc_dest_path")]
    internal static partial int MidiEffectCcDestPath(EngineHandle engine, int trackId, int index, out int chain, out int slot);

    [LibraryImport(Lib, EntryPoint = "nota_midi_effect_set_cc_dest_path")]
    internal static partial int MidiEffectSetCcDestPath(EngineHandle engine, int trackId, int index, int chain, int slot);

    [LibraryImport(Lib, EntryPoint = "nota_rack_chain_midi_cc_dest")]
    internal static partial int RackChainMidiCcDest(EngineHandle engine, int trackId, int deviceIndex, int chain, int index,
                                                    out int destDevice, out int destChain, out int destSlot, out int param,
                                                    out float depth);

    [LibraryImport(Lib, EntryPoint = "nota_rack_chain_midi_set_cc_dest")]
    internal static partial int RackChainMidiSetCcDest(EngineHandle engine, int trackId, int deviceIndex, int chain, int index,
                                                       int destDevice, int destChain, int destSlot, int param, float depth);

    [LibraryImport(Lib, EntryPoint = "nota_rack_chain_sidechain")]
    internal static partial int RackChainSidechain(EngineHandle engine, int trackId, int deviceIndex, int chain, int slot,
                                                   out int sourceTrack, out int tapPre, out float gainDb, out float mix);

    [LibraryImport(Lib, EntryPoint = "nota_rack_chain_accepts_sidechain")]
    internal static partial int RackChainAcceptsSidechain(EngineHandle engine, int trackId, int deviceIndex, int chain, int slot);

    [LibraryImport(Lib, EntryPoint = "nota_rack_chain_set_sidechain")]
    internal static partial int RackChainSetSidechain(EngineHandle engine, int trackId, int deviceIndex, int chain, int slot,
                                                      int sourceTrack, int tapPre, float gainDb, float mix);

    [LibraryImport(Lib, EntryPoint = "nota_device_name")]
    internal static partial IntPtr DeviceName(EngineHandle engine, int trackId, int deviceIndex);

    [LibraryImport(Lib, EntryPoint = "nota_device_param_count")]
    internal static partial int DeviceParamCount(EngineHandle engine, int trackId, int deviceIndex);

    [LibraryImport(Lib, EntryPoint = "nota_device_param_name")]
    internal static partial IntPtr DeviceParamName(EngineHandle engine, int trackId, int deviceIndex, int paramIndex);

    [LibraryImport(Lib, EntryPoint = "nota_device_param_min")]
    internal static partial float DeviceParamMin(EngineHandle engine, int trackId, int deviceIndex, int paramIndex);

    [LibraryImport(Lib, EntryPoint = "nota_device_param_max")]
    internal static partial float DeviceParamMax(EngineHandle engine, int trackId, int deviceIndex, int paramIndex);

    [LibraryImport(Lib, EntryPoint = "nota_device_get_param")]
    internal static partial float DeviceGetParam(EngineHandle engine, int trackId, int deviceIndex, int paramIndex);

    [LibraryImport(Lib, EntryPoint = "nota_device_set_param")]
    internal static partial NotaResult DeviceSetParam(EngineHandle engine, int trackId, int deviceIndex, int paramIndex, float value);

    [LibraryImport(Lib, EntryPoint = "nota_device_gain_reduction")]
    internal static partial float DeviceGainReduction(EngineHandle engine, int trackId, int deviceIndex);

    [LibraryImport(Lib, EntryPoint = "nota_device_param_default")]
    internal static partial float DeviceParamDefault(EngineHandle engine, int trackId, int deviceIndex, int paramIndex);
    [LibraryImport(Lib, EntryPoint = "nota_builtin_device_param_default")]
    internal static partial float BuiltinDeviceParamDefault(EngineHandle engine, int kind, int paramIndex);
    [LibraryImport(Lib, EntryPoint = "nota_device_param_flags")]
    internal static partial uint DeviceParamFlags(EngineHandle engine, int trackId, int deviceIndex, int paramIndex);
    [LibraryImport(Lib, EntryPoint = "nota_builtin_device_param_flags")]
    internal static partial uint BuiltinDeviceParamFlags(EngineHandle engine, int kind, int paramIndex);
    [LibraryImport(Lib, EntryPoint = "nota_instrument_param_default")]
    internal static partial float InstrumentParamDefault(EngineHandle engine, int trackId, int paramIndex);
    [LibraryImport(Lib, EntryPoint = "nota_midi_effect_param_default")]
    internal static partial float MidiEffectParamDefault(EngineHandle engine, int trackId, int index, int paramIndex);

    [LibraryImport(Lib, EntryPoint = "nota_device_scope")]
    internal static partial int DeviceScope(EngineHandle engine, int trackId, int deviceIndex, [Out] float[] outSamples, int maxSamples);

    [LibraryImport(Lib, EntryPoint = "nota_engine_reverb_wrap_selftest")]
    internal static partial int ReverbWrapSelfTest(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_device_action")]
    internal static partial void DeviceAction(EngineHandle engine, int trackId, int deviceIndex, int id, int iarg, float farg);
    [LibraryImport(Lib, EntryPoint = "nota_device_layer_wave")]
    internal static partial int DeviceLayerWave(EngineHandle engine, int trackId, int deviceIndex, int layer, [Out] float[] outSamples, int maxSamples);
    [LibraryImport(Lib, EntryPoint = "nota_device_get_state")]
    internal static partial int DeviceGetState(EngineHandle engine, int trackId, int deviceIndex, [Out] byte[]? outBytes, int cap);
    [LibraryImport(Lib, EntryPoint = "nota_device_set_state")]
    internal static partial void DeviceSetState(EngineHandle engine, int trackId, int deviceIndex, [In] byte[] data, int size);
    [LibraryImport(Lib, EntryPoint = "nota_device_load_file", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial NotaResult DeviceLoadFile(EngineHandle engine, int trackId, int deviceIndex, string path);
    [LibraryImport(Lib, EntryPoint = "nota_device_text")]
    internal static partial int DeviceText(EngineHandle engine, int trackId, int deviceIndex, int id, [Out] byte[]? outBytes, int cap);
    [LibraryImport(Lib, EntryPoint = "nota_eq_set_band_text", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int EqSetBandText(EngineHandle engine, int trackId, int deviceIndex, int band, string label, string note);
    [LibraryImport(Lib, EntryPoint = "nota_eq_band_text")]
    internal static partial int EqBandText(EngineHandle engine, int trackId, int deviceIndex, int band, int which, [Out] byte[]? outBytes, int cap);

    // --- MIDI effects ---
    [LibraryImport(Lib, EntryPoint = "nota_track_add_midi_effect")]
    internal static partial int AddMidiEffect(EngineHandle engine, int trackId, int kind);
    [LibraryImport(Lib, EntryPoint = "nota_track_midi_effect_count")]
    internal static partial int TrackMidiEffectCount(EngineHandle engine, int trackId);
    [LibraryImport(Lib, EntryPoint = "nota_track_move_midi_effect")]
    internal static partial NotaResult MoveMidiEffect(EngineHandle engine, int trackId, int fromIndex, int toIndex);
    [LibraryImport(Lib, EntryPoint = "nota_track_remove_midi_effect")]
    internal static partial NotaResult RemoveMidiEffect(EngineHandle engine, int trackId, int index);
    [LibraryImport(Lib, EntryPoint = "nota_midi_effect_kind")]
    internal static partial int MidiEffectKind(EngineHandle engine, int trackId, int index);
    [LibraryImport(Lib, EntryPoint = "nota_midi_effect_last_in")]
    internal static partial int MidiEffectLastIn(EngineHandle engine, int trackId, int index);
    [LibraryImport(Lib, EntryPoint = "nota_midi_effect_last_out")]
    internal static partial int MidiEffectLastOut(EngineHandle engine, int trackId, int index);
    [LibraryImport(Lib, EntryPoint = "nota_midi_effect_scope")]
    internal static partial int MidiEffectScope(EngineHandle engine, int trackId, int index, [Out] float[] outv, int maxN);

    [LibraryImport(Lib, EntryPoint = "nota_midi_effect_get_state")]
    internal static partial int MidiEffectGetState(EngineHandle engine, int trackId, int index, [Out] byte[]? outBuffer, int capacity);

    [LibraryImport(Lib, EntryPoint = "nota_midi_effect_set_state")]
    internal static partial NotaResult MidiEffectSetState(EngineHandle engine, int trackId, int index, [In] byte[] data, int size, int checkpoint);

    [LibraryImport(Lib, EntryPoint = "nota_midi_effect_command")]
    internal static partial void MidiEffectCommand(EngineHandle engine, int trackId, int index, int cmd);
    [LibraryImport(Lib, EntryPoint = "nota_midi_effect_name")]
    internal static partial IntPtr MidiEffectName(EngineHandle engine, int trackId, int index);
    [LibraryImport(Lib, EntryPoint = "nota_midi_effect_param_count")]
    internal static partial int MidiEffectParamCount(EngineHandle engine, int trackId, int index);
    [LibraryImport(Lib, EntryPoint = "nota_midi_effect_param_name")]
    internal static partial IntPtr MidiEffectParamName(EngineHandle engine, int trackId, int index, int paramIndex);
    [LibraryImport(Lib, EntryPoint = "nota_midi_effect_param_min")]
    internal static partial float MidiEffectParamMin(EngineHandle engine, int trackId, int index, int paramIndex);
    [LibraryImport(Lib, EntryPoint = "nota_midi_effect_param_max")]
    internal static partial float MidiEffectParamMax(EngineHandle engine, int trackId, int index, int paramIndex);
    [LibraryImport(Lib, EntryPoint = "nota_midi_effect_get_param")]
    internal static partial float MidiEffectGetParam(EngineHandle engine, int trackId, int index, int paramIndex);
    [LibraryImport(Lib, EntryPoint = "nota_midi_effect_set_param")]
    internal static partial NotaResult MidiEffectSetParam(EngineHandle engine, int trackId, int index, int paramIndex, float value);
    [LibraryImport(Lib, EntryPoint = "nota_midi_effect_set_bypassed")]
    internal static partial void MidiEffectSetBypassed(EngineHandle engine, int trackId, int index, int bypassed);
    [LibraryImport(Lib, EntryPoint = "nota_midi_effect_bypassed")]
    internal static partial int MidiEffectBypassed(EngineHandle engine, int trackId, int index);
    [LibraryImport(Lib, EntryPoint = "nota_midi_effect_set_folded")]
    internal static partial void MidiEffectSetFolded(EngineHandle engine, int trackId, int index, int folded);
    [LibraryImport(Lib, EntryPoint = "nota_midi_effect_folded")]
    internal static partial int MidiEffectFolded(EngineHandle engine, int trackId, int index);
    [LibraryImport(Lib, EntryPoint = "nota_midi_effect_set_cc_dest")]
    internal static partial void MidiEffectSetCcDest(EngineHandle engine, int trackId, int index, int destDevice, int destParam);
    [LibraryImport(Lib, EntryPoint = "nota_midi_effect_set_cc_depth")]
    internal static partial void MidiEffectSetCcDepth(EngineHandle engine, int trackId, int index, float depth);
    [LibraryImport(Lib, EntryPoint = "nota_midi_effect_cc_dest_device")]
    internal static partial int MidiEffectCcDestDevice(EngineHandle engine, int trackId, int index);
    [LibraryImport(Lib, EntryPoint = "nota_midi_effect_cc_dest_param")]
    internal static partial int MidiEffectCcDestParam(EngineHandle engine, int trackId, int index);
    [LibraryImport(Lib, EntryPoint = "nota_midi_effect_cc_depth")]
    internal static partial float MidiEffectCcDepth(EngineHandle engine, int trackId, int index);

    // Sidechain sub-sources (specs/050).
    [LibraryImport(Lib, EntryPoint = "nota_track_part_count")]
    internal static partial int TrackPartCount(EngineHandle engine, int trackId);

    [LibraryImport(Lib, EntryPoint = "nota_track_part_name")]
    internal static partial int TrackPartName(EngineHandle engine, int trackId, int index, [Out] byte[]? outBytes, int cap);

    [LibraryImport(Lib, EntryPoint = "nota_device_set_sidechain_key")]
    internal static partial int DeviceSetSidechainKey(EngineHandle engine, int trackId, int deviceIndex, int sourceTrackId, int part);

    [LibraryImport(Lib, EntryPoint = "nota_device_sidechain_key")]
    internal static partial int DeviceSidechainKey(EngineHandle engine, int trackId, int deviceIndex, out int source, out int part);

    [LibraryImport(Lib, EntryPoint = "nota_track_set_instrument_sidechain_key")]
    internal static partial int TrackSetInstrumentSidechainKey(EngineHandle engine, int trackId, int sourceTrackId, int part);

    [LibraryImport(Lib, EntryPoint = "nota_track_instrument_sidechain_key")]
    internal static partial int TrackInstrumentSidechainKey(EngineHandle engine, int trackId, out int source, out int part);

    [LibraryImport(Lib, EntryPoint = "nota_rack_chain_sidechain_part")]
    internal static partial int RackChainSidechainPart(EngineHandle engine, int trackId, int deviceIndex, int chain, int slot, out int part);

    [LibraryImport(Lib, EntryPoint = "nota_rack_chain_set_sidechain_key")]
    internal static partial int RackChainSetSidechainKey(EngineHandle engine, int trackId, int deviceIndex, int chain, int slot,
                                                         int sourceTrack, int part, int tapPre, float gainDb, float mix);

    [LibraryImport(Lib, EntryPoint = "nota_rack_chain_set_sidechain_part")]
    internal static partial int RackChainSetSidechainPart(EngineHandle engine, int trackId, int deviceIndex, int chain, int slot, int part);

    [LibraryImport(Lib, EntryPoint = "nota_sidechain_route_capacity")]
    internal static partial int SidechainRouteCapacity(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_sidechain_routes_free")]
    internal static partial int SidechainRoutesFree(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_sidechain_route_in_use")]
    internal static partial int SidechainRouteInUse(EngineHandle engine, int sourceTrackId, int part);

    [LibraryImport(Lib, EntryPoint = "nota_device_set_sidechain_source")]
    internal static partial void DeviceSetSidechainSource(EngineHandle engine, int trackId, int deviceIndex, int sourceTrackId);

    [LibraryImport(Lib, EntryPoint = "nota_device_sidechain_source")]
    internal static partial int DeviceSidechainSource(EngineHandle engine, int trackId, int deviceIndex);

    [LibraryImport(Lib, EntryPoint = "nota_device_accepts_sidechain")]
    internal static partial int DeviceAcceptsSidechain(EngineHandle engine, int trackId, int deviceIndex);

    [LibraryImport(Lib, EntryPoint = "nota_track_set_instrument_sidechain_source")]
    internal static partial void TrackSetInstrumentSidechainSource(EngineHandle engine, int trackId, int sourceTrackId);

    [LibraryImport(Lib, EntryPoint = "nota_track_instrument_sidechain_source")]
    internal static partial int TrackInstrumentSidechainSource(EngineHandle engine, int trackId);

    [LibraryImport(Lib, EntryPoint = "nota_track_instrument_accepts_sidechain")]
    internal static partial int TrackInstrumentAcceptsSidechain(EngineHandle engine, int trackId);

    [LibraryImport(Lib, EntryPoint = "nota_device_set_sidechain_gain")]
    internal static partial void DeviceSetSidechainGain(EngineHandle engine, int trackId, int deviceIndex, float gainDb);

    [LibraryImport(Lib, EntryPoint = "nota_device_sidechain_gain")]
    internal static partial float DeviceSidechainGain(EngineHandle engine, int trackId, int deviceIndex);

    [LibraryImport(Lib, EntryPoint = "nota_device_set_sidechain_mix")]
    internal static partial void DeviceSetSidechainMix(EngineHandle engine, int trackId, int deviceIndex, float mix);

    [LibraryImport(Lib, EntryPoint = "nota_device_sidechain_mix")]
    internal static partial float DeviceSidechainMix(EngineHandle engine, int trackId, int deviceIndex);

    [LibraryImport(Lib, EntryPoint = "nota_device_set_sidechain_tap_pre")]
    internal static partial void DeviceSetSidechainTapPre(EngineHandle engine, int trackId, int deviceIndex, int pre);

    [LibraryImport(Lib, EntryPoint = "nota_device_sidechain_tap_pre")]
    internal static partial int DeviceSidechainTapPre(EngineHandle engine, int trackId, int deviceIndex);

    [LibraryImport(Lib, EntryPoint = "nota_fx_selftest")]
    internal static partial int FxSelfTest();

    [LibraryImport(Lib, EntryPoint = "nota_spectrum_analyze_offline")]
    internal static partial int SpectrumAnalyzeOffline(float[] mono, int n, double sampleRate, int hop, double dt,
        [Out] float[] curves, int maxFrames);

    [LibraryImport(Lib, EntryPoint = "nota_plugin_open_editor")]
    internal static partial NotaResult PluginOpenEditor(EngineHandle engine, int trackId, int deviceIndex);

    [LibraryImport(Lib, EntryPoint = "nota_plugin_close_editor")]
    internal static partial NotaResult PluginCloseEditor(EngineHandle engine, int trackId, int deviceIndex);

    [LibraryImport(Lib, EntryPoint = "nota_plugin_editor_is_open")]
    internal static partial int PluginEditorIsOpen(EngineHandle engine, int trackId, int deviceIndex);

    [LibraryImport(Lib, EntryPoint = "nota_editor_keys_set_claimed")]
    internal static partial void EditorKeysSetClaimed(int[] chars, int count);

    [LibraryImport(Lib, EntryPoint = "nota_editor_keys_push")]
    internal static partial void EditorKeysPush(int code, int down);

    [LibraryImport(Lib, EntryPoint = "nota_editor_keys_drain")]
    internal static partial int EditorKeysDrain([Out] int[] outChars, [Out] byte[] outDown, int max);

    [LibraryImport(Lib, EntryPoint = "nota_plugin_get_state")]
    internal static partial int PluginGetState(EngineHandle engine, int trackId, int deviceIndex,
                                               [Out] byte[]? outBuffer, int capacity);

    [LibraryImport(Lib, EntryPoint = "nota_plugin_get_state_without_previews")]
    internal static partial int PluginGetStateWithoutPreviews(EngineHandle engine, int trackId, int deviceIndex,
                                                              [Out] byte[]? outBuffer, int capacity);

    [LibraryImport(Lib, EntryPoint = "nota_plugin_set_state")]
    internal static partial NotaResult PluginSetState(EngineHandle engine, int trackId, int deviceIndex,
                                                      [In] byte[] data, int size);

    [LibraryImport(Lib, EntryPoint = "nota_plugin_preview_get")]
    internal static partial int PluginPreviewGet(EngineHandle engine, int trackId, int deviceIndex,
                                                 [Out] byte[]? outBuffer, int capacity);

    [LibraryImport(Lib, EntryPoint = "nota_plugin_preview_set")]
    internal static partial NotaResult PluginPreviewSet(EngineHandle engine, int trackId, int deviceIndex,
                                                        [In] byte[]? data, int size);

    [LibraryImport(Lib, EntryPoint = "nota_plugin_preview_serial")]
    internal static partial int PluginPreviewSerial(EngineHandle engine, int trackId, int deviceIndex);

    [LibraryImport(Lib, EntryPoint = "nota_track_set_device_bypassed")]
    internal static partial NotaResult SetDeviceBypassed(EngineHandle engine, int trackId, int deviceIndex, int bypassed);

    [LibraryImport(Lib, EntryPoint = "nota_track_device_bypassed")]
    internal static partial int DeviceBypassed(EngineHandle engine, int trackId, int deviceIndex);

    [LibraryImport(Lib, EntryPoint = "nota_plugin_set_sleep_mode")]
    internal static partial NotaResult PluginSetSleepMode(EngineHandle engine, int trackId, int deviceIndex, int mode);

    [LibraryImport(Lib, EntryPoint = "nota_plugin_sleep_mode")]
    internal static partial int PluginSleepMode(EngineHandle engine, int trackId, int deviceIndex);

    [LibraryImport(Lib, EntryPoint = "nota_engine_plugin_editor_sleep_selftest")]
    internal static partial int PluginEditorSleepSelfTest(int catalogIndex);

    [LibraryImport(Lib, EntryPoint = "nota_track_set_device_folded")]
    internal static partial void SetDeviceFolded(EngineHandle engine, int trackId, int deviceIndex, int folded);

    [LibraryImport(Lib, EntryPoint = "nota_track_device_folded")]
    internal static partial int DeviceFolded(EngineHandle engine, int trackId, int deviceIndex);

    [LibraryImport(Lib, EntryPoint = "nota_track_latency_samples")]
    internal static partial int TrackLatencySamples(EngineHandle engine, int trackId);

    [LibraryImport(Lib, EntryPoint = "nota_pdc_selftest")]
    internal static partial int PdcSelfTest();

    [LibraryImport(Lib, EntryPoint = "nota_track_instrument_kind")]
    internal static partial int TrackInstrumentKind(EngineHandle engine, int trackId);

    [LibraryImport(Lib, EntryPoint = "nota_track_instrument_id")]
    internal static partial long TrackInstrumentId(EngineHandle engine, int trackId);

    [LibraryImport(Lib, EntryPoint = "nota_track_instrument_supports_mpe")]
    internal static partial int TrackInstrumentSupportsMpe(EngineHandle engine, int trackId);

    [LibraryImport(Lib, EntryPoint = "nota_track_device_builtin_kind")]
    internal static partial int TrackDeviceBuiltinKind(EngineHandle engine, int trackId, int deviceIndex);

    [LibraryImport(Lib, EntryPoint = "nota_track_device_id")]
    internal static partial long TrackDeviceId(EngineHandle engine, int trackId, int deviceIndex);

    [LibraryImport(Lib, EntryPoint = "nota_track_instrument_plugin_id")]
    internal static partial IntPtr TrackInstrumentPluginId(EngineHandle engine, int trackId);

    [LibraryImport(Lib, EntryPoint = "nota_track_device_plugin_id")]
    internal static partial IntPtr TrackDevicePluginId(EngineHandle engine, int trackId, int deviceIndex);

    [LibraryImport(Lib, EntryPoint = "nota_plugin_param_count")]
    internal static partial int PluginParamCount(EngineHandle engine, int trackId, int deviceIndex);

    [LibraryImport(Lib, EntryPoint = "nota_plugin_param_id")]
    internal static partial IntPtr PluginParamId(EngineHandle engine, int trackId, int deviceIndex, int paramIndex);

    [LibraryImport(Lib, EntryPoint = "nota_plugin_param_index_from_v1")]
    internal static partial int PluginParamIndexFromV1(EngineHandle engine, int trackId, int deviceIndex, int paramIndex);

    [LibraryImport(Lib, EntryPoint = "nota_plugin_param_name")]
    internal static partial IntPtr PluginParamName(EngineHandle engine, int trackId, int deviceIndex, int paramIndex);

    [LibraryImport(Lib, EntryPoint = "nota_plugin_param_text")]
    internal static partial IntPtr PluginParamText(EngineHandle engine, int trackId, int deviceIndex, int paramIndex);

    [LibraryImport(Lib, EntryPoint = "nota_plugin_param_steps")]
    internal static partial int PluginParamSteps(EngineHandle engine, int trackId, int deviceIndex, int paramIndex);

    [LibraryImport(Lib, EntryPoint = "nota_plugin_param_step_text")]
    internal static partial IntPtr PluginParamStepText(EngineHandle engine, int trackId, int deviceIndex, int paramIndex, int step);

    [LibraryImport(Lib, EntryPoint = "nota_plugin_param_default")]
    internal static partial float PluginParamDefault(EngineHandle engine, int trackId, int deviceIndex, int paramIndex);

    [LibraryImport(Lib, EntryPoint = "nota_plugin_param_get")]
    internal static partial float PluginParamGet(EngineHandle engine, int trackId, int deviceIndex, int paramIndex);

    [LibraryImport(Lib, EntryPoint = "nota_plugin_param_set")]
    internal static partial NotaResult PluginParamSet(EngineHandle engine, int trackId, int deviceIndex, int paramIndex, float normalized);

    [LibraryImport(Lib, EntryPoint = "nota_plugin_last_touched_param")]
    internal static partial int PluginLastTouchedParam(EngineHandle engine, int trackId, int deviceIndex);
}
