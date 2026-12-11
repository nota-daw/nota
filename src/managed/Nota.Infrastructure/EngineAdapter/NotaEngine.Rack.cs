// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Engine;
using Nota.Application;

namespace Nota.Infrastructure;

public sealed partial class NotaEngine
{
    private InstrumentRack? FindInstrumentRack(int trackId)
    {
        ThrowIfDisposed();
        return TryTrack(trackId)?.Rack;
    }

    private static NotaSamplerInfo ToAppSamplerInfo(SamplerInfo value) => new()
    {
        SampleId = value.SampleId,
        RootNote = value.RootNote,
        Loop = value.Loop ? 1 : 0,
    };

    private static NotaMosaicStatus ToAppMosaicStatus(MosaicStatusInfo value) => new()
    {
        State = value.State,
        FilesDone = value.FilesDone,
        FilesTotal = value.FilesTotal,
        Missing = value.Missing,
        Zones = value.Zones,
        Serial = value.Serial,
        DiskDone = value.DiskDone,
        DiskTotal = value.DiskTotal,
        RamBytes = value.RamBytes,
    };

    // --- Instrument Rack ----------------------------------------------------
    // Parallel chains (instrument + insert devices), per-chain controls and 8
    // macros with parameter mappings. Addressed by (trackId, chain, dev, param).

    public int AddInstrumentRackTrack()
    {
        ThrowIfDisposed();
        try
        {
            return _engine.Tracks.AddInstrument(InstrumentKind.InstrumentRack).Id;
        }
        catch (InvalidOperationException)
        {
            throw new NotaEngineException("Failed to create an Instrument Rack track.");
        }
    }

    public int AddDrumRackTrack()
    {
        ThrowIfDisposed();
        try
        {
            return _engine.Tracks.AddInstrument(InstrumentKind.DrumRack).Id;
        }
        catch (InvalidOperationException)
        {
            throw new NotaEngineException("Failed to create a Drum Rack track.");
        }
    }

    public int RackAddSamplerChain(int trackId, string path, int rootNote, bool loop)
    {
        var rack = FindInstrumentRack(trackId);
        int chain = rack?.AddSamplerChain(path, rootNote, loop) ?? -1;
        if (chain >= 0 && rack!.TryGetChainSamplerInfo(chain, out var info))
            RememberSampleName(info.SampleId, path);
        return chain;
    }

    public bool RackSetChainSamplerSample(int trackId, int chain, string path, int rootNote)
    {
        if (FindInstrumentRack(trackId) is not { } rack || !rack.SetChainSamplerSample(chain, path, rootNote))
            return false;
        if (rack.TryGetChainSamplerInfo(chain, out var info))
            RememberSampleName(info.SampleId, path);
        return true;
    }

    public void RackOpenChainInstrumentEditor(int trackId, int chain)
        => FindInstrumentRack(trackId)?.OpenChainInstrumentEditor(chain);

    public void RackOpenChainDeviceEditor(int trackId, int chain, int dev)
        => FindInstrumentRack(trackId)?.OpenChainDeviceEditor(chain, dev);

    public string RackChainInstrumentPluginId(int trackId, int chain)
        => FindInstrumentRack(trackId)?.GetChainInstrumentPluginId(chain) ?? "";

    public byte[] RackGetChainInstrumentState(int trackId, int chain)
        => FindInstrumentRack(trackId)?.GetChainInstrumentState(chain) ?? [];

    public int RackAddPluginInstrumentChain(int trackId, int catalogIndex)
        => FindInstrumentRack(trackId)?.AddPluginInstrumentChain(catalogIndex) ?? -1;

    public int RackAddPluginChainDevice(int trackId, int chain, int catalogIndex)
        => FindInstrumentRack(trackId)?.AddPluginChainDevice(chain, catalogIndex) ?? -1;

    public int RackChainTriggerNote(int trackId, int chain)
        => FindInstrumentRack(trackId)?.GetChainTriggerNote(chain) ?? -1;

    public void RackSetChainTriggerNote(int trackId, int chain, int note)
        => FindInstrumentRack(trackId)?.SetChainTriggerNote(chain, note);

    public string RackChainName(int trackId, int chain)
        => FindInstrumentRack(trackId)?.GetChainName(chain) ?? "";

