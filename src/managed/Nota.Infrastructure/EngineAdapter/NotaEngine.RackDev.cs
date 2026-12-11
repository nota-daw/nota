// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Engine;
using Nota.Application;

namespace Nota.Infrastructure;

public sealed partial class NotaEngine
{
    private EffectRack? FindEffectRack(int trackId, int deviceIndex)
    {
        ThrowIfDisposed();
        return TryTrack(trackId)?.Devices.EffectRackAt(deviceIndex);
    }

    // --- Audio Effect Rack (a RackDevice in a track's device chain) ---------
    // Same rack surface as the Instrument Rack, addressed by (trackId, deviceIndex).

    public bool RackDeviceSelfTest()
    {
        ThrowIfDisposed();
        return EffectRack.RunRackDeviceSelfTest(_engine);
    }

    public bool DrumRackSelfTest()
    {
        ThrowIfDisposed();
        return EffectRack.RunDrumRackSelfTest(_engine);
    }

    public int RackDevAddPluginChainDevice(int trackId, int deviceIndex, int chain, int catalogIndex)
        => FindEffectRack(trackId, deviceIndex)?.AddPluginChainDevice(chain, catalogIndex) ?? -1;

    public int RackDevChainTriggerNote(int trackId, int deviceIndex, int chain)
        => FindEffectRack(trackId, deviceIndex)?.GetChainTriggerNote(chain) ?? -1;

    public void RackDevSetChainTriggerNote(int trackId, int deviceIndex, int chain, int note)
        => FindEffectRack(trackId, deviceIndex)?.SetChainTriggerNote(chain, note);

    public int RackDevChainCount(int trackId, int deviceIndex)
        => FindEffectRack(trackId, deviceIndex)?.ChainCount ?? 0;

    public int RackDevAddChain(int trackId, int deviceIndex, int instKind)
        => FindEffectRack(trackId, deviceIndex)?.AddChain(instKind) ?? -1;

    public bool RackDevRemoveChain(int trackId, int deviceIndex, int chain)
        => FindEffectRack(trackId, deviceIndex)?.RemoveChain(chain) ?? false;

    public bool RackDevSetChainInstrument(int trackId, int deviceIndex, int chain, int instKind)
        => FindEffectRack(trackId, deviceIndex)?.SetChainInstrument(chain, instKind) ?? false;

    public int RackDevChainInstrumentKind(int trackId, int deviceIndex, int chain)
        => FindEffectRack(trackId, deviceIndex)?.GetChainInstrumentKind(chain) ?? -2;

    public string RackDevChainInstrumentName(int trackId, int deviceIndex, int chain)
        => FindEffectRack(trackId, deviceIndex)?.GetChainInstrumentName(chain) ?? "";

    public int RackDevChainInstrumentParamCount(int trackId, int deviceIndex, int chain)
        => FindEffectRack(trackId, deviceIndex)?.GetChainInstrumentParameterCount(chain) ?? 0;

    public string RackDevChainInstrumentParamName(int trackId, int deviceIndex, int chain, int param)
        => FindEffectRack(trackId, deviceIndex)?.GetChainInstrumentParameterName(chain, param) ?? "";

    public float RackDevChainInstrumentParamGet(int trackId, int deviceIndex, int chain, int param)
        => FindEffectRack(trackId, deviceIndex)?.GetChainInstrumentParameter(chain, param) ?? 0;

    public void RackDevChainInstrumentParamSet(int trackId, int deviceIndex, int chain, int param, float normalized)
        => FindEffectRack(trackId, deviceIndex)?.SetChainInstrumentParameter(chain, param, normalized);

    public int RackDevChainDeviceCount(int trackId, int deviceIndex, int chain)
        => FindEffectRack(trackId, deviceIndex)?.GetChainDeviceCount(chain) ?? 0;

    public int RackDevAddChainDevice(int trackId, int deviceIndex, int chain, int deviceKind)
        => FindEffectRack(trackId, deviceIndex)?.AddAudioEffect(chain, deviceKind) ?? -1;

    public bool RackDevRemoveChainDevice(int trackId, int deviceIndex, int chain, int dev)
        => FindEffectRack(trackId, deviceIndex)?.RemoveChainDevice(chain, dev) ?? false;

    public bool RackDevMoveChainDevice(int trackId, int deviceIndex, int chain, int fromIndex, int toIndex)
        => FindEffectRack(trackId, deviceIndex)?.MoveChainDevice(chain, fromIndex, toIndex) ?? false;

    public string RackDevChainDeviceName(int trackId, int deviceIndex, int chain, int dev)
        => FindEffectRack(trackId, deviceIndex)?.GetChainDeviceName(chain, dev) ?? "";

