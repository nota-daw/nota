// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Text;
using Nota.Engine.Interop;

namespace Nota.Engine;

/// <summary>Parallel chains in an audio effect rack or nested rack address. Chain and child indices are positional.</summary>
public sealed class EffectRack
{
    private const int InstrumentRoutingKind = 0;
    private const int AudioEffectRoutingKind = 1;
    private readonly Engine _engine;
    private readonly Track _track;
    private readonly AudioEffect? _effect;
    private readonly DeviceEditTarget? _container;
    private readonly int _deviceAddress;

    internal EffectRack(Engine engine, Track track, AudioEffect effect)
    {
        _engine = engine;
        _track = track;
        _effect = effect;
    }

    internal EffectRack(Engine engine, Track track, int deviceAddress, DeviceEditTarget? container = null)
    {
        _engine = engine;
        _track = track;
        _deviceAddress = deviceAddress;
        _container = container;
    }

    private EngineHandle Handle
    {
        get { _track.EnsureAvailable(); return _engine.Handle; }
    }

    internal int DeviceAddress => _container is { IsAvailable: false } ? int.MaxValue : _effect?.CurrentIndex() ?? _deviceAddress;

    public bool IsAvailable => _track.IsAvailable && _container?.IsAvailable != false && _effect?.IsAvailable != false;

    internal InstrumentEdit EditInstrument(ChainInstrument instrument) => new(_engine, _track, instrument);

    /// <summary>The parent Instrument Rack chain for a nested rack.</summary>
    public int? ParentChain => _effect is null ? InstrumentRack.NestedRackChain(_deviceAddress) : null;

    internal EffectRack? BindDrumRack(int chain, DeviceEditTarget target) => _effect is null && _deviceAddress == -1
        ? new(_engine, _track, InstrumentRack.NestedRackAddress(chain), target) : null;

    public int ChainCount => NativeMethods.RackDevChainCount(Handle, _track.Id, DeviceAddress);
    public int AddChain(int instrumentKind = -1) => NativeMethods.RackDevAddChain(Handle, _track.Id, DeviceAddress, instrumentKind);
    public bool RemoveChain(int chain) => NativeMethods.RackDevRemoveChain(Handle, _track.Id, DeviceAddress, chain) != 0;
    public int DuplicateChain(int chain) => NativeMethods.RackDevDuplicateChain(Handle, _track.Id, DeviceAddress, chain);
    public long GetChainId(int chain) => NativeMethods.RackDevChainId(Handle, _track.Id, DeviceAddress, chain);
    public bool Checkpoint() => NativeMethods.RackDevCheckpoint(Handle, _track.Id, DeviceAddress) != 0;

    public int AddSamplerChain(string path, int rootNote, bool loop) =>
        NativeMethods.RackDevAddSamplerChain(Handle, _track.Id, DeviceAddress, path, rootNote, loop ? 1 : 0);
    public bool SetChainSamplerSample(int chain, string path, int rootNote) =>
        NativeMethods.RackDevSetChainSamplerSample(Handle, _track.Id, DeviceAddress, chain, path, rootNote) != 0;
    public bool TryGetChainSamplerInfo(int chain, out SamplerInfo info)
    {
        bool ok = NativeMethods.RackDevChainSamplerInfo(Handle, _track.Id, DeviceAddress, chain, out var native) != 0;
        info = Track.ToSamplerInfo(ok, native);
        return ok;
    }
    public bool SetChainSamplerRoot(int chain, int rootNote) =>
        NativeMethods.RackDevSetChainSamplerRoot(Handle, _track.Id, DeviceAddress, chain, rootNote) != 0;
    public float GetChainSamplerPlayPosition(int chain) =>
        NativeMethods.RackDevChainSamplerPlayPosition(Handle, _track.Id, DeviceAddress, chain);

    public bool SetChainGrainSample(int chain, string path, int rootNote = 60) =>
        NativeMethods.RackDevChainGrainSetSample(Handle, _track.Id, DeviceAddress, chain, path, rootNote) == 0;
    public bool TryGetChainGrainInfo(int chain, out SamplerInfo info)
    {
        bool ok = NativeMethods.RackDevChainGrainInfo(Handle, _track.Id, DeviceAddress, chain, out var native) != 0;
        info = Track.ToSamplerInfo(ok, native);
        return ok;
    }

