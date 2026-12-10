// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Runtime.InteropServices;

namespace Nota.Infrastructure;

public sealed partial class NotaEngine
{
    // --- Hosted plugins (M3-3) ---------------------------------------------

    /// <summary>Creates a new instrument track hosting catalog plugin <paramref name="catalogIndex"/>. Returns its id, or throws.</summary>
    public int AddPluginInstrumentTrack(int catalogIndex)
    {
        ThrowIfDisposed();
        int id = EngineNativeMethods.AddPluginInstrumentTrack(_handle, catalogIndex);
        if (id <= 0) throw new NotaEngineException("Failed to load plugin instrument.");
        return id;
    }

    /// <summary>Replaces an instrument track's instrument with a hosted plugin.</summary>
    public void SetTrackInstrumentPlugin(int trackId, int catalogIndex)
    {
        ThrowIfDisposed();
        Check(EngineNativeMethods.SetTrackInstrumentPlugin(_handle, trackId, catalogIndex));
    }

    /// <summary>Replaces an instrument track's instrument with a fresh built-in synth. Returns
    /// false for Racks / unknown kinds or non-instrument tracks (caller adds a new track instead).</summary>
    public bool SetTrackBuiltinInstrument(int trackId, int kind)
    {
        ThrowIfDisposed();
        return EngineNativeMethods.SetTrackBuiltinInstrument(_handle, trackId, kind) == EngineResult.Ok;
    }

    /// <summary>Copies an audio clip's played region down-mixed to mono (offline audio→MIDI
    /// analysis). Pass null to query the frame count; else fills up to <paramref name="outOrNull"/>.
    /// Returns the frame count. <paramref name="sr"/> receives the sample's source sample rate.</summary>
    public int GetClipAudioMono(int trackId, int clipIndex, float[]? outOrNull, out double sr)
    {
        ThrowIfDisposed();
        return EngineNativeMethods.ClipAudioMono(_handle, trackId, clipIndex, outOrNull, outOrNull?.Length ?? 0, out sr);
    }

    /// <summary>Appends a hosted effect plugin to a track's device chain. Returns the device index, or -1.
    /// The device is there at once; its plug-in is still loading (<see cref="DevicePluginLoadState"/>).</summary>
    public int AddTrackEffectPlugin(int trackId, int catalogIndex)
    {
        ThrowIfDisposed();
        return EngineNativeMethods.AddTrackEffectPlugin(_handle, trackId, catalogIndex);
    }

    // --- hosted plug-ins load after they are inserted (#979, specs/113) ----------

    /// <inheritdoc />
    public int ServicePluginLoads() { ThrowIfDisposed(); return _engine.ServicePluginLoads(); }

    /// <inheritdoc />
    public int WaitPluginLoads(int timeoutMs) { ThrowIfDisposed(); return _engine.WaitForPluginLoads(timeoutMs); }

    /// <inheritdoc />
    public PluginLoadState DevicePluginLoadState(int trackId, int deviceIndex)
    { ThrowIfDisposed(); return (PluginLoadState)EngineNativeMethods.DevicePluginLoadState(_handle, trackId, deviceIndex); }

    /// <inheritdoc />
    public PluginLoadReason DevicePluginLoadReasonCode(int trackId, int deviceIndex)
    { ThrowIfDisposed(); return (PluginLoadReason)EngineNativeMethods.DevicePluginLoadReasonCode(_handle, trackId, deviceIndex); }

    /// <inheritdoc />
    public string DevicePluginLoadReasonArg(int trackId, int deviceIndex)
    { ThrowIfDisposed(); return Marshal.PtrToStringUTF8(EngineNativeMethods.DevicePluginLoadReasonArg(_handle, trackId, deviceIndex)) ?? ""; }

    /// <inheritdoc />
    public bool DevicePluginLoadAction(int trackId, int deviceIndex, PluginLoadAction action)
    { ThrowIfDisposed(); return EngineNativeMethods.DevicePluginLoadAction(_handle, trackId, deviceIndex, (int)action) == EngineResult.Ok; }

    /// <summary>Project open: inside the scope a plug-in that froze Nota last time isn't loaded
    /// (it comes up "couldn't load", with Try again). Process-wide; pair every true with a false.</summary>
    public static void PluginAutoloadScope(bool on) => EngineNativeMethods.PluginHostAutoloadScope(on ? 1 : 0);

    /// <summary>The plug-in that was loading when Nota last ended (it froze Nota) — once, then empty.</summary>
    public static string TakeFrozenPluginNotice() => Marshal.PtrToStringUTF8(EngineNativeMethods.PluginHostFrozenNotice()) ?? "";

    /// <summary>Number of insert effects on a track's device chain.</summary>
    public int TrackDeviceCount(int trackId)
    {
        ThrowIfDisposed();
        return EngineNativeMethods.TrackDeviceCount(_handle, trackId);
    }

    // --- Built-in devices + params (M4-4/5) --------------------------------

    /// <summary>Appends a built-in device (0=EQ, 1=Compressor, 2=Reverb, 3=Delay, 4=Utility, 5=Rack, 6=Amp). Returns device index, or -1.</summary>
    public int AddBuiltinDevice(int trackId, int kind)
    { ThrowIfDisposed(); return EngineNativeMethods.AddBuiltinDevice(_handle, trackId, kind); }

    /// <summary>Reorders a device within the track chain.</summary>
    public void MoveDevice(int trackId, int fromIndex, int toIndex)
    { ThrowIfDisposed(); Check(EngineNativeMethods.MoveDevice(_handle, trackId, fromIndex, toIndex)); }

    /// <summary>Removes a device from the track chain.</summary>
    public void RemoveDevice(int trackId, int deviceIndex)
    { ThrowIfDisposed(); Check(EngineNativeMethods.RemoveDevice(_handle, trackId, deviceIndex)); }

