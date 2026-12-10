// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Runtime.InteropServices;
using Nota.Application;

namespace Nota.Infrastructure;

public sealed partial class NotaEngine
{
    // --- Instrument Rack ----------------------------------------------------
    // Parallel chains (instrument + insert devices), per-chain controls and 8
    // macros with parameter mappings. Addressed by (trackId, chain, dev, param).

    public int AddInstrumentRackTrack()
    {
        ThrowIfDisposed();
        int id = EngineNativeMethods.AddInstrumentRackTrack(_handle);
        if (id <= 0) throw new NotaEngineException("Failed to create an Instrument Rack track.");
        return id;
    }

    public int AddDrumRackTrack()
    {
        ThrowIfDisposed();
        int id = EngineNativeMethods.AddDrumRackTrack(_handle);
        if (id <= 0) throw new NotaEngineException("Failed to create a Drum Rack track.");
        return id;
    }

    public int RackAddSamplerChain(int trackId, string path, int rootNote, bool loop)
    {
        ThrowIfDisposed();
        int c = EngineNativeMethods.RackAddSamplerChain(_handle, trackId, path, rootNote, loop ? 1 : 0);
        if (c >= 0 && RackChainSamplerInfo(trackId, c, out var si)) RememberSampleName(si.SampleId, path);
        return c;
    }

    public bool RackSetChainSamplerSample(int trackId, int chain, string path, int rootNote)
    {
        ThrowIfDisposed();
        bool ok = EngineNativeMethods.RackSetChainSamplerSample(_handle, trackId, chain, path, rootNote) != 0;
        if (ok && RackChainSamplerInfo(trackId, chain, out var si)) RememberSampleName(si.SampleId, path);
        return ok;
    }

    public void RackOpenChainInstrumentEditor(int trackId, int chain)
    { ThrowIfDisposed(); EngineNativeMethods.RackOpenChainInstrumentEditor(_handle, trackId, chain); }

    public void RackOpenChainDeviceEditor(int trackId, int chain, int dev)
    { ThrowIfDisposed(); EngineNativeMethods.RackOpenChainDeviceEditor(_handle, trackId, chain, dev); }

    public string RackChainInstrumentPluginId(int trackId, int chain)
    { ThrowIfDisposed(); return Marshal.PtrToStringUTF8(EngineNativeMethods.RackChainInstrumentPluginId(_handle, trackId, chain)) ?? ""; }

    public byte[] RackGetChainInstrumentState(int trackId, int chain)
    {
        ThrowIfDisposed();
        int size = EngineNativeMethods.RackChainInstrumentGetState(_handle, trackId, chain, null, 0);
        if (size <= 0) return System.Array.Empty<byte>();
        var buf = new byte[size];
        EngineNativeMethods.RackChainInstrumentGetState(_handle, trackId, chain, buf, size);
        return buf;
    }

    public int RackAddPluginInstrumentChain(int trackId, int catalogIndex)
    { ThrowIfDisposed(); return EngineNativeMethods.RackAddPluginInstrumentChain(_handle, trackId, catalogIndex); }

    public int RackAddPluginChainDevice(int trackId, int chain, int catalogIndex)
    { ThrowIfDisposed(); return EngineNativeMethods.RackAddPluginChainDevice(_handle, trackId, chain, catalogIndex); }

    public int RackChainTriggerNote(int trackId, int chain)
    { ThrowIfDisposed(); return EngineNativeMethods.RackChainTriggerNote(_handle, trackId, chain); }

    public void RackSetChainTriggerNote(int trackId, int chain, int note)
    { ThrowIfDisposed(); EngineNativeMethods.RackSetChainTriggerNote(_handle, trackId, chain, note); }

    public string RackChainName(int trackId, int chain)
    { ThrowIfDisposed(); return Marshal.PtrToStringUTF8(EngineNativeMethods.RackChainName(_handle, trackId, chain)) ?? ""; }

    public void RackSetChainName(int trackId, int chain, string name)
    { ThrowIfDisposed(); EngineNativeMethods.RackSetChainName(_handle, trackId, chain, name ?? ""); }

    public int RackChainCount(int trackId)
    { ThrowIfDisposed(); return EngineNativeMethods.RackChainCount(_handle, trackId); }

