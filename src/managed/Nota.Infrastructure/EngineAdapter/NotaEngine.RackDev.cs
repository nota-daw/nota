// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Runtime.InteropServices;
using Nota.Application;

namespace Nota.Infrastructure;

public sealed partial class NotaEngine
{
    // --- Audio Effect Rack (a RackDevice in a track's device chain) ---------
    // Same rack surface as the Instrument Rack, addressed by (trackId, deviceIndex).

    public bool RackDeviceSelfTest()
    { ThrowIfDisposed(); return EngineNativeMethods.RackDeviceSelfTest(_handle) != 0; }

    public bool DrumRackSelfTest()
    { ThrowIfDisposed(); return EngineNativeMethods.DrumRackSelfTest(_handle) != 0; }

    public int RackDevAddPluginChainDevice(int trackId, int deviceIndex, int chain, int catalogIndex)
    { ThrowIfDisposed(); return EngineNativeMethods.RackDevAddPluginChainDevice(_handle, trackId, deviceIndex, chain, catalogIndex); }

    public int RackDevChainTriggerNote(int trackId, int deviceIndex, int chain)
    { ThrowIfDisposed(); return EngineNativeMethods.RackDevChainTriggerNote(_handle, trackId, deviceIndex, chain); }

    public void RackDevSetChainTriggerNote(int trackId, int deviceIndex, int chain, int note)
    { ThrowIfDisposed(); EngineNativeMethods.RackDevSetChainTriggerNote(_handle, trackId, deviceIndex, chain, note); }

    public int RackDevChainCount(int trackId, int deviceIndex)
    { ThrowIfDisposed(); return EngineNativeMethods.RackDevChainCount(_handle, trackId, deviceIndex); }

    public int RackDevAddChain(int trackId, int deviceIndex, int instKind)
    { ThrowIfDisposed(); return EngineNativeMethods.RackDevAddChain(_handle, trackId, deviceIndex, instKind); }

    public bool RackDevRemoveChain(int trackId, int deviceIndex, int chain)
    { ThrowIfDisposed(); return EngineNativeMethods.RackDevRemoveChain(_handle, trackId, deviceIndex, chain) != 0; }

    public bool RackDevSetChainInstrument(int trackId, int deviceIndex, int chain, int instKind)
    { ThrowIfDisposed(); return EngineNativeMethods.RackDevSetChainInstrument(_handle, trackId, deviceIndex, chain, instKind) != 0; }

    public int RackDevChainInstrumentKind(int trackId, int deviceIndex, int chain)
    { ThrowIfDisposed(); return EngineNativeMethods.RackDevChainInstrumentKind(_handle, trackId, deviceIndex, chain); }

    public string RackDevChainInstrumentName(int trackId, int deviceIndex, int chain)
    { ThrowIfDisposed(); return Marshal.PtrToStringUTF8(EngineNativeMethods.RackDevChainInstrumentName(_handle, trackId, deviceIndex, chain)) ?? ""; }

    public int RackDevChainInstrumentParamCount(int trackId, int deviceIndex, int chain)
    { ThrowIfDisposed(); return EngineNativeMethods.RackDevChainInstrumentParamCount(_handle, trackId, deviceIndex, chain); }

    public string RackDevChainInstrumentParamName(int trackId, int deviceIndex, int chain, int param)
    { ThrowIfDisposed(); return Marshal.PtrToStringUTF8(EngineNativeMethods.RackDevChainInstrumentParamName(_handle, trackId, deviceIndex, chain, param)) ?? ""; }

    public float RackDevChainInstrumentParamGet(int trackId, int deviceIndex, int chain, int param)
    { ThrowIfDisposed(); return EngineNativeMethods.RackDevChainInstrumentParamGet(_handle, trackId, deviceIndex, chain, param); }

    public void RackDevChainInstrumentParamSet(int trackId, int deviceIndex, int chain, int param, float normalized)
    { ThrowIfDisposed(); EngineNativeMethods.RackDevChainInstrumentParamSet(_handle, trackId, deviceIndex, chain, param, normalized); }

    public int RackDevChainDeviceCount(int trackId, int deviceIndex, int chain)
    { ThrowIfDisposed(); return EngineNativeMethods.RackDevChainDeviceCount(_handle, trackId, deviceIndex, chain); }

    public int RackDevAddChainDevice(int trackId, int deviceIndex, int chain, int deviceKind)
    { ThrowIfDisposed(); return EngineNativeMethods.RackDevAddChainDevice(_handle, trackId, deviceIndex, chain, deviceKind); }