    public void RackSetChainName(int trackId, int chain, string name)
        => FindInstrumentRack(trackId)?.SetChainName(chain, name);

    public int RackChainCount(int trackId)
        => FindInstrumentRack(trackId)?.ChainCount ?? 0;

    public int RackAddChain(int trackId, int instKind)
        => FindInstrumentRack(trackId)?.AddChain(instKind) ?? -1;

    public bool RackRemoveChain(int trackId, int chain)
        => FindInstrumentRack(trackId)?.RemoveChain(chain) ?? false;

    public bool RackSetChainInstrument(int trackId, int chain, int instKind)
        => FindInstrumentRack(trackId)?.SetChainInstrument(chain, instKind) ?? false;

    public int RackChainInstrumentKind(int trackId, int chain)
        => FindInstrumentRack(trackId)?.GetChainInstrumentKind(chain) ?? -2;

    public string RackChainInstrumentName(int trackId, int chain)
        => FindInstrumentRack(trackId)?.GetChainInstrumentName(chain) ?? "";

    public int RackChainInstrumentParamCount(int trackId, int chain)
        => FindInstrumentRack(trackId)?.GetChainInstrumentParameterCount(chain) ?? 0;

    public string RackChainInstrumentParamName(int trackId, int chain, int param)
        => FindInstrumentRack(trackId)?.GetChainInstrumentParameterName(chain, param) ?? "";

    public string RackChainInstrumentParamId(int trackId, int chain, int param)
        => FindInstrumentRack(trackId)?.GetChainInstrumentParameterId(chain, param) ?? "";

    public float RackChainInstrumentParamGet(int trackId, int chain, int param)
        => FindInstrumentRack(trackId)?.GetChainInstrumentParameter(chain, param) ?? 0;

    public void RackChainInstrumentParamSet(int trackId, int chain, int param, float normalized)
        => FindInstrumentRack(trackId)?.SetChainInstrumentParameter(chain, param, normalized);

    public float RackChainInstrumentParamDefault(int trackId, int chain, int param)
        => FindInstrumentRack(trackId)?.GetChainInstrumentParameterDefault(chain, param) ?? 0;

    public int RackChainInstrumentScope(int trackId, int chain, float[] outv)
        => FindInstrumentRack(trackId)?.ReadChainInstrumentScope(chain, outv) ?? 0;
    public int RackChainInstrumentVoiceCount(int trackId, int chain)
        => FindInstrumentRack(trackId)?.GetChainInstrumentVoiceCount(chain) ?? -1;
    public int RackChainInstrumentHeldNotes(int trackId, int chain, int[] outNotes)
        => FindInstrumentRack(trackId)?.ReadChainInstrumentHeldNotes(chain, outNotes) ?? 0;
    public void RackChainInstrumentAction(int trackId, int chain, int id, int iarg, float farg)
        => FindInstrumentRack(trackId)?.SendChainInstrumentAction(chain, id, iarg, farg);

    public bool RackSetChainInstrumentStateUndoable(int trackId, int chain, byte[] data)
        => FindInstrumentRack(trackId)?.SetChainInstrumentStateUndoable(chain, data) ?? false;

    public bool RackChainInstrumentRecordStateUndo(int trackId, int chain, byte[] before)
        => FindInstrumentRack(trackId)?.RecordChainInstrumentStateUndo(chain, before) ?? false;

    public bool RackDevChainInstrumentRecordStateUndo(int trackId, int deviceIndex, int chain, byte[] before)
        => FindEffectRack(trackId, deviceIndex)?.RecordChainInstrumentStateUndo(chain, before) ?? false;

    public bool RackChainSamplerInfo(int trackId, int chain, out NotaSamplerInfo info)
    {
        if (FindInstrumentRack(trackId) is { } rack && rack.TryGetChainSamplerInfo(chain, out var sampler))
        {
            info = ToAppSamplerInfo(sampler);
            return true;
        }
        info = default;
        return false;
    }

    public bool RackSetChainSamplerRoot(int trackId, int chain, int rootNote)
        => FindInstrumentRack(trackId)?.SetChainSamplerRoot(chain, rootNote) ?? false;