    /// <summary>Copies a full clone of an audio effect to the engine's device clipboard (#238).</summary>
    public bool CopyDevice(int trackId, int deviceIndex)
    { ThrowIfDisposed(); return EngineNativeMethods.CopyDevice(_handle, trackId, deviceIndex) == EngineResult.Ok; }

    /// <summary>Copies a full clone of a MIDI effect to the engine's device clipboard.</summary>
    public bool CopyMidiEffect(int trackId, int index)
    { ThrowIfDisposed(); return EngineNativeMethods.CopyMidiEffect(_handle, trackId, index) == EngineResult.Ok; }

    /// <summary>0 = empty, 1 = an audio effect, 2 = a MIDI effect.</summary>
    public int DeviceClipboardKind() { ThrowIfDisposed(); return EngineNativeMethods.DeviceClipboardKind(_handle); }

    /// <summary>True when the clipboard holds an audio effect keyed from another track.</summary>
    public bool DeviceClipboardSidechain() { ThrowIfDisposed(); return EngineNativeMethods.DeviceClipboardSidechain(_handle) != 0; }

    /// <summary>Inserts a clone of the copied audio effect at atIndex (-1 = end), one undo step. New index or -1.</summary>
    public int PasteDevice(int trackId, int atIndex)
    { ThrowIfDisposed(); return EngineNativeMethods.PasteDevice(_handle, trackId, atIndex); }

    /// <summary>Inserts a clone of the copied MIDI effect at atIndex (-1 = end), one undo step. New index or -1.</summary>
    public int PasteMidiEffect(int trackId, int atIndex)
    { ThrowIfDisposed(); return EngineNativeMethods.PasteMidiEffect(_handle, trackId, atIndex); }
    public int DuplicateDevice(int trackId, int deviceIndex)
    { ThrowIfDisposed(); return EngineNativeMethods.DuplicateDevice(_handle, trackId, deviceIndex); }
    public int DuplicateMidiEffect(int trackId, int index)
    { ThrowIfDisposed(); return EngineNativeMethods.DuplicateMidiEffect(_handle, trackId, index); }

    /// <summary>The track's instrument on the device clipboard (specs/043), a full clone.</summary>
    public bool CopyInstrument(int trackId)
    { ThrowIfDisposed(); return EngineNativeMethods.CopyInstrument(_handle, trackId) == 1; }
    /// <summary>Replaces the track's instrument with a clone of the copied one, one undo step.
    /// 0 done, -1 nothing to paste, -2 not an instrument track, -3 the clone failed.</summary>
    public int PasteInstrument(int trackId)
    { ThrowIfDisposed(); return EngineNativeMethods.PasteInstrument(_handle, trackId); }
    /// <summary>Moves (or copies) a device to another track in one undo step (specs/043). The new
    /// index (0 for the instrument), -1 bad address, -2 the target can't take it, -3 the clone failed.</summary>
    public int TransferDevice(int srcTrackId, DeviceFamily family, int index, int dstTrackId, int atIndex, bool keepSource, out TransferFlags flags)
    {
        ThrowIfDisposed();
        int r = EngineNativeMethods.TransferDevice(_handle, srcTrackId, (int)family, index, dstTrackId, atIndex, keepSource ? 1 : 0, out int f);
        flags = (TransferFlags)f;
        return r;
    }

    /// <summary>Wraps an audio effect in a new Audio Effect Rack in its place (#257). The rack's index, or -1.</summary>
    public int WrapDeviceInRack(int trackId, int deviceIndex)
    { ThrowIfDisposed(); return EngineNativeMethods.WrapDeviceInRack(_handle, trackId, deviceIndex); }

    /// <summary>Replaces a one-chain Audio Effect Rack with its chain's devices. Their count, or -1.</summary>
    public int UnwrapRack(int trackId, int deviceIndex)
    { ThrowIfDisposed(); return EngineNativeMethods.UnwrapRack(_handle, trackId, deviceIndex); }

    public int GroupDevices(int trackId, int midiFirst, int midiCount, bool withInstrument, int fxFirst, int fxCount)
    { ThrowIfDisposed(); return EngineNativeMethods.GroupDevices(_handle, trackId, midiFirst, midiCount, withInstrument ? 1 : 0, fxFirst, fxCount); }

    public int UngroupRack(int trackId, DeviceFamily family, int index, out UngroupDropped dropped)
    {
        ThrowIfDisposed();
        int r = EngineNativeMethods.UngroupRack(_handle, trackId, (int)family, index, out int d);
        dropped = (UngroupDropped)d;
        return r;
    }

    public int CopyDevices(int trackId, int[] midiIndices, bool withInstrument, int[] fxIndices)
    { ThrowIfDisposed(); return EngineNativeMethods.CopyDevices(_handle, trackId, midiIndices, midiIndices.Length, withInstrument ? 1 : 0, fxIndices, fxIndices.Length); }

    public int DeviceClipboardCount() { ThrowIfDisposed(); return EngineNativeMethods.DeviceClipboardCount(_handle); }

    public int PasteDevices(int trackId, int midiAt, int fxAt, out int skipped)
    { ThrowIfDisposed(); return EngineNativeMethods.PasteDevices(_handle, trackId, midiAt, fxAt, out skipped); }

    public string DeviceName(int trackId, int deviceIndex)
    { ThrowIfDisposed(); return Marshal.PtrToStringUTF8(EngineNativeMethods.DeviceName(_handle, trackId, deviceIndex)) ?? ""; }

    public int DeviceParamCount(int trackId, int deviceIndex)
    { ThrowIfDisposed(); return EngineNativeMethods.DeviceParamCount(_handle, trackId, deviceIndex); }