    public bool RackDevRemoveChainDevice(int trackId, int deviceIndex, int chain, int dev)
    { ThrowIfDisposed(); return EngineNativeMethods.RackDevRemoveChainDevice(_handle, trackId, deviceIndex, chain, dev) != 0; }

    public bool RackDevMoveChainDevice(int trackId, int deviceIndex, int chain, int fromIndex, int toIndex)
    { ThrowIfDisposed(); return EngineNativeMethods.RackDevMoveChainDevice(_handle, trackId, deviceIndex, chain, fromIndex, toIndex) != 0; }

    public string RackDevChainDeviceName(int trackId, int deviceIndex, int chain, int dev)
    { ThrowIfDisposed(); return Marshal.PtrToStringUTF8(EngineNativeMethods.RackDevChainDeviceName(_handle, trackId, deviceIndex, chain, dev)) ?? ""; }

    public int RackDevChainDeviceBuiltinKind(int trackId, int deviceIndex, int chain, int dev)
    { ThrowIfDisposed(); return EngineNativeMethods.RackDevChainDeviceBuiltinKind(_handle, trackId, deviceIndex, chain, dev); }

    public void RackDevOpenChainDeviceEditor(int trackId, int deviceIndex, int chain, int dev)
    { ThrowIfDisposed(); EngineNativeMethods.RackDevOpenChainDeviceEditor(_handle, trackId, deviceIndex, chain, dev); }

    public int RackDevChainDeviceParamCount(int trackId, int deviceIndex, int chain, int dev)
    { ThrowIfDisposed(); return EngineNativeMethods.RackDevChainDeviceParamCount(_handle, trackId, deviceIndex, chain, dev); }

    public string RackDevChainDeviceParamName(int trackId, int deviceIndex, int chain, int dev, int param)
    { ThrowIfDisposed(); return Marshal.PtrToStringUTF8(EngineNativeMethods.RackDevChainDeviceParamName(_handle, trackId, deviceIndex, chain, dev, param)) ?? ""; }

    public float RackDevChainDeviceParamMin(int trackId, int deviceIndex, int chain, int dev, int param)
    { ThrowIfDisposed(); return EngineNativeMethods.RackDevChainDeviceParamMin(_handle, trackId, deviceIndex, chain, dev, param); }

    public float RackDevChainDeviceParamMax(int trackId, int deviceIndex, int chain, int dev, int param)
    { ThrowIfDisposed(); return EngineNativeMethods.RackDevChainDeviceParamMax(_handle, trackId, deviceIndex, chain, dev, param); }

    public float RackDevChainDeviceParamGet(int trackId, int deviceIndex, int chain, int dev, int param)
    { ThrowIfDisposed(); return EngineNativeMethods.RackDevChainDeviceParamGet(_handle, trackId, deviceIndex, chain, dev, param); }

    public void RackDevChainDeviceParamSet(int trackId, int deviceIndex, int chain, int dev, int param, float value)
    { ThrowIfDisposed(); EngineNativeMethods.RackDevChainDeviceParamSet(_handle, trackId, deviceIndex, chain, dev, param, value); }

    public void RackDevSetChainDeviceBypassed(int trackId, int deviceIndex, int chain, int dev, bool bypassed)
    { ThrowIfDisposed(); EngineNativeMethods.RackDevSetChainDeviceBypassed(_handle, trackId, deviceIndex, chain, dev, bypassed ? 1 : 0); }

    public bool RackDevChainDeviceBypassed(int trackId, int deviceIndex, int chain, int dev)
    { ThrowIfDisposed(); return EngineNativeMethods.RackDevChainDeviceBypassed(_handle, trackId, deviceIndex, chain, dev) != 0; }