    public float RackChainSamplerPlayPosition(int trackId, int chain)
        => FindInstrumentRack(trackId)?.GetChainSamplerPlayPosition(chain) ?? -1f;

    public int RackChainDeviceCount(int trackId, int chain)
        => FindInstrumentRack(trackId)?.GetChainDeviceCount(chain) ?? 0;

    public int RackAddChainDevice(int trackId, int chain, int deviceKind)
        => FindInstrumentRack(trackId)?.AddChainDevice(chain, deviceKind) ?? -1;

    public bool RackRemoveChainDevice(int trackId, int chain, int dev)
        => FindInstrumentRack(trackId)?.RemoveChainDevice(chain, dev) ?? false;

    public bool RackMoveChainDevice(int trackId, int chain, int fromIndex, int toIndex)
        => FindInstrumentRack(trackId)?.MoveChainDevice(chain, fromIndex, toIndex) ?? false;

    public string RackChainDeviceName(int trackId, int chain, int dev)
        => FindInstrumentRack(trackId)?.GetChainDeviceName(chain, dev) ?? "";

    public int RackChainDeviceBuiltinKind(int trackId, int chain, int dev)
        => FindInstrumentRack(trackId)?.GetChainDeviceBuiltinKind(chain, dev) ?? -1;

    public int RackChainDeviceParamCount(int trackId, int chain, int dev)
        => FindInstrumentRack(trackId)?.GetChainDeviceParameterCount(chain, dev) ?? 0;

    public string RackChainDeviceParamName(int trackId, int chain, int dev, int param)
        => FindInstrumentRack(trackId)?.GetChainDeviceParameterName(chain, dev, param) ?? "";

    public float RackChainDeviceParamMin(int trackId, int chain, int dev, int param)
        => FindInstrumentRack(trackId)?.GetChainDeviceParameterMin(chain, dev, param) ?? 0;

    public float RackChainDeviceParamMax(int trackId, int chain, int dev, int param)
        => FindInstrumentRack(trackId)?.GetChainDeviceParameterMax(chain, dev, param) ?? 1f;

    public float RackChainDeviceParamGet(int trackId, int chain, int dev, int param)
        => FindInstrumentRack(trackId)?.GetChainDeviceParameter(chain, dev, param) ?? 0;

    public void RackChainDeviceParamSet(int trackId, int chain, int dev, int param, float value)
        => FindInstrumentRack(trackId)?.SetChainDeviceParameter(chain, dev, param, value);

    public void RackSetChainDeviceBypassed(int trackId, int chain, int dev, bool bypassed)
        => FindInstrumentRack(trackId)?.SetChainDeviceBypassed(chain, dev, bypassed);

    public bool RackChainDeviceBypassed(int trackId, int chain, int dev)
        => FindInstrumentRack(trackId)?.IsChainDeviceBypassed(chain, dev) ?? false;

    public void RackSetChainGain(int trackId, int chain, float v)
        => FindInstrumentRack(trackId)?.SetChainGain(chain, v);

    public void RackSetChainPan(int trackId, int chain, float v)
        => FindInstrumentRack(trackId)?.SetChainPan(chain, v);

    public void RackSetChainMute(int trackId, int chain, bool mute)
        => FindInstrumentRack(trackId)?.SetChainMute(chain, mute);

    public void RackSetChainSolo(int trackId, int chain, bool solo)
        => FindInstrumentRack(trackId)?.SetChainSolo(chain, solo);

    public float RackChainGain(int trackId, int chain)
        => FindInstrumentRack(trackId)?.GetChainGain(chain) ?? 1f;

    public float RackChainPan(int trackId, int chain)
        => FindInstrumentRack(trackId)?.GetChainPan(chain) ?? 0;

    public bool RackChainMute(int trackId, int chain)
        => FindInstrumentRack(trackId)?.IsChainMuted(chain) ?? false;

    public bool RackChainSolo(int trackId, int chain)
        => FindInstrumentRack(trackId)?.IsChainSoloed(chain) ?? false;

    public float RackMacroGet(int trackId, int macro)
        => FindInstrumentRack(trackId)?.GetMacro(macro) ?? 0;

    public void RackMacroSet(int trackId, int macro, float v)
        => FindInstrumentRack(trackId)?.SetMacro(macro, v);