    public int RackAddChain(int trackId, int instKind)
    { ThrowIfDisposed(); return EngineNativeMethods.RackAddChain(_handle, trackId, instKind); }

    public bool RackRemoveChain(int trackId, int chain)
    { ThrowIfDisposed(); return EngineNativeMethods.RackRemoveChain(_handle, trackId, chain) != 0; }

    public bool RackSetChainInstrument(int trackId, int chain, int instKind)
    { ThrowIfDisposed(); return EngineNativeMethods.RackSetChainInstrument(_handle, trackId, chain, instKind) != 0; }

    public int RackChainInstrumentKind(int trackId, int chain)
    { ThrowIfDisposed(); return EngineNativeMethods.RackChainInstrumentKind(_handle, trackId, chain); }

    public string RackChainInstrumentName(int trackId, int chain)
    { ThrowIfDisposed(); return Marshal.PtrToStringUTF8(EngineNativeMethods.RackChainInstrumentName(_handle, trackId, chain)) ?? ""; }

    public int RackChainInstrumentParamCount(int trackId, int chain)
    { ThrowIfDisposed(); return EngineNativeMethods.RackChainInstrumentParamCount(_handle, trackId, chain); }

    public string RackChainInstrumentParamName(int trackId, int chain, int param)
    { ThrowIfDisposed(); return Marshal.PtrToStringUTF8(EngineNativeMethods.RackChainInstrumentParamName(_handle, trackId, chain, param)) ?? ""; }

    public string RackChainInstrumentParamId(int trackId, int chain, int param)
    { ThrowIfDisposed(); return Marshal.PtrToStringUTF8(EngineNativeMethods.RackChainInstrumentParamId(_handle, trackId, chain, param)) ?? ""; }

    public float RackChainInstrumentParamGet(int trackId, int chain, int param)
    { ThrowIfDisposed(); return EngineNativeMethods.RackChainInstrumentParamGet(_handle, trackId, chain, param); }

    public void RackChainInstrumentParamSet(int trackId, int chain, int param, float normalized)
    { ThrowIfDisposed(); EngineNativeMethods.RackChainInstrumentParamSet(_handle, trackId, chain, param, normalized); }

    public float RackChainInstrumentParamDefault(int trackId, int chain, int param)
    { ThrowIfDisposed(); return EngineNativeMethods.RackChainInstrumentParamDefault(_handle, trackId, chain, param); }

    public int RackChainInstrumentScope(int trackId, int chain, float[] outv)
    { ThrowIfDisposed(); return EngineNativeMethods.RackChainInstrumentScope(_handle, trackId, chain, outv, outv.Length); }
    public int RackChainInstrumentVoiceCount(int trackId, int chain)
    { ThrowIfDisposed(); return EngineNativeMethods.RackChainInstrumentVoiceCount(_handle, trackId, chain); }
    public int RackChainInstrumentHeldNotes(int trackId, int chain, int[] outNotes)
    { ThrowIfDisposed(); return EngineNativeMethods.RackChainInstrumentHeldNotes(_handle, trackId, chain, outNotes, outNotes.Length); }
    public void RackChainInstrumentAction(int trackId, int chain, int id, int iarg, float farg)
    { ThrowIfDisposed(); EngineNativeMethods.RackChainInstrumentAction(_handle, trackId, chain, id, iarg, farg); }

    public bool RackSetChainInstrumentStateUndoable(int trackId, int chain, byte[] data)
    { ThrowIfDisposed(); return EngineNativeMethods.RackChainInstrumentSetStateUndoable(_handle, trackId, chain, data, data.Length) != 0; }

    public bool RackChainInstrumentRecordStateUndo(int trackId, int chain, byte[] before)
    { ThrowIfDisposed(); return EngineNativeMethods.RackChainInstrumentRecordStateUndo(_handle, trackId, chain, before, before.Length) != 0; }

    public bool RackDevChainInstrumentRecordStateUndo(int trackId, int deviceIndex, int chain, byte[] before)
    { ThrowIfDisposed(); return EngineNativeMethods.RackDevChainInstrumentRecordStateUndo(_handle, trackId, deviceIndex, chain, before, before.Length) != 0; }