    public int RackDevChainDeviceBuiltinKind(int trackId, int deviceIndex, int chain, int dev)
        => FindEffectRack(trackId, deviceIndex)?.GetChainDeviceBuiltinKind(chain, dev) ?? -1;

    public void RackDevOpenChainDeviceEditor(int trackId, int deviceIndex, int chain, int dev)
        => FindEffectRack(trackId, deviceIndex)?.OpenChainDeviceEditor(chain, dev);

    public int RackDevChainDeviceParamCount(int trackId, int deviceIndex, int chain, int dev)
        => FindEffectRack(trackId, deviceIndex)?.GetChainDeviceParameterCount(chain, dev) ?? 0;

    public string RackDevChainDeviceParamName(int trackId, int deviceIndex, int chain, int dev, int param)
        => FindEffectRack(trackId, deviceIndex)?.GetChainDeviceParameterName(chain, dev, param) ?? "";

    public float RackDevChainDeviceParamMin(int trackId, int deviceIndex, int chain, int dev, int param)
        => FindEffectRack(trackId, deviceIndex)?.GetChainDeviceParameterMin(chain, dev, param) ?? 0;

    public float RackDevChainDeviceParamMax(int trackId, int deviceIndex, int chain, int dev, int param)
        => FindEffectRack(trackId, deviceIndex)?.GetChainDeviceParameterMax(chain, dev, param) ?? 1f;

    public float RackDevChainDeviceParamGet(int trackId, int deviceIndex, int chain, int dev, int param)
        => FindEffectRack(trackId, deviceIndex)?.GetChainDeviceParameter(chain, dev, param) ?? 0;

    public void RackDevChainDeviceParamSet(int trackId, int deviceIndex, int chain, int dev, int param, float value)
        => FindEffectRack(trackId, deviceIndex)?.SetChainDeviceParameter(chain, dev, param, value);

    public void RackDevSetChainDeviceBypassed(int trackId, int deviceIndex, int chain, int dev, bool bypassed)
        => FindEffectRack(trackId, deviceIndex)?.SetChainDeviceBypassed(chain, dev, bypassed);

    public bool RackDevChainDeviceBypassed(int trackId, int deviceIndex, int chain, int dev)
        => FindEffectRack(trackId, deviceIndex)?.IsChainDeviceBypassed(chain, dev) ?? false;

    public float RackDevChainDeviceGainReduction(int trackId, int deviceIndex, int chain, int dev)
        => FindEffectRack(trackId, deviceIndex)?.GetChainDeviceGainReduction(chain, dev) ?? 0;
    public int RackDevChainDeviceScope(int trackId, int deviceIndex, int chain, int dev, float[] outSamples, int maxSamples)
        => FindEffectRack(trackId, deviceIndex)?.ReadChainDeviceScope(chain, dev, outSamples, maxSamples) ?? 0;
    public int RackDevChainDeviceLayerWave(int trackId, int deviceIndex, int chain, int dev, int layer, float[] outSamples, int maxSamples)
        => FindEffectRack(trackId, deviceIndex)?.ReadChainDeviceLayerWave(chain, dev, layer, outSamples, maxSamples) ?? 0;
    public void RackDevChainDeviceAction(int trackId, int deviceIndex, int chain, int dev, int id, int iarg, float farg)
        => FindEffectRack(trackId, deviceIndex)?.SendChainDeviceAction(chain, dev, id, iarg, farg);
    public string RackDevChainDeviceText(int trackId, int deviceIndex, int chain, int dev, int id)
        => FindEffectRack(trackId, deviceIndex)?.GetChainDeviceText(chain, dev, id) ?? "";

    public void RackDevSetChainGain(int trackId, int deviceIndex, int chain, float v)
        => FindEffectRack(trackId, deviceIndex)?.SetChainGain(chain, v);

    public void RackDevSetChainPan(int trackId, int deviceIndex, int chain, float v)
        => FindEffectRack(trackId, deviceIndex)?.SetChainPan(chain, v);

    public void RackDevSetChainMute(int trackId, int deviceIndex, int chain, bool mute)
        => FindEffectRack(trackId, deviceIndex)?.SetChainMute(chain, mute);

    public void RackDevSetChainSolo(int trackId, int deviceIndex, int chain, bool solo)
        => FindEffectRack(trackId, deviceIndex)?.SetChainSolo(chain, solo);

    public float RackDevChainGain(int trackId, int deviceIndex, int chain)
        => FindEffectRack(trackId, deviceIndex)?.GetChainGain(chain) ?? 1f;

    public float RackDevChainPan(int trackId, int deviceIndex, int chain)
        => FindEffectRack(trackId, deviceIndex)?.GetChainPan(chain) ?? 0;

    public bool RackDevChainMute(int trackId, int deviceIndex, int chain)
        => FindEffectRack(trackId, deviceIndex)?.IsChainMuted(chain) ?? false;

