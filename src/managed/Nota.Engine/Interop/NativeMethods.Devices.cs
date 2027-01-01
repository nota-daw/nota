// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Runtime.InteropServices;

namespace Nota.Engine.Interop;

internal static partial class NativeMethods
{
    [LibraryImport(Library, EntryPoint = "nota_engine_add_plugin_instrument_track")]
    internal static partial int AddPluginInstrumentTrack(EngineHandle engine, int catalogIndex);

    [LibraryImport(Library, EntryPoint = "nota_engine_add_missing_plugin_instrument_track", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int AddMissingPluginInstrumentTrack(EngineHandle engine, string identifier, string name);

    [LibraryImport(Library, EntryPoint = "nota_track_set_instrument_plugin")]
    internal static partial EngineResult SetTrackInstrumentPlugin(EngineHandle engine, int trackId, int catalogIndex);

    [LibraryImport(Library, EntryPoint = "nota_track_set_builtin_instrument")]
    internal static partial EngineResult SetTrackBuiltinInstrument(EngineHandle engine, int trackId, int kind);

    [LibraryImport(Library, EntryPoint = "nota_track_clear_instrument")]
    internal static partial EngineResult TrackClearInstrument(EngineHandle engine, int trackId);

    [LibraryImport(Library, EntryPoint = "nota_track_add_effect_plugin")]
    internal static partial int AddTrackEffectPlugin(EngineHandle engine, int trackId, int catalogIndex);

    [LibraryImport(Library, EntryPoint = "nota_track_add_missing_effect_plugin", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int AddMissingTrackEffectPlugin(EngineHandle engine, int trackId, string identifier, string name);

    // Hosted plug-ins load after they are inserted (#979, specs/113).
    [LibraryImport(Library, EntryPoint = "nota_engine_plugin_loads_service")]
    internal static partial int PluginLoadsService(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_plugin_loads_wait")]
    internal static partial int PluginLoadsWait(EngineHandle engine, int timeoutMs);

    [LibraryImport(Library, EntryPoint = "nota_device_plugin_load_state")]
    internal static partial int DevicePluginLoadState(EngineHandle engine, int trackId, int deviceIndex);

    [LibraryImport(Library, EntryPoint = "nota_device_plugin_load_reason_code")]
    internal static partial int DevicePluginLoadReasonCode(EngineHandle engine, int trackId, int deviceIndex);

    [LibraryImport(Library, EntryPoint = "nota_device_plugin_load_reason_arg")]
    internal static partial IntPtr DevicePluginLoadReasonArg(EngineHandle engine, int trackId, int deviceIndex);

    [LibraryImport(Library, EntryPoint = "nota_device_plugin_load_action")]
    internal static partial EngineResult DevicePluginLoadAction(EngineHandle engine, int trackId, int deviceIndex, int action);

    [LibraryImport(Library, EntryPoint = "nota_pluginhost_autoload_scope")]
    internal static partial void PluginHostAutoloadScope(int on);

    [LibraryImport(Library, EntryPoint = "nota_pluginhost_frozen_notice")]
    internal static partial IntPtr PluginHostFrozenNotice();

    [LibraryImport(Library, EntryPoint = "nota_track_device_count")]
    internal static partial int TrackDeviceCount(EngineHandle engine, int trackId);

    [LibraryImport(Library, EntryPoint = "nota_clip_audio_mono")]
    internal static partial int ClipAudioMono(EngineHandle engine, int trackId, int clipIndex,
        [Out] float[]? outBuf, int maxFrames, out double outSr);

    [LibraryImport(Library, EntryPoint = "nota_track_add_builtin_device")]
    internal static partial int AddBuiltinDevice(EngineHandle engine, int trackId, int kind);

    [LibraryImport(Library, EntryPoint = "nota_track_move_device")]
    internal static partial EngineResult MoveDevice(EngineHandle engine, int trackId, int fromIndex, int toIndex);

    [LibraryImport(Library, EntryPoint = "nota_track_remove_device")]
    internal static partial EngineResult RemoveDevice(EngineHandle engine, int trackId, int deviceIndex);

    [LibraryImport(Library, EntryPoint = "nota_track_copy_device")]
    internal static partial EngineResult CopyDevice(EngineHandle engine, int trackId, int deviceIndex);

    [LibraryImport(Library, EntryPoint = "nota_track_copy_midi_effect")]
    internal static partial EngineResult CopyMidiEffect(EngineHandle engine, int trackId, int index);

    [LibraryImport(Library, EntryPoint = "nota_device_clipboard_kind")]
    internal static partial int DeviceClipboardKind(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_device_clipboard_sidechain")]
    internal static partial int DeviceClipboardSidechain(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_track_paste_device")]
    internal static partial int PasteDevice(EngineHandle engine, int trackId, int atIndex);

    [LibraryImport(Library, EntryPoint = "nota_track_paste_midi_effect")]
    internal static partial int PasteMidiEffect(EngineHandle engine, int trackId, int atIndex);

    [LibraryImport(Library, EntryPoint = "nota_track_duplicate_device")]
    internal static partial int DuplicateDevice(EngineHandle engine, int trackId, int deviceIndex);

    [LibraryImport(Library, EntryPoint = "nota_track_duplicate_midi_effect")]
    internal static partial int DuplicateMidiEffect(EngineHandle engine, int trackId, int index);

    [LibraryImport(Library, EntryPoint = "nota_track_copy_instrument")]
    internal static partial int CopyInstrument(EngineHandle engine, int trackId);

    [LibraryImport(Library, EntryPoint = "nota_track_paste_instrument")]
    internal static partial int PasteInstrument(EngineHandle engine, int trackId);

    [LibraryImport(Library, EntryPoint = "nota_track_transfer_device")]
    internal static partial int TransferDevice(EngineHandle engine, int srcTrackId, int family, int index, int dstTrackId,
                                               int atIndex, int keepSource, out int flags);

    [LibraryImport(Library, EntryPoint = "nota_track_wrap_device_in_rack")]
    internal static partial int WrapDeviceInRack(EngineHandle engine, int trackId, int deviceIndex);

    [LibraryImport(Library, EntryPoint = "nota_track_unwrap_rack")]
    internal static partial int UnwrapRack(EngineHandle engine, int trackId, int deviceIndex);

    [LibraryImport(Library, EntryPoint = "nota_track_group_devices")]
    internal static partial int GroupDevices(EngineHandle engine, int trackId, int midiFirst, int midiCount, int withInstrument,
                                             int fxFirst, int fxCount);

    [LibraryImport(Library, EntryPoint = "nota_track_ungroup_rack")]
    internal static partial int UngroupRack(EngineHandle engine, int trackId, int family, int index, out int dropped);

    [LibraryImport(Library, EntryPoint = "nota_track_copy_devices")]
    internal static partial int CopyDevices(EngineHandle engine, int trackId, int[] midiIdx, int midiN, int withInstrument,
                                            int[] fxIdx, int fxN);

    [LibraryImport(Library, EntryPoint = "nota_device_clipboard_count")]
    internal static partial int DeviceClipboardCount(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_track_paste_devices")]
    internal static partial int PasteDevices(EngineHandle engine, int trackId, int midiAt, int fxAt, out int skipped);

    [LibraryImport(Library, EntryPoint = "nota_midi_effect_cc_dest_path")]
    internal static partial int MidiEffectCcDestPath(EngineHandle engine, int trackId, int index, out int chain, out int slot);

    [LibraryImport(Library, EntryPoint = "nota_midi_effect_set_cc_dest_path")]
    internal static partial int MidiEffectSetCcDestPath(EngineHandle engine, int trackId, int index, int chain, int slot);

    [LibraryImport(Library, EntryPoint = "nota_rack_chain_midi_cc_dest")]
    internal static partial int RackChainMidiCcDest(EngineHandle engine, int trackId, int deviceIndex, int chain, int index,
                                                    out int destDevice, out int destChain, out int destSlot, out int param,
                                                    out float depth);

    [LibraryImport(Library, EntryPoint = "nota_rack_chain_midi_set_cc_dest")]
    internal static partial int RackChainMidiSetCcDest(EngineHandle engine, int trackId, int deviceIndex, int chain, int index,
                                                       int destDevice, int destChain, int destSlot, int param, float depth);

    [LibraryImport(Library, EntryPoint = "nota_rack_chain_sidechain")]
    internal static partial int RackChainSidechain(EngineHandle engine, int trackId, int deviceIndex, int chain, int slot,
                                                   out int sourceTrack, out int tapPre, out float gainDb, out float mix);

    [LibraryImport(Library, EntryPoint = "nota_rack_chain_accepts_sidechain")]
    internal static partial int RackChainAcceptsSidechain(EngineHandle engine, int trackId, int deviceIndex, int chain, int slot);

    [LibraryImport(Library, EntryPoint = "nota_rack_chain_set_sidechain")]
    internal static partial int RackChainSetSidechain(EngineHandle engine, int trackId, int deviceIndex, int chain, int slot,
                                                      int sourceTrack, int tapPre, float gainDb, float mix);

    [LibraryImport(Library, EntryPoint = "nota_device_name")]
    internal static partial IntPtr DeviceName(EngineHandle engine, int trackId, int deviceIndex);

    [LibraryImport(Library, EntryPoint = "nota_device_param_count")]
    internal static partial int DeviceParamCount(EngineHandle engine, int trackId, int deviceIndex);

    [LibraryImport(Library, EntryPoint = "nota_device_param_name")]
    internal static partial IntPtr DeviceParamName(EngineHandle engine, int trackId, int deviceIndex, int paramIndex);

    [LibraryImport(Library, EntryPoint = "nota_device_param_min")]
    internal static partial float DeviceParamMin(EngineHandle engine, int trackId, int deviceIndex, int paramIndex);

    [LibraryImport(Library, EntryPoint = "nota_device_param_max")]
    internal static partial float DeviceParamMax(EngineHandle engine, int trackId, int deviceIndex, int paramIndex);

    [LibraryImport(Library, EntryPoint = "nota_device_get_param")]
    internal static partial float DeviceGetParam(EngineHandle engine, int trackId, int deviceIndex, int paramIndex);

    [LibraryImport(Library, EntryPoint = "nota_device_set_param")]
    internal static partial EngineResult DeviceSetParam(EngineHandle engine, int trackId, int deviceIndex, int paramIndex, float value);

    [LibraryImport(Library, EntryPoint = "nota_device_gain_reduction")]
    internal static partial float DeviceGainReduction(EngineHandle engine, int trackId, int deviceIndex);

    [LibraryImport(Library, EntryPoint = "nota_device_param_default")]
    internal static partial float DeviceParamDefault(EngineHandle engine, int trackId, int deviceIndex, int paramIndex);

    [LibraryImport(Library, EntryPoint = "nota_builtin_device_param_default")]
    internal static partial float BuiltinDeviceParamDefault(EngineHandle engine, int kind, int paramIndex);

    [LibraryImport(Library, EntryPoint = "nota_device_param_flags")]
    internal static partial uint DeviceParamFlags(EngineHandle engine, int trackId, int deviceIndex, int paramIndex);

    [LibraryImport(Library, EntryPoint = "nota_builtin_device_param_flags")]
    internal static partial uint BuiltinDeviceParamFlags(EngineHandle engine, int kind, int paramIndex);

    [LibraryImport(Library, EntryPoint = "nota_instrument_param_default")]
    internal static partial float InstrumentParamDefault(EngineHandle engine, int trackId, int paramIndex);

    [LibraryImport(Library, EntryPoint = "nota_midi_effect_param_default")]
    internal static partial float MidiEffectParamDefault(EngineHandle engine, int trackId, int index, int paramIndex);

    [LibraryImport(Library, EntryPoint = "nota_device_scope")]
    internal static partial int DeviceScope(EngineHandle engine, int trackId, int deviceIndex, [Out] float[] outSamples, int maxSamples);

    [LibraryImport(Library, EntryPoint = "nota_chorus_lfo_preview")]
    private static unsafe partial int ReadChorusLfoPreviewNative(EngineHandle engine, int trackId, int rack,
        int chain, int slot, int rhythm, int cents, float* output, int frames);

    internal static unsafe int ReadChorusLfoPreview(EngineHandle engine, int trackId, int rack,
        int chain, int slot, bool rhythm, bool cents, Span<float> output)
    {
        int frames = output.Length / 3;
        if (frames < 2) return 0;
        fixed (float* samples = output)
            return ReadChorusLfoPreviewNative(engine, trackId, rack, chain, slot, rhythm ? 1 : 0,
                cents ? 1 : 0, samples, frames);
    }

    [LibraryImport(Library, EntryPoint = "nota_stereo_lfo_preview")]
    private static unsafe partial int ReadStereoLfoPreviewNative(EngineHandle engine, int trackId, int rack,
        int chain, int slot, int rhythm, float* left, float* right, int cap, out float phase);

    internal static unsafe StereoLfoPreview ReadStereoLfoPreview(EngineHandle engine, int trackId, int rack,
        int chain, int slot, bool rhythm, Span<float> left, Span<float> right)
    {
        int cap = Math.Min(left.Length, right.Length);
        if (cap < 2) return default;
        fixed (float* leftSamples = left, rightSamples = right)
        {
            int count = ReadStereoLfoPreviewNative(engine, trackId, rack, chain, slot, rhythm ? 1 : 0,
                leftSamples, rightSamples, cap, out float phase);
            return new(count, phase);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct NativeAutoFilterLfoPreview(double Cycles, double Seconds, float Amount,
        NativeLfoPreviewPosition Position, int Synced, int Stereo);

    [LibraryImport(Library, EntryPoint = "nota_auto_filter_lfo_preview")]
    private static unsafe partial int ReadAutoFilterLfoPreviewNative(EngineHandle engine, int trackId, int rack,
        int chain, int slot, int rhythm, float* raw, float* left, float* right, int cap, out NativeAutoFilterLfoPreview info);

    internal static unsafe AutoFilterLfoPreview ReadAutoFilterLfoPreview(EngineHandle engine, int trackId, int rack,
        int chain, int slot, bool rhythm, Span<float> raw, Span<float> left, Span<float> right)
    {
        int cap = Math.Min(raw.Length, Math.Min(left.Length, right.Length));
        if (cap < 2) return default;
        fixed (float* rawSamples = raw, leftSamples = left, rightSamples = right)
        {
            int count = ReadAutoFilterLfoPreviewNative(engine, trackId, rack, chain, slot, rhythm ? 1 : 0,
                rawSamples, leftSamples, rightSamples, cap, out var info);
            return new(count, info.Cycles, info.Seconds, info.Amount, info.Position.Phase, info.Position.Value,
                info.Synced != 0, info.Stereo != 0);
        }
    }

    [LibraryImport(Library, EntryPoint = "nota_engine_reverb_wrap_selftest")]
    internal static partial int ReverbWrapSelfTest(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_device_action")]
    internal static partial void DeviceAction(EngineHandle engine, int trackId, int deviceIndex, int id, int iarg, float farg);

    [LibraryImport(Library, EntryPoint = "nota_device_layer_wave")]
    internal static partial int DeviceLayerWave(EngineHandle engine, int trackId, int deviceIndex, int layer, [Out] float[] outSamples, int maxSamples);

    [LibraryImport(Library, EntryPoint = "nota_device_get_state")]
    internal static partial int DeviceGetState(EngineHandle engine, int trackId, int deviceIndex, [Out] byte[]? outBytes, int cap);

    [LibraryImport(Library, EntryPoint = "nota_device_set_state")]
    internal static partial void DeviceSetState(EngineHandle engine, int trackId, int deviceIndex, [In] byte[] data, int size);

    [LibraryImport(Library, EntryPoint = "nota_device_load_file", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial EngineResult DeviceLoadFile(EngineHandle engine, int trackId, int deviceIndex, string path);

    [LibraryImport(Library, EntryPoint = "nota_device_text")]
    internal static partial int DeviceText(EngineHandle engine, int trackId, int deviceIndex, int id, [Out] byte[]? outBytes, int cap);

    [LibraryImport(Library, EntryPoint = "nota_eq_set_band_text", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int EqSetBandText(EngineHandle engine, int trackId, int deviceIndex, int band, string label, string note);

    [LibraryImport(Library, EntryPoint = "nota_eq_band_text")]
    internal static partial int EqBandText(EngineHandle engine, int trackId, int deviceIndex, int band, int which, [Out] byte[]? outBytes, int cap);

    // --- MIDI effects ---
    [LibraryImport(Library, EntryPoint = "nota_track_add_midi_effect")]
    internal static partial int AddMidiEffect(EngineHandle engine, int trackId, int kind);

    [LibraryImport(Library, EntryPoint = "nota_track_midi_effect_count")]
    internal static partial int TrackMidiEffectCount(EngineHandle engine, int trackId);

    [LibraryImport(Library, EntryPoint = "nota_track_move_midi_effect")]
    internal static partial EngineResult MoveMidiEffect(EngineHandle engine, int trackId, int fromIndex, int toIndex);

    [LibraryImport(Library, EntryPoint = "nota_track_remove_midi_effect")]
    internal static partial EngineResult RemoveMidiEffect(EngineHandle engine, int trackId, int index);

    [LibraryImport(Library, EntryPoint = "nota_midi_effect_kind")]
    internal static partial int MidiEffectKind(EngineHandle engine, int trackId, int index);

    [LibraryImport(Library, EntryPoint = "nota_midi_effect_last_in")]
    internal static partial int MidiEffectLastIn(EngineHandle engine, int trackId, int index);

    [LibraryImport(Library, EntryPoint = "nota_midi_effect_last_out")]
    internal static partial int MidiEffectLastOut(EngineHandle engine, int trackId, int index);

    [LibraryImport(Library, EntryPoint = "nota_midi_effect_scope")]
    internal static partial int MidiEffectScope(EngineHandle engine, int trackId, int index, [Out] float[] outv, int maxN);

    [LibraryImport(Library, EntryPoint = "nota_midi_effect_get_state")]
    internal static partial int MidiEffectGetState(EngineHandle engine, int trackId, int index, [Out] byte[]? outBuffer, int capacity);

    [LibraryImport(Library, EntryPoint = "nota_midi_effect_set_state")]
    internal static partial EngineResult MidiEffectSetState(EngineHandle engine, int trackId, int index, [In] byte[] data, int size, int checkpoint);

    [LibraryImport(Library, EntryPoint = "nota_midi_effect_command")]
    internal static partial void MidiEffectCommand(EngineHandle engine, int trackId, int index, int cmd);

    [LibraryImport(Library, EntryPoint = "nota_midi_effect_name")]
    internal static partial IntPtr MidiEffectName(EngineHandle engine, int trackId, int index);

    [LibraryImport(Library, EntryPoint = "nota_midi_effect_param_count")]
    internal static partial int MidiEffectParamCount(EngineHandle engine, int trackId, int index);

    [LibraryImport(Library, EntryPoint = "nota_midi_effect_param_name")]
    internal static partial IntPtr MidiEffectParamName(EngineHandle engine, int trackId, int index, int paramIndex);

    [LibraryImport(Library, EntryPoint = "nota_midi_effect_param_min")]
    internal static partial float MidiEffectParamMin(EngineHandle engine, int trackId, int index, int paramIndex);

    [LibraryImport(Library, EntryPoint = "nota_midi_effect_param_max")]
    internal static partial float MidiEffectParamMax(EngineHandle engine, int trackId, int index, int paramIndex);

    [LibraryImport(Library, EntryPoint = "nota_midi_effect_get_param")]
    internal static partial float MidiEffectGetParam(EngineHandle engine, int trackId, int index, int paramIndex);

    [LibraryImport(Library, EntryPoint = "nota_midi_effect_set_param")]
    internal static partial EngineResult MidiEffectSetParam(EngineHandle engine, int trackId, int index, int paramIndex, float value);

    [LibraryImport(Library, EntryPoint = "nota_midi_effect_set_bypassed")]
    internal static partial void MidiEffectSetBypassed(EngineHandle engine, int trackId, int index, int bypassed);

    [LibraryImport(Library, EntryPoint = "nota_midi_effect_bypassed")]
    internal static partial int MidiEffectBypassed(EngineHandle engine, int trackId, int index);

    [LibraryImport(Library, EntryPoint = "nota_midi_effect_set_folded")]
    internal static partial void MidiEffectSetFolded(EngineHandle engine, int trackId, int index, int folded);

    [LibraryImport(Library, EntryPoint = "nota_midi_effect_folded")]
    internal static partial int MidiEffectFolded(EngineHandle engine, int trackId, int index);

    [LibraryImport(Library, EntryPoint = "nota_midi_effect_set_cc_dest")]
    internal static partial void MidiEffectSetCcDest(EngineHandle engine, int trackId, int index, int destDevice, int destParam);

    [LibraryImport(Library, EntryPoint = "nota_midi_effect_set_cc_depth")]
    internal static partial void MidiEffectSetCcDepth(EngineHandle engine, int trackId, int index, float depth);

    [LibraryImport(Library, EntryPoint = "nota_midi_effect_cc_dest_device")]
    internal static partial int MidiEffectCcDestDevice(EngineHandle engine, int trackId, int index);

    [LibraryImport(Library, EntryPoint = "nota_midi_effect_cc_dest_param")]
    internal static partial int MidiEffectCcDestParam(EngineHandle engine, int trackId, int index);

    [LibraryImport(Library, EntryPoint = "nota_midi_effect_cc_depth")]
    internal static partial float MidiEffectCcDepth(EngineHandle engine, int trackId, int index);

    // Sidechain sub-sources (specs/050).
    [LibraryImport(Library, EntryPoint = "nota_track_part_count")]
    internal static partial int TrackPartCount(EngineHandle engine, int trackId);

    [LibraryImport(Library, EntryPoint = "nota_track_part_name")]
    internal static partial int TrackPartName(EngineHandle engine, int trackId, int index, [Out] byte[]? outBytes, int cap);

    [LibraryImport(Library, EntryPoint = "nota_device_set_sidechain_key")]
    internal static partial int DeviceSetSidechainKey(EngineHandle engine, int trackId, int deviceIndex, int sourceTrackId, int part);

    [LibraryImport(Library, EntryPoint = "nota_device_sidechain_key")]
    internal static partial int DeviceSidechainKey(EngineHandle engine, int trackId, int deviceIndex, out int source, out int part);

    [LibraryImport(Library, EntryPoint = "nota_track_set_instrument_sidechain_key")]
    internal static partial int TrackSetInstrumentSidechainKey(EngineHandle engine, int trackId, int sourceTrackId, int part);

    [LibraryImport(Library, EntryPoint = "nota_track_instrument_sidechain_key")]
    internal static partial int TrackInstrumentSidechainKey(EngineHandle engine, int trackId, out int source, out int part);

    [LibraryImport(Library, EntryPoint = "nota_rack_chain_sidechain_part")]
    internal static partial int RackChainSidechainPart(EngineHandle engine, int trackId, int deviceIndex, int chain, int slot, out int part);

    [LibraryImport(Library, EntryPoint = "nota_rack_chain_set_sidechain_key")]
    internal static partial int RackChainSetSidechainKey(EngineHandle engine, int trackId, int deviceIndex, int chain, int slot,
                                                         int sourceTrack, int part, int tapPre, float gainDb, float mix);

    [LibraryImport(Library, EntryPoint = "nota_rack_chain_set_sidechain_part")]
    internal static partial int RackChainSetSidechainPart(EngineHandle engine, int trackId, int deviceIndex, int chain, int slot, int part);

    [LibraryImport(Library, EntryPoint = "nota_sidechain_route_capacity")]
    internal static partial int SidechainRouteCapacity(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_sidechain_routes_free")]
    internal static partial int SidechainRoutesFree(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_sidechain_route_in_use")]
    internal static partial int SidechainRouteInUse(EngineHandle engine, int sourceTrackId, int part);

    [LibraryImport(Library, EntryPoint = "nota_device_set_sidechain_source")]
    internal static partial void DeviceSetSidechainSource(EngineHandle engine, int trackId, int deviceIndex, int sourceTrackId);

    [LibraryImport(Library, EntryPoint = "nota_device_sidechain_source")]
    internal static partial int DeviceSidechainSource(EngineHandle engine, int trackId, int deviceIndex);

    [LibraryImport(Library, EntryPoint = "nota_device_accepts_sidechain")]
    internal static partial int DeviceAcceptsSidechain(EngineHandle engine, int trackId, int deviceIndex);

    [LibraryImport(Library, EntryPoint = "nota_track_set_instrument_sidechain_source")]
    internal static partial void TrackSetInstrumentSidechainSource(EngineHandle engine, int trackId, int sourceTrackId);

    [LibraryImport(Library, EntryPoint = "nota_track_instrument_sidechain_source")]
    internal static partial int TrackInstrumentSidechainSource(EngineHandle engine, int trackId);

    [LibraryImport(Library, EntryPoint = "nota_track_instrument_accepts_sidechain")]
    internal static partial int TrackInstrumentAcceptsSidechain(EngineHandle engine, int trackId);

    [LibraryImport(Library, EntryPoint = "nota_device_set_sidechain_gain")]
    internal static partial void DeviceSetSidechainGain(EngineHandle engine, int trackId, int deviceIndex, float gainDb);

    [LibraryImport(Library, EntryPoint = "nota_device_sidechain_gain")]
    internal static partial float DeviceSidechainGain(EngineHandle engine, int trackId, int deviceIndex);

    [LibraryImport(Library, EntryPoint = "nota_device_set_sidechain_mix")]
    internal static partial void DeviceSetSidechainMix(EngineHandle engine, int trackId, int deviceIndex, float mix);

    [LibraryImport(Library, EntryPoint = "nota_device_sidechain_mix")]
    internal static partial float DeviceSidechainMix(EngineHandle engine, int trackId, int deviceIndex);

    [LibraryImport(Library, EntryPoint = "nota_device_set_sidechain_tap_pre")]
    internal static partial void DeviceSetSidechainTapPre(EngineHandle engine, int trackId, int deviceIndex, int pre);

    [LibraryImport(Library, EntryPoint = "nota_device_sidechain_tap_pre")]
    internal static partial int DeviceSidechainTapPre(EngineHandle engine, int trackId, int deviceIndex);

    [LibraryImport(Library, EntryPoint = "nota_fx_selftest")]
    internal static partial int FxSelfTest();

    [LibraryImport(Library, EntryPoint = "nota_spectrum_analyze_offline")]
    internal static partial int SpectrumAnalyzeOffline(float[] mono, int n, double sampleRate, int hop, double dt,
        [Out] float[] curves, int maxFrames);

    [LibraryImport(Library, EntryPoint = "nota_plugin_open_editor")]
    internal static partial EngineResult PluginOpenEditor(EngineHandle engine, int trackId, int deviceIndex);

    [LibraryImport(Library, EntryPoint = "nota_plugin_close_editor")]
    internal static partial EngineResult PluginCloseEditor(EngineHandle engine, int trackId, int deviceIndex);

    [LibraryImport(Library, EntryPoint = "nota_plugin_editor_is_open")]
    internal static partial int PluginEditorIsOpen(EngineHandle engine, int trackId, int deviceIndex);

    [LibraryImport(Library, EntryPoint = "nota_editor_keys_set_claimed")]
    internal static partial void EditorKeysSetClaimed(int[] chars, int count);

    [LibraryImport(Library, EntryPoint = "nota_editor_keys_push")]
    internal static partial void EditorKeysPush(int code, int down);

    [LibraryImport(Library, EntryPoint = "nota_editor_keys_drain")]
    internal static partial int EditorKeysDrain([Out] int[] outChars, [Out] byte[] outDown, int max);

    [LibraryImport(Library, EntryPoint = "nota_plugin_get_state")]
    internal static partial int PluginGetState(EngineHandle engine, int trackId, int deviceIndex,
                                               [Out] byte[]? outBuffer, int capacity);

    [LibraryImport(Library, EntryPoint = "nota_plugin_get_state_without_previews")]
    internal static partial int PluginGetStateWithoutPreviews(EngineHandle engine, int trackId, int deviceIndex,
                                                              [Out] byte[]? outBuffer, int capacity);

    [LibraryImport(Library, EntryPoint = "nota_plugin_set_state")]
    internal static partial EngineResult PluginSetState(EngineHandle engine, int trackId, int deviceIndex,
                                                      [In] byte[] data, int size);

    [LibraryImport(Library, EntryPoint = "nota_plugin_preview_get")]
    internal static partial int PluginPreviewGet(EngineHandle engine, int trackId, int deviceIndex,
                                                 [Out] byte[]? outBuffer, int capacity);

    [LibraryImport(Library, EntryPoint = "nota_plugin_preview_set")]
    internal static partial EngineResult PluginPreviewSet(EngineHandle engine, int trackId, int deviceIndex,
                                                        [In] byte[]? data, int size);

    [LibraryImport(Library, EntryPoint = "nota_plugin_preview_serial")]
    internal static partial int PluginPreviewSerial(EngineHandle engine, int trackId, int deviceIndex);

    [LibraryImport(Library, EntryPoint = "nota_track_set_device_bypassed")]
    internal static partial EngineResult SetDeviceBypassed(EngineHandle engine, int trackId, int deviceIndex, int bypassed);

    [LibraryImport(Library, EntryPoint = "nota_track_device_bypassed")]
    internal static partial int DeviceBypassed(EngineHandle engine, int trackId, int deviceIndex);

    [LibraryImport(Library, EntryPoint = "nota_plugin_set_sleep_mode")]
    internal static partial EngineResult PluginSetSleepMode(EngineHandle engine, int trackId, int deviceIndex, int mode);

    [LibraryImport(Library, EntryPoint = "nota_plugin_sleep_mode")]
    internal static partial int PluginSleepMode(EngineHandle engine, int trackId, int deviceIndex);

    [LibraryImport(Library, EntryPoint = "nota_engine_plugin_editor_sleep_selftest")]
    internal static partial int PluginEditorSleepSelfTest(int catalogIndex);

    [LibraryImport(Library, EntryPoint = "nota_track_set_device_folded")]
    internal static partial void SetDeviceFolded(EngineHandle engine, int trackId, int deviceIndex, int folded);

    [LibraryImport(Library, EntryPoint = "nota_track_device_folded")]
    internal static partial int DeviceFolded(EngineHandle engine, int trackId, int deviceIndex);

    [LibraryImport(Library, EntryPoint = "nota_track_latency_samples")]
    internal static partial int TrackLatencySamples(EngineHandle engine, int trackId);

    [LibraryImport(Library, EntryPoint = "nota_pdc_selftest")]
    internal static partial int PdcSelfTest();

    [LibraryImport(Library, EntryPoint = "nota_track_instrument_kind")]
    internal static partial int TrackInstrumentKind(EngineHandle engine, int trackId);

    [LibraryImport(Library, EntryPoint = "nota_track_instrument_id")]
    internal static partial long TrackInstrumentId(EngineHandle engine, int trackId);

    [LibraryImport(Library, EntryPoint = "nota_track_instrument_supports_mpe")]
    internal static partial int TrackInstrumentSupportsMpe(EngineHandle engine, int trackId);

    [LibraryImport(Library, EntryPoint = "nota_track_device_builtin_kind")]
    internal static partial int TrackDeviceBuiltinKind(EngineHandle engine, int trackId, int deviceIndex);

    [LibraryImport(Library, EntryPoint = "nota_track_device_id")]
    internal static partial long TrackDeviceId(EngineHandle engine, int trackId, int deviceIndex);

    [LibraryImport(Library, EntryPoint = "nota_track_instrument_plugin_id")]
    internal static partial IntPtr TrackInstrumentPluginId(EngineHandle engine, int trackId);

    [LibraryImport(Library, EntryPoint = "nota_track_device_plugin_id")]
    internal static partial IntPtr TrackDevicePluginId(EngineHandle engine, int trackId, int deviceIndex);

    [LibraryImport(Library, EntryPoint = "nota_plugin_param_count")]
    internal static partial int PluginParamCount(EngineHandle engine, int trackId, int deviceIndex);

    [LibraryImport(Library, EntryPoint = "nota_plugin_param_id")]
    internal static partial IntPtr PluginParamId(EngineHandle engine, int trackId, int deviceIndex, int paramIndex);

    [LibraryImport(Library, EntryPoint = "nota_plugin_param_index_from_v1")]
    internal static partial int PluginParamIndexFromV1(EngineHandle engine, int trackId, int deviceIndex, int paramIndex);

    [LibraryImport(Library, EntryPoint = "nota_plugin_param_name")]
    internal static partial IntPtr PluginParamName(EngineHandle engine, int trackId, int deviceIndex, int paramIndex);

    [LibraryImport(Library, EntryPoint = "nota_plugin_param_text")]
    internal static partial IntPtr PluginParamText(EngineHandle engine, int trackId, int deviceIndex, int paramIndex);

    [LibraryImport(Library, EntryPoint = "nota_plugin_param_steps")]
    internal static partial int PluginParamSteps(EngineHandle engine, int trackId, int deviceIndex, int paramIndex);

    [LibraryImport(Library, EntryPoint = "nota_plugin_param_step_text")]
    internal static partial IntPtr PluginParamStepText(EngineHandle engine, int trackId, int deviceIndex, int paramIndex, int step);

    [LibraryImport(Library, EntryPoint = "nota_plugin_param_default")]
    internal static partial float PluginParamDefault(EngineHandle engine, int trackId, int deviceIndex, int paramIndex);

    [LibraryImport(Library, EntryPoint = "nota_plugin_param_get")]
    internal static partial float PluginParamGet(EngineHandle engine, int trackId, int deviceIndex, int paramIndex);

    [LibraryImport(Library, EntryPoint = "nota_plugin_param_set")]
    internal static partial EngineResult PluginParamSet(EngineHandle engine, int trackId, int deviceIndex, int paramIndex, float normalized);

    [LibraryImport(Library, EntryPoint = "nota_plugin_last_touched_param")]
    internal static partial int PluginLastTouchedParam(EngineHandle engine, int trackId, int deviceIndex);
}