    public bool RackChainSamplerInfo(int trackId, int chain, out NotaSamplerInfo info)
    { ThrowIfDisposed(); return LegacyWireConversions.RackChainSamplerInfo(_handle, trackId, chain, out info) != 0; }

    public bool RackSetChainSamplerRoot(int trackId, int chain, int rootNote)
    { ThrowIfDisposed(); return EngineNativeMethods.RackSetChainSamplerRoot(_handle, trackId, chain, rootNote) != 0; }

    public float RackChainSamplerPlayPosition(int trackId, int chain)
    { ThrowIfDisposed(); return EngineNativeMethods.RackChainSamplerPlayPosition(_handle, trackId, chain); }

    public int RackChainDeviceCount(int trackId, int chain)
    { ThrowIfDisposed(); return EngineNativeMethods.RackChainDeviceCount(_handle, trackId, chain); }

    public int RackAddChainDevice(int trackId, int chain, int deviceKind)
    { ThrowIfDisposed(); return EngineNativeMethods.RackAddChainDevice(_handle, trackId, chain, deviceKind); }

    public bool RackRemoveChainDevice(int trackId, int chain, int dev)
    { ThrowIfDisposed(); return EngineNativeMethods.RackRemoveChainDevice(_handle, trackId, chain, dev) != 0; }

    public bool RackMoveChainDevice(int trackId, int chain, int fromIndex, int toIndex)
    { ThrowIfDisposed(); return EngineNativeMethods.RackMoveChainDevice(_handle, trackId, chain, fromIndex, toIndex) != 0; }

    public string RackChainDeviceName(int trackId, int chain, int dev)
    { ThrowIfDisposed(); return Marshal.PtrToStringUTF8(EngineNativeMethods.RackChainDeviceName(_handle, trackId, chain, dev)) ?? ""; }

    public int RackChainDeviceBuiltinKind(int trackId, int chain, int dev)
    { ThrowIfDisposed(); return EngineNativeMethods.RackChainDeviceBuiltinKind(_handle, trackId, chain, dev); }

    public int RackChainDeviceParamCount(int trackId, int chain, int dev)
    { ThrowIfDisposed(); return EngineNativeMethods.RackChainDeviceParamCount(_handle, trackId, chain, dev); }

    public string RackChainDeviceParamName(int trackId, int chain, int dev, int param)
    { ThrowIfDisposed(); return Marshal.PtrToStringUTF8(EngineNativeMethods.RackChainDeviceParamName(_handle, trackId, chain, dev, param)) ?? ""; }

    public float RackChainDeviceParamMin(int trackId, int chain, int dev, int param)
    { ThrowIfDisposed(); return EngineNativeMethods.RackChainDeviceParamMin(_handle, trackId, chain, dev, param); }

    public float RackChainDeviceParamMax(int trackId, int chain, int dev, int param)
    { ThrowIfDisposed(); return EngineNativeMethods.RackChainDeviceParamMax(_handle, trackId, chain, dev, param); }

    public float RackChainDeviceParamGet(int trackId, int chain, int dev, int param)
    { ThrowIfDisposed(); return EngineNativeMethods.RackChainDeviceParamGet(_handle, trackId, chain, dev, param); }

    public void RackChainDeviceParamSet(int trackId, int chain, int dev, int param, float value)
    { ThrowIfDisposed(); EngineNativeMethods.RackChainDeviceParamSet(_handle, trackId, chain, dev, param, value); }

    public void RackSetChainDeviceBypassed(int trackId, int chain, int dev, bool bypassed)
    { ThrowIfDisposed(); EngineNativeMethods.RackSetChainDeviceBypassed(_handle, trackId, chain, dev, bypassed ? 1 : 0); }

    public bool RackChainDeviceBypassed(int trackId, int chain, int dev)
    { ThrowIfDisposed(); return EngineNativeMethods.RackChainDeviceBypassed(_handle, trackId, chain, dev) != 0; }

    public void RackSetChainGain(int trackId, int chain, float v)
    { ThrowIfDisposed(); EngineNativeMethods.RackSetChainGain(_handle, trackId, chain, v); }

    public void RackSetChainPan(int trackId, int chain, float v)
    { ThrowIfDisposed(); EngineNativeMethods.RackSetChainPan(_handle, trackId, chain, v); }