    public int RackAddMacroMapping(int trackId, int macro, int chain, int deviceIndex, int paramIndex, float rangeMin, float rangeMax)
        => FindInstrumentRack(trackId)?.AddMacroMapping(macro, chain, deviceIndex, paramIndex, rangeMin, rangeMax) ?? -1;

    public int RackMappingCount(int trackId)
        => FindInstrumentRack(trackId)?.MappingCount ?? 0;

    public bool RackTryGetMapping(int trackId, int index, out RackMacroMapping mapping)
    {
        if (FindInstrumentRack(trackId) is { } rack && rack.TryGetMapping(index, out var value))
        {
            mapping = new RackMacroMapping(value.Macro, value.Chain, value.Device, value.Parameter, value.RangeMin, value.RangeMax);
            return true;
        }
        mapping = default;
        return false;
    }

    public bool RackRemoveMapping(int trackId, int index)
        => FindInstrumentRack(trackId)?.RemoveMapping(index) ?? false;

    public void RackChainZone(int trackId, int chain, out int keyLo, out int keyHi, out int velLo, out int velHi)
    {
        if (FindInstrumentRack(trackId) is { } rack)
            rack.GetChainZone(chain, out keyLo, out keyHi, out velLo, out velHi);
        else
            (keyLo, keyHi, velLo, velHi) = (0, 127, 0, 127);
    }

    public void RackSetChainZone(int trackId, int chain, int keyLo, int keyHi, int velLo, int velHi)
        => FindInstrumentRack(trackId)?.SetChainZone(chain, keyLo, keyHi, velLo, velHi);

    public float RackChainMeter(int trackId, int chain)
        => FindInstrumentRack(trackId)?.GetChainMeter(chain) ?? 0;

    public string RackMacroName(int trackId, int macro)
        => FindInstrumentRack(trackId)?.GetMacroName(macro) ?? "";

    public void RackSetMacroName(int trackId, int macro, string name)
        => FindInstrumentRack(trackId)?.SetMacroName(macro, name);

    public float RackVolume(int trackId)
        => FindInstrumentRack(trackId)?.Volume ?? 1f;

    public void RackSetVolume(int trackId, float v)
    {
        if (FindInstrumentRack(trackId) is { } rack)
            rack.Volume = v;
    }

    /// <summary>Copies a chain after itself (children, controls, its mappings); the new index or &lt;0. One undo step.</summary>
    public int RackDuplicateChain(int trackId, int chain)
        => FindInstrumentRack(trackId)?.DuplicateChain(chain) ?? -1;

    /// <summary>Instrument Rack mono: one note at a time, last-note priority; glide bends between notes.</summary>
    public bool RackMono(int trackId)
        => FindInstrumentRack(trackId)?.Mono ?? false;

    public void RackSetMono(int trackId, bool on)
    {
        if (FindInstrumentRack(trackId) is { } rack)
            rack.Mono = on;
    }

    public float RackGlide(int trackId)
        => FindInstrumentRack(trackId)?.Glide ?? 0;

    public void RackSetGlide(int trackId, float v)
    {
        if (FindInstrumentRack(trackId) is { } rack)
            rack.Glide = v;
    }

    public bool RackSetMappingRange(int trackId, int index, float rangeMin, float rangeMax)
        => FindInstrumentRack(trackId)?.SetMappingRange(index, rangeMin, rangeMax) ?? false;

    public int RackMappingCurve(int trackId, int index)
        => FindInstrumentRack(trackId)?.GetMappingCurve(index) ?? 0;

    public bool RackSetMappingCurve(int trackId, int index, int curve)
        => FindInstrumentRack(trackId)?.SetMappingCurve(index, curve) ?? false;