    public bool SetChainMosaicProgram(int chain, string text, bool undoable = true) =>
        NativeMethods.RackDevChainMosaicSetProgram(Handle, _track.Id, DeviceAddress, chain, text ?? "", undoable ? 1 : 0) != 0;

    public unsafe string GetChainMosaicProgram(int chain)
    {
        EngineHandle handle = Handle;
        int address = DeviceAddress;
        int count = NativeMethods.RackDevChainMosaicProgram(handle, _track.Id, address, chain, null, 0);
        if (count <= 0)
            return "";
        var buffer = new byte[count];
        fixed (byte* pointer = buffer)
            count = Math.Min(count, NativeMethods.RackDevChainMosaicProgram(handle, _track.Id, address, chain, pointer, buffer.Length));
        return Encoding.UTF8.GetString(buffer, 0, count);
    }

    public bool TryGetChainMosaicStatus(int chain, out MosaicStatusInfo status)
    {
        bool ok = NativeMethods.RackDevChainMosaicStatus(Handle, _track.Id, DeviceAddress, chain, out var native) != 0;
        status = Track.ToMosaicStatus(ok, native);
        return ok;
    }

    public long GetChainMosaicZoneSampleId(int chain, int zone) =>
        NativeMethods.RackDevChainMosaicZoneSampleId(Handle, _track.Id, DeviceAddress, chain, zone);

    public int AddPluginInstrumentChain(int catalogIndex) =>
        NativeMethods.RackDevAddPluginInstrumentChain(Handle, _track.Id, DeviceAddress, catalogIndex);
    public int AddPluginChainDevice(int chain, int catalogIndex) =>
        NativeMethods.RackDevAddPluginChainDevice(Handle, _track.Id, DeviceAddress, chain, catalogIndex);
    public int GetChainTriggerNote(int chain) => NativeMethods.RackDevChainTriggerNote(Handle, _track.Id, DeviceAddress, chain);
    public void SetChainTriggerNote(int chain, int note) =>
        NativeMethods.RackDevSetChainTriggerNote(Handle, _track.Id, DeviceAddress, chain, note);
    public string GetChainName(int chain) =>
        NativeText.PtrToUtf8(NativeMethods.RackDevChainName(Handle, _track.Id, DeviceAddress, chain)) ?? "";
    public void SetChainName(int chain, string name) =>
        NativeMethods.RackDevSetChainName(Handle, _track.Id, DeviceAddress, chain, name ?? "");
    public int GetChainChoke(int chain) => NativeMethods.RackDevChainChoke(Handle, _track.Id, DeviceAddress, chain);
    public void SetChainChoke(int chain, int group) => NativeMethods.RackDevSetChainChoke(Handle, _track.Id, DeviceAddress, chain, group);
    public int GetChainTune(int chain) => NativeMethods.RackDevChainTune(Handle, _track.Id, DeviceAddress, chain);
    public void SetChainTune(int chain, int semitones) => NativeMethods.RackDevSetChainTune(Handle, _track.Id, DeviceAddress, chain, semitones);
    public float GetChainDecay(int chain) => NativeMethods.RackDevChainDecay(Handle, _track.Id, DeviceAddress, chain);
    public void SetChainDecay(int chain, float value) => NativeMethods.RackDevSetChainDecay(Handle, _track.Id, DeviceAddress, chain, value);

