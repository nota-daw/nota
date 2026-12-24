// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Engine.Interop;

namespace Nota.Engine;

/// <summary>Positional operations for a MIDI Effect Rack at a track MIDI effect slot.</summary>
public sealed class MidiEffectRack
{
    private readonly Engine _engine;
    private readonly Track _track;
    private readonly int _midiIndex;

    internal MidiEffectRack(Engine engine, Track track, int midiIndex)
    {
        _engine = engine;
        _track = track;
        _midiIndex = midiIndex;
    }

    private EngineHandle Handle
    {
        get { _track.EnsureAvailable(); return _engine.Handle; }
    }

    public const int AddressBase = -1000;

    /// <summary>Encode the MIDI effect index for stored rack mappings and routing.</summary>
    public static int AddressOf(int index) => AddressBase - index;

    /// <summary>Decode the index from a stored MIDI Effect Rack address.</summary>
    public static int IndexFromAddress(int address) => AddressBase - address;

    public int ChainCount => NativeMethods.MidiRackChainCount(Handle, _track.Id, _midiIndex);
    public int AddChain() => NativeMethods.MidiRackAddChain(Handle, _track.Id, _midiIndex);
    public bool RemoveChain(int chain) => NativeMethods.MidiRackRemoveChain(Handle, _track.Id, _midiIndex, chain) != 0;
    public int DuplicateChain(int chain) => NativeMethods.MidiRackDuplicateChain(Handle, _track.Id, _midiIndex, chain);
    public bool Checkpoint() => NativeMethods.MidiRackCheckpoint(Handle, _track.Id, _midiIndex) != 0;

    public string GetChainName(int chain) =>
        NativeText.PtrToUtf8(NativeMethods.MidiRackChainName(Handle, _track.Id, _midiIndex, chain)) ?? "";
    public void SetChainName(int chain, string name) =>
        NativeMethods.MidiRackSetChainName(Handle, _track.Id, _midiIndex, chain, name ?? "");
    public void SetChainMute(int chain, bool muted) =>
        NativeMethods.MidiRackSetChainMute(Handle, _track.Id, _midiIndex, chain, muted ? 1 : 0);
    public bool IsChainMuted(int chain) =>
        NativeMethods.MidiRackChainMute(Handle, _track.Id, _midiIndex, chain) != 0;
    public void SetChainSolo(int chain, bool soloed) =>
        NativeMethods.MidiRackSetChainSolo(Handle, _track.Id, _midiIndex, chain, soloed ? 1 : 0);
    public bool IsChainSoloed(int chain) =>
        NativeMethods.MidiRackChainSolo(Handle, _track.Id, _midiIndex, chain) != 0;
    public void SetChainZone(int chain, int keyLo, int keyHi, int velLo, int velHi) =>
        NativeMethods.MidiRackSetChainZone(Handle, _track.Id, _midiIndex, chain, keyLo, keyHi, velLo, velHi);
    public void GetChainZone(int chain, out int keyLo, out int keyHi, out int velLo, out int velHi) =>
        NativeMethods.MidiRackChainZone(Handle, _track.Id, _midiIndex, chain, out keyLo, out keyHi, out velLo, out velHi);
    public void SetChainSelect(int chain, int lo, int hi) =>
        NativeMethods.MidiRackSetChainSelect(Handle, _track.Id, _midiIndex, chain, lo, hi);
    public void GetChainSelectRange(int chain, out int lo, out int hi) =>
        NativeMethods.MidiRackChainSelectRange(Handle, _track.Id, _midiIndex, chain, out lo, out hi);
    public void SetChainTranspose(int chain, int semitones) =>
        NativeMethods.MidiRackSetChainTranspose(Handle, _track.Id, _midiIndex, chain, semitones);
    public int GetChainTranspose(int chain) =>
        NativeMethods.MidiRackChainTranspose(Handle, _track.Id, _midiIndex, chain);
    public void SetChainVelocityScale(int chain, float scale) =>
        NativeMethods.MidiRackSetChainVelScale(Handle, _track.Id, _midiIndex, chain, scale);
    public float GetChainVelocityScale(int chain) =>
        NativeMethods.MidiRackChainVelScale(Handle, _track.Id, _midiIndex, chain);
    public float GetChainActivity(int chain) =>
        NativeMethods.MidiRackChainActivity(Handle, _track.Id, _midiIndex, chain);