    public string DeviceParamName(int trackId, int deviceIndex, int paramIndex)
    { ThrowIfDisposed(); return Marshal.PtrToStringUTF8(EngineNativeMethods.DeviceParamName(_handle, trackId, deviceIndex, paramIndex)) ?? ""; }

    public float DeviceParamMin(int trackId, int deviceIndex, int paramIndex)
    { ThrowIfDisposed(); return EngineNativeMethods.DeviceParamMin(_handle, trackId, deviceIndex, paramIndex); }

    public float DeviceParamMax(int trackId, int deviceIndex, int paramIndex)
    { ThrowIfDisposed(); return EngineNativeMethods.DeviceParamMax(_handle, trackId, deviceIndex, paramIndex); }

    public float DeviceGetParam(int trackId, int deviceIndex, int paramIndex)
    { ThrowIfDisposed(); return EngineNativeMethods.DeviceGetParam(_handle, trackId, deviceIndex, paramIndex); }

    public void DeviceSetParam(int trackId, int deviceIndex, int paramIndex, float value)
    { ThrowIfDisposed(); Check(EngineNativeMethods.DeviceSetParam(_handle, trackId, deviceIndex, paramIndex, value)); }

    public float DeviceGainReduction(int trackId, int deviceIndex)
    { ThrowIfDisposed(); return EngineNativeMethods.DeviceGainReduction(_handle, trackId, deviceIndex); }

    public float DeviceParamDefault(int trackId, int deviceIndex, int paramIndex)
    { ThrowIfDisposed(); return EngineNativeMethods.DeviceParamDefault(_handle, trackId, deviceIndex, paramIndex); }

    public float BuiltinDeviceParamDefault(int kind, int paramIndex)
    { ThrowIfDisposed(); return EngineNativeMethods.BuiltinDeviceParamDefault(_handle, kind, paramIndex); }
    public DeviceParamFlags DeviceParamFlags(int trackId, int deviceIndex, int paramIndex)
    { ThrowIfDisposed(); return (DeviceParamFlags)EngineNativeMethods.DeviceParamFlags(_handle, trackId, deviceIndex, paramIndex); }
    public DeviceParamFlags BuiltinDeviceParamFlags(int kind, int paramIndex)
    { ThrowIfDisposed(); return (DeviceParamFlags)EngineNativeMethods.BuiltinDeviceParamFlags(_handle, kind, paramIndex); }
    public float InstrumentParamDefault(int trackId, int paramIndex)
    { ThrowIfDisposed(); return EngineNativeMethods.InstrumentParamDefault(_handle, trackId, paramIndex); }
    public float MidiEffectParamDefault(int trackId, int index, int paramIndex)
    { ThrowIfDisposed(); return EngineNativeMethods.MidiEffectParamDefault(_handle, trackId, index, paramIndex); }

    public int DeviceScope(int trackId, int deviceIndex, float[] outSamples, int maxSamples)
    { ThrowIfDisposed(); return EngineNativeMethods.DeviceScope(_handle, trackId, deviceIndex, outSamples, maxSamples); }

    /// <summary>Device-free self-test: the Reverb comb read stays inside its delay line at the wrap edge.</summary>
    public bool ReverbWrapSelfTest()
    { ThrowIfDisposed(); return EngineNativeMethods.ReverbWrapSelfTest(_handle) != 0; }

    public void DeviceAction(int trackId, int deviceIndex, int id, int iarg, float farg)
    { ThrowIfDisposed(); EngineNativeMethods.DeviceAction(_handle, trackId, deviceIndex, id, iarg, farg); }
    public int DeviceLayerWave(int trackId, int deviceIndex, int layer, float[] outSamples, int maxSamples)
    { ThrowIfDisposed(); return EngineNativeMethods.DeviceLayerWave(_handle, trackId, deviceIndex, layer, outSamples, maxSamples); }
    public byte[] DeviceGetState(int trackId, int deviceIndex)
    {
        ThrowIfDisposed();
        int n = EngineNativeMethods.DeviceGetState(_handle, trackId, deviceIndex, null, 0);
        if (n <= 0) return System.Array.Empty<byte>();
        var buf = new byte[n];
        EngineNativeMethods.DeviceGetState(_handle, trackId, deviceIndex, buf, n);
        return buf;
    }
    public void DeviceSetState(int trackId, int deviceIndex, byte[] data)
    { ThrowIfDisposed(); if (data is { Length: > 0 }) EngineNativeMethods.DeviceSetState(_handle, trackId, deviceIndex, data, data.Length); }
    public bool DeviceLoadFile(int trackId, int deviceIndex, string path)
    { ThrowIfDisposed(); return EngineNativeMethods.DeviceLoadFile(_handle, trackId, deviceIndex, path) == EngineResult.Ok; }
    public string DeviceText(int trackId, int deviceIndex, int id)
    {
        ThrowIfDisposed();
        int n = EngineNativeMethods.DeviceText(_handle, trackId, deviceIndex, id, null, 0);
        if (n <= 0) return "";
        var buf = new byte[n + 1];
        EngineNativeMethods.DeviceText(_handle, trackId, deviceIndex, id, buf, buf.Length);
        return System.Text.Encoding.UTF8.GetString(buf, 0, n);
    }
    public bool EqSetBandText(int trackId, int deviceIndex, int band, string label, string note)
    { ThrowIfDisposed(); return EngineNativeMethods.EqSetBandText(_handle, trackId, deviceIndex, band, label ?? "", note ?? "") != 0; }
    public string EqBandText(int trackId, int deviceIndex, int band, int which)
    {
        ThrowIfDisposed();
        int n = EngineNativeMethods.EqBandText(_handle, trackId, deviceIndex, band, which, null, 0);
        if (n <= 0) return "";
        var buf = new byte[n + 1];
        EngineNativeMethods.EqBandText(_handle, trackId, deviceIndex, band, which, buf, buf.Length);
        return System.Text.Encoding.UTF8.GetString(buf, 0, n);
    }