    public bool SetChainInstrument(int chain, int instrumentKind) =>
        NativeMethods.RackDevSetChainInstrument(Handle, _track.Id, DeviceAddress, chain, instrumentKind) != 0;
    public int GetChainInstrumentKind(int chain) => NativeMethods.RackDevChainInstrumentKind(Handle, _track.Id, DeviceAddress, chain);
    public string GetChainInstrumentName(int chain) =>
        NativeText.PtrToUtf8(NativeMethods.RackDevChainInstrumentName(Handle, _track.Id, DeviceAddress, chain)) ?? "";
    public string GetChainInstrumentPluginId(int chain) =>
        NativeText.PtrToUtf8(NativeMethods.RackDevChainInstrumentPluginId(Handle, _track.Id, DeviceAddress, chain)) ?? "";
    public byte[] GetChainInstrumentState(int chain)
    {
        EngineHandle handle = Handle;
        int address = DeviceAddress;
        return DeviceChain.ReadBlob((buf, cap) => NativeMethods.RackDevChainInstrumentGetState(handle, _track.Id, address, chain, buf, cap));
    }
    public bool SetChainInstrumentStateUndoable(int chain, byte[] data) =>
        NativeMethods.RackDevChainInstrumentSetStateUndoable(Handle, _track.Id, DeviceAddress, chain, data, data.Length) != 0;
    public bool RecordChainInstrumentStateUndo(int chain, byte[] before) =>
        NativeMethods.RackDevChainInstrumentRecordStateUndo(Handle, _track.Id, DeviceAddress, chain, before, before.Length) != 0;
    public void OpenChainInstrumentEditor(int chain) =>
        NativeMethods.RackDevOpenChainInstrumentEditor(Handle, _track.Id, DeviceAddress, chain);
    public int GetChainInstrumentParameterCount(int chain) =>
        NativeMethods.RackDevChainInstrumentParamCount(Handle, _track.Id, DeviceAddress, chain);
    public string GetChainInstrumentParameterName(int chain, int parameter) =>
        NativeText.PtrToUtf8(NativeMethods.RackDevChainInstrumentParamName(Handle, _track.Id, DeviceAddress, chain, parameter)) ?? "";
    public string GetChainInstrumentParameterId(int chain, int parameter) =>
        NativeText.PtrToUtf8(NativeMethods.RackDevChainInstrumentParamId(Handle, _track.Id, DeviceAddress, chain, parameter)) ?? "";
    public float GetChainInstrumentParameter(int chain, int parameter) =>
        NativeMethods.RackDevChainInstrumentParamGet(Handle, _track.Id, DeviceAddress, chain, parameter);
    public void SetChainInstrumentParameter(int chain, int parameter, float normalized) =>
        NativeMethods.RackDevChainInstrumentParamSet(Handle, _track.Id, DeviceAddress, chain, parameter, normalized);
    public float GetChainInstrumentParameterDefault(int chain, int parameter) =>
        NativeMethods.RackDevChainInstrumentParamDefault(Handle, _track.Id, DeviceAddress, chain, parameter);
    public int ReadChainInstrumentScope(int chain, float[] output) =>
        NativeMethods.RackDevChainInstrumentScope(Handle, _track.Id, DeviceAddress, chain, output, output.Length);
    internal int ReadInstrumentModFxPreview(int chain, int part, int side, Span<float> output) =>
        NativeMethods.ReadInstrumentModFxPreview(Handle, _track.Id, DeviceAddress, chain, part, side, output);

    internal InstrumentLfoPreview ReadLfoPreview(int chain, int part, int side, int lfo, Span<float> output) =>
        NativeMethods.ReadLfoPreview(Handle, _track.Id, DeviceAddress, chain, part, side, lfo, output);
    internal int ReadChorusLfoPreview(int chain, int slot, bool cents, Span<float> output) =>
        NativeMethods.ReadChorusLfoPreview(Handle, _track.Id, DeviceAddress, chain, slot, false, cents, output);

    internal StereoLfoPreview ReadStereoLfoPreview(int chain, int slot, Span<float> left, Span<float> right) =>
        NativeMethods.ReadStereoLfoPreview(Handle, _track.Id, DeviceAddress, chain, slot, false, left, right);

    internal AutoFilterLfoPreview ReadAutoFilterLfoPreview(int chain, int slot, Span<float> raw, Span<float> left, Span<float> right) =>
        NativeMethods.ReadAutoFilterLfoPreview(Handle, _track.Id, DeviceAddress, chain, slot, false, raw, left, right);
    public int GetChainInstrumentVoiceCount(int chain) =>
        NativeMethods.RackDevChainInstrumentVoiceCount(Handle, _track.Id, DeviceAddress, chain);
    public int ReadChainInstrumentHeldNotes(int chain, int[] outNotes) =>
        NativeMethods.RackDevChainInstrumentHeldNotes(Handle, _track.Id, DeviceAddress, chain, outNotes, outNotes.Length);
    public void SendChainInstrumentAction(int chain, int id, int intArg, float floatArg) =>
        NativeMethods.RackDevChainInstrumentAction(Handle, _track.Id, DeviceAddress, chain, id, intArg, floatArg);

    public int GetChainDeviceCount(int chain) => NativeMethods.RackDevChainDeviceCount(Handle, _track.Id, DeviceAddress, chain);