    public float RackDevChainDeviceGainReduction(int trackId, int deviceIndex, int chain, int dev)
    { ThrowIfDisposed(); return EngineNativeMethods.RackDevChainDeviceGainReduction(_handle, trackId, deviceIndex, chain, dev); }
    public int RackDevChainDeviceScope(int trackId, int deviceIndex, int chain, int dev, float[] outSamples, int maxSamples)
    { ThrowIfDisposed(); return EngineNativeMethods.RackDevChainDeviceScope(_handle, trackId, deviceIndex, chain, dev, outSamples, maxSamples); }
    public int RackDevChainDeviceLayerWave(int trackId, int deviceIndex, int chain, int dev, int layer, float[] outSamples, int maxSamples)
    { ThrowIfDisposed(); return EngineNativeMethods.RackDevChainDeviceLayerWave(_handle, trackId, deviceIndex, chain, dev, layer, outSamples, maxSamples); }
    public void RackDevChainDeviceAction(int trackId, int deviceIndex, int chain, int dev, int id, int iarg, float farg)
    { ThrowIfDisposed(); EngineNativeMethods.RackDevChainDeviceAction(_handle, trackId, deviceIndex, chain, dev, id, iarg, farg); }
    public string RackDevChainDeviceText(int trackId, int deviceIndex, int chain, int dev, int id)
    {
        ThrowIfDisposed();
        int n = EngineNativeMethods.RackDevChainDeviceText(_handle, trackId, deviceIndex, chain, dev, id, null, 0);
        if (n <= 0) return "";
        var buf = new byte[n + 1];
        EngineNativeMethods.RackDevChainDeviceText(_handle, trackId, deviceIndex, chain, dev, id, buf, buf.Length);
        return System.Text.Encoding.UTF8.GetString(buf, 0, n);
    }

    public void RackDevSetChainGain(int trackId, int deviceIndex, int chain, float v)
    { ThrowIfDisposed(); EngineNativeMethods.RackDevSetChainGain(_handle, trackId, deviceIndex, chain, v); }

    public void RackDevSetChainPan(int trackId, int deviceIndex, int chain, float v)
    { ThrowIfDisposed(); EngineNativeMethods.RackDevSetChainPan(_handle, trackId, deviceIndex, chain, v); }

    public void RackDevSetChainMute(int trackId, int deviceIndex, int chain, bool mute)
    { ThrowIfDisposed(); EngineNativeMethods.RackDevSetChainMute(_handle, trackId, deviceIndex, chain, mute ? 1 : 0); }

    public void RackDevSetChainSolo(int trackId, int deviceIndex, int chain, bool solo)
    { ThrowIfDisposed(); EngineNativeMethods.RackDevSetChainSolo(_handle, trackId, deviceIndex, chain, solo ? 1 : 0); }

    public float RackDevChainGain(int trackId, int deviceIndex, int chain)
    { ThrowIfDisposed(); return EngineNativeMethods.RackDevChainGain(_handle, trackId, deviceIndex, chain); }

    public float RackDevChainPan(int trackId, int deviceIndex, int chain)
    { ThrowIfDisposed(); return EngineNativeMethods.RackDevChainPan(_handle, trackId, deviceIndex, chain); }

    public bool RackDevChainMute(int trackId, int deviceIndex, int chain)
    { ThrowIfDisposed(); return EngineNativeMethods.RackDevChainMute(_handle, trackId, deviceIndex, chain) != 0; }

    public bool RackDevChainSolo(int trackId, int deviceIndex, int chain)
    { ThrowIfDisposed(); return EngineNativeMethods.RackDevChainSolo(_handle, trackId, deviceIndex, chain) != 0; }

    public float RackDevMacroGet(int trackId, int deviceIndex, int macro)
    { ThrowIfDisposed(); return EngineNativeMethods.RackDevMacroGet(_handle, trackId, deviceIndex, macro); }

    public void RackDevMacroSet(int trackId, int deviceIndex, int macro, float v)
    { ThrowIfDisposed(); EngineNativeMethods.RackDevMacroSet(_handle, trackId, deviceIndex, macro, v); }

    public int RackDevAddMacroMapping(int trackId, int deviceIndex, int macro, int chain, int targetDevice, int paramIndex, float rangeMin, float rangeMax)
    { ThrowIfDisposed(); return EngineNativeMethods.RackDevAddMacroMapping(_handle, trackId, deviceIndex, macro, chain, targetDevice, paramIndex, rangeMin, rangeMax); }

    public int RackDevMappingCount(int trackId, int deviceIndex)
    { ThrowIfDisposed(); return EngineNativeMethods.RackDevMappingCount(_handle, trackId, deviceIndex); }

    public bool RackDevTryGetMapping(int trackId, int deviceIndex, int index, out RackMacroMapping mapping)
    {
        ThrowIfDisposed();
        int ok = EngineNativeMethods.RackDevMappingInfo(_handle, trackId, deviceIndex, index,
            out int macro, out int chain, out int dev, out int param, out float lo, out float hi);
        mapping = new RackMacroMapping(macro, chain, dev, param, lo, hi);
        return ok != 0;
    }

    public bool RackDevRemoveMapping(int trackId, int deviceIndex, int index)
    { ThrowIfDisposed(); return EngineNativeMethods.RackDevRemoveMapping(_handle, trackId, deviceIndex, index) != 0; }

