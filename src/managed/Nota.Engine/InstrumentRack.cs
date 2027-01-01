// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Text;
using Nota.Engine.Interop;

namespace Nota.Engine;

/// <summary>Positional operations for a track's Instrument Rack or Drum Rack.</summary>
public sealed class InstrumentRack
{
    private readonly Engine _engine;
    private readonly Track _track;

    internal InstrumentRack(Engine engine, Track track)
    {
        _engine = engine;
        _track = track;
    }

    private EngineHandle Handle
    {
        get { _track.EnsureAvailable(); return _engine.Handle; }
    }

    public bool Checkpoint() => NativeMethods.RackDevCheckpoint(Handle, _track.Id, -1) != 0;

    public int ChainCount => NativeMethods.RackChainCount(Handle, _track.Id);
    public int AddChain(int instrumentKind) => NativeMethods.RackAddChain(Handle, _track.Id, instrumentKind);

    /// <summary>Base of the explicit nested-rack address space (NOTA_RACK_NESTED_BASE).</summary>
    public const int NestedRackBase = -100000;

    /// <summary>The address of the nested rack hosted by instrument-rack <paramref name="chain"/>.</summary>
    public static int NestedRackAddress(int chain) => NestedRackBase - chain;

    /// <summary>Decode a nested rack address, or return null for a top-level device.</summary>
    public static int? NestedRackChain(int address) => address <= NestedRackBase ? NestedRackBase - address : null;

    /// <summary>The nested rack inside <paramref name="chain"/>; chain and child indices stay positional.</summary>
    public EffectRack NestedRack(int chain) => new(_engine, _track, NestedRackAddress(chain));

    /// <summary>Bind the nested Drum Rack to the current instrument's identity in this chain.</summary>
    public EffectRack? GetNestedDrumRack(int chain) => GetChainInstrumentTarget(chain)?.Instrument?.DrumRack;
    public int AddSamplerChain(string path, int rootNote, bool loop) =>
        NativeMethods.RackAddSamplerChain(Handle, _track.Id, path, rootNote, loop ? 1 : 0);

    /// <summary>Add a Drum Rack pad at its original pitch. Undo removes the sample and its trigger together.</summary>
    public int AddSamplerPad(string path, int note)
    {
        _engine.History.BeginGroup();
        try
        {
            int chain = AddSamplerChain(path, note, loop: false);
            if (chain >= 0) SetChainTriggerNote(chain, note);
            return chain;
        }
        finally { _engine.History.EndGroup(); }
    }

    public int AddPluginInstrumentChain(int catalogIndex) =>
        NativeMethods.RackAddPluginInstrumentChain(Handle, _track.Id, catalogIndex);
    public int AddPluginChainDevice(int chain, int catalogIndex) =>
        NativeMethods.RackAddPluginChainDevice(Handle, _track.Id, chain, catalogIndex);
    public bool RemoveChain(int chain) => NativeMethods.RackRemoveChain(Handle, _track.Id, chain) != 0;
    public int DuplicateChain(int chain) => NativeMethods.RackDuplicateChain(Handle, _track.Id, chain);

    public bool SetChainInstrument(int chain, int instrumentKind) =>
        NativeMethods.RackSetChainInstrument(Handle, _track.Id, chain, instrumentKind) != 0;
    public int GetChainInstrumentKind(int chain) => NativeMethods.RackChainInstrumentKind(Handle, _track.Id, chain);
    public string GetChainInstrumentName(int chain) =>
        NativeText.PtrToUtf8(NativeMethods.RackChainInstrumentName(Handle, _track.Id, chain)) ?? "";
    public string GetChainInstrumentPluginId(int chain) =>
        NativeText.PtrToUtf8(NativeMethods.RackChainInstrumentPluginId(Handle, _track.Id, chain)) ?? "";
    public byte[] GetChainInstrumentState(int chain)
    {
        EngineHandle handle = Handle;
        return DeviceChain.ReadBlob((buf, cap) => NativeMethods.RackChainInstrumentGetState(handle, _track.Id, chain, buf, cap));
    }
    public bool SetChainInstrumentStateUndoable(int chain, byte[] data) =>
        NativeMethods.RackChainInstrumentSetStateUndoable(Handle, _track.Id, chain, data, data.Length) != 0;
    public bool RecordChainInstrumentStateUndo(int chain, byte[] before) =>
        NativeMethods.RackChainInstrumentRecordStateUndo(Handle, _track.Id, chain, before, before.Length) != 0;

