// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// NotaEngine — the MIDI Effect Rack (a MIDI effect, addressed by track + MIDI effect index)
// and the MIDI effects in an Instrument Rack chain (addressed by track + chain).

using Nota.Engine;

namespace Nota.Infrastructure;

public sealed partial class NotaEngine
{
    private MidiEffectRack? FindMidiRack(int trackId, int midiIndex)
    {
        ThrowIfDisposed();
        return TryTrack(trackId)?.Devices.MidiRackAt(midiIndex);
    }

    public int RackChainMidiCount(int trackId, int chain)
        => FindInstrumentRack(trackId)?.GetChainMidiCount(chain) ?? 0;

    public int RackChainMidiAdd(int trackId, int chain, int midiKind)
        => FindInstrumentRack(trackId)?.AddChainMidi(chain, midiKind) ?? -1;

    public bool RackChainMidiRemove(int trackId, int chain, int index)
        => FindInstrumentRack(trackId)?.RemoveChainMidi(chain, index) ?? false;

    public bool RackChainMidiMove(int trackId, int chain, int fromIndex, int toIndex)
        => FindInstrumentRack(trackId)?.MoveChainMidi(chain, fromIndex, toIndex) ?? false;

    public int RackChainMidiKind(int trackId, int chain, int index)
        => FindInstrumentRack(trackId)?.GetChainMidiKind(chain, index) ?? -1;

    public string RackChainMidiName(int trackId, int chain, int index)
        => FindInstrumentRack(trackId)?.GetChainMidiName(chain, index) ?? "";

    public int RackChainMidiParamCount(int trackId, int chain, int index)
        => FindInstrumentRack(trackId)?.GetChainMidiParameterCount(chain, index) ?? 0;

    public string RackChainMidiParamName(int trackId, int chain, int index, int param)
        => FindInstrumentRack(trackId)?.GetChainMidiParameterName(chain, index, param) ?? "";

    public float RackChainMidiParamMin(int trackId, int chain, int index, int param)
        => FindInstrumentRack(trackId)?.GetChainMidiParameterMin(chain, index, param) ?? 0;

    public float RackChainMidiParamMax(int trackId, int chain, int index, int param)
        => FindInstrumentRack(trackId)?.GetChainMidiParameterMax(chain, index, param) ?? 1f;

    public float RackChainMidiParamGet(int trackId, int chain, int index, int param)
        => FindInstrumentRack(trackId)?.GetChainMidiParameter(chain, index, param) ?? 0;

    public void RackChainMidiParamSet(int trackId, int chain, int index, int param, float value)
        => FindInstrumentRack(trackId)?.SetChainMidiParameter(chain, index, param, value);

    public void RackChainMidiSetBypassed(int trackId, int chain, int index, bool bypassed)
        => FindInstrumentRack(trackId)?.SetChainMidiBypassed(chain, index, bypassed);

    public bool RackChainMidiBypassed(int trackId, int chain, int index)
        => FindInstrumentRack(trackId)?.IsChainMidiBypassed(chain, index) ?? false;

    public int RackChainMidiLastIn(int trackId, int chain, int index)
        => FindInstrumentRack(trackId)?.GetChainMidiLastIn(chain, index) ?? -1;

    public int RackChainMidiLastOut(int trackId, int chain, int index)
        => FindInstrumentRack(trackId)?.GetChainMidiLastOut(chain, index) ?? -1;

    public int RackChainMidiScope(int trackId, int chain, int index, float[] outv)
        => FindInstrumentRack(trackId)?.ReadChainMidiScope(chain, index, outv) ?? 0;

    public void RackChainMidiCommand(int trackId, int chain, int index, int cmd)
        => FindInstrumentRack(trackId)?.SendChainMidiCommand(chain, index, cmd);

    public int MidiRackChainDeviceCount(int trackId, int midiIndex, int chain)
        => FindMidiRack(trackId, midiIndex)?.GetChainDeviceCount(chain) ?? 0;

    public int MidiRackChainDeviceAdd(int trackId, int midiIndex, int chain, int midiKind)
        => FindMidiRack(trackId, midiIndex)?.AddChainDevice(chain, midiKind) ?? -1;

    public bool MidiRackChainDeviceRemove(int trackId, int midiIndex, int chain, int index)
        => FindMidiRack(trackId, midiIndex)?.RemoveChainDevice(chain, index) ?? false;

    public bool MidiRackChainDeviceMove(int trackId, int midiIndex, int chain, int fromIndex, int toIndex)
        => FindMidiRack(trackId, midiIndex)?.MoveChainDevice(chain, fromIndex, toIndex) ?? false;

    public int MidiRackChainDeviceKind(int trackId, int midiIndex, int chain, int index)
        => FindMidiRack(trackId, midiIndex)?.GetChainDeviceKind(chain, index) ?? -1;

    public string MidiRackChainDeviceName(int trackId, int midiIndex, int chain, int index)
        => FindMidiRack(trackId, midiIndex)?.GetChainDeviceName(chain, index) ?? "";