    public void RackSetChainMute(int trackId, int chain, bool mute)
    { ThrowIfDisposed(); EngineNativeMethods.RackSetChainMute(_handle, trackId, chain, mute ? 1 : 0); }

    public void RackSetChainSolo(int trackId, int chain, bool solo)
    { ThrowIfDisposed(); EngineNativeMethods.RackSetChainSolo(_handle, trackId, chain, solo ? 1 : 0); }

    public float RackChainGain(int trackId, int chain)
    { ThrowIfDisposed(); return EngineNativeMethods.RackChainGain(_handle, trackId, chain); }

    public float RackChainPan(int trackId, int chain)
    { ThrowIfDisposed(); return EngineNativeMethods.RackChainPan(_handle, trackId, chain); }

    public bool RackChainMute(int trackId, int chain)
    { ThrowIfDisposed(); return EngineNativeMethods.RackChainMute(_handle, trackId, chain) != 0; }

    public bool RackChainSolo(int trackId, int chain)
    { ThrowIfDisposed(); return EngineNativeMethods.RackChainSolo(_handle, trackId, chain) != 0; }

    public float RackMacroGet(int trackId, int macro)
    { ThrowIfDisposed(); return EngineNativeMethods.RackMacroGet(_handle, trackId, macro); }

    public void RackMacroSet(int trackId, int macro, float v)
    { ThrowIfDisposed(); EngineNativeMethods.RackMacroSet(_handle, trackId, macro, v); }

    public int RackAddMacroMapping(int trackId, int macro, int chain, int deviceIndex, int paramIndex, float rangeMin, float rangeMax)
    { ThrowIfDisposed(); return EngineNativeMethods.RackAddMacroMapping(_handle, trackId, macro, chain, deviceIndex, paramIndex, rangeMin, rangeMax); }

    public int RackMappingCount(int trackId)
    { ThrowIfDisposed(); return EngineNativeMethods.RackMappingCount(_handle, trackId); }

    public bool RackTryGetMapping(int trackId, int index, out RackMacroMapping mapping)
    {
        ThrowIfDisposed();
        int ok = EngineNativeMethods.RackMappingInfo(_handle, trackId, index,
            out int macro, out int chain, out int dev, out int param, out float lo, out float hi);
        mapping = new RackMacroMapping(macro, chain, dev, param, lo, hi);
        return ok != 0;
    }

    public bool RackRemoveMapping(int trackId, int index)
    { ThrowIfDisposed(); return EngineNativeMethods.RackRemoveMapping(_handle, trackId, index) != 0; }

    public void RackChainZone(int trackId, int chain, out int keyLo, out int keyHi, out int velLo, out int velHi)
    { ThrowIfDisposed(); EngineNativeMethods.RackChainZone(_handle, trackId, chain, out keyLo, out keyHi, out velLo, out velHi); }

    public void RackSetChainZone(int trackId, int chain, int keyLo, int keyHi, int velLo, int velHi)
    { ThrowIfDisposed(); EngineNativeMethods.RackSetChainZone(_handle, trackId, chain, keyLo, keyHi, velLo, velHi); }

    public float RackChainMeter(int trackId, int chain)
    { ThrowIfDisposed(); return EngineNativeMethods.RackChainMeter(_handle, trackId, chain); }

    public string RackMacroName(int trackId, int macro)
    { ThrowIfDisposed(); return Marshal.PtrToStringUTF8(EngineNativeMethods.RackMacroName(_handle, trackId, macro)) ?? ""; }

    public void RackSetMacroName(int trackId, int macro, string name)
    { ThrowIfDisposed(); EngineNativeMethods.RackSetMacroName(_handle, trackId, macro, name ?? ""); }

    public float RackVolume(int trackId)
    { ThrowIfDisposed(); return EngineNativeMethods.RackVolume(_handle, trackId); }

    public void RackSetVolume(int trackId, float v)
    { ThrowIfDisposed(); EngineNativeMethods.RackSetVolume(_handle, trackId, v); }

    /// <summary>Copies a chain after itself (children, controls, its mappings); the new index or &lt;0. One undo step.</summary>
    public int RackDuplicateChain(int trackId, int chain)
    { ThrowIfDisposed(); return EngineNativeMethods.RackDuplicateChain(_handle, trackId, chain); }