    public void OpenChainInstrumentEditor(int chain) => NativeMethods.RackOpenChainInstrumentEditor(Handle, _track.Id, chain);
    public void OpenChainDeviceEditor(int chain, int device) => NativeMethods.RackOpenChainDeviceEditor(Handle, _track.Id, chain, device);
    public int GetChainTriggerNote(int chain) => NativeMethods.RackChainTriggerNote(Handle, _track.Id, chain);
    public void SetChainTriggerNote(int chain, int note) => NativeMethods.RackSetChainTriggerNote(Handle, _track.Id, chain, note);
    public string GetChainName(int chain) => NativeText.PtrToUtf8(NativeMethods.RackChainName(Handle, _track.Id, chain)) ?? "";
    public void SetChainName(int chain, string name) => NativeMethods.RackSetChainName(Handle, _track.Id, chain, name ?? "");

    public int GetChainInstrumentParameterCount(int chain) => NativeMethods.RackChainInstrumentParamCount(Handle, _track.Id, chain);
    public string GetChainInstrumentParameterName(int chain, int parameter) =>
        NativeText.PtrToUtf8(NativeMethods.RackChainInstrumentParamName(Handle, _track.Id, chain, parameter)) ?? "";
    public string GetChainInstrumentParameterId(int chain, int parameter) =>
        NativeText.PtrToUtf8(NativeMethods.RackChainInstrumentParamId(Handle, _track.Id, chain, parameter)) ?? "";
    public float GetChainInstrumentParameter(int chain, int parameter) =>
        NativeMethods.RackChainInstrumentParamGet(Handle, _track.Id, chain, parameter);
    public void SetChainInstrumentParameter(int chain, int parameter, float normalized) =>
        NativeMethods.RackChainInstrumentParamSet(Handle, _track.Id, chain, parameter, normalized);
    public float GetChainInstrumentParameterDefault(int chain, int parameter) =>
        NativeMethods.RackChainInstrumentParamDefault(Handle, _track.Id, chain, parameter);
    public int ReadChainInstrumentScope(int chain, float[] output) =>
        NativeMethods.RackChainInstrumentScope(Handle, _track.Id, chain, output, output.Length);
    public int GetChainInstrumentVoiceCount(int chain) => NativeMethods.RackChainInstrumentVoiceCount(Handle, _track.Id, chain);
    public int ReadChainInstrumentHeldNotes(int chain, int[] outNotes) =>
        NativeMethods.RackChainInstrumentHeldNotes(Handle, _track.Id, chain, outNotes, outNotes.Length);
    public void SendChainInstrumentAction(int chain, int id, int intArg, float floatArg) =>
        NativeMethods.RackChainInstrumentAction(Handle, _track.Id, chain, id, intArg, floatArg);

    public bool SetChainSamplerSample(int chain, string path, int rootNote) =>
        NativeMethods.RackSetChainSamplerSample(Handle, _track.Id, chain, path, rootNote) != 0;
    public bool TryGetChainSamplerInfo(int chain, out SamplerInfo info)
    {
        bool ok = NativeMethods.RackChainSamplerInfo(Handle, _track.Id, chain, out var native) != 0;
        info = Track.ToSamplerInfo(ok, native);
        return ok;
    }
    public bool SetChainSamplerRoot(int chain, int rootNote) =>
        NativeMethods.RackSetChainSamplerRoot(Handle, _track.Id, chain, rootNote) != 0;
    public float GetChainSamplerPlayPosition(int chain) =>
        NativeMethods.RackChainSamplerPlayPosition(Handle, _track.Id, chain);

    public int GetChainDeviceCount(int chain) => NativeMethods.RackChainDeviceCount(Handle, _track.Id, chain);