    public bool RackDevChainSolo(int trackId, int deviceIndex, int chain)
        => FindEffectRack(trackId, deviceIndex)?.IsChainSoloed(chain) ?? false;

    public float RackDevMacroGet(int trackId, int deviceIndex, int macro)
        => FindEffectRack(trackId, deviceIndex)?.GetMacro(macro) ?? 0;

    public void RackDevMacroSet(int trackId, int deviceIndex, int macro, float v)
        => FindEffectRack(trackId, deviceIndex)?.SetMacro(macro, v);

    public int RackDevAddMacroMapping(int trackId, int deviceIndex, int macro, int chain, int targetDevice, int paramIndex, float rangeMin, float rangeMax)
        => FindEffectRack(trackId, deviceIndex)?.AddMacroMapping(macro, chain, targetDevice, paramIndex, rangeMin, rangeMax) ?? -1;

    public int RackDevMappingCount(int trackId, int deviceIndex)
        => FindEffectRack(trackId, deviceIndex)?.MappingCount ?? 0;

    public bool RackDevTryGetMapping(int trackId, int deviceIndex, int index, out RackMacroMapping mapping)
    {
        if (FindEffectRack(trackId, deviceIndex) is { } rack && rack.TryGetMapping(index, out var value))
        {
            mapping = new RackMacroMapping(value.Macro, value.Chain, value.Device, value.Parameter, value.RangeMin, value.RangeMax);
            return true;
        }
        mapping = default;
        return false;
    }

    public bool RackDevRemoveMapping(int trackId, int deviceIndex, int index)
        => FindEffectRack(trackId, deviceIndex)?.RemoveMapping(index) ?? false;

    // ---- Audio Effect Rack: rack-out, routing, meter, zone, macro-name, mapping edit ----
    public float RackDevChainMeter(int trackId, int deviceIndex, int chain)
        => FindEffectRack(trackId, deviceIndex)?.GetChainMeter(chain) ?? 0;
    public void RackDevChainZone(int trackId, int deviceIndex, int chain, out int velLo, out int velHi)
    {
        if (FindEffectRack(trackId, deviceIndex) is { } rack)
            rack.GetChainZone(chain, out velLo, out velHi);
        else
            (velLo, velHi) = (0, 127);
    }
    public void RackDevSetChainZone(int trackId, int deviceIndex, int chain, int velLo, int velHi)
        => FindEffectRack(trackId, deviceIndex)?.SetChainZone(chain, velLo, velHi);
    public string RackDevMacroName(int trackId, int deviceIndex, int macro)
        => FindEffectRack(trackId, deviceIndex)?.GetMacroName(macro) ?? "";
    public void RackDevSetMacroName(int trackId, int deviceIndex, int macro, string name)
        => FindEffectRack(trackId, deviceIndex)?.SetMacroName(macro, name);
    public bool RackDevSetMappingRange(int trackId, int deviceIndex, int index, float rangeMin, float rangeMax)
        => FindEffectRack(trackId, deviceIndex)?.SetMappingRange(index, rangeMin, rangeMax) ?? false;
    public int RackDevMappingCurve(int trackId, int deviceIndex, int index)
        => FindEffectRack(trackId, deviceIndex)?.GetMappingCurve(index) ?? 0;
    public bool RackDevSetMappingCurve(int trackId, int deviceIndex, int index, int curve)
        => FindEffectRack(trackId, deviceIndex)?.SetMappingCurve(index, curve) ?? false;
    public float RackDevVolume(int trackId, int deviceIndex)
        => FindEffectRack(trackId, deviceIndex)?.Volume ?? 1f;
    public void RackDevSetVolume(int trackId, int deviceIndex, float v)
    {
        if (FindEffectRack(trackId, deviceIndex) is { } rack)
            rack.Volume = v;
    }
    public int RackDevMode(int trackId, int deviceIndex)
        => FindEffectRack(trackId, deviceIndex)?.Mode ?? 0;
    public void RackDevSetMode(int trackId, int deviceIndex, int mode)
    {
        if (FindEffectRack(trackId, deviceIndex) is { } rack)
            rack.Mode = mode;
    }

    /// <summary>Copies an Audio Effect Rack chain after itself (devices, controls, its mappings); the new index or &lt;0.</summary>
    public int RackDevDuplicateChain(int trackId, int deviceIndex, int chain)
        => FindEffectRack(trackId, deviceIndex)?.DuplicateChain(chain) ?? -1;