    public int MidiRackChainDeviceParamCount(int trackId, int midiIndex, int chain, int index)
        => FindMidiRack(trackId, midiIndex)?.GetChainDeviceParameterCount(chain, index) ?? 0;

    public string MidiRackChainDeviceParamName(int trackId, int midiIndex, int chain, int index, int param)
        => FindMidiRack(trackId, midiIndex)?.GetChainDeviceParameterName(chain, index, param) ?? "";

    public float MidiRackChainDeviceParamMin(int trackId, int midiIndex, int chain, int index, int param)
        => FindMidiRack(trackId, midiIndex)?.GetChainDeviceParameterMin(chain, index, param) ?? 0;

    public float MidiRackChainDeviceParamMax(int trackId, int midiIndex, int chain, int index, int param)
        => FindMidiRack(trackId, midiIndex)?.GetChainDeviceParameterMax(chain, index, param) ?? 1f;

    public float MidiRackChainDeviceParamGet(int trackId, int midiIndex, int chain, int index, int param)
        => FindMidiRack(trackId, midiIndex)?.GetChainDeviceParameter(chain, index, param) ?? 0;

    public void MidiRackChainDeviceParamSet(int trackId, int midiIndex, int chain, int index, int param, float value)
        => FindMidiRack(trackId, midiIndex)?.SetChainDeviceParameter(chain, index, param, value);

    public void MidiRackChainDeviceSetBypassed(int trackId, int midiIndex, int chain, int index, bool bypassed)
        => FindMidiRack(trackId, midiIndex)?.SetChainDeviceBypassed(chain, index, bypassed);

    public bool MidiRackChainDeviceBypassed(int trackId, int midiIndex, int chain, int index)
        => FindMidiRack(trackId, midiIndex)?.IsChainDeviceBypassed(chain, index) ?? false;

    public int MidiRackChainDeviceLastIn(int trackId, int midiIndex, int chain, int index)
        => FindMidiRack(trackId, midiIndex)?.GetChainDeviceLastIn(chain, index) ?? -1;

    public int MidiRackChainDeviceLastOut(int trackId, int midiIndex, int chain, int index)
        => FindMidiRack(trackId, midiIndex)?.GetChainDeviceLastOut(chain, index) ?? -1;

    public int MidiRackChainDeviceScope(int trackId, int midiIndex, int chain, int index, float[] outv)
        => FindMidiRack(trackId, midiIndex)?.ReadChainDeviceScope(chain, index, outv) ?? 0;

    public void MidiRackChainDeviceCommand(int trackId, int midiIndex, int chain, int index, int cmd)
        => FindMidiRack(trackId, midiIndex)?.SendChainDeviceCommand(chain, index, cmd);

    public int MidiRackChainCount(int trackId, int midiIndex)
        => FindMidiRack(trackId, midiIndex)?.ChainCount ?? 0;

    public int MidiRackAddChain(int trackId, int midiIndex)
        => FindMidiRack(trackId, midiIndex)?.AddChain() ?? -1;

    public bool MidiRackRemoveChain(int trackId, int midiIndex, int chain)
        => FindMidiRack(trackId, midiIndex)?.RemoveChain(chain) ?? false;

    public int MidiRackDuplicateChain(int trackId, int midiIndex, int chain)
        => FindMidiRack(trackId, midiIndex)?.DuplicateChain(chain) ?? -1;

    public bool MidiRackCheckpoint(int trackId, int midiIndex)
        => FindMidiRack(trackId, midiIndex)?.Checkpoint() ?? false;

    public string MidiRackChainName(int trackId, int midiIndex, int chain)
        => FindMidiRack(trackId, midiIndex)?.GetChainName(chain) ?? "";

    public void MidiRackSetChainName(int trackId, int midiIndex, int chain, string name)
        => FindMidiRack(trackId, midiIndex)?.SetChainName(chain, name);

    public void MidiRackSetChainMute(int trackId, int midiIndex, int chain, bool on)
        => FindMidiRack(trackId, midiIndex)?.SetChainMute(chain, on);

    public bool MidiRackChainMute(int trackId, int midiIndex, int chain)
        => FindMidiRack(trackId, midiIndex)?.IsChainMuted(chain) ?? false;

    public void MidiRackSetChainSolo(int trackId, int midiIndex, int chain, bool on)
        => FindMidiRack(trackId, midiIndex)?.SetChainSolo(chain, on);

    public bool MidiRackChainSolo(int trackId, int midiIndex, int chain)
        => FindMidiRack(trackId, midiIndex)?.IsChainSoloed(chain) ?? false;

    public void MidiRackSetChainZone(int trackId, int midiIndex, int chain, int keyLo, int keyHi, int velLo, int velHi)
        => FindMidiRack(trackId, midiIndex)?.SetChainZone(chain, keyLo, keyHi, velLo, velHi);

    public void MidiRackChainZone(int trackId, int midiIndex, int chain, out int keyLo, out int keyHi, out int velLo, out int velHi)
    {
        if (FindMidiRack(trackId, midiIndex) is { } rack)
            rack.GetChainZone(chain, out keyLo, out keyHi, out velLo, out velHi);
        else
            (keyLo, keyHi, velLo, velHi) = (0, 127, 0, 127);
    }