    // ---- Audio Effect Rack: rack-out, routing, meter, zone, macro-name, mapping edit ----
    public float RackDevChainMeter(int trackId, int deviceIndex, int chain)
    { ThrowIfDisposed(); return EngineNativeMethods.RackDevChainMeter(_handle, trackId, deviceIndex, chain); }
    public void RackDevChainZone(int trackId, int deviceIndex, int chain, out int velLo, out int velHi)
    { ThrowIfDisposed(); EngineNativeMethods.RackDevChainZone(_handle, trackId, deviceIndex, chain, out velLo, out velHi); }
    public void RackDevSetChainZone(int trackId, int deviceIndex, int chain, int velLo, int velHi)
    { ThrowIfDisposed(); EngineNativeMethods.RackDevSetChainZone(_handle, trackId, deviceIndex, chain, velLo, velHi); }
    public string RackDevMacroName(int trackId, int deviceIndex, int macro)
    { ThrowIfDisposed(); return Marshal.PtrToStringUTF8(EngineNativeMethods.RackDevMacroName(_handle, trackId, deviceIndex, macro)) ?? ""; }
    public void RackDevSetMacroName(int trackId, int deviceIndex, int macro, string name)
    { ThrowIfDisposed(); EngineNativeMethods.RackDevSetMacroName(_handle, trackId, deviceIndex, macro, name); }
    public bool RackDevSetMappingRange(int trackId, int deviceIndex, int index, float rangeMin, float rangeMax)
    { ThrowIfDisposed(); return EngineNativeMethods.RackDevSetMappingRange(_handle, trackId, deviceIndex, index, rangeMin, rangeMax) != 0; }
    public int RackDevMappingCurve(int trackId, int deviceIndex, int index)
    { ThrowIfDisposed(); return EngineNativeMethods.RackDevMappingCurve(_handle, trackId, deviceIndex, index); }
    public bool RackDevSetMappingCurve(int trackId, int deviceIndex, int index, int curve)
    { ThrowIfDisposed(); return EngineNativeMethods.RackDevSetMappingCurve(_handle, trackId, deviceIndex, index, curve) != 0; }
    public float RackDevVolume(int trackId, int deviceIndex)
    { ThrowIfDisposed(); return EngineNativeMethods.RackDevVolume(_handle, trackId, deviceIndex); }
    public void RackDevSetVolume(int trackId, int deviceIndex, float v)
    { ThrowIfDisposed(); EngineNativeMethods.RackDevSetVolume(_handle, trackId, deviceIndex, v); }
    public int RackDevMode(int trackId, int deviceIndex)
    { ThrowIfDisposed(); return EngineNativeMethods.RackDevMode(_handle, trackId, deviceIndex); }
    public void RackDevSetMode(int trackId, int deviceIndex, int mode)
    { ThrowIfDisposed(); EngineNativeMethods.RackDevSetMode(_handle, trackId, deviceIndex, mode); }

    /// <summary>Copies an Audio Effect Rack chain after itself (devices, controls, its mappings); the new index or &lt;0.</summary>
    public int RackDevDuplicateChain(int trackId, int deviceIndex, int chain)
    { ThrowIfDisposed(); return EngineNativeMethods.RackDevDuplicateChain(_handle, trackId, deviceIndex, chain); }

    public bool RackDevChainGrainSetSample(int trackId, int deviceIndex, int chain, string path, int rootNote = 60)
    {
        ThrowIfDisposed();
        bool ok = EngineNativeMethods.RackDevChainGrainSetSample(_handle, trackId, deviceIndex, chain, path, rootNote) == 0;
        if (ok && RackDevChainGrainInfo(trackId, deviceIndex, chain, out var info)) RememberSampleName(info.SampleId, path, keepBundleCopy: true);
        return ok;
    }
    public bool RackDevChainGrainInfo(int trackId, int deviceIndex, int chain, out NotaSamplerInfo info)
    { ThrowIfDisposed(); return LegacyWireConversions.RackDevChainGrainInfo(_handle, trackId, deviceIndex, chain, out info) != 0; }

    public long RackDevChainId(int trackId, int deviceIndex, int chain)
    { ThrowIfDisposed(); return EngineNativeMethods.RackDevChainId(_handle, trackId, deviceIndex, chain); }

    public bool RackDevCheckpoint(int trackId, int deviceIndex)
    { ThrowIfDisposed(); return EngineNativeMethods.RackDevCheckpoint(_handle, trackId, deviceIndex) != 0; }