    // --- MIDI effects ---
    public int AddMidiEffect(int trackId, int kind) { ThrowIfDisposed(); return EngineNativeMethods.AddMidiEffect(_handle, trackId, kind); }
    public int TrackMidiEffectCount(int trackId) { ThrowIfDisposed(); return EngineNativeMethods.TrackMidiEffectCount(_handle, trackId); }
    public void MoveMidiEffect(int trackId, int fromIndex, int toIndex) { ThrowIfDisposed(); EngineNativeMethods.MoveMidiEffect(_handle, trackId, fromIndex, toIndex); }
    public void RemoveMidiEffect(int trackId, int index) { ThrowIfDisposed(); EngineNativeMethods.RemoveMidiEffect(_handle, trackId, index); }
    public int MidiEffectKind(int trackId, int index) { ThrowIfDisposed(); return EngineNativeMethods.MidiEffectKind(_handle, trackId, index); }
    public int MidiEffectLastIn(int trackId, int index) { ThrowIfDisposed(); return EngineNativeMethods.MidiEffectLastIn(_handle, trackId, index); }
    public int MidiEffectLastOut(int trackId, int index) { ThrowIfDisposed(); return EngineNativeMethods.MidiEffectLastOut(_handle, trackId, index); }
    public int MidiEffectScope(int trackId, int index, float[] outv) { ThrowIfDisposed(); return EngineNativeMethods.MidiEffectScope(_handle, trackId, index, outv, outv.Length); }
    public void MidiEffectCommand(int trackId, int index, int cmd) { ThrowIfDisposed(); EngineNativeMethods.MidiEffectCommand(_handle, trackId, index, cmd); }

    /// <summary>A MIDI effect's opaque state blob (the MIDI Effect Rack: its whole structure); empty for params-only effects.</summary>
    public byte[] MidiEffectGetState(int trackId, int index)
    {
        ThrowIfDisposed();
        int size = EngineNativeMethods.MidiEffectGetState(_handle, trackId, index, null, 0);
        if (size <= 0) return Array.Empty<byte>();
        var buf = new byte[size];
        EngineNativeMethods.MidiEffectGetState(_handle, trackId, index, buf, size);
        return buf;
    }

    /// <summary>Restores a MIDI effect's state blob; checkpoint makes it one undo step. False if it couldn't be applied.</summary>
    public bool MidiEffectSetState(int trackId, int index, byte[] data, bool checkpoint)
    {
        ThrowIfDisposed();
        return data.Length > 0 && EngineNativeMethods.MidiEffectSetState(_handle, trackId, index, data, data.Length, checkpoint ? 1 : 0) == EngineResult.Ok;
    }
    public string MidiEffectName(int trackId, int index) { ThrowIfDisposed(); return Marshal.PtrToStringUTF8(EngineNativeMethods.MidiEffectName(_handle, trackId, index)) ?? ""; }
    public int MidiEffectParamCount(int trackId, int index) { ThrowIfDisposed(); return EngineNativeMethods.MidiEffectParamCount(_handle, trackId, index); }
    public string MidiEffectParamName(int trackId, int index, int paramIndex) { ThrowIfDisposed(); return Marshal.PtrToStringUTF8(EngineNativeMethods.MidiEffectParamName(_handle, trackId, index, paramIndex)) ?? ""; }
    public float MidiEffectParamMin(int trackId, int index, int paramIndex) { ThrowIfDisposed(); return EngineNativeMethods.MidiEffectParamMin(_handle, trackId, index, paramIndex); }
    public float MidiEffectParamMax(int trackId, int index, int paramIndex) { ThrowIfDisposed(); return EngineNativeMethods.MidiEffectParamMax(_handle, trackId, index, paramIndex); }
    public float MidiEffectGetParam(int trackId, int index, int paramIndex) { ThrowIfDisposed(); return EngineNativeMethods.MidiEffectGetParam(_handle, trackId, index, paramIndex); }
    public void MidiEffectSetParam(int trackId, int index, int paramIndex, float value) { ThrowIfDisposed(); EngineNativeMethods.MidiEffectSetParam(_handle, trackId, index, paramIndex, value); }
    public void SetMidiEffectBypassed(int trackId, int index, bool bypassed) { ThrowIfDisposed(); EngineNativeMethods.MidiEffectSetBypassed(_handle, trackId, index, bypassed ? 1 : 0); }
    public bool MidiEffectBypassed(int trackId, int index) { ThrowIfDisposed(); return EngineNativeMethods.MidiEffectBypassed(_handle, trackId, index) != 0; }
    public void SetMidiEffectFolded(int trackId, int index, bool folded) { ThrowIfDisposed(); EngineNativeMethods.MidiEffectSetFolded(_handle, trackId, index, folded ? 1 : 0); }
    public bool MidiEffectFolded(int trackId, int index) { ThrowIfDisposed(); return EngineNativeMethods.MidiEffectFolded(_handle, trackId, index) != 0; }
    public void SetMidiEffectCcDest(int trackId, int index, int destDevice, int destParam) { ThrowIfDisposed(); EngineNativeMethods.MidiEffectSetCcDest(_handle, trackId, index, destDevice, destParam); }
    public void SetMidiEffectCcDepth(int trackId, int index, float depth) { ThrowIfDisposed(); EngineNativeMethods.MidiEffectSetCcDepth(_handle, trackId, index, depth); }
    public int MidiEffectCcDestDevice(int trackId, int index) { ThrowIfDisposed(); return EngineNativeMethods.MidiEffectCcDestDevice(_handle, trackId, index); }
    public int MidiEffectCcDestParam(int trackId, int index) { ThrowIfDisposed(); return EngineNativeMethods.MidiEffectCcDestParam(_handle, trackId, index); }
    public (int Chain, int Slot) MidiEffectCcDestPath(int trackId, int index)
    {
        ThrowIfDisposed();
        return EngineNativeMethods.MidiEffectCcDestPath(_handle, trackId, index, out int c, out int s) == 0 ? (c, s) : (-1, -1);
    }
    public bool SetMidiEffectCcDestPath(int trackId, int index, int chain, int slot)
    { ThrowIfDisposed(); return EngineNativeMethods.MidiEffectSetCcDestPath(_handle, trackId, index, chain, slot) == 0; }
    public NestedCcDest? RackChainMidiCcDest(int trackId, int rackAddress, int chain, int index)
    {
        ThrowIfDisposed();
        return EngineNativeMethods.RackChainMidiCcDest(_handle, trackId, rackAddress, chain, index, out int dev, out int dc, out int ds,
                                                 out int p, out float depth) == 0 ? new NestedCcDest(dev, dc, ds, p, depth) : null;
    }
    public bool RackChainMidiSetCcDest(int trackId, int rackAddress, int chain, int index, NestedCcDest dest)
    {
        ThrowIfDisposed();
        return EngineNativeMethods.RackChainMidiSetCcDest(_handle, trackId, rackAddress, chain, index, dest.Device, dest.Chain,
                                                    dest.Slot, dest.Param, dest.Depth) == 0;
    }
    public NestedSidechain? RackChainSidechain(int trackId, int rackAddress, int chain, int slot)
    {
        ThrowIfDisposed();
        return EngineNativeMethods.RackChainSidechain(_handle, trackId, rackAddress, chain, slot, out int src, out int pre,
                                                out float g, out float m) == 0 ? new NestedSidechain(src, pre != 0, g, m) : null;
    }
    public bool RackChainAcceptsSidechain(int trackId, int rackAddress, int chain, int slot)
    { ThrowIfDisposed(); return EngineNativeMethods.RackChainAcceptsSidechain(_handle, trackId, rackAddress, chain, slot) != 0; }
    public int RackChainSetSidechain(int trackId, int rackAddress, int chain, int slot, NestedSidechain sc)
    {
        ThrowIfDisposed();
        return EngineNativeMethods.RackChainSetSidechain(_handle, trackId, rackAddress, chain, slot, sc.SourceTrack, sc.TapPre ? 1 : 0,
                                                   sc.GainDb, sc.Mix);
    }
    public float MidiEffectCcDepth(int trackId, int index) { ThrowIfDisposed(); return EngineNativeMethods.MidiEffectCcDepth(_handle, trackId, index); }