    public int Mode
    {
        get => NativeMethods.MidiRackMode(Handle, _track.Id, _midiIndex);
        set => NativeMethods.MidiRackSetMode(Handle, _track.Id, _midiIndex, value);
    }

    public float Selector
    {
        get => NativeMethods.MidiRackSelector(Handle, _track.Id, _midiIndex);
        set => NativeMethods.MidiRackSetSelector(Handle, _track.Id, _midiIndex, value);
    }

    public bool Merge
    {
        get => NativeMethods.MidiRackMerge(Handle, _track.Id, _midiIndex) != 0;
        set => NativeMethods.MidiRackSetMerge(Handle, _track.Id, _midiIndex, value ? 1 : 0);
    }

    public bool Thru
    {
        get => NativeMethods.MidiRackThru(Handle, _track.Id, _midiIndex) != 0;
        set => NativeMethods.MidiRackSetThru(Handle, _track.Id, _midiIndex, value ? 1 : 0);
    }

    public float GetMacro(int macro) => NativeMethods.MidiRackMacroGet(Handle, _track.Id, _midiIndex, macro);
    public void SetMacro(int macro, float value) => NativeMethods.MidiRackMacroSet(Handle, _track.Id, _midiIndex, macro, value);
    public string GetMacroName(int macro) =>
        NativeText.PtrToUtf8(NativeMethods.MidiRackMacroName(Handle, _track.Id, _midiIndex, macro)) ?? "";
    public void SetMacroName(int macro, string name) =>
        NativeMethods.MidiRackSetMacroName(Handle, _track.Id, _midiIndex, macro, name ?? "");
    public int AddMacroMapping(int macro, int chain, int device, int parameter, float lo, float hi) =>
        NativeMethods.MidiRackAddMacroMapping(Handle, _track.Id, _midiIndex, macro, chain, device, parameter, lo, hi);
    public int MappingCount => NativeMethods.MidiRackMappingCount(Handle, _track.Id, _midiIndex);
    public int GetMappingInfo(int index, out int macro, out int chain, out int device, out int parameter, out float lo, out float hi, out int curve) =>
        NativeMethods.MidiRackMappingInfo(Handle, _track.Id, _midiIndex, index, out macro, out chain, out device, out parameter, out lo, out hi, out curve);
    public bool RemoveMapping(int index) => NativeMethods.MidiRackRemoveMapping(Handle, _track.Id, _midiIndex, index) != 0;
    public bool SetMappingRange(int index, float lo, float hi) =>
        NativeMethods.MidiRackSetMappingRange(Handle, _track.Id, _midiIndex, index, lo, hi) != 0;
    public bool SetMappingCurve(int index, int curve) =>
        NativeMethods.MidiRackSetMappingCurve(Handle, _track.Id, _midiIndex, index, curve) != 0;

    /// <summary>Capture the MIDI effect at this chain and slot for a later edit.</summary>
    public DeviceEditTarget? GetChainDeviceTarget(int chain, int slot)
    {
        const int midiRoutingKind = 2;
        if (_midiIndex is < 0 or >= AddressBase - InstrumentRack.NestedRackBase
            || chain < 0 || slot < 0 || !_track.IsAvailable)
            return null;

        ulong ReadIdentity() => NativeMethods.RoutingObjectId(_engine.Handle, _track.Id, AddressOf(_midiIndex), chain, midiRoutingKind, slot);
        ulong identity = ReadIdentity();
        if (identity == 0) return null;

        return new(_engine, _track, identity, DeviceEditFamily.MidiEffect, GetChainDeviceKind(chain, slot), ReadIdentity,
            () => GetChainDeviceParameterCount(chain, slot), p => GetChainDeviceParameterName(chain, slot, p),
            p => GetChainDeviceParameter(chain, slot, p), (p, value) =>
            {
                SetChainDeviceParameter(chain, slot, p, value);
                return true;
            },
            p => (GetChainDeviceParameterMin(chain, slot, p), GetChainDeviceParameterMax(chain, slot, p)),
            () => IsChainDeviceBypassed(chain, slot), bypassed => SetChainDeviceBypassed(chain, slot, bypassed));
    }