    public bool RackDevChainDeviceCopy(int trackId, int deviceIndex, int chain, int index)
    { ThrowIfDisposed(); return EngineNativeMethods.RackDevChainDeviceCopy(_handle, trackId, deviceIndex, chain, index) != 0; }

    public bool RackDevChainMidiCopy(int trackId, int deviceIndex, int chain, int index)
    { ThrowIfDisposed(); return EngineNativeMethods.RackDevChainMidiCopy(_handle, trackId, deviceIndex, chain, index) != 0; }

    public int RackDevChainDevicePaste(int trackId, int deviceIndex, int chain, int atIndex)
    { ThrowIfDisposed(); return EngineNativeMethods.RackDevChainDevicePaste(_handle, trackId, deviceIndex, chain, atIndex); }

    public int RackDevChainMidiPaste(int trackId, int deviceIndex, int chain, int atIndex)
    { ThrowIfDisposed(); return EngineNativeMethods.RackDevChainMidiPaste(_handle, trackId, deviceIndex, chain, atIndex); }
    public int RackDevChainPasteDevices(int trackId, int deviceIndex, int chain, int midiAt, int fxAt, out int skipped, out int firstMidi, out int firstFx)
    { ThrowIfDisposed(); return EngineNativeMethods.RackDevChainPasteDevices(_handle, trackId, deviceIndex, chain, midiAt, fxAt, out skipped, out firstMidi, out firstFx); }

    public int RackDevChainDeviceDuplicate(int trackId, int deviceIndex, int chain, int index)
    { ThrowIfDisposed(); return EngineNativeMethods.RackDevChainDeviceDuplicate(_handle, trackId, deviceIndex, chain, index); }

    public int RackDevChainMidiDuplicate(int trackId, int deviceIndex, int chain, int index)
    { ThrowIfDisposed(); return EngineNativeMethods.RackDevChainMidiDuplicate(_handle, trackId, deviceIndex, chain, index); }

    public int RackDevChainDeviceMoveTo(int trackId, int deviceIndex, int chain, int index, int toChain)
    { ThrowIfDisposed(); return EngineNativeMethods.RackDevChainDeviceMoveTo(_handle, trackId, deviceIndex, chain, index, toChain); }

    public int RackDevChainMidiMoveTo(int trackId, int deviceIndex, int chain, int index, int toChain)
    { ThrowIfDisposed(); return EngineNativeMethods.RackDevChainMidiMoveTo(_handle, trackId, deviceIndex, chain, index, toChain); }
    public float RackDevDryWet(int trackId, int deviceIndex)
    { ThrowIfDisposed(); return EngineNativeMethods.RackDevDryWet(_handle, trackId, deviceIndex); }
    public void RackDevSetDryWet(int trackId, int deviceIndex, float v)
    { ThrowIfDisposed(); EngineNativeMethods.RackDevSetDryWet(_handle, trackId, deviceIndex, v); }
    public bool RackDevPdc(int trackId, int deviceIndex)
    { ThrowIfDisposed(); return EngineNativeMethods.RackDevPdc(_handle, trackId, deviceIndex) != 0; }
    public void RackDevSetPdc(int trackId, int deviceIndex, bool on)
    { ThrowIfDisposed(); EngineNativeMethods.RackDevSetPdc(_handle, trackId, deviceIndex, on ? 1 : 0); }
    public float RackDevChainSelect(int trackId, int deviceIndex)
    { ThrowIfDisposed(); return EngineNativeMethods.RackDevChainSelect(_handle, trackId, deviceIndex); }
    public void RackDevSetChainSelect(int trackId, int deviceIndex, float v)
    { ThrowIfDisposed(); EngineNativeMethods.RackDevSetChainSelect(_handle, trackId, deviceIndex, v); }
    public bool RackDevSelFollow(int trackId, int deviceIndex)
    { ThrowIfDisposed(); return EngineNativeMethods.RackDevSelFollow(_handle, trackId, deviceIndex) != 0; }
    public void RackDevSetSelFollow(int trackId, int deviceIndex, bool on)
    { ThrowIfDisposed(); EngineNativeMethods.RackDevSetSelFollow(_handle, trackId, deviceIndex, on ? 1 : 0); }
    public float RackDevLiveSelector(int trackId, int deviceIndex)
    { ThrowIfDisposed(); return EngineNativeMethods.RackDevLiveSelector(_handle, trackId, deviceIndex); }
}