    public void SetDeviceSidechainSource(int trackId, int deviceIndex, int sourceTrackId)
    { ThrowIfDisposed(); EngineNativeMethods.DeviceSetSidechainSource(_handle, trackId, deviceIndex, sourceTrackId); }

    public int DeviceSidechainSource(int trackId, int deviceIndex)
    { ThrowIfDisposed(); return EngineNativeMethods.DeviceSidechainSource(_handle, trackId, deviceIndex); }

    public bool DeviceAcceptsSidechain(int trackId, int deviceIndex)
    { ThrowIfDisposed(); return EngineNativeMethods.DeviceAcceptsSidechain(_handle, trackId, deviceIndex) != 0; }

    // Sidechain sub-sources (specs/050).
    public int TrackPartCount(int trackId) { ThrowIfDisposed(); return EngineNativeMethods.TrackPartCount(_handle, trackId); }
    public string TrackPartName(int trackId, int index)
    {
        ThrowIfDisposed();
        int n = EngineNativeMethods.TrackPartName(_handle, trackId, index, null, 0);
        if (n <= 0) return "";
        var buf = new byte[n + 1];
        EngineNativeMethods.TrackPartName(_handle, trackId, index, buf, buf.Length);
        return System.Text.Encoding.UTF8.GetString(buf, 0, n);
    }
    public int SetDeviceSidechainKey(int trackId, int deviceIndex, int sourceTrackId, int part)
    { ThrowIfDisposed(); return EngineNativeMethods.DeviceSetSidechainKey(_handle, trackId, deviceIndex, sourceTrackId, part); }
    public SidechainKey DeviceSidechainKey(int trackId, int deviceIndex)
    {
        ThrowIfDisposed();
        return EngineNativeMethods.DeviceSidechainKey(_handle, trackId, deviceIndex, out int src, out int part) == 0
            ? new SidechainKey(src, part) : SidechainKey.None;
    }
    public int SetInstrumentSidechainKey(int trackId, int sourceTrackId, int part)
    { ThrowIfDisposed(); return EngineNativeMethods.TrackSetInstrumentSidechainKey(_handle, trackId, sourceTrackId, part); }
    public SidechainKey InstrumentSidechainKey(int trackId)
    {
        ThrowIfDisposed();
        return EngineNativeMethods.TrackInstrumentSidechainKey(_handle, trackId, out int src, out int part) == 0
            ? new SidechainKey(src, part) : SidechainKey.None;
    }
    public int RackChainSidechainPart(int trackId, int rackAddress, int chain, int slot)
    {
        ThrowIfDisposed();
        return EngineNativeMethods.RackChainSidechainPart(_handle, trackId, rackAddress, chain, slot, out int part) == 0 ? part : SidechainKey.WholeTrack;
    }
    public int RackChainSetSidechainKey(int trackId, int rackAddress, int chain, int slot, NestedSidechain sc, int part)
    {
        ThrowIfDisposed();
        return EngineNativeMethods.RackChainSetSidechainKey(_handle, trackId, rackAddress, chain, slot, sc.SourceTrack, part,
                                                      sc.TapPre ? 1 : 0, sc.GainDb, sc.Mix);
    }
    public int RackChainSetSidechainPart(int trackId, int rackAddress, int chain, int slot, int part)
    { ThrowIfDisposed(); return EngineNativeMethods.RackChainSetSidechainPart(_handle, trackId, rackAddress, chain, slot, part); }
    public int SidechainRouteCapacity() { ThrowIfDisposed(); return EngineNativeMethods.SidechainRouteCapacity(_handle); }
    public int SidechainRoutesFree() { ThrowIfDisposed(); return EngineNativeMethods.SidechainRoutesFree(_handle); }
    public bool SidechainRouteInUse(int sourceTrackId, int part)
    { ThrowIfDisposed(); return EngineNativeMethods.SidechainRouteInUse(_handle, sourceTrackId, part) != 0; }