    public void MidiRackSetChainSelect(int trackId, int midiIndex, int chain, int lo, int hi)
        => FindMidiRack(trackId, midiIndex)?.SetChainSelect(chain, lo, hi);

    public void MidiRackChainSelectRange(int trackId, int midiIndex, int chain, out int lo, out int hi)
    {
        if (FindMidiRack(trackId, midiIndex) is { } rack)
            rack.GetChainSelectRange(chain, out lo, out hi);
        else
            (lo, hi) = (0, 127);
    }

    public void MidiRackSetChainTranspose(int trackId, int midiIndex, int chain, int semitones)
        => FindMidiRack(trackId, midiIndex)?.SetChainTranspose(chain, semitones);

    public int MidiRackChainTranspose(int trackId, int midiIndex, int chain)
        => FindMidiRack(trackId, midiIndex)?.GetChainTranspose(chain) ?? 0;

    public void MidiRackSetChainVelScale(int trackId, int midiIndex, int chain, float scale)
        => FindMidiRack(trackId, midiIndex)?.SetChainVelocityScale(chain, scale);

    public float MidiRackChainVelScale(int trackId, int midiIndex, int chain)
        => FindMidiRack(trackId, midiIndex)?.GetChainVelocityScale(chain) ?? 1f;

    public float MidiRackChainActivity(int trackId, int midiIndex, int chain)
        => FindMidiRack(trackId, midiIndex)?.GetChainActivity(chain) ?? 0;

    public void MidiRackSetMode(int trackId, int midiIndex, int mode)
    {
        if (FindMidiRack(trackId, midiIndex) is { } rack)
            rack.Mode = mode;
    }

    public int MidiRackMode(int trackId, int midiIndex)
        => FindMidiRack(trackId, midiIndex)?.Mode ?? 0;

    public void MidiRackSetSelector(int trackId, int midiIndex, float v)
    {
        if (FindMidiRack(trackId, midiIndex) is { } rack)
            rack.Selector = v;
    }

    public float MidiRackSelector(int trackId, int midiIndex)
        => FindMidiRack(trackId, midiIndex)?.Selector ?? 0;

    public void MidiRackSetMerge(int trackId, int midiIndex, bool on)
    {
        if (FindMidiRack(trackId, midiIndex) is { } rack)
            rack.Merge = on;
    }

    public bool MidiRackMerge(int trackId, int midiIndex)
        => FindMidiRack(trackId, midiIndex)?.Merge ?? false;

    public void MidiRackSetThru(int trackId, int midiIndex, bool on)
    {
        if (FindMidiRack(trackId, midiIndex) is { } rack)
            rack.Thru = on;
    }

    public bool MidiRackThru(int trackId, int midiIndex)
        => FindMidiRack(trackId, midiIndex)?.Thru ?? false;

    public float MidiRackMacroGet(int trackId, int midiIndex, int macro)
        => FindMidiRack(trackId, midiIndex)?.GetMacro(macro) ?? 0;

    public void MidiRackMacroSet(int trackId, int midiIndex, int macro, float v)
        => FindMidiRack(trackId, midiIndex)?.SetMacro(macro, v);

    public string MidiRackMacroName(int trackId, int midiIndex, int macro)
        => FindMidiRack(trackId, midiIndex)?.GetMacroName(macro) ?? "";

    public void MidiRackSetMacroName(int trackId, int midiIndex, int macro, string name)
        => FindMidiRack(trackId, midiIndex)?.SetMacroName(macro, name);

    public int MidiRackAddMacroMapping(int trackId, int midiIndex, int macro, int chain, int device, int param, float lo, float hi)
        => FindMidiRack(trackId, midiIndex)?.AddMacroMapping(macro, chain, device, param, lo, hi) ?? -1;

    public int MidiRackMappingCount(int trackId, int midiIndex)
        => FindMidiRack(trackId, midiIndex)?.MappingCount ?? 0;

    public int MidiRackMappingInfo(int trackId, int midiIndex, int index, out int macro, out int chain, out int device, out int param, out float lo, out float hi, out int curve)
    {
        if (FindMidiRack(trackId, midiIndex) is { } rack)
            return rack.GetMappingInfo(index, out macro, out chain, out device, out param, out lo, out hi, out curve);
        (macro, chain, device, param, lo, hi, curve) = default((int, int, int, int, float, float, int));
        return 0;
    }

    public bool MidiRackRemoveMapping(int trackId, int midiIndex, int index)
        => FindMidiRack(trackId, midiIndex)?.RemoveMapping(index) ?? false;

    public bool MidiRackSetMappingRange(int trackId, int midiIndex, int index, float lo, float hi)
        => FindMidiRack(trackId, midiIndex)?.SetMappingRange(index, lo, hi) ?? false;

    public bool MidiRackSetMappingCurve(int trackId, int midiIndex, int index, int curve)
        => FindMidiRack(trackId, midiIndex)?.SetMappingCurve(index, curve) ?? false;
}