    /// <summary>Capture the effect at this chain and slot for a later edit. Returns null when
    /// the address has no device. Resolve and edit on the serialized control thread.</summary>
    public DeviceEditTarget? GetChainDeviceTarget(int chain, int slot)
    {
        if (chain < 0 || slot < 0 || !_track.IsAvailable) return null;
        ulong ReadIdentity() => ReadChildIdentity(chain, AudioEffectRoutingKind, slot);
        ulong identity = ReadIdentity();
        if (identity == 0) return null;

        int kind = GetChainDeviceBuiltinKind(chain, slot);
        bool builtin = kind >= 0;
        bool SetBuiltinParameter(int parameter, float value)
        {
            SetChainDeviceParameter(chain, slot, parameter, value);
            return true;
        }

        return new(_engine, _track, identity, DeviceEditFamily.AudioEffect, kind, ReadIdentity,
            () => builtin ? GetChainDeviceParameterCount(chain, slot) : GetChainDevicePluginParameterCount(chain, slot),
            p => builtin ? GetChainDeviceParameterName(chain, slot, p) : GetChainDevicePluginParameterName(chain, slot, p),
            p => builtin ? GetChainDeviceParameter(chain, slot, p) : GetChainDevicePluginParameter(chain, slot, p),
            builtin ? SetBuiltinParameter : (p, value) => TrySetChainDevicePluginParameter(chain, slot, p, value),
            builtin ? p => (GetChainDeviceParameterMin(chain, slot, p), GetChainDeviceParameterMax(chain, slot, p)) : null,
            () => IsChainDeviceBypassed(chain, slot),
            bypassed => SetChainDeviceBypassed(chain, slot, bypassed),
            builtin ? null : () => OpenChainDeviceEditor(chain, slot),
            target => new(target, this, _track.Devices, chain, slot));
    }

    /// <summary>Capture the instrument in this chain for normalized parameter edits.</summary>
    public DeviceEditTarget? GetChainInstrumentTarget(int chain)
    {
        if (chain < 0 || !_track.IsAvailable) return null;
        ulong ReadIdentity() => ReadChildIdentity(chain, InstrumentRoutingKind, -1);
        ulong identity = ReadIdentity();
        if (identity == 0) return null;

        int kind = GetChainInstrumentKind(chain);
        return new(_engine, _track, identity, DeviceEditFamily.Instrument, kind, ReadIdentity,
            () => GetChainInstrumentParameterCount(chain), p => GetChainInstrumentParameterName(chain, p),
            p => GetChainInstrumentParameter(chain, p), (p, value) =>
            {
                SetChainInstrumentParameter(chain, p, value);
                return true;
            },
            openEditor: kind == -1 ? () => OpenChainInstrumentEditor(chain) : null,
            bindInstrument: target => new(target, this, chain));
    }

    private ulong ReadChildIdentity(int chain, int kind, int slot)
    {
        if (_container is { IsAvailable: false }) return 0;
        int address = _deviceAddress;
        if (_effect is not null && !_effect.TryGetIndex(out address))
            return 0;
        return NativeMethods.RoutingObjectId(_engine.Handle, _track.Id, address, chain, kind, slot);
    }