    /// <summary>Instrument Rack mono: one note at a time, last-note priority; glide bends between notes.</summary>
    public bool RackMono(int trackId)
    { ThrowIfDisposed(); return EngineNativeMethods.RackMono(_handle, trackId) != 0; }

    public void RackSetMono(int trackId, bool on)
    { ThrowIfDisposed(); EngineNativeMethods.RackSetMono(_handle, trackId, on ? 1 : 0); }

    public float RackGlide(int trackId)
    { ThrowIfDisposed(); return EngineNativeMethods.RackGlide(_handle, trackId); }

    public void RackSetGlide(int trackId, float v)
    { ThrowIfDisposed(); EngineNativeMethods.RackSetGlide(_handle, trackId, v); }

    public bool RackSetMappingRange(int trackId, int index, float rangeMin, float rangeMax)
    { ThrowIfDisposed(); return EngineNativeMethods.RackSetMappingRange(_handle, trackId, index, rangeMin, rangeMax) != 0; }

    public int RackMappingCurve(int trackId, int index)
    { ThrowIfDisposed(); return EngineNativeMethods.RackMappingCurve(_handle, trackId, index); }

    public bool RackSetMappingCurve(int trackId, int index, int curve)
    { ThrowIfDisposed(); return EngineNativeMethods.RackSetMappingCurve(_handle, trackId, index, curve) != 0; }

    // ---- Drum Rack per-pad shaping + kit-level swing/humanize ----
    public void RackSetChainChoke(int trackId, int chain, int group)
    { ThrowIfDisposed(); EngineNativeMethods.RackSetChainChoke(_handle, trackId, chain, group); }
    public int RackChainChoke(int trackId, int chain)
    { ThrowIfDisposed(); return EngineNativeMethods.RackChainChoke(_handle, trackId, chain); }
    public void RackSetChainTune(int trackId, int chain, int semitones)
    { ThrowIfDisposed(); EngineNativeMethods.RackSetChainTune(_handle, trackId, chain, semitones); }
    public int RackChainTune(int trackId, int chain)
    { ThrowIfDisposed(); return EngineNativeMethods.RackChainTune(_handle, trackId, chain); }
    public void RackSetChainDecay(int trackId, int chain, float v)
    { ThrowIfDisposed(); EngineNativeMethods.RackSetChainDecay(_handle, trackId, chain, v); }
    public float RackChainDecay(int trackId, int chain)
    { ThrowIfDisposed(); return EngineNativeMethods.RackChainDecay(_handle, trackId, chain); }
    public void RackSetSwing(int trackId, float v)
    { ThrowIfDisposed(); EngineNativeMethods.RackSetSwing(_handle, trackId, v); }
    public float RackSwing(int trackId)
    { ThrowIfDisposed(); return EngineNativeMethods.RackSwing(_handle, trackId); }
    public void RackSetHumanize(int trackId, float v)
    { ThrowIfDisposed(); EngineNativeMethods.RackSetHumanize(_handle, trackId, v); }
    public float RackHumanize(int trackId)
    { ThrowIfDisposed(); return EngineNativeMethods.RackHumanize(_handle, trackId); }

