// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Runtime.InteropServices;

namespace Nota.Engine.Interop;

internal static partial class NativeMethods
{
    [LibraryImport(Library, EntryPoint = "nota_rack_chain_midi_count")]
    internal static partial int RackChainMidiCount(EngineHandle engine, int trackId, int chain);

    [LibraryImport(Library, EntryPoint = "nota_rack_chain_midi_add")]
    internal static partial int RackChainMidiAdd(EngineHandle engine, int trackId, int chain, int midiKind);

    [LibraryImport(Library, EntryPoint = "nota_rack_chain_midi_remove")]
    internal static partial int RackChainMidiRemove(EngineHandle engine, int trackId, int chain, int index);

    [LibraryImport(Library, EntryPoint = "nota_rack_chain_midi_move")]
    internal static partial int RackChainMidiMove(EngineHandle engine, int trackId, int chain, int fromIndex, int toIndex);

    [LibraryImport(Library, EntryPoint = "nota_rack_chain_midi_kind")]
    internal static partial int RackChainMidiKind(EngineHandle engine, int trackId, int chain, int index);

    [LibraryImport(Library, EntryPoint = "nota_rack_chain_midi_name")]
    internal static partial IntPtr RackChainMidiName(EngineHandle engine, int trackId, int chain, int index);

    [LibraryImport(Library, EntryPoint = "nota_rack_chain_midi_param_count")]
    internal static partial int RackChainMidiParamCount(EngineHandle engine, int trackId, int chain, int index);

    [LibraryImport(Library, EntryPoint = "nota_rack_chain_midi_param_name")]
    internal static partial IntPtr RackChainMidiParamName(EngineHandle engine, int trackId, int chain, int index, int param);

    [LibraryImport(Library, EntryPoint = "nota_rack_chain_midi_param_min")]
    internal static partial float RackChainMidiParamMin(EngineHandle engine, int trackId, int chain, int index, int param);

    [LibraryImport(Library, EntryPoint = "nota_rack_chain_midi_param_max")]
    internal static partial float RackChainMidiParamMax(EngineHandle engine, int trackId, int chain, int index, int param);

    [LibraryImport(Library, EntryPoint = "nota_rack_chain_midi_param_get")]
    internal static partial float RackChainMidiParamGet(EngineHandle engine, int trackId, int chain, int index, int param);

    [LibraryImport(Library, EntryPoint = "nota_rack_chain_midi_param_set")]
    internal static partial void RackChainMidiParamSet(EngineHandle engine, int trackId, int chain, int index, int param, float value);

    [LibraryImport(Library, EntryPoint = "nota_rack_chain_midi_set_bypassed")]
    internal static partial void RackChainMidiSetBypassed(EngineHandle engine, int trackId, int chain, int index, int bypassed);

    [LibraryImport(Library, EntryPoint = "nota_rack_chain_midi_bypassed")]
    internal static partial int RackChainMidiBypassed(EngineHandle engine, int trackId, int chain, int index);

    [LibraryImport(Library, EntryPoint = "nota_rack_chain_midi_last_in")]
    internal static partial int RackChainMidiLastIn(EngineHandle engine, int trackId, int chain, int index);

    [LibraryImport(Library, EntryPoint = "nota_rack_chain_midi_last_out")]
    internal static partial int RackChainMidiLastOut(EngineHandle engine, int trackId, int chain, int index);

    [LibraryImport(Library, EntryPoint = "nota_rack_chain_midi_scope")]
    internal static partial int RackChainMidiScope(EngineHandle engine, int trackId, int chain, int index, [Out] float[] outv, int maxN);

    [LibraryImport(Library, EntryPoint = "nota_rack_chain_midi_command")]
    internal static partial void RackChainMidiCommand(EngineHandle engine, int trackId, int chain, int index, int cmd);

    [LibraryImport(Library, EntryPoint = "nota_midirack_chain_device_count")]
    internal static partial int MidiRackChainDeviceCount(EngineHandle engine, int trackId, int midiIndex, int chain);