    public void SetInstrumentSidechainSource(int trackId, int sourceTrackId)
    { ThrowIfDisposed(); EngineNativeMethods.TrackSetInstrumentSidechainSource(_handle, trackId, sourceTrackId); }
    public int InstrumentSidechainSource(int trackId)
    { ThrowIfDisposed(); return EngineNativeMethods.TrackInstrumentSidechainSource(_handle, trackId); }
    public bool InstrumentAcceptsSidechain(int trackId)
    { ThrowIfDisposed(); return EngineNativeMethods.TrackInstrumentAcceptsSidechain(_handle, trackId) != 0; }

    public void SetDeviceSidechainGain(int trackId, int deviceIndex, float gainDb)
    { ThrowIfDisposed(); EngineNativeMethods.DeviceSetSidechainGain(_handle, trackId, deviceIndex, gainDb); }
    public float DeviceSidechainGain(int trackId, int deviceIndex)
    { ThrowIfDisposed(); return EngineNativeMethods.DeviceSidechainGain(_handle, trackId, deviceIndex); }

    public void SetDeviceSidechainMix(int trackId, int deviceIndex, float mix)
    { ThrowIfDisposed(); EngineNativeMethods.DeviceSetSidechainMix(_handle, trackId, deviceIndex, mix); }
    public float DeviceSidechainMix(int trackId, int deviceIndex)
    { ThrowIfDisposed(); return EngineNativeMethods.DeviceSidechainMix(_handle, trackId, deviceIndex); }

    public void SetDeviceSidechainTapPre(int trackId, int deviceIndex, bool pre)
    { ThrowIfDisposed(); EngineNativeMethods.DeviceSetSidechainTapPre(_handle, trackId, deviceIndex, pre ? 1 : 0); }
    public bool DeviceSidechainTapPre(int trackId, int deviceIndex)
    { ThrowIfDisposed(); return EngineNativeMethods.DeviceSidechainTapPre(_handle, trackId, deviceIndex) != 0; }

    /// <summary>Deterministic DSP self-test of the built-in EQ + Compressor. True if sane.</summary>
    public static bool FxSelfTest() => EngineNativeMethods.FxSelfTest() != 0;
    /// <summary>The EQ cards' spectrum analyzer over <paramref name="mono"/> on a fixed clock (a
    /// frame every <paramref name="hop"/> samples, <paramref name="dt"/> s apart), for tests:
    /// each frame's 256-point curve in dB.</summary>
    public static float[][] SpectrumAnalyzeOffline(float[] mono, double sampleRate, int hop, double dt, int maxFrames)
    {
        const int pts = 256;
        var flat = new float[maxFrames * pts];
        int n = EngineNativeMethods.SpectrumAnalyzeOffline(mono, mono.Length, sampleRate, hop, dt, flat, maxFrames);
        return Enumerable.Range(0, Math.Max(0, n)).Select(f => flat.AsSpan(f * pts, pts).ToArray()).ToArray();
    }

    /// <summary>Opens a hosted plugin's native GUI. deviceIndex &lt; 0 = the instrument.</summary>
    public void OpenPluginEditor(int trackId, int deviceIndex)
    {
        ThrowIfDisposed();
        Check(EngineNativeMethods.PluginOpenEditor(_handle, trackId, deviceIndex));
    }

    /// <summary>Hides a hosted plugin's native GUI.</summary>
    public void ClosePluginEditor(int trackId, int deviceIndex)
    {
        ThrowIfDisposed();
        Check(EngineNativeMethods.PluginCloseEditor(_handle, trackId, deviceIndex));
    }

    /// <summary>Whether a hosted plugin's native GUI is on screen.</summary>
    public bool PluginEditorIsOpen(int trackId, int deviceIndex)
    {
        ThrowIfDisposed();
        return EngineNativeMethods.PluginEditorIsOpen(_handle, trackId, deviceIndex) != 0;
    }

    public void SetEditorTypingKeys(int[] tokenChars)
    {
        ThrowIfDisposed();
        EngineNativeMethods.EditorKeysSetClaimed(tokenChars, tokenChars.Length);
    }

    /// <summary>Queues a key press / release as a plug-in editor window would (tests).</summary>
    public void PushEditorKey(int code, bool down)
    {
        ThrowIfDisposed();
        EngineNativeMethods.EditorKeysPush(code, down ? 1 : 0);
    }

    public int DrainEditorKeys(int[] tokenChars, byte[] down)
    {
        ThrowIfDisposed();
        return EngineNativeMethods.EditorKeysDrain(tokenChars, down, Math.Min(tokenChars.Length, down.Length));
    }