    /// <summary>Capture the effect at this chain and slot for a later edit.</summary>
    public DeviceEditTarget? GetChainDeviceTarget(int chain, int slot) =>
        new EffectRack(_engine, _track, -1).GetChainDeviceTarget(chain, slot);

    public int AddChainDevice(int chain, int deviceKind) => NativeMethods.RackAddChainDevice(Handle, _track.Id, chain, deviceKind);
    public bool RemoveChainDevice(int chain, int device) => NativeMethods.RackRemoveChainDevice(Handle, _track.Id, chain, device) != 0;
    public bool MoveChainDevice(int chain, int fromIndex, int toIndex) =>
        NativeMethods.RackMoveChainDevice(Handle, _track.Id, chain, fromIndex, toIndex) != 0;
    public string GetChainDeviceName(int chain, int device) =>
        NativeText.PtrToUtf8(NativeMethods.RackChainDeviceName(Handle, _track.Id, chain, device)) ?? "";
    public int GetChainDeviceBuiltinKind(int chain, int device) =>
        NativeMethods.RackChainDeviceBuiltinKind(Handle, _track.Id, chain, device);
    public int GetChainDeviceParameterCount(int chain, int device) =>
        NativeMethods.RackChainDeviceParamCount(Handle, _track.Id, chain, device);
    public string GetChainDeviceParameterName(int chain, int device, int parameter) =>
        NativeText.PtrToUtf8(NativeMethods.RackChainDeviceParamName(Handle, _track.Id, chain, device, parameter)) ?? "";
    public float GetChainDeviceParameterMin(int chain, int device, int parameter) =>
        NativeMethods.RackChainDeviceParamMin(Handle, _track.Id, chain, device, parameter);
    public float GetChainDeviceParameterMax(int chain, int device, int parameter) =>
        NativeMethods.RackChainDeviceParamMax(Handle, _track.Id, chain, device, parameter);
    public float GetChainDeviceParameter(int chain, int device, int parameter) =>
        NativeMethods.RackChainDeviceParamGet(Handle, _track.Id, chain, device, parameter);
    public void SetChainDeviceParameter(int chain, int device, int parameter, float value) =>
        NativeMethods.RackChainDeviceParamSet(Handle, _track.Id, chain, device, parameter, value);
    public void SetChainDeviceBypassed(int chain, int device, bool bypassed) =>
        NativeMethods.RackSetChainDeviceBypassed(Handle, _track.Id, chain, device, bypassed ? 1 : 0);
    public bool IsChainDeviceBypassed(int chain, int device) =>
        NativeMethods.RackChainDeviceBypassed(Handle, _track.Id, chain, device) != 0;

    /// <summary>Capture this chain's instrument for normalized parameter edits.</summary>
    public DeviceEditTarget? GetChainInstrumentTarget(int chain) =>
        new EffectRack(_engine, _track, -1).GetChainInstrumentTarget(chain);

    /// <summary>Capture the MIDI effect at this chain and slot for a later edit.</summary>
    public DeviceEditTarget? GetChainMidiTarget(int chain, int slot)
    {
        if (chain < 0 || slot < 0 || !_track.IsAvailable) return null;
        const int midiRoutingKind = 2;
        ulong ReadIdentity() => NativeMethods.RoutingObjectId(_engine.Handle, _track.Id, -1, chain, midiRoutingKind, slot);
        ulong identity = ReadIdentity();
        if (identity == 0) return null;

        return new(_engine, _track, identity, DeviceEditFamily.MidiEffect, GetChainMidiKind(chain, slot), ReadIdentity,
            () => GetChainMidiParameterCount(chain, slot), p => GetChainMidiParameterName(chain, slot, p),
            p => GetChainMidiParameter(chain, slot, p), (p, value) =>
            {
                SetChainMidiParameter(chain, slot, p, value);
                return true;
            },
            p => (GetChainMidiParameterMin(chain, slot, p), GetChainMidiParameterMax(chain, slot, p)),
            () => IsChainMidiBypassed(chain, slot), bypassed => SetChainMidiBypassed(chain, slot, bypassed));
    }