    public int AddAudioEffect(int chain, int kind) =>
        NativeMethods.RackDevAddChainDevice(Handle, _track.Id, DeviceAddress, chain, kind);
    public bool RemoveChainDevice(int chain, int device) =>
        NativeMethods.RackDevRemoveChainDevice(Handle, _track.Id, DeviceAddress, chain, device) != 0;
    public bool MoveChainDevice(int chain, int fromIndex, int toIndex) =>
        NativeMethods.RackDevMoveChainDevice(Handle, _track.Id, DeviceAddress, chain, fromIndex, toIndex) != 0;
    public string GetChainDeviceName(int chain, int device) =>
        NativeText.PtrToUtf8(NativeMethods.RackDevChainDeviceName(Handle, _track.Id, DeviceAddress, chain, device)) ?? "";
    public int GetChainDeviceBuiltinKind(int chain, int device) =>
        NativeMethods.RackDevChainDeviceBuiltinKind(Handle, _track.Id, DeviceAddress, chain, device);
    public void OpenChainDeviceEditor(int chain, int device) =>
        NativeMethods.RackDevOpenChainDeviceEditor(Handle, _track.Id, DeviceAddress, chain, device);
    public int GetChainDeviceParameterCount(int chain, int device) =>
        NativeMethods.RackDevChainDeviceParamCount(Handle, _track.Id, DeviceAddress, chain, device);
    public string GetChainDeviceParameterName(int chain, int device, int parameter) =>
        NativeText.PtrToUtf8(NativeMethods.RackDevChainDeviceParamName(Handle, _track.Id, DeviceAddress, chain, device, parameter)) ?? "";
    public float GetChainDeviceParameterMin(int chain, int device, int parameter) =>
        NativeMethods.RackDevChainDeviceParamMin(Handle, _track.Id, DeviceAddress, chain, device, parameter);
    public float GetChainDeviceParameterMax(int chain, int device, int parameter) =>
        NativeMethods.RackDevChainDeviceParamMax(Handle, _track.Id, DeviceAddress, chain, device, parameter);
    public float GetChainDeviceParameter(int chain, int device, int parameter) =>
        NativeMethods.RackDevChainDeviceParamGet(Handle, _track.Id, DeviceAddress, chain, device, parameter);
    public void SetChainDeviceParameter(int chain, int device, int parameter, float value) =>
        NativeMethods.RackDevChainDeviceParamSet(Handle, _track.Id, DeviceAddress, chain, device, parameter, value);

    internal int GetChainDevicePluginParameterCount(int chain, int device) =>
        NativeMethods.RackDevChainDevicePluginParamCount(Handle, _track.Id, DeviceAddress, chain, device);
    internal string GetChainDevicePluginParameterName(int chain, int device, int parameter) =>
        NativeText.PtrToUtf8(NativeMethods.RackDevChainDevicePluginParamName(Handle, _track.Id, DeviceAddress, chain, device, parameter)) ?? "";
    internal float GetChainDevicePluginParameter(int chain, int device, int parameter) =>
        NativeMethods.RackDevChainDevicePluginParamGet(Handle, _track.Id, DeviceAddress, chain, device, parameter);
    internal bool TrySetChainDevicePluginParameter(int chain, int device, int parameter, float value) =>
        NativeMethods.RackDevChainDevicePluginParamSet(Handle, _track.Id, DeviceAddress, chain, device, parameter, value) == EngineResult.Ok;

    public void SetChainDeviceBypassed(int chain, int device, bool bypassed) =>
        NativeMethods.RackDevSetChainDeviceBypassed(Handle, _track.Id, DeviceAddress, chain, device, bypassed ? 1 : 0);
    public bool IsChainDeviceBypassed(int chain, int device) =>
        NativeMethods.RackDevChainDeviceBypassed(Handle, _track.Id, DeviceAddress, chain, device) != 0;
    public float GetChainDeviceGainReduction(int chain, int device) =>
        NativeMethods.RackDevChainDeviceGainReduction(Handle, _track.Id, DeviceAddress, chain, device);
    public int ReadChainDeviceScope(int chain, int device, float[] outSamples, int maxSamples) =>
        NativeMethods.RackDevChainDeviceScope(Handle, _track.Id, DeviceAddress, chain, device, outSamples, maxSamples);
    public int ReadChainDeviceLayerWave(int chain, int device, int layer, float[] outSamples, int maxSamples) =>
        NativeMethods.RackDevChainDeviceLayerWave(Handle, _track.Id, DeviceAddress, chain, device, layer, outSamples, maxSamples);
    internal byte[] CaptureChainDeviceState(int chain, int device)
    {
        EngineHandle handle = Handle;
        int address = DeviceAddress;
        return DeviceChain.ReadBlob((output, capacity) =>
            NativeMethods.RackDevChainDeviceGetState(handle, _track.Id, address, chain, device, output, capacity),
            requireExactSize: true);
    }

    public void SendChainDeviceAction(int chain, int device, int id, int intArg, float floatArg) =>
        NativeMethods.RackDevChainDeviceAction(Handle, _track.Id, DeviceAddress, chain, device, id, intArg, floatArg);

    internal bool SetChainDeviceState(int chain, int device, byte[] data) =>
        NativeMethods.RackDevChainDeviceSetState(Handle, _track.Id, DeviceAddress, chain, device, data, data.Length) == 0;

    public bool LoadChainDeviceFile(int chain, int device, string path) =>
        !string.IsNullOrEmpty(path) &&
        NativeMethods.RackDevChainDeviceLoadFile(Handle, _track.Id, DeviceAddress, chain, device, path) == 0;