    public bool RackDevChainGrainSetSample(int trackId, int deviceIndex, int chain, string path, int rootNote = 60)
    {
        if (FindEffectRack(trackId, deviceIndex) is not { } rack || !rack.SetChainGrainSample(chain, path, rootNote))
            return false;
        if (rack.TryGetChainGrainInfo(chain, out var info))
            RememberSampleName(info.SampleId, path, keepBundleCopy: true);
        return true;
    }
    public bool RackDevChainGrainInfo(int trackId, int deviceIndex, int chain, out NotaSamplerInfo info)
    {
        if (FindEffectRack(trackId, deviceIndex) is { } rack && rack.TryGetChainGrainInfo(chain, out var sampler))
        {
            info = ToAppSamplerInfo(sampler);
            return true;
        }
        info = default;
        return false;
    }

    public long RackDevChainId(int trackId, int deviceIndex, int chain)
        => FindEffectRack(trackId, deviceIndex)?.GetChainId(chain) ?? 0;

    public bool RackDevCheckpoint(int trackId, int deviceIndex)
        => FindEffectRack(trackId, deviceIndex)?.Checkpoint() ?? false;

    public bool RackDevChainDeviceCopy(int trackId, int deviceIndex, int chain, int index)
        => FindEffectRack(trackId, deviceIndex)?.CopyChainDevice(chain, index) ?? false;

    public bool RackDevChainMidiCopy(int trackId, int deviceIndex, int chain, int index)
        => FindEffectRack(trackId, deviceIndex)?.CopyChainMidi(chain, index) ?? false;

    public int RackDevChainDevicePaste(int trackId, int deviceIndex, int chain, int atIndex)
        => FindEffectRack(trackId, deviceIndex)?.PasteChainDevice(chain, atIndex) ?? -1;

    public int RackDevChainMidiPaste(int trackId, int deviceIndex, int chain, int atIndex)
        => FindEffectRack(trackId, deviceIndex)?.PasteChainMidi(chain, atIndex) ?? -1;
    public int RackDevChainPasteDevices(int trackId, int deviceIndex, int chain, int midiAt, int fxAt, out int skipped, out int firstMidi, out int firstFx)
    {
        if (FindEffectRack(trackId, deviceIndex) is { } rack)
            return rack.PasteChainDevices(chain, midiAt, fxAt, out skipped, out firstMidi, out firstFx);
        (skipped, firstMidi, firstFx) = (0, -1, -1);
        return -1;
    }

    public int RackDevChainDeviceDuplicate(int trackId, int deviceIndex, int chain, int index)
        => FindEffectRack(trackId, deviceIndex)?.DuplicateChainDevice(chain, index) ?? -1;

    public int RackDevChainMidiDuplicate(int trackId, int deviceIndex, int chain, int index)
        => FindEffectRack(trackId, deviceIndex)?.DuplicateChainMidi(chain, index) ?? -1;

    public int RackDevChainDeviceMoveTo(int trackId, int deviceIndex, int chain, int index, int toChain)
        => FindEffectRack(trackId, deviceIndex)?.MoveChainDeviceToChain(chain, index, toChain) ?? -1;

    public int RackDevChainMidiMoveTo(int trackId, int deviceIndex, int chain, int index, int toChain)
        => FindEffectRack(trackId, deviceIndex)?.MoveChainMidiToChain(chain, index, toChain) ?? -1;
    public float RackDevDryWet(int trackId, int deviceIndex)
        => FindEffectRack(trackId, deviceIndex)?.DryWet ?? 1f;
    public void RackDevSetDryWet(int trackId, int deviceIndex, float v)
    {
        if (FindEffectRack(trackId, deviceIndex) is { } rack)
            rack.DryWet = v;
    }
    public bool RackDevPdc(int trackId, int deviceIndex)
        => FindEffectRack(trackId, deviceIndex)?.PdcEnabled ?? false;
    public void RackDevSetPdc(int trackId, int deviceIndex, bool on)
    {
        if (FindEffectRack(trackId, deviceIndex) is { } rack)
            rack.PdcEnabled = on;
    }
    public float RackDevChainSelect(int trackId, int deviceIndex)
        => FindEffectRack(trackId, deviceIndex)?.ChainSelect ?? 0;
    public void RackDevSetChainSelect(int trackId, int deviceIndex, float v)
    {
        if (FindEffectRack(trackId, deviceIndex) is { } rack)
            rack.ChainSelect = v;
    }
    public bool RackDevSelFollow(int trackId, int deviceIndex)
        => FindEffectRack(trackId, deviceIndex)?.SelectorFollows ?? false;
    public void RackDevSetSelFollow(int trackId, int deviceIndex, bool on)
    {
        if (FindEffectRack(trackId, deviceIndex) is { } rack)
            rack.SelectorFollows = on;
    }
    public float RackDevLiveSelector(int trackId, int deviceIndex)
        => FindEffectRack(trackId, deviceIndex)?.LiveSelector ?? 0;
}