    // specs/041: the Drum Rack card's Rack* surface for any rack address (a nested Drum Rack too).
    public int RackDevAddSamplerChain(int trackId, int deviceIndex, string path, int rootNote, bool loop)
    {
        ThrowIfDisposed();
        int c = EngineNativeMethods.RackDevAddSamplerChain(_handle, trackId, deviceIndex, path, rootNote, loop ? 1 : 0);
        if (c >= 0 && RackDevChainSamplerInfo(trackId, deviceIndex, c, out var si)) RememberSampleName(si.SampleId, path);
        return c;
    }
    public bool RackDevSetChainSamplerSample(int trackId, int deviceIndex, int chain, string path, int rootNote)
    {
        ThrowIfDisposed();
        bool ok = EngineNativeMethods.RackDevSetChainSamplerSample(_handle, trackId, deviceIndex, chain, path, rootNote) != 0;
        if (ok && RackDevChainSamplerInfo(trackId, deviceIndex, chain, out var si)) RememberSampleName(si.SampleId, path);
        return ok;
    }
    public int RackDevAddPluginInstrumentChain(int trackId, int deviceIndex, int catalogIndex)
    { ThrowIfDisposed(); return EngineNativeMethods.RackDevAddPluginInstrumentChain(_handle, trackId, deviceIndex, catalogIndex); }
    public string RackDevChainName(int trackId, int deviceIndex, int chain)
    { ThrowIfDisposed(); return Marshal.PtrToStringUTF8(EngineNativeMethods.RackDevChainName(_handle, trackId, deviceIndex, chain)) ?? ""; }
    public void RackDevSetChainName(int trackId, int deviceIndex, int chain, string name)
    { ThrowIfDisposed(); EngineNativeMethods.RackDevSetChainName(_handle, trackId, deviceIndex, chain, name ?? ""); }
    public int RackDevChainChoke(int trackId, int deviceIndex, int chain)
    { ThrowIfDisposed(); return EngineNativeMethods.RackDevChainChoke(_handle, trackId, deviceIndex, chain); }
    public void RackDevSetChainChoke(int trackId, int deviceIndex, int chain, int group)
    { ThrowIfDisposed(); EngineNativeMethods.RackDevSetChainChoke(_handle, trackId, deviceIndex, chain, group); }
    public int RackDevChainTune(int trackId, int deviceIndex, int chain)
    { ThrowIfDisposed(); return EngineNativeMethods.RackDevChainTune(_handle, trackId, deviceIndex, chain); }
    public void RackDevSetChainTune(int trackId, int deviceIndex, int chain, int semitones)
    { ThrowIfDisposed(); EngineNativeMethods.RackDevSetChainTune(_handle, trackId, deviceIndex, chain, semitones); }
    public float RackDevChainDecay(int trackId, int deviceIndex, int chain)
    { ThrowIfDisposed(); return EngineNativeMethods.RackDevChainDecay(_handle, trackId, deviceIndex, chain); }
    public void RackDevSetChainDecay(int trackId, int deviceIndex, int chain, float v)
    { ThrowIfDisposed(); EngineNativeMethods.RackDevSetChainDecay(_handle, trackId, deviceIndex, chain, v); }
    public float RackDevSwing(int trackId, int deviceIndex)
    { ThrowIfDisposed(); return EngineNativeMethods.RackDevSwing(_handle, trackId, deviceIndex); }
    public void RackDevSetSwing(int trackId, int deviceIndex, float v)
    { ThrowIfDisposed(); EngineNativeMethods.RackDevSetSwing(_handle, trackId, deviceIndex, v); }
    public float RackDevHumanize(int trackId, int deviceIndex)
    { ThrowIfDisposed(); return EngineNativeMethods.RackDevHumanize(_handle, trackId, deviceIndex); }
    public void RackDevSetHumanize(int trackId, int deviceIndex, float v)
    { ThrowIfDisposed(); EngineNativeMethods.RackDevSetHumanize(_handle, trackId, deviceIndex, v); }
    public bool RackDevChainSamplerInfo(int trackId, int deviceIndex, int chain, out NotaSamplerInfo info)
    { ThrowIfDisposed(); return LegacyWireConversions.RackDevChainSamplerInfo(_handle, trackId, deviceIndex, chain, out info) != 0; }
    public bool RackDevSetChainSamplerRoot(int trackId, int deviceIndex, int chain, int rootNote)
    { ThrowIfDisposed(); return EngineNativeMethods.RackDevSetChainSamplerRoot(_handle, trackId, deviceIndex, chain, rootNote) != 0; }
    public float RackDevChainSamplerPlayPosition(int trackId, int deviceIndex, int chain)
    { ThrowIfDisposed(); return EngineNativeMethods.RackDevChainSamplerPlayPosition(_handle, trackId, deviceIndex, chain); }
    public string RackDevChainInstrumentParamId(int trackId, int deviceIndex, int chain, int param)
    { ThrowIfDisposed(); return Marshal.PtrToStringUTF8(EngineNativeMethods.RackDevChainInstrumentParamId(_handle, trackId, deviceIndex, chain, param)) ?? ""; }
    public float RackDevChainInstrumentParamDefault(int trackId, int deviceIndex, int chain, int param)
    { ThrowIfDisposed(); return EngineNativeMethods.RackDevChainInstrumentParamDefault(_handle, trackId, deviceIndex, chain, param); }
    public int RackDevChainInstrumentScope(int trackId, int deviceIndex, int chain, float[] outv)
    { ThrowIfDisposed(); return EngineNativeMethods.RackDevChainInstrumentScope(_handle, trackId, deviceIndex, chain, outv, outv.Length); }
    public int RackDevChainInstrumentVoiceCount(int trackId, int deviceIndex, int chain)
    { ThrowIfDisposed(); return EngineNativeMethods.RackDevChainInstrumentVoiceCount(_handle, trackId, deviceIndex, chain); }
    public int RackDevChainInstrumentHeldNotes(int trackId, int deviceIndex, int chain, int[] outNotes)
    { ThrowIfDisposed(); return EngineNativeMethods.RackDevChainInstrumentHeldNotes(_handle, trackId, deviceIndex, chain, outNotes, outNotes.Length); }
    public void RackDevChainInstrumentAction(int trackId, int deviceIndex, int chain, int id, int iarg, float farg)
    { ThrowIfDisposed(); EngineNativeMethods.RackDevChainInstrumentAction(_handle, trackId, deviceIndex, chain, id, iarg, farg); }