    // ---- Drum Rack per-pad shaping + kit-level swing/humanize ----
    public void RackSetChainChoke(int trackId, int chain, int group)
        => FindInstrumentRack(trackId)?.SetChainChoke(chain, group);
    public int RackChainChoke(int trackId, int chain)
        => FindInstrumentRack(trackId)?.GetChainChoke(chain) ?? 0;
    public void RackSetChainTune(int trackId, int chain, int semitones)
        => FindInstrumentRack(trackId)?.SetChainTune(chain, semitones);
    public int RackChainTune(int trackId, int chain)
        => FindInstrumentRack(trackId)?.GetChainTune(chain) ?? 0;
    public void RackSetChainDecay(int trackId, int chain, float v)
        => FindInstrumentRack(trackId)?.SetChainDecay(chain, v);
    public float RackChainDecay(int trackId, int chain)
        => FindInstrumentRack(trackId)?.GetChainDecay(chain) ?? 1f;
    public void RackSetSwing(int trackId, float v)
    {
        if (FindInstrumentRack(trackId) is { } rack)
            rack.Swing = v;
    }
    public float RackSwing(int trackId)
        => FindInstrumentRack(trackId)?.Swing ?? 0;
    public void RackSetHumanize(int trackId, float v)
    {
        if (FindInstrumentRack(trackId) is { } rack)
            rack.Humanize = v;
    }
    public float RackHumanize(int trackId)
        => FindInstrumentRack(trackId)?.Humanize ?? 0;

    // specs/041: the Drum Rack card's Rack* surface for any rack address (a nested Drum Rack too).
    public int RackDevAddSamplerChain(int trackId, int deviceIndex, string path, int rootNote, bool loop)
    {
        var rack = FindEffectRack(trackId, deviceIndex);
        int chain = rack?.AddSamplerChain(path, rootNote, loop) ?? -1;
        if (chain >= 0 && rack!.TryGetChainSamplerInfo(chain, out var info))
            RememberSampleName(info.SampleId, path);
        return chain;
    }
    public bool RackDevSetChainSamplerSample(int trackId, int deviceIndex, int chain, string path, int rootNote)
    {
        if (FindEffectRack(trackId, deviceIndex) is not { } rack || !rack.SetChainSamplerSample(chain, path, rootNote))
            return false;
        if (rack.TryGetChainSamplerInfo(chain, out var info))
            RememberSampleName(info.SampleId, path);
        return true;
    }
    public int RackDevAddPluginInstrumentChain(int trackId, int deviceIndex, int catalogIndex)
        => FindEffectRack(trackId, deviceIndex)?.AddPluginInstrumentChain(catalogIndex) ?? -1;
    public string RackDevChainName(int trackId, int deviceIndex, int chain)
        => FindEffectRack(trackId, deviceIndex)?.GetChainName(chain) ?? "";
    public void RackDevSetChainName(int trackId, int deviceIndex, int chain, string name)
        => FindEffectRack(trackId, deviceIndex)?.SetChainName(chain, name);
    public int RackDevChainChoke(int trackId, int deviceIndex, int chain)
        => FindEffectRack(trackId, deviceIndex)?.GetChainChoke(chain) ?? 0;
    public void RackDevSetChainChoke(int trackId, int deviceIndex, int chain, int group)
        => FindEffectRack(trackId, deviceIndex)?.SetChainChoke(chain, group);
    public int RackDevChainTune(int trackId, int deviceIndex, int chain)
        => FindEffectRack(trackId, deviceIndex)?.GetChainTune(chain) ?? 0;
    public void RackDevSetChainTune(int trackId, int deviceIndex, int chain, int semitones)
        => FindEffectRack(trackId, deviceIndex)?.SetChainTune(chain, semitones);
    public float RackDevChainDecay(int trackId, int deviceIndex, int chain)
        => FindEffectRack(trackId, deviceIndex)?.GetChainDecay(chain) ?? 1f;
    public void RackDevSetChainDecay(int trackId, int deviceIndex, int chain, float v)
        => FindEffectRack(trackId, deviceIndex)?.SetChainDecay(chain, v);
    public float RackDevSwing(int trackId, int deviceIndex)
        => FindEffectRack(trackId, deviceIndex)?.Swing ?? 0;
    public void RackDevSetSwing(int trackId, int deviceIndex, float v)
    {
        if (FindEffectRack(trackId, deviceIndex) is { } rack)
            rack.Swing = v;
    }
    public float RackDevHumanize(int trackId, int deviceIndex)
        => FindEffectRack(trackId, deviceIndex)?.Humanize ?? 0;
    public void RackDevSetHumanize(int trackId, int deviceIndex, float v)
    {
        if (FindEffectRack(trackId, deviceIndex) is { } rack)
            rack.Humanize = v;
    }
    public bool RackDevChainSamplerInfo(int trackId, int deviceIndex, int chain, out NotaSamplerInfo info)
    {
        if (FindEffectRack(trackId, deviceIndex) is { } rack && rack.TryGetChainSamplerInfo(chain, out var sampler))
        {
            info = ToAppSamplerInfo(sampler);
            return true;
        }
        info = default;
        return false;
    }
    public bool RackDevSetChainSamplerRoot(int trackId, int deviceIndex, int chain, int rootNote)
        => FindEffectRack(trackId, deviceIndex)?.SetChainSamplerRoot(chain, rootNote) ?? false;
    public float RackDevChainSamplerPlayPosition(int trackId, int deviceIndex, int chain)
        => FindEffectRack(trackId, deviceIndex)?.GetChainSamplerPlayPosition(chain) ?? -1f;
    public string RackDevChainInstrumentParamId(int trackId, int deviceIndex, int chain, int param)
        => FindEffectRack(trackId, deviceIndex)?.GetChainInstrumentParameterId(chain, param) ?? "";
    public float RackDevChainInstrumentParamDefault(int trackId, int deviceIndex, int chain, int param)
        => FindEffectRack(trackId, deviceIndex)?.GetChainInstrumentParameterDefault(chain, param) ?? 0;
    public int RackDevChainInstrumentScope(int trackId, int deviceIndex, int chain, float[] outv)
        => FindEffectRack(trackId, deviceIndex)?.ReadChainInstrumentScope(chain, outv) ?? 0;
    public int RackDevChainInstrumentVoiceCount(int trackId, int deviceIndex, int chain)
        => FindEffectRack(trackId, deviceIndex)?.GetChainInstrumentVoiceCount(chain) ?? -1;
    public int RackDevChainInstrumentHeldNotes(int trackId, int deviceIndex, int chain, int[] outNotes)
        => FindEffectRack(trackId, deviceIndex)?.ReadChainInstrumentHeldNotes(chain, outNotes) ?? 0;
    public void RackDevChainInstrumentAction(int trackId, int deviceIndex, int chain, int id, int iarg, float farg)
        => FindEffectRack(trackId, deviceIndex)?.SendChainInstrumentAction(chain, id, iarg, farg);