    public int GetChainDeviceCount(int chain) => NativeMethods.MidiRackChainDeviceCount(Handle, _track.Id, _midiIndex, chain);
    public int AddChainDevice(int chain, int midiKind) => NativeMethods.MidiRackChainDeviceAdd(Handle, _track.Id, _midiIndex, chain, midiKind);
    public bool RemoveChainDevice(int chain, int index) => NativeMethods.MidiRackChainDeviceRemove(Handle, _track.Id, _midiIndex, chain, index) != 0;
    public bool MoveChainDevice(int chain, int fromIndex, int toIndex) =>
        NativeMethods.MidiRackChainDeviceMove(Handle, _track.Id, _midiIndex, chain, fromIndex, toIndex) != 0;
    public int GetChainDeviceKind(int chain, int index) => NativeMethods.MidiRackChainDeviceKind(Handle, _track.Id, _midiIndex, chain, index);
    public string GetChainDeviceName(int chain, int index) =>
        NativeText.PtrToUtf8(NativeMethods.MidiRackChainDeviceName(Handle, _track.Id, _midiIndex, chain, index)) ?? "";
    public int GetChainDeviceParameterCount(int chain, int index) =>
        NativeMethods.MidiRackChainDeviceParamCount(Handle, _track.Id, _midiIndex, chain, index);
    public string GetChainDeviceParameterName(int chain, int index, int parameter) =>
        NativeText.PtrToUtf8(NativeMethods.MidiRackChainDeviceParamName(Handle, _track.Id, _midiIndex, chain, index, parameter)) ?? "";
    public float GetChainDeviceParameterMin(int chain, int index, int parameter) =>
        NativeMethods.MidiRackChainDeviceParamMin(Handle, _track.Id, _midiIndex, chain, index, parameter);
    public float GetChainDeviceParameterMax(int chain, int index, int parameter) =>
        NativeMethods.MidiRackChainDeviceParamMax(Handle, _track.Id, _midiIndex, chain, index, parameter);
    public float GetChainDeviceParameter(int chain, int index, int parameter) =>
        NativeMethods.MidiRackChainDeviceParamGet(Handle, _track.Id, _midiIndex, chain, index, parameter);
    public void SetChainDeviceParameter(int chain, int index, int parameter, float value) =>
        NativeMethods.MidiRackChainDeviceParamSet(Handle, _track.Id, _midiIndex, chain, index, parameter, value);
    public void SetChainDeviceBypassed(int chain, int index, bool bypassed) =>
        NativeMethods.MidiRackChainDeviceSetBypassed(Handle, _track.Id, _midiIndex, chain, index, bypassed ? 1 : 0);
    public bool IsChainDeviceBypassed(int chain, int index) =>
        NativeMethods.MidiRackChainDeviceBypassed(Handle, _track.Id, _midiIndex, chain, index) != 0;
    public int GetChainDeviceLastIn(int chain, int index) => NativeMethods.MidiRackChainDeviceLastIn(Handle, _track.Id, _midiIndex, chain, index);
    public int GetChainDeviceLastOut(int chain, int index) => NativeMethods.MidiRackChainDeviceLastOut(Handle, _track.Id, _midiIndex, chain, index);
    public int ReadChainDeviceScope(int chain, int index, float[] output) =>
        NativeMethods.MidiRackChainDeviceScope(Handle, _track.Id, _midiIndex, chain, index, output, output.Length);
    public void SendChainDeviceCommand(int chain, int index, int command) =>
        NativeMethods.MidiRackChainDeviceCommand(Handle, _track.Id, _midiIndex, chain, index, command);
}