    /// <summary>Reads a hosted plugin's opaque state blob (for project save). Empty for built-ins.</summary>
    public byte[] GetPluginState(int trackId, int deviceIndex)
        => GetPluginState(trackId, deviceIndex, includeEditorPreviews: true);

    public byte[] GetPluginState(int trackId, int deviceIndex, bool includeEditorPreviews)
    {
        ThrowIfDisposed();
        int Read(byte[]? buffer, int capacity) => includeEditorPreviews
            ? EngineNativeMethods.PluginGetState(_handle, trackId, deviceIndex, buffer, capacity)
            : EngineNativeMethods.PluginGetStateWithoutPreviews(_handle, trackId, deviceIndex, buffer, capacity);
        int size = Read(null, 0);
        if (size <= 0) return Array.Empty<byte>();
        var buf = new byte[size];
        Read(buf, size);
        return buf;
    }

    /// <summary>Restores a hosted plugin's state from a previously saved blob.</summary>
    public void SetPluginState(int trackId, int deviceIndex, byte[] data)
    {
        ThrowIfDisposed();
        Check(EngineNativeMethods.PluginSetState(_handle, trackId, deviceIndex, data, data.Length));
    }

    /// <summary>The picture of a hosted plug-in's window taken when it was last hidden (JPEG,
    /// specs/046); empty when there is none.</summary>
    public byte[] GetPluginPreview(int trackId, int deviceIndex)
    {
        ThrowIfDisposed();
        int size = EngineNativeMethods.PluginPreviewGet(_handle, trackId, deviceIndex, null, 0);
        if (size <= 0) return Array.Empty<byte>();
        var buf = new byte[size];
        int got = EngineNativeMethods.PluginPreviewGet(_handle, trackId, deviceIndex, buf, size);
        return got == size ? buf : Array.Empty<byte>();   // replaced in between: next poll catches it
    }

    /// <summary>Replaces a device's editor preview (project load); empty clears it. False for an
    /// unknown device or an oversized blob — the card then just stays plain.</summary>
    public bool SetPluginPreview(int trackId, int deviceIndex, byte[] jpeg)
    {
        ThrowIfDisposed();
        return EngineNativeMethods.PluginPreviewSet(_handle, trackId, deviceIndex, jpeg.Length > 0 ? jpeg : null, jpeg.Length) == EngineResult.Ok;
    }

    /// <summary>Changes whenever the device's editor preview does; 0 = none.</summary>
    public int PluginPreviewSerial(int trackId, int deviceIndex)
    {
        ThrowIfDisposed();
        return EngineNativeMethods.PluginPreviewSerial(_handle, trackId, deviceIndex);
    }

    /// <summary>Bypasses (or re-enables) the effect at deviceIndex on a track.</summary>
    public void SetDeviceBypassed(int trackId, int deviceIndex, bool bypassed)
    {
        ThrowIfDisposed();
        Check(EngineNativeMethods.SetDeviceBypassed(_handle, trackId, deviceIndex, bypassed ? 1 : 0));
    }

    /// <summary>Whether the effect at deviceIndex is bypassed.</summary>
    public bool DeviceBypassed(int trackId, int deviceIndex)
    {
        ThrowIfDisposed();
        return EngineNativeMethods.DeviceBypassed(_handle, trackId, deviceIndex) != 0;
    }

    /// <summary>Configures auto-sleep policy for an instrument (-1) or insert device (>= 0).</summary>
    public void SetPluginSleepMode(int trackId, int deviceIndex, PluginSleepMode mode)
    {
        ThrowIfDisposed();
        Check(EngineNativeMethods.PluginSetSleepMode(_handle, trackId, deviceIndex, (int)mode));
    }

    /// <summary>Returns the current auto-sleep policy for an instrument (-1) or insert device (>= 0).</summary>
    public PluginSleepMode GetPluginSleepMode(int trackId, int deviceIndex)
    {
        ThrowIfDisposed();
        return (PluginSleepMode)EngineNativeMethods.PluginSleepMode(_handle, trackId, deviceIndex);
    }

    /// <summary>Folds (or unfolds) the device at deviceIndex in the Devices panel (specs/022);
    /// -1 = the instrument. A view flag, saved with the project.</summary>
    public void SetDeviceFolded(int trackId, int deviceIndex, bool folded)
    {
        ThrowIfDisposed();
        EngineNativeMethods.SetDeviceFolded(_handle, trackId, deviceIndex, folded ? 1 : 0);
    }

    /// <summary>Whether the device at deviceIndex (-1 = the instrument) is folded.</summary>
    public bool DeviceFolded(int trackId, int deviceIndex)
    {
        ThrowIfDisposed();
        return EngineNativeMethods.DeviceFolded(_handle, trackId, deviceIndex) != 0;
    }

    /// <summary>Total reported latency (samples) of a track's plugin chain (M3-7).</summary>
    public int TrackLatencySamples(int trackId)
    {
        ThrowIfDisposed();
        return EngineNativeMethods.TrackLatencySamples(_handle, trackId);
    }

    /// <summary>Deterministic self-test of the delay-compensation line. True if correct.</summary>
    public static bool PdcSelfTest() => EngineNativeMethods.PdcSelfTest() != 0;

    /// <summary>Verifies open plugin editors keep VST3/AU processing active without mutating SleepMode (0 = pass).</summary>
    public static int PluginEditorSleepSelfTest(int catalogIndex) => EngineNativeMethods.PluginEditorSleepSelfTest(catalogIndex);