    public string GetChainDeviceText(int chain, int device, int id)
    {
        EngineHandle handle = Handle;
        int address = DeviceAddress;
        int count = NativeMethods.RackDevChainDeviceText(handle, _track.Id, address, chain, device, id, null, 0);
        if (count <= 0)
            return "";
        var buffer = new byte[count + 1];
        NativeMethods.RackDevChainDeviceText(handle, _track.Id, address, chain, device, id, buffer, buffer.Length);
        return Encoding.UTF8.GetString(buffer, 0, count);
    }

    public bool CopyChainDevice(int chain, int index) =>
        NativeMethods.RackDevChainDeviceCopy(Handle, _track.Id, DeviceAddress, chain, index) != 0;
    public bool CopyChainMidi(int chain, int index) =>
        NativeMethods.RackDevChainMidiCopy(Handle, _track.Id, DeviceAddress, chain, index) != 0;
    public int PasteChainDevice(int chain, int atIndex) =>
        NativeMethods.RackDevChainDevicePaste(Handle, _track.Id, DeviceAddress, chain, atIndex);
    public int PasteChainMidi(int chain, int atIndex) =>
        NativeMethods.RackDevChainMidiPaste(Handle, _track.Id, DeviceAddress, chain, atIndex);
    public int PasteChainDevices(int chain, int midiAt, int fxAt, out int skipped, out int firstMidi, out int firstFx) =>
        NativeMethods.RackDevChainPasteDevices(Handle, _track.Id, DeviceAddress, chain, midiAt, fxAt, out skipped, out firstMidi, out firstFx);
    public int DuplicateChainDevice(int chain, int index) =>
        NativeMethods.RackDevChainDeviceDuplicate(Handle, _track.Id, DeviceAddress, chain, index);
    public int DuplicateChainMidi(int chain, int index) =>
        NativeMethods.RackDevChainMidiDuplicate(Handle, _track.Id, DeviceAddress, chain, index);
    public int MoveChainDeviceToChain(int chain, int index, int toChain) =>
        NativeMethods.RackDevChainDeviceMoveTo(Handle, _track.Id, DeviceAddress, chain, index, toChain);
    public int MoveChainMidiToChain(int chain, int index, int toChain) =>
        NativeMethods.RackDevChainMidiMoveTo(Handle, _track.Id, DeviceAddress, chain, index, toChain);

    public float GetChainGain(int chain) => NativeMethods.RackDevChainGain(Handle, _track.Id, DeviceAddress, chain);
    public void SetChainGain(int chain, float value) => NativeMethods.RackDevSetChainGain(Handle, _track.Id, DeviceAddress, chain, value);
    public float GetChainPan(int chain) => NativeMethods.RackDevChainPan(Handle, _track.Id, DeviceAddress, chain);
    public void SetChainPan(int chain, float value) => NativeMethods.RackDevSetChainPan(Handle, _track.Id, DeviceAddress, chain, value);
    public bool IsChainMuted(int chain) => NativeMethods.RackDevChainMute(Handle, _track.Id, DeviceAddress, chain) != 0;
    public void SetChainMute(int chain, bool mute) => NativeMethods.RackDevSetChainMute(Handle, _track.Id, DeviceAddress, chain, mute ? 1 : 0);
    public bool IsChainSoloed(int chain) => NativeMethods.RackDevChainSolo(Handle, _track.Id, DeviceAddress, chain) != 0;
    public void SetChainSolo(int chain, bool solo) => NativeMethods.RackDevSetChainSolo(Handle, _track.Id, DeviceAddress, chain, solo ? 1 : 0);
    public float GetChainMeter(int chain) => NativeMethods.RackDevChainMeter(Handle, _track.Id, DeviceAddress, chain);
    public void GetChainZone(int chain, out int velLo, out int velHi) =>
        NativeMethods.RackDevChainZone(Handle, _track.Id, DeviceAddress, chain, out velLo, out velHi);
    public void SetChainZone(int chain, int velLo, int velHi) =>
        NativeMethods.RackDevSetChainZone(Handle, _track.Id, DeviceAddress, chain, velLo, velHi);