    public int GetChainMidiCount(int chain) => NativeMethods.RackChainMidiCount(Handle, _track.Id, chain);
    public int AddChainMidi(int chain, int midiKind) => NativeMethods.RackChainMidiAdd(Handle, _track.Id, chain, midiKind);
    public bool RemoveChainMidi(int chain, int index) => NativeMethods.RackChainMidiRemove(Handle, _track.Id, chain, index) != 0;
    public bool MoveChainMidi(int chain, int fromIndex, int toIndex) =>
        NativeMethods.RackChainMidiMove(Handle, _track.Id, chain, fromIndex, toIndex) != 0;
    public int GetChainMidiKind(int chain, int index) => NativeMethods.RackChainMidiKind(Handle, _track.Id, chain, index);
    public string GetChainMidiName(int chain, int index) =>
        NativeText.PtrToUtf8(NativeMethods.RackChainMidiName(Handle, _track.Id, chain, index)) ?? "";
    public int GetChainMidiParameterCount(int chain, int index) =>
        NativeMethods.RackChainMidiParamCount(Handle, _track.Id, chain, index);
    public string GetChainMidiParameterName(int chain, int index, int parameter) =>
        NativeText.PtrToUtf8(NativeMethods.RackChainMidiParamName(Handle, _track.Id, chain, index, parameter)) ?? "";
    public float GetChainMidiParameterMin(int chain, int index, int parameter) =>
        NativeMethods.RackChainMidiParamMin(Handle, _track.Id, chain, index, parameter);
    public float GetChainMidiParameterMax(int chain, int index, int parameter) =>
        NativeMethods.RackChainMidiParamMax(Handle, _track.Id, chain, index, parameter);
    public float GetChainMidiParameter(int chain, int index, int parameter) =>
        NativeMethods.RackChainMidiParamGet(Handle, _track.Id, chain, index, parameter);
    public void SetChainMidiParameter(int chain, int index, int parameter, float value) =>
        NativeMethods.RackChainMidiParamSet(Handle, _track.Id, chain, index, parameter, value);
    public void SetChainMidiBypassed(int chain, int index, bool bypassed) =>
        NativeMethods.RackChainMidiSetBypassed(Handle, _track.Id, chain, index, bypassed ? 1 : 0);
    public bool IsChainMidiBypassed(int chain, int index) =>
        NativeMethods.RackChainMidiBypassed(Handle, _track.Id, chain, index) != 0;
    public int GetChainMidiLastIn(int chain, int index) => NativeMethods.RackChainMidiLastIn(Handle, _track.Id, chain, index);
    public int GetChainMidiLastOut(int chain, int index) => NativeMethods.RackChainMidiLastOut(Handle, _track.Id, chain, index);
    public int ReadChainMidiScope(int chain, int index, float[] output) =>
        NativeMethods.RackChainMidiScope(Handle, _track.Id, chain, index, output, output.Length);
    public void SendChainMidiCommand(int chain, int index, int command) =>
        NativeMethods.RackChainMidiCommand(Handle, _track.Id, chain, index, command);

    public float GetChainGain(int chain) => NativeMethods.RackChainGain(Handle, _track.Id, chain);
    public void SetChainGain(int chain, float value) => NativeMethods.RackSetChainGain(Handle, _track.Id, chain, value);
    public float GetChainPan(int chain) => NativeMethods.RackChainPan(Handle, _track.Id, chain);
    public void SetChainPan(int chain, float value) => NativeMethods.RackSetChainPan(Handle, _track.Id, chain, value);
    public bool IsChainMuted(int chain) => NativeMethods.RackChainMute(Handle, _track.Id, chain) != 0;
    public void SetChainMute(int chain, bool mute) => NativeMethods.RackSetChainMute(Handle, _track.Id, chain, mute ? 1 : 0);
    public bool IsChainSoloed(int chain) => NativeMethods.RackChainSolo(Handle, _track.Id, chain) != 0;
    public void SetChainSolo(int chain, bool solo) => NativeMethods.RackSetChainSolo(Handle, _track.Id, chain, solo ? 1 : 0);
    public float GetChainMeter(int chain) => NativeMethods.RackChainMeter(Handle, _track.Id, chain);
    public void GetChainZone(int chain, out int keyLo, out int keyHi, out int velLo, out int velHi) =>
        NativeMethods.RackChainZone(Handle, _track.Id, chain, out keyLo, out keyHi, out velLo, out velHi);
    public void SetChainZone(int chain, int keyLo, int keyHi, int velLo, int velHi) =>
        NativeMethods.RackSetChainZone(Handle, _track.Id, chain, keyLo, keyHi, velLo, velHi);