    [LibraryImport(Library, EntryPoint = "nota_midirack_chain_device_add")]
    internal static partial int MidiRackChainDeviceAdd(EngineHandle engine, int trackId, int midiIndex, int chain, int midiKind);

    [LibraryImport(Library, EntryPoint = "nota_midirack_chain_device_remove")]
    internal static partial int MidiRackChainDeviceRemove(EngineHandle engine, int trackId, int midiIndex, int chain, int index);

    [LibraryImport(Library, EntryPoint = "nota_midirack_chain_device_move")]
    internal static partial int MidiRackChainDeviceMove(EngineHandle engine, int trackId, int midiIndex, int chain, int fromIndex, int toIndex);

    [LibraryImport(Library, EntryPoint = "nota_midirack_chain_device_kind")]
    internal static partial int MidiRackChainDeviceKind(EngineHandle engine, int trackId, int midiIndex, int chain, int index);

    [LibraryImport(Library, EntryPoint = "nota_midirack_chain_device_name")]
    internal static partial IntPtr MidiRackChainDeviceName(EngineHandle engine, int trackId, int midiIndex, int chain, int index);

    [LibraryImport(Library, EntryPoint = "nota_midirack_chain_device_param_count")]
    internal static partial int MidiRackChainDeviceParamCount(EngineHandle engine, int trackId, int midiIndex, int chain, int index);

    [LibraryImport(Library, EntryPoint = "nota_midirack_chain_device_param_name")]
    internal static partial IntPtr MidiRackChainDeviceParamName(EngineHandle engine, int trackId, int midiIndex, int chain, int index, int param);

    [LibraryImport(Library, EntryPoint = "nota_midirack_chain_device_param_min")]
    internal static partial float MidiRackChainDeviceParamMin(EngineHandle engine, int trackId, int midiIndex, int chain, int index, int param);

    [LibraryImport(Library, EntryPoint = "nota_midirack_chain_device_param_max")]
    internal static partial float MidiRackChainDeviceParamMax(EngineHandle engine, int trackId, int midiIndex, int chain, int index, int param);

    [LibraryImport(Library, EntryPoint = "nota_midirack_chain_device_param_get")]
    internal static partial float MidiRackChainDeviceParamGet(EngineHandle engine, int trackId, int midiIndex, int chain, int index, int param);

    [LibraryImport(Library, EntryPoint = "nota_midirack_chain_device_param_set")]
    internal static partial void MidiRackChainDeviceParamSet(EngineHandle engine, int trackId, int midiIndex, int chain, int index, int param, float value);

    [LibraryImport(Library, EntryPoint = "nota_midirack_chain_device_set_bypassed")]
    internal static partial void MidiRackChainDeviceSetBypassed(EngineHandle engine, int trackId, int midiIndex, int chain, int index, int bypassed);

    [LibraryImport(Library, EntryPoint = "nota_midirack_chain_device_bypassed")]
    internal static partial int MidiRackChainDeviceBypassed(EngineHandle engine, int trackId, int midiIndex, int chain, int index);

    [LibraryImport(Library, EntryPoint = "nota_midirack_chain_device_last_in")]
    internal static partial int MidiRackChainDeviceLastIn(EngineHandle engine, int trackId, int midiIndex, int chain, int index);

    [LibraryImport(Library, EntryPoint = "nota_midirack_chain_device_last_out")]
    internal static partial int MidiRackChainDeviceLastOut(EngineHandle engine, int trackId, int midiIndex, int chain, int index);

    [LibraryImport(Library, EntryPoint = "nota_midirack_chain_device_scope")]
    internal static partial int MidiRackChainDeviceScope(EngineHandle engine, int trackId, int midiIndex, int chain, int index, [Out] float[] outv, int maxN);

    [LibraryImport(Library, EntryPoint = "nota_midirack_chain_device_command")]
    internal static partial void MidiRackChainDeviceCommand(EngineHandle engine, int trackId, int midiIndex, int chain, int index, int cmd);