    public float GetMacro(int macro) => NativeMethods.RackDevMacroGet(Handle, _track.Id, DeviceAddress, macro);
    public void SetMacro(int macro, float value) => NativeMethods.RackDevMacroSet(Handle, _track.Id, DeviceAddress, macro, value);
    public string GetMacroName(int macro) =>
        NativeText.PtrToUtf8(NativeMethods.RackDevMacroName(Handle, _track.Id, DeviceAddress, macro)) ?? "";
    public void SetMacroName(int macro, string name) =>
        NativeMethods.RackDevSetMacroName(Handle, _track.Id, DeviceAddress, macro, name);
    public int AddMacroMapping(int macro, int chain, int targetDevice, int parameterIndex, float rangeMin, float rangeMax) =>
        NativeMethods.RackDevAddMacroMapping(Handle, _track.Id, DeviceAddress, macro, chain, targetDevice, parameterIndex, rangeMin, rangeMax);
    public int MappingCount => NativeMethods.RackDevMappingCount(Handle, _track.Id, DeviceAddress);

    public bool TryGetMapping(int index, out RackMapping mapping)
    {
        bool ok = NativeMethods.RackDevMappingInfo(Handle, _track.Id, DeviceAddress, index,
            out int macro, out int chain, out int dev, out int param, out float lo, out float hi) != 0;
        mapping = ok ? new RackMapping(macro, chain, dev, param, lo, hi) : default;
        return ok;
    }

    public bool RemoveMapping(int index) => NativeMethods.RackDevRemoveMapping(Handle, _track.Id, DeviceAddress, index) != 0;
    public bool SetMappingRange(int index, float rangeMin, float rangeMax) =>
        NativeMethods.RackDevSetMappingRange(Handle, _track.Id, DeviceAddress, index, rangeMin, rangeMax) != 0;
    public int GetMappingCurve(int index) => NativeMethods.RackDevMappingCurve(Handle, _track.Id, DeviceAddress, index);
    public bool SetMappingCurve(int index, int curve) =>
        NativeMethods.RackDevSetMappingCurve(Handle, _track.Id, DeviceAddress, index, curve) != 0;

    public float Volume
    {
        get => NativeMethods.RackDevVolume(Handle, _track.Id, DeviceAddress);
        set => NativeMethods.RackDevSetVolume(Handle, _track.Id, DeviceAddress, value);
    }

    public int Mode
    {
        get => NativeMethods.RackDevMode(Handle, _track.Id, DeviceAddress);
        set => NativeMethods.RackDevSetMode(Handle, _track.Id, DeviceAddress, value);
    }

    public float Swing
    {
        get => NativeMethods.RackDevSwing(Handle, _track.Id, DeviceAddress);
        set => NativeMethods.RackDevSetSwing(Handle, _track.Id, DeviceAddress, value);
    }

    public float Humanize
    {
        get => NativeMethods.RackDevHumanize(Handle, _track.Id, DeviceAddress);
        set => NativeMethods.RackDevSetHumanize(Handle, _track.Id, DeviceAddress, value);
    }

    public float DryWet
    {
        get => NativeMethods.RackDevDryWet(Handle, _track.Id, DeviceAddress);
        set => NativeMethods.RackDevSetDryWet(Handle, _track.Id, DeviceAddress, value);
    }

    public bool PdcEnabled
    {
        get => NativeMethods.RackDevPdc(Handle, _track.Id, DeviceAddress) != 0;
        set => NativeMethods.RackDevSetPdc(Handle, _track.Id, DeviceAddress, value ? 1 : 0);
    }

    public float ChainSelect
    {
        get => NativeMethods.RackDevChainSelect(Handle, _track.Id, DeviceAddress);
        set => NativeMethods.RackDevSetChainSelect(Handle, _track.Id, DeviceAddress, value);
    }

    public bool SelectorFollows
    {
        get => NativeMethods.RackDevSelFollow(Handle, _track.Id, DeviceAddress) != 0;
        set => NativeMethods.RackDevSetSelFollow(Handle, _track.Id, DeviceAddress, value ? 1 : 0);
    }

    public float LiveSelector => NativeMethods.RackDevLiveSelector(Handle, _track.Id, DeviceAddress);

    public static bool RunRackDeviceSelfTest(Engine engine) => NativeMethods.RackDeviceSelfTest(engine.Handle) != 0;
    public static bool RunDrumRackSelfTest(Engine engine) => NativeMethods.DrumRackSelfTest(engine.Handle) != 0;
}