    public int GetChainChoke(int chain) => NativeMethods.RackChainChoke(Handle, _track.Id, chain);
    public void SetChainChoke(int chain, int group) => NativeMethods.RackSetChainChoke(Handle, _track.Id, chain, group);
    public int GetChainTune(int chain) => NativeMethods.RackChainTune(Handle, _track.Id, chain);
    public void SetChainTune(int chain, int semitones) => NativeMethods.RackSetChainTune(Handle, _track.Id, chain, semitones);
    public float GetChainDecay(int chain) => NativeMethods.RackChainDecay(Handle, _track.Id, chain);
    public void SetChainDecay(int chain, float value) => NativeMethods.RackSetChainDecay(Handle, _track.Id, chain, value);

    public float Volume
    {
        get => NativeMethods.RackVolume(Handle, _track.Id);
        set => NativeMethods.RackSetVolume(Handle, _track.Id, value);
    }

    public bool Mono
    {
        get => NativeMethods.RackMono(Handle, _track.Id) != 0;
        set => NativeMethods.RackSetMono(Handle, _track.Id, value ? 1 : 0);
    }

    public float Glide
    {
        get => NativeMethods.RackGlide(Handle, _track.Id);
        set => NativeMethods.RackSetGlide(Handle, _track.Id, value);
    }

    public float Swing
    {
        get => NativeMethods.RackSwing(Handle, _track.Id);
        set => NativeMethods.RackSetSwing(Handle, _track.Id, value);
    }

    public float Humanize
    {
        get => NativeMethods.RackHumanize(Handle, _track.Id);
        set => NativeMethods.RackSetHumanize(Handle, _track.Id, value);
    }

    public float GetMacro(int macro) => NativeMethods.RackMacroGet(Handle, _track.Id, macro);
    public void SetMacro(int macro, float value) => NativeMethods.RackMacroSet(Handle, _track.Id, macro, value);
    public string GetMacroName(int macro) => NativeText.PtrToUtf8(NativeMethods.RackMacroName(Handle, _track.Id, macro)) ?? "";
    public void SetMacroName(int macro, string name) => NativeMethods.RackSetMacroName(Handle, _track.Id, macro, name ?? "");
    public int AddMacroMapping(int macro, int chain, int deviceIndex, int parameterIndex, float rangeMin, float rangeMax) =>
        NativeMethods.RackAddMacroMapping(Handle, _track.Id, macro, chain, deviceIndex, parameterIndex, rangeMin, rangeMax);
    public int MappingCount => NativeMethods.RackMappingCount(Handle, _track.Id);

    public bool TryGetMapping(int index, out RackMapping mapping)
    {
        bool ok = NativeMethods.RackMappingInfo(Handle, _track.Id, index,
            out int macro, out int chain, out int dev, out int param, out float lo, out float hi) != 0;
        mapping = ok ? new RackMapping(macro, chain, dev, param, lo, hi) : default;
        return ok;
    }

    public bool RemoveMapping(int index) => NativeMethods.RackRemoveMapping(Handle, _track.Id, index) != 0;
    public bool SetMappingRange(int index, float rangeMin, float rangeMax) =>
        NativeMethods.RackSetMappingRange(Handle, _track.Id, index, rangeMin, rangeMax) != 0;
    public int GetMappingCurve(int index) => NativeMethods.RackMappingCurve(Handle, _track.Id, index);
    public bool SetMappingCurve(int index, int curve) => NativeMethods.RackSetMappingCurve(Handle, _track.Id, index, curve) != 0;
}