    /// <summary>Instrument identity: 0=Synth, 1=Sampler, -1=plugin/unknown, -2=no instrument.</summary>
    public int TrackInstrumentKind(int trackId) { ThrowIfDisposed(); return EngineNativeMethods.TrackInstrumentKind(_handle, trackId); }
    public long TrackInstrumentId(int trackId) { ThrowIfDisposed(); return EngineNativeMethods.TrackInstrumentId(_handle, trackId); }
    public bool TrackInstrumentSupportsMpe(int trackId) { ThrowIfDisposed(); return EngineNativeMethods.TrackInstrumentSupportsMpe(_handle, trackId) != 0; }

    /// <summary>Built-in device kind (0=EQ,1=Comp,2=Reverb,3=Delay,4=Utility) or -1 for a plugin.</summary>
    public int TrackDeviceBuiltinKind(int trackId, int deviceIndex) { ThrowIfDisposed(); return EngineNativeMethods.TrackDeviceBuiltinKind(_handle, trackId, deviceIndex); }
    public long TrackDeviceId(int trackId, int deviceIndex) { ThrowIfDisposed(); return EngineNativeMethods.TrackDeviceId(_handle, trackId, deviceIndex); }

    /// <summary>Stable identifier of a track's plugin instrument (empty if it isn't a plugin, M7-6c).</summary>
    public string TrackInstrumentPluginId(int trackId) { ThrowIfDisposed(); return Marshal.PtrToStringUTF8(EngineNativeMethods.TrackInstrumentPluginId(_handle, trackId)) ?? ""; }

    /// <summary>Stable identifier of a track's plugin effect (empty if it isn't a plugin, M7-6c).</summary>
    public string TrackDevicePluginId(int trackId, int deviceIndex) { ThrowIfDisposed(); return Marshal.PtrToStringUTF8(EngineNativeMethods.TrackDevicePluginId(_handle, trackId, deviceIndex)) ?? ""; }

    // --- hosted-plugin parameters (M9-B). deviceIndex < 0 = the instrument. ---
    public int PluginParamCount(int trackId, int deviceIndex)
    { ThrowIfDisposed(); return EngineNativeMethods.PluginParamCount(_handle, trackId, deviceIndex); }
    /// <summary>Where a param index saved before Nota Twin's layout grew (#531) sits today;
    /// any other device's index comes back unchanged.</summary>
    public int PluginParamIndexFromV1(int trackId, int deviceIndex, int paramIndex)
    { ThrowIfDisposed(); return EngineNativeMethods.PluginParamIndexFromV1(_handle, trackId, deviceIndex, paramIndex); }
    public string PluginParamId(int trackId, int deviceIndex, int paramIndex)
    { ThrowIfDisposed(); return Marshal.PtrToStringUTF8(EngineNativeMethods.PluginParamId(_handle, trackId, deviceIndex, paramIndex)) ?? ""; }
    public string PluginParamName(int trackId, int deviceIndex, int paramIndex)
    { ThrowIfDisposed(); return Marshal.PtrToStringUTF8(EngineNativeMethods.PluginParamName(_handle, trackId, deviceIndex, paramIndex)) ?? ""; }
    public string PluginParamText(int trackId, int deviceIndex, int paramIndex)
    { ThrowIfDisposed(); return Marshal.PtrToStringUTF8(EngineNativeMethods.PluginParamText(_handle, trackId, deviceIndex, paramIndex)) ?? ""; }
    public int PluginParamSteps(int trackId, int deviceIndex, int paramIndex)
    { ThrowIfDisposed(); return EngineNativeMethods.PluginParamSteps(_handle, trackId, deviceIndex, paramIndex); }
    public string PluginParamStepText(int trackId, int deviceIndex, int paramIndex, int step)
    { ThrowIfDisposed(); return Marshal.PtrToStringUTF8(EngineNativeMethods.PluginParamStepText(_handle, trackId, deviceIndex, paramIndex, step)) ?? ""; }
    public float PluginParamDefault(int trackId, int deviceIndex, int paramIndex)
    { ThrowIfDisposed(); return EngineNativeMethods.PluginParamDefault(_handle, trackId, deviceIndex, paramIndex); }
    public float PluginParamGet(int trackId, int deviceIndex, int paramIndex)
    { ThrowIfDisposed(); return EngineNativeMethods.PluginParamGet(_handle, trackId, deviceIndex, paramIndex); }
    public void PluginParamSet(int trackId, int deviceIndex, int paramIndex, float normalized)
    { ThrowIfDisposed(); Check(EngineNativeMethods.PluginParamSet(_handle, trackId, deviceIndex, paramIndex, normalized)); }
    public int AddPluginAutomationLane(int trackId, int deviceIndex, string paramId)
    { ThrowIfDisposed(); return EngineNativeMethods.AddPluginAutomationLane(_handle, trackId, deviceIndex, paramId); }
    public string AutomationLaneParamId(int trackId, int laneIndex)
    { ThrowIfDisposed(); return Marshal.PtrToStringUTF8(EngineNativeMethods.AutomationLaneParamId(_handle, trackId, laneIndex)) ?? ""; }
    public (int Chain, int Slot) AutomationLanePath(int trackId, int laneIndex)
    {
        ThrowIfDisposed();
        return EngineNativeMethods.AutomationLanePath(_handle, trackId, laneIndex, out int c, out int sl) == EngineResult.Ok ? (c, sl) : (-1, -1);
    }
    public int AddNestedAutomationLane(int trackId, AutomationTarget target, int deviceIndex, int chain, int slot, int paramIndex, string? paramId)
    { ThrowIfDisposed(); return EngineNativeMethods.AddNestedAutomationLane(_handle, trackId, (int)target, deviceIndex, chain, slot, paramIndex, paramId); }
    public int PluginLastTouchedParam(int trackId, int deviceIndex)
    { ThrowIfDisposed(); return EngineNativeMethods.PluginLastTouchedParam(_handle, trackId, deviceIndex); }
}