    public bool RackDevSetChainInstrumentStateUndoable(int trackId, int deviceIndex, int chain, byte[] data)
    {
        ThrowIfDisposed();
        return EngineNativeMethods.RackDevChainInstrumentSetStateUndoable(_handle, trackId, deviceIndex, chain, data, data.Length) != 0;
    }
    public void RackDevOpenChainInstrumentEditor(int trackId, int deviceIndex, int chain)
    { ThrowIfDisposed(); EngineNativeMethods.RackDevOpenChainInstrumentEditor(_handle, trackId, deviceIndex, chain); }
    public string RackDevChainInstrumentPluginId(int trackId, int deviceIndex, int chain)
    { ThrowIfDisposed(); return Marshal.PtrToStringUTF8(EngineNativeMethods.RackDevChainInstrumentPluginId(_handle, trackId, deviceIndex, chain)) ?? ""; }
    public byte[] RackDevGetChainInstrumentState(int trackId, int deviceIndex, int chain)
    {
        ThrowIfDisposed();
        int size = EngineNativeMethods.RackDevChainInstrumentGetState(_handle, trackId, deviceIndex, chain, null, 0);
        if (size <= 0) return System.Array.Empty<byte>();
        var buf = new byte[size];
        EngineNativeMethods.RackDevChainInstrumentGetState(_handle, trackId, deviceIndex, chain, buf, size);
        return buf;
    }

    // Nota Mosaic as a chain instrument (specs/041), as MosaicSetProgram & co. for a track.
    public bool RackDevChainMosaicSetProgram(int trackId, int deviceIndex, int chain, string text, bool undoable = true)
    { ThrowIfDisposed(); return EngineNativeMethods.RackDevChainMosaicSetProgram(_handle, trackId, deviceIndex, chain, text ?? "", undoable ? 1 : 0) != 0; }

    public unsafe string RackDevChainMosaicProgram(int trackId, int deviceIndex, int chain)
    {
        ThrowIfDisposed();
        int n = EngineNativeMethods.RackDevChainMosaicProgram(_handle, trackId, deviceIndex, chain, null, 0);
        if (n <= 0) return "";
        var buf = new byte[n];
        fixed (byte* p = buf) n = System.Math.Min(n, EngineNativeMethods.RackDevChainMosaicProgram(_handle, trackId, deviceIndex, chain, p, buf.Length));
        return System.Text.Encoding.UTF8.GetString(buf, 0, n);
    }

    public bool RackDevTryGetChainMosaicStatus(int trackId, int deviceIndex, int chain, out NotaMosaicStatus status)
    { ThrowIfDisposed(); return LegacyWireConversions.RackDevChainMosaicStatus(_handle, trackId, deviceIndex, chain, out status) != 0; }

    public long RackDevChainMosaicZoneSampleId(int trackId, int deviceIndex, int chain, int zone)
    { ThrowIfDisposed(); return EngineNativeMethods.RackDevChainMosaicZoneSampleId(_handle, trackId, deviceIndex, chain, zone); }
}