    [LibraryImport(Library, EntryPoint = "nota_midirack_chain_count")]
    internal static partial int MidiRackChainCount(EngineHandle engine, int trackId, int midiIndex);

    [LibraryImport(Library, EntryPoint = "nota_midirack_add_chain")]
    internal static partial int MidiRackAddChain(EngineHandle engine, int trackId, int midiIndex);

    [LibraryImport(Library, EntryPoint = "nota_midirack_remove_chain")]
    internal static partial int MidiRackRemoveChain(EngineHandle engine, int trackId, int midiIndex, int chain);

    [LibraryImport(Library, EntryPoint = "nota_midirack_duplicate_chain")]
    internal static partial int MidiRackDuplicateChain(EngineHandle engine, int trackId, int midiIndex, int chain);

    [LibraryImport(Library, EntryPoint = "nota_midirack_checkpoint")]
    internal static partial int MidiRackCheckpoint(EngineHandle engine, int trackId, int midiIndex);

    [LibraryImport(Library, EntryPoint = "nota_midirack_chain_name")]
    internal static partial IntPtr MidiRackChainName(EngineHandle engine, int trackId, int midiIndex, int chain);

    [LibraryImport(Library, EntryPoint = "nota_midirack_set_chain_name", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial void MidiRackSetChainName(EngineHandle engine, int trackId, int midiIndex, int chain, string name);

    [LibraryImport(Library, EntryPoint = "nota_midirack_set_chain_mute")]
    internal static partial void MidiRackSetChainMute(EngineHandle engine, int trackId, int midiIndex, int chain, int on);

    [LibraryImport(Library, EntryPoint = "nota_midirack_chain_mute")]
    internal static partial int MidiRackChainMute(EngineHandle engine, int trackId, int midiIndex, int chain);

    [LibraryImport(Library, EntryPoint = "nota_midirack_set_chain_solo")]
    internal static partial void MidiRackSetChainSolo(EngineHandle engine, int trackId, int midiIndex, int chain, int on);

    [LibraryImport(Library, EntryPoint = "nota_midirack_chain_solo")]
    internal static partial int MidiRackChainSolo(EngineHandle engine, int trackId, int midiIndex, int chain);

    [LibraryImport(Library, EntryPoint = "nota_midirack_set_chain_zone")]
    internal static partial void MidiRackSetChainZone(EngineHandle engine, int trackId, int midiIndex, int chain, int keyLo, int keyHi, int velLo, int velHi);

    [LibraryImport(Library, EntryPoint = "nota_midirack_chain_zone")]
    internal static partial void MidiRackChainZone(EngineHandle engine, int trackId, int midiIndex, int chain, out int keyLo, out int keyHi, out int velLo, out int velHi);

    [LibraryImport(Library, EntryPoint = "nota_midirack_set_chain_select")]
    internal static partial void MidiRackSetChainSelect(EngineHandle engine, int trackId, int midiIndex, int chain, int lo, int hi);

    [LibraryImport(Library, EntryPoint = "nota_midirack_chain_select_range")]
    internal static partial void MidiRackChainSelectRange(EngineHandle engine, int trackId, int midiIndex, int chain, out int lo, out int hi);

    [LibraryImport(Library, EntryPoint = "nota_midirack_set_chain_transpose")]
    internal static partial void MidiRackSetChainTranspose(EngineHandle engine, int trackId, int midiIndex, int chain, int semitones);

    [LibraryImport(Library, EntryPoint = "nota_midirack_chain_transpose")]
    internal static partial int MidiRackChainTranspose(EngineHandle engine, int trackId, int midiIndex, int chain);

    [LibraryImport(Library, EntryPoint = "nota_midirack_set_chain_vel_scale")]
    internal static partial void MidiRackSetChainVelScale(EngineHandle engine, int trackId, int midiIndex, int chain, float scale);

    [LibraryImport(Library, EntryPoint = "nota_midirack_chain_vel_scale")]
    internal static partial float MidiRackChainVelScale(EngineHandle engine, int trackId, int midiIndex, int chain);

    [LibraryImport(Library, EntryPoint = "nota_midirack_chain_activity")]
    internal static partial float MidiRackChainActivity(EngineHandle engine, int trackId, int midiIndex, int chain);

    [LibraryImport(Library, EntryPoint = "nota_midirack_set_mode")]
    internal static partial void MidiRackSetMode(EngineHandle engine, int trackId, int midiIndex, int mode);

    [LibraryImport(Library, EntryPoint = "nota_midirack_mode")]
    internal static partial int MidiRackMode(EngineHandle engine, int trackId, int midiIndex);

    [LibraryImport(Library, EntryPoint = "nota_midirack_set_selector")]
    internal static partial void MidiRackSetSelector(EngineHandle engine, int trackId, int midiIndex, float v);

    [LibraryImport(Library, EntryPoint = "nota_midirack_selector")]
    internal static partial float MidiRackSelector(EngineHandle engine, int trackId, int midiIndex);

    [LibraryImport(Library, EntryPoint = "nota_midirack_set_merge")]
    internal static partial void MidiRackSetMerge(EngineHandle engine, int trackId, int midiIndex, int on);

    [LibraryImport(Library, EntryPoint = "nota_midirack_merge")]
    internal static partial int MidiRackMerge(EngineHandle engine, int trackId, int midiIndex);

    [LibraryImport(Library, EntryPoint = "nota_midirack_set_thru")]
    internal static partial void MidiRackSetThru(EngineHandle engine, int trackId, int midiIndex, int on);

    [LibraryImport(Library, EntryPoint = "nota_midirack_thru")]
    internal static partial int MidiRackThru(EngineHandle engine, int trackId, int midiIndex);

    [LibraryImport(Library, EntryPoint = "nota_midirack_macro_get")]
    internal static partial float MidiRackMacroGet(EngineHandle engine, int trackId, int midiIndex, int macro);

    [LibraryImport(Library, EntryPoint = "nota_midirack_macro_set")]
    internal static partial void MidiRackMacroSet(EngineHandle engine, int trackId, int midiIndex, int macro, float v);

    [LibraryImport(Library, EntryPoint = "nota_midirack_macro_name")]
    internal static partial IntPtr MidiRackMacroName(EngineHandle engine, int trackId, int midiIndex, int macro);

    [LibraryImport(Library, EntryPoint = "nota_midirack_set_macro_name", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial void MidiRackSetMacroName(EngineHandle engine, int trackId, int midiIndex, int macro, string name);

    [LibraryImport(Library, EntryPoint = "nota_midirack_add_macro_mapping")]
    internal static partial int MidiRackAddMacroMapping(EngineHandle engine, int trackId, int midiIndex, int macro, int chain, int device, int param, float lo, float hi);

    [LibraryImport(Library, EntryPoint = "nota_midirack_mapping_count")]
    internal static partial int MidiRackMappingCount(EngineHandle engine, int trackId, int midiIndex);

    [LibraryImport(Library, EntryPoint = "nota_midirack_mapping_info")]
    internal static partial int MidiRackMappingInfo(EngineHandle engine, int trackId, int midiIndex, int index, out int macro, out int chain, out int device, out int param, out float lo, out float hi, out int curve);

    [LibraryImport(Library, EntryPoint = "nota_midirack_remove_mapping")]
    internal static partial int MidiRackRemoveMapping(EngineHandle engine, int trackId, int midiIndex, int index);

    [LibraryImport(Library, EntryPoint = "nota_midirack_set_mapping_range")]
    internal static partial int MidiRackSetMappingRange(EngineHandle engine, int trackId, int midiIndex, int index, float lo, float hi);

    [LibraryImport(Library, EntryPoint = "nota_midirack_set_mapping_curve")]
    internal static partial int MidiRackSetMappingCurve(EngineHandle engine, int trackId, int midiIndex, int index, int curve);
}