    public bool RackDevSetChainInstrumentStateUndoable(int trackId, int deviceIndex, int chain, byte[] data)
        => FindEffectRack(trackId, deviceIndex)?.SetChainInstrumentStateUndoable(chain, data) ?? false;
    public void RackDevOpenChainInstrumentEditor(int trackId, int deviceIndex, int chain)
        => FindEffectRack(trackId, deviceIndex)?.OpenChainInstrumentEditor(chain);
    public string RackDevChainInstrumentPluginId(int trackId, int deviceIndex, int chain)
        => FindEffectRack(trackId, deviceIndex)?.GetChainInstrumentPluginId(chain) ?? "";
    public byte[] RackDevGetChainInstrumentState(int trackId, int deviceIndex, int chain)
        => FindEffectRack(trackId, deviceIndex)?.GetChainInstrumentState(chain) ?? [];

    // Nota Mosaic as a chain instrument (specs/041), as MosaicSetProgram & co. for a track.
    public bool RackDevChainMosaicSetProgram(int trackId, int deviceIndex, int chain, string text, bool undoable = true)
        => FindEffectRack(trackId, deviceIndex)?.SetChainMosaicProgram(chain, text, undoable) ?? false;

    public string RackDevChainMosaicProgram(int trackId, int deviceIndex, int chain)
        => FindEffectRack(trackId, deviceIndex)?.GetChainMosaicProgram(chain) ?? "";

    public bool RackDevTryGetChainMosaicStatus(int trackId, int deviceIndex, int chain, out NotaMosaicStatus status)
    {
        if (FindEffectRack(trackId, deviceIndex) is { } rack && rack.TryGetChainMosaicStatus(chain, out var value))
        {
            status = ToAppMosaicStatus(value);
            return true;
        }
        status = default;
        return false;
    }

    public long RackDevChainMosaicZoneSampleId(int trackId, int deviceIndex, int chain, int zone)
        => FindEffectRack(trackId, deviceIndex)?.GetChainMosaicZoneSampleId(chain, zone) ?? 0;
}
