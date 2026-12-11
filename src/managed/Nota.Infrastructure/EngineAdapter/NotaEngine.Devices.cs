// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using EngineAutomationTarget = Nota.Engine.AutomationTarget;
using EngineNestedCcDestination = Nota.Engine.NestedCcDestination;
using EngineNestedSidechainInfo = Nota.Engine.NestedSidechainInfo;
using EnginePluginHost = Nota.Engine.PluginHost;

namespace Nota.Infrastructure;

public sealed partial class NotaEngine
{
    // --- Hosted plugins (M3-3) ---------------------------------------------

    /// <summary>Creates a new instrument track hosting catalog plugin <paramref name="catalogIndex"/>. Returns its id, or throws.</summary>
    public int AddPluginInstrumentTrack(int catalogIndex)
    {
        ThrowIfDisposed();
        try { return _engine.Tracks.AddPluginInstrument(catalogIndex).Id; }
        catch (Exception) { throw new NotaEngineException("Failed to load plugin instrument."); }
    }

    /// <summary>Replaces an instrument track's instrument with a hosted plugin.</summary>
    public void SetTrackInstrumentPlugin(int trackId, int catalogIndex)
    { ThrowIfDisposed(); InvokeEngine(() => RequireTrack(trackId).Devices.SetInstrumentPlugin(catalogIndex)); }

    /// <summary>Replaces an instrument track's instrument with a fresh built-in synth. Returns
    /// false for Racks / unknown kinds or non-instrument tracks (caller adds a new track instead).</summary>
    public bool SetTrackBuiltinInstrument(int trackId, int kind)
    { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.TrySetBuiltinInstrument(kind) ?? false; }

    /// <summary>Copies an audio clip's played region down-mixed to mono (offline audio→MIDI
    /// analysis). Pass null to query the frame count; else fills up to <paramref name="outOrNull"/>.
    /// Returns the frame count. <paramref name="sr"/> receives the sample's source sample rate.</summary>
    public int GetClipAudioMono(int trackId, int clipIndex, float[]? outOrNull, out double sr)
    {
        ThrowIfDisposed();
        if (TryTrack(trackId) is not { } track)
        {
            sr = 0;
            return 0;
        }
        return track.Clips.ReadAudioMono(clipIndex, outOrNull, out sr);
    }

    /// <summary>Appends a hosted effect plugin to a track's device chain. Returns the device index, or -1.
    /// The device is there at once; its plug-in is still loading (<see cref="DevicePluginLoadState"/>).</summary>
    public int AddTrackEffectPlugin(int trackId, int catalogIndex)
    { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.AddAudioPluginIndex(catalogIndex) ?? -1; }

    // --- hosted plug-ins load after they are inserted (#979, specs/113) ----------

    /// <inheritdoc />
    public int ServicePluginLoads() { ThrowIfDisposed(); return _engine.ServicePluginLoads(); }

    /// <inheritdoc />
    public int WaitPluginLoads(int timeoutMs) { ThrowIfDisposed(); return _engine.WaitForPluginLoads(timeoutMs); }

    /// <inheritdoc />
    public PluginLoadState DevicePluginLoadState(int trackId, int deviceIndex)
    {
        ThrowIfDisposed();
        return TryTrack(trackId) is { } track
            ? (PluginLoadState)track.Devices.GetPluginLoadStatus(deviceIndex).State
            : PluginLoadState.Loaded;
    }

    /// <inheritdoc />
    public PluginLoadReason DevicePluginLoadReasonCode(int trackId, int deviceIndex)
    {
        ThrowIfDisposed();
        return TryTrack(trackId) is { } track
            ? (PluginLoadReason)track.Devices.GetPluginLoadStatus(deviceIndex).ReasonCode
            : 0;
    }

    /// <inheritdoc />
    public string DevicePluginLoadReasonArg(int trackId, int deviceIndex)
    {
        ThrowIfDisposed();
        return TryTrack(trackId)?.Devices.GetPluginLoadStatus(deviceIndex).ReasonArgument ?? "";
    }

    /// <inheritdoc />
    public bool DevicePluginLoadAction(int trackId, int deviceIndex, PluginLoadAction action)
    {
        ThrowIfDisposed();
        return TryTrack(trackId)?.Devices.PerformPluginLoadAction(deviceIndex, (int)action) ?? false;
    }

    /// <summary>Project open: inside the scope a plug-in that froze Nota last time isn't loaded
    /// (it comes up "couldn't load", with Try again). Process-wide; pair every true with a false.</summary>
    public static void PluginAutoloadScope(bool on) => EnginePluginHost.SetAutoloadScope(on);

    /// <summary>The plug-in that was loading when Nota last ended (it froze Nota) — once, then empty.</summary>
    public static string TakeFrozenPluginNotice() => EnginePluginHost.TakeFrozenPluginNotice();

    /// <summary>Number of insert effects on a track's device chain.</summary>
    public int TrackDeviceCount(int trackId)
    { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.AudioEffectCount ?? 0; }

    // --- Built-in devices + params (M4-4/5) --------------------------------

    /// <summary>Appends a built-in device (0=EQ, 1=Compressor, 2=Reverb, 3=Delay, 4=Utility, 5=Rack, 6=Amp). Returns device index, or -1.</summary>
    public int AddBuiltinDevice(int trackId, int kind)
    { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.AddAudioEffectIndex(kind) ?? -1; }

    /// <summary>Reorders a device within the track chain.</summary>
    public void MoveDevice(int trackId, int fromIndex, int toIndex)
    { ThrowIfDisposed(); InvokeEngine(() => RequireTrack(trackId).Devices.MoveAudioEffect(fromIndex, toIndex)); }

    /// <summary>Removes a device from the track chain.</summary>
    public void RemoveDevice(int trackId, int deviceIndex)
    { ThrowIfDisposed(); InvokeEngine(() => RequireTrack(trackId).Devices.RemoveAudioEffectOrThrow(deviceIndex)); }

    /// <summary>Copies a full clone of an audio effect to the engine's device clipboard (#238).</summary>
    public bool CopyDevice(int trackId, int deviceIndex)
    { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.CopyAudioEffect(deviceIndex) ?? false; }

    /// <summary>Copies a full clone of a MIDI effect to the engine's device clipboard.</summary>
    public bool CopyMidiEffect(int trackId, int index)
    { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.CopyMidiEffect(index) ?? false; }

    /// <summary>0 = empty, 1 = an audio effect, 2 = a MIDI effect.</summary>
    public int DeviceClipboardKind() { ThrowIfDisposed(); return _engine.MasterTrack.Devices.DeviceClipboardKind; }

    /// <summary>True when the clipboard holds an audio effect keyed from another track.</summary>
    public bool DeviceClipboardSidechain()
    { ThrowIfDisposed(); return _engine.MasterTrack.Devices.DeviceClipboardHasSidechain; }

    /// <summary>Inserts a clone of the copied audio effect at atIndex (-1 = end), one undo step. New index or -1.</summary>
    public int PasteDevice(int trackId, int atIndex)
    { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.PasteAudioEffect(atIndex) ?? -1; }

    /// <summary>Inserts a clone of the copied MIDI effect at atIndex (-1 = end), one undo step. New index or -1.</summary>
    public int PasteMidiEffect(int trackId, int atIndex)
    { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.PasteMidiEffect(atIndex) ?? -1; }
    public int DuplicateDevice(int trackId, int deviceIndex)
    { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.DuplicateAudioEffect(deviceIndex) ?? -1; }
    public int DuplicateMidiEffect(int trackId, int index)
    { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.DuplicateMidiEffect(index) ?? -1; }

    /// <summary>The track's instrument on the device clipboard (specs/043), a full clone.</summary>
    public bool CopyInstrument(int trackId)
    { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.CopyInstrument() ?? false; }
    /// <summary>Replaces the track's instrument with a clone of the copied one, one undo step.
    /// 0 done, -1 nothing to paste, -2 not an instrument track, -3 the clone failed.</summary>
    public int PasteInstrument(int trackId)
    { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.PasteInstrument() ?? -1; }
    /// <summary>Moves (or copies) a device to another track in one undo step (specs/043). The new
    /// index (0 for the instrument), -1 bad address, -2 the target can't take it, -3 the clone failed.</summary>
    public int TransferDevice(int srcTrackId, DeviceFamily family, int index, int dstTrackId, int atIndex, bool keepSource, out TransferFlags flags)
    {
        ThrowIfDisposed();
        if (TryTrack(srcTrackId) is not { } source || TryTrack(dstTrackId) is not { } destination)
        {
            flags = TransferFlags.None;
            return -1;
        }
        int result = source.Devices.TransferDevice((int)family, index, destination, atIndex, keepSource, out int rawFlags);
        flags = (TransferFlags)rawFlags;
        return result;
    }

    /// <summary>Wraps an audio effect in a new Audio Effect Rack in its place (#257). The rack's index, or -1.</summary>
    public int WrapDeviceInRack(int trackId, int deviceIndex)
    { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.WrapInRack(deviceIndex) ?? -1; }

    /// <summary>Replaces a one-chain Audio Effect Rack with its chain's devices. Their count, or -1.</summary>
    public int UnwrapRack(int trackId, int deviceIndex)
    { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.UnwrapRack(deviceIndex) ?? -1; }

    public int GroupDevices(int trackId, int midiFirst, int midiCount, bool withInstrument, int fxFirst, int fxCount)
    { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.GroupDevices(midiFirst, midiCount, withInstrument, fxFirst, fxCount) ?? -1; }

    public int UngroupRack(int trackId, DeviceFamily family, int index, out UngroupDropped dropped)
    {
        ThrowIfDisposed();
        if (TryTrack(trackId) is not { } track)
        {
            dropped = UngroupDropped.None;
            return -1;
        }
        int result = track.Devices.UngroupRack((int)family, index, out int rawDropped);
        dropped = (UngroupDropped)rawDropped;
        return result;
    }

    public int CopyDevices(int trackId, int[] midiIndices, bool withInstrument, int[] fxIndices)
    { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.CopyDevices(midiIndices, withInstrument, fxIndices) ?? -1; }

    public int DeviceClipboardCount() { ThrowIfDisposed(); return _engine.MasterTrack.Devices.DeviceClipboardCount; }

    public int PasteDevices(int trackId, int midiAt, int fxAt, out int skipped)
    {
        ThrowIfDisposed();
        skipped = 0;
        return TryTrack(trackId) is { } track ? track.Devices.PasteDevices(midiAt, fxAt, out skipped) : -1;
    }

    public string DeviceName(int trackId, int deviceIndex)
    { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.GetAudioEffectName(deviceIndex) ?? ""; }

    public int DeviceParamCount(int trackId, int deviceIndex)
    { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.GetAudioEffectParameterCount(deviceIndex) ?? 0; }

    public string DeviceParamName(int trackId, int deviceIndex, int paramIndex)
    { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.GetAudioEffectParameterName(deviceIndex, paramIndex) ?? ""; }

    public float DeviceParamMin(int trackId, int deviceIndex, int paramIndex)
    { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.GetAudioEffectParameterMin(deviceIndex, paramIndex) ?? 0; }

    public float DeviceParamMax(int trackId, int deviceIndex, int paramIndex)
    { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.GetAudioEffectParameterMax(deviceIndex, paramIndex) ?? 0; }

    public float DeviceGetParam(int trackId, int deviceIndex, int paramIndex)
    { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.GetAudioEffectParameter(deviceIndex, paramIndex) ?? 0; }

    public void DeviceSetParam(int trackId, int deviceIndex, int paramIndex, float value)
    { ThrowIfDisposed(); InvokeEngine(() => RequireTrack(trackId).Devices.SetAudioEffectParameter(deviceIndex, paramIndex, value)); }

    public float DeviceGainReduction(int trackId, int deviceIndex)
    { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.GetAudioEffectGainReduction(deviceIndex) ?? 0; }

    public float DeviceParamDefault(int trackId, int deviceIndex, int paramIndex)
    { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.GetAudioEffectParameterDefault(deviceIndex, paramIndex) ?? 0; }

    public float BuiltinDeviceParamDefault(int kind, int paramIndex)
    { ThrowIfDisposed(); return _engine.MasterTrack.Devices.GetBuiltinDeviceParameterDefault(kind, paramIndex); }
    public DeviceParamFlags DeviceParamFlags(int trackId, int deviceIndex, int paramIndex)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? (DeviceParamFlags)track.Devices.GetAudioEffectParameterFlags(deviceIndex, paramIndex) : 0; }
    public DeviceParamFlags BuiltinDeviceParamFlags(int kind, int paramIndex)
    { ThrowIfDisposed(); return (DeviceParamFlags)_engine.MasterTrack.Devices.GetBuiltinDeviceParameterFlags(kind, paramIndex); }
    public float InstrumentParamDefault(int trackId, int paramIndex)
    { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.GetInstrumentParameterDefault(paramIndex) ?? 0; }
    public float MidiEffectParamDefault(int trackId, int index, int paramIndex)
    { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.GetMidiEffectParameterDefault(index, paramIndex) ?? 0; }

    public int DeviceScope(int trackId, int deviceIndex, float[] outSamples, int maxSamples)
    { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.ReadAudioEffectScope(deviceIndex, outSamples, maxSamples) ?? 0; }

    /// <summary>Device-free self-test: the Reverb comb read stays inside its delay line at the wrap edge.</summary>
    public bool ReverbWrapSelfTest()
    { ThrowIfDisposed(); return Nota.Engine.DeviceChain.RunReverbWrapSelfTest(_engine); }

    public void DeviceAction(int trackId, int deviceIndex, int id, int iarg, float farg)
    { ThrowIfDisposed(); TryTrack(trackId)?.Devices.SendAudioEffectAction(deviceIndex, id, iarg, farg); }
    public int DeviceLayerWave(int trackId, int deviceIndex, int layer, float[] outSamples, int maxSamples)
    { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.ReadAudioEffectLayerWave(deviceIndex, layer, outSamples, maxSamples) ?? 0; }
    public byte[] DeviceGetState(int trackId, int deviceIndex)
    { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.GetAudioEffectState(deviceIndex) ?? []; }
    public void DeviceSetState(int trackId, int deviceIndex, byte[] data)
    { ThrowIfDisposed(); if (data is { Length: > 0 } && TryTrack(trackId) is { } track) track.Devices.SetAudioEffectState(deviceIndex, data); }
    public bool DeviceLoadFile(int trackId, int deviceIndex, string path)
    { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.LoadAudioEffectFile(deviceIndex, path) ?? false; }
    public string DeviceText(int trackId, int deviceIndex, int id)
    { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.GetAudioEffectText(deviceIndex, id) ?? ""; }
    public bool EqSetBandText(int trackId, int deviceIndex, int band, string label, string note)
    { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.SetEqBandText(deviceIndex, band, label ?? "", note ?? "") ?? false; }
    public string EqBandText(int trackId, int deviceIndex, int band, int which)
    { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.GetEqBandText(deviceIndex, band, which) ?? ""; }

    // --- MIDI effects ---
    public int AddMidiEffect(int trackId, int kind) { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.AddMidiEffect(kind) ?? -1; }
    public int TrackMidiEffectCount(int trackId) { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.MidiEffectCount ?? 0; }
    public void MoveMidiEffect(int trackId, int fromIndex, int toIndex) { ThrowIfDisposed(); if (TryTrack(trackId) is { } track) track.Devices.MoveMidiEffect(fromIndex, toIndex); }
    public void RemoveMidiEffect(int trackId, int index) { ThrowIfDisposed(); TryTrack(trackId)?.Devices.RemoveMidiEffect(index); }
    public int MidiEffectKind(int trackId, int index) { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.GetMidiEffectKind(index) ?? -1; }
    public int MidiEffectLastIn(int trackId, int index) { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.GetMidiEffectLastIn(index) ?? 0; }
    public int MidiEffectLastOut(int trackId, int index) { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.GetMidiEffectLastOut(index) ?? 0; }
    public int MidiEffectScope(int trackId, int index, float[] outv) { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.ReadMidiEffectScope(index, outv) ?? 0; }
    public void MidiEffectCommand(int trackId, int index, int cmd) { ThrowIfDisposed(); TryTrack(trackId)?.Devices.SendMidiEffectCommand(index, cmd); }

    /// <summary>A MIDI effect's opaque state blob (the MIDI Effect Rack: its whole structure); empty for params-only effects.</summary>
    public byte[] MidiEffectGetState(int trackId, int index)
    { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.GetMidiEffectState(index) ?? []; }

    /// <summary>Restores a MIDI effect's state blob; checkpoint makes it one undo step. False if it couldn't be applied.</summary>
    public bool MidiEffectSetState(int trackId, int index, byte[] data, bool checkpoint)
    { ThrowIfDisposed(); return data is { Length: > 0 } && (TryTrack(trackId)?.Devices.SetMidiEffectState(index, data, checkpoint) ?? false); }
    public string MidiEffectName(int trackId, int index) { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.GetMidiEffectName(index) ?? ""; }
    public int MidiEffectParamCount(int trackId, int index) { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.GetMidiEffectParameterCount(index) ?? 0; }
    public string MidiEffectParamName(int trackId, int index, int paramIndex) { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.GetMidiEffectParameterName(index, paramIndex) ?? ""; }
    public float MidiEffectParamMin(int trackId, int index, int paramIndex) { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.GetMidiEffectParameterMin(index, paramIndex) ?? 0; }
    public float MidiEffectParamMax(int trackId, int index, int paramIndex) { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.GetMidiEffectParameterMax(index, paramIndex) ?? 0; }
    public float MidiEffectGetParam(int trackId, int index, int paramIndex) { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.GetMidiEffectParameter(index, paramIndex) ?? 0; }
    public void MidiEffectSetParam(int trackId, int index, int paramIndex, float value) { ThrowIfDisposed(); TryTrack(trackId)?.Devices.SetMidiEffectParameter(index, paramIndex, value); }
    public void SetMidiEffectBypassed(int trackId, int index, bool bypassed) { ThrowIfDisposed(); TryTrack(trackId)?.Devices.SetMidiEffectBypassed(index, bypassed); }
    public bool MidiEffectBypassed(int trackId, int index) { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.IsMidiEffectBypassed(index) ?? false; }
    public void SetMidiEffectFolded(int trackId, int index, bool folded) { ThrowIfDisposed(); TryTrack(trackId)?.Devices.SetMidiEffectFolded(index, folded); }
    public bool MidiEffectFolded(int trackId, int index) { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.IsMidiEffectFolded(index) ?? false; }
    public void SetMidiEffectCcDest(int trackId, int index, int destDevice, int destParam) { ThrowIfDisposed(); TryTrack(trackId)?.Devices.SetMidiEffectCcDestination(index, destDevice, destParam); }
    public void SetMidiEffectCcDepth(int trackId, int index, float depth) { ThrowIfDisposed(); TryTrack(trackId)?.Devices.SetMidiEffectCcDepth(index, depth); }
    public int MidiEffectCcDestDevice(int trackId, int index) { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.GetMidiEffectCcDestinationDevice(index) ?? -1; }
    public int MidiEffectCcDestParam(int trackId, int index) { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.GetMidiEffectCcDestinationParameter(index) ?? -1; }
    public (int Chain, int Slot) MidiEffectCcDestPath(int trackId, int index)
    { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.GetMidiEffectCcDestinationPath(index) ?? (-1, -1); }
    public bool SetMidiEffectCcDestPath(int trackId, int index, int chain, int slot)
    { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.SetMidiEffectCcDestinationPath(index, chain, slot) ?? false; }
    public NestedCcDest? RackChainMidiCcDest(int trackId, int rackAddress, int chain, int index)
    {
        ThrowIfDisposed();
        return TryTrack(trackId)?.Devices.GetRackChainMidiCcDestination(rackAddress, chain, index) is { } destination
            ? new NestedCcDest(destination.Device, destination.Chain, destination.Slot, destination.Parameter, destination.Depth)
            : null;
    }
    public bool RackChainMidiSetCcDest(int trackId, int rackAddress, int chain, int index, NestedCcDest dest)
    {
        ThrowIfDisposed();
        return TryTrack(trackId)?.Devices.SetRackChainMidiCcDestination(rackAddress, chain, index,
            new EngineNestedCcDestination(dest.Device, dest.Chain, dest.Slot, dest.Param, dest.Depth)) ?? false;
    }
    public NestedSidechain? RackChainSidechain(int trackId, int rackAddress, int chain, int slot)
    {
        ThrowIfDisposed();
        return TryTrack(trackId)?.Devices.GetRackChainSidechain(rackAddress, chain, slot) is { } sidechain
            ? new NestedSidechain(sidechain.SourceTrack, sidechain.TapPre, sidechain.GainDb, sidechain.Mix)
            : null;
    }
    public bool RackChainAcceptsSidechain(int trackId, int rackAddress, int chain, int slot)
    { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.DoesRackChainAcceptSidechain(rackAddress, chain, slot) ?? false; }
    public int RackChainSetSidechain(int trackId, int rackAddress, int chain, int slot, NestedSidechain sc)
    {
        ThrowIfDisposed();
        return TryTrack(trackId)?.Devices.SetRackChainSidechain(rackAddress, chain, slot,
            new EngineNestedSidechainInfo(sc.SourceTrack, sc.TapPre, sc.GainDb, sc.Mix)) ?? -1;
    }
    public float MidiEffectCcDepth(int trackId, int index) { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.GetMidiEffectCcDepth(index) ?? 0; }

    public void SetDeviceSidechainSource(int trackId, int deviceIndex, int sourceTrackId)
    { ThrowIfDisposed(); TryTrack(trackId)?.Devices.SetAudioEffectSidechainSource(deviceIndex, sourceTrackId); }

    public int DeviceSidechainSource(int trackId, int deviceIndex)
    { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.GetAudioEffectSidechainSource(deviceIndex) ?? -1; }

    public bool DeviceAcceptsSidechain(int trackId, int deviceIndex)
    { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.DoesAudioEffectAcceptSidechain(deviceIndex) ?? false; }

    // Sidechain sub-sources (specs/050).
    public int TrackPartCount(int trackId) { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.PartCount ?? 0; }
    public string TrackPartName(int trackId, int index)
    { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.GetPartName(index) ?? ""; }
    public int SetDeviceSidechainKey(int trackId, int deviceIndex, int sourceTrackId, int part)
    { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.SetAudioEffectSidechainKey(deviceIndex, sourceTrackId, part) ?? -1; }
    public SidechainKey DeviceSidechainKey(int trackId, int deviceIndex)
    {
        ThrowIfDisposed();
        return TryTrack(trackId)?.Devices.GetAudioEffectSidechainKey(deviceIndex) is { } key
            ? new SidechainKey(key.SourceTrackId, key.Part) : SidechainKey.None;
    }
    public int SetInstrumentSidechainKey(int trackId, int sourceTrackId, int part)
    { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.SetInstrumentSidechainKey(sourceTrackId, part) ?? -1; }
    public SidechainKey InstrumentSidechainKey(int trackId)
    {
        ThrowIfDisposed();
        return TryTrack(trackId)?.Devices.GetInstrumentSidechainKey() is { } key
            ? new SidechainKey(key.SourceTrackId, key.Part) : SidechainKey.None;
    }
    public int RackChainSidechainPart(int trackId, int rackAddress, int chain, int slot)
    { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.GetRackChainSidechainPart(rackAddress, chain, slot, SidechainKey.WholeTrack) ?? SidechainKey.WholeTrack; }
    public int RackChainSetSidechainKey(int trackId, int rackAddress, int chain, int slot, NestedSidechain sc, int part)
    {
        ThrowIfDisposed();
        return TryTrack(trackId)?.Devices.SetRackChainSidechainKey(rackAddress, chain, slot,
            new EngineNestedSidechainInfo(sc.SourceTrack, sc.TapPre, sc.GainDb, sc.Mix), part) ?? -1;
    }
    public int RackChainSetSidechainPart(int trackId, int rackAddress, int chain, int slot, int part)
    { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.SetRackChainSidechainPart(rackAddress, chain, slot, part) ?? -1; }
    public int SidechainRouteCapacity() { ThrowIfDisposed(); return _engine.MasterTrack.Devices.SidechainRouteCapacity; }
    public int SidechainRoutesFree() { ThrowIfDisposed(); return _engine.MasterTrack.Devices.SidechainRoutesFree; }
    public bool SidechainRouteInUse(int sourceTrackId, int part)
    { ThrowIfDisposed(); return _engine.MasterTrack.Devices.IsSidechainRouteInUse(sourceTrackId, part); }

    public void SetInstrumentSidechainSource(int trackId, int sourceTrackId)
    { ThrowIfDisposed(); TryTrack(trackId)?.Devices.SetInstrumentSidechainSource(sourceTrackId); }
    public int InstrumentSidechainSource(int trackId)
    { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.GetInstrumentSidechainSource() ?? -1; }
    public bool InstrumentAcceptsSidechain(int trackId)
    { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.DoesInstrumentAcceptSidechain() ?? false; }

    public void SetDeviceSidechainGain(int trackId, int deviceIndex, float gainDb)
    { ThrowIfDisposed(); TryTrack(trackId)?.Devices.SetAudioEffectSidechainGain(deviceIndex, gainDb); }
    public float DeviceSidechainGain(int trackId, int deviceIndex)
    { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.GetAudioEffectSidechainGain(deviceIndex) ?? 0; }

    public void SetDeviceSidechainMix(int trackId, int deviceIndex, float mix)
    { ThrowIfDisposed(); TryTrack(trackId)?.Devices.SetAudioEffectSidechainMix(deviceIndex, mix); }
    public float DeviceSidechainMix(int trackId, int deviceIndex)
    { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.GetAudioEffectSidechainMix(deviceIndex) ?? 0; }

    public void SetDeviceSidechainTapPre(int trackId, int deviceIndex, bool pre)
    { ThrowIfDisposed(); TryTrack(trackId)?.Devices.SetAudioEffectSidechainTapPre(deviceIndex, pre); }
    public bool DeviceSidechainTapPre(int trackId, int deviceIndex)
    { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.GetAudioEffectSidechainTapPre(deviceIndex) ?? false; }

    /// <summary>Deterministic DSP self-test of the built-in EQ + Compressor. True if sane.</summary>
    public static bool FxSelfTest() => EnginePluginHost.RunFxSelfTest();
    /// <summary>The EQ cards' spectrum analyzer over <paramref name="mono"/> on a fixed clock (a
    /// frame every <paramref name="hop"/> samples, <paramref name="dt"/> s apart), for tests:
    /// each frame's 256-point curve in dB.</summary>
    public static float[][] SpectrumAnalyzeOffline(float[] mono, double sampleRate, int hop, double dt, int maxFrames) =>
        Nota.Engine.AudioMedia.AnalyzeSpectrum(mono, sampleRate, hop, dt, maxFrames);

    /// <summary>Opens a hosted plugin's native GUI. deviceIndex &lt; 0 = the instrument.</summary>
    public void OpenPluginEditor(int trackId, int deviceIndex)
    { ThrowIfDisposed(); InvokeEngine(() => RequireTrack(trackId).Devices.OpenPluginEditor(deviceIndex)); }

    /// <summary>Hides a hosted plugin's native GUI.</summary>
    public void ClosePluginEditor(int trackId, int deviceIndex)
    { ThrowIfDisposed(); InvokeEngine(() => RequireTrack(trackId).Devices.ClosePluginEditor(deviceIndex)); }

    /// <summary>Whether a hosted plugin's native GUI is on screen.</summary>
    public bool PluginEditorIsOpen(int trackId, int deviceIndex)
    { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.IsPluginEditorOpen(deviceIndex) ?? false; }

    public void SetEditorTypingKeys(int[] tokenChars)
    { ThrowIfDisposed(); EnginePluginHost.SetEditorTypingKeys(tokenChars); }

    /// <summary>Queues a key press / release as a plug-in editor window would (tests).</summary>
    public void PushEditorKey(int code, bool down)
    { ThrowIfDisposed(); EnginePluginHost.PushEditorKey(code, down); }

    public int DrainEditorKeys(int[] tokenChars, byte[] down)
    { ThrowIfDisposed(); return EnginePluginHost.DrainEditorKeys(tokenChars, down); }

    /// <summary>Reads a hosted plugin's opaque state blob (for project save). Empty for built-ins.</summary>
    public byte[] GetPluginState(int trackId, int deviceIndex)
        => GetPluginState(trackId, deviceIndex, includeEditorPreviews: true);

    public byte[] GetPluginState(int trackId, int deviceIndex, bool includeEditorPreviews)
    { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.GetPluginState(deviceIndex, includeEditorPreviews) ?? []; }

    /// <summary>Restores a hosted plugin's state from a previously saved blob.</summary>
    public void SetPluginState(int trackId, int deviceIndex, byte[] data)
    { ThrowIfDisposed(); if (data is { Length: > 0 }) InvokeEngine(() => RequireTrack(trackId).Devices.SetPluginState(deviceIndex, data)); }

    /// <summary>The picture of a hosted plug-in's window taken when it was last hidden (JPEG,
    /// specs/046); empty when there is none.</summary>
    public byte[] GetPluginPreview(int trackId, int deviceIndex)
    { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.GetPluginPreview(deviceIndex) ?? []; }

    /// <summary>Replaces a device's editor preview (project load); empty clears it. False for an
    /// unknown device or an oversized blob — the card then just stays plain.</summary>
    public bool SetPluginPreview(int trackId, int deviceIndex, byte[] jpeg)
    { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.SetPluginPreview(deviceIndex, jpeg) ?? false; }

    /// <summary>Changes whenever the device's editor preview does; 0 = none.</summary>
    public int PluginPreviewSerial(int trackId, int deviceIndex)
    { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.GetPluginPreviewSerial(deviceIndex) ?? 0; }

    /// <summary>Bypasses (or re-enables) the effect at deviceIndex on a track.</summary>
    public void SetDeviceBypassed(int trackId, int deviceIndex, bool bypassed)
    { ThrowIfDisposed(); TryTrack(trackId)?.Devices.SetAudioEffectBypassed(deviceIndex, bypassed); }

    /// <summary>Whether the effect at deviceIndex is bypassed.</summary>
    public bool DeviceBypassed(int trackId, int deviceIndex)
    { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.IsAudioEffectBypassed(deviceIndex) ?? false; }

    /// <summary>Configures auto-sleep policy for an instrument (-1) or insert device (>= 0).</summary>
    public void SetPluginSleepMode(int trackId, int deviceIndex, PluginSleepMode mode)
    { InvokeEngine(() => RequireTrack(trackId).Devices.SetPluginSleepMode(deviceIndex, (int)mode)); }

    /// <summary>Returns the current auto-sleep policy for an instrument (-1) or insert device (>= 0).</summary>
    public PluginSleepMode GetPluginSleepMode(int trackId, int deviceIndex)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? (PluginSleepMode)track.Devices.GetPluginSleepMode(deviceIndex) : 0; }

    /// <summary>Folds (or unfolds) the device at deviceIndex in the Devices panel (specs/022);
    /// -1 = the instrument. A view flag, saved with the project.</summary>
    public void SetDeviceFolded(int trackId, int deviceIndex, bool folded)
    { ThrowIfDisposed(); TryTrack(trackId)?.Devices.SetDeviceFolded(deviceIndex, folded); }

    /// <summary>Whether the device at deviceIndex (-1 = the instrument) is folded.</summary>
    public bool DeviceFolded(int trackId, int deviceIndex)
    { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.IsDeviceFolded(deviceIndex) ?? false; }

    /// <summary>Total reported latency (samples) of a track's plugin chain (M3-7).</summary>
    public int TrackLatencySamples(int trackId)
    { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.LatencySamples ?? 0; }

    /// <summary>Deterministic self-test of the delay-compensation line. True if correct.</summary>
    public static bool PdcSelfTest() => EnginePluginHost.RunPdcSelfTest();

    /// <summary>Verifies open plugin editors keep VST3/AU processing active without mutating SleepMode (0 = pass).</summary>
    public static int PluginEditorSleepSelfTest(int catalogIndex) => EnginePluginHost.RunPluginEditorSleepSelfTest(catalogIndex);

    /// <summary>Instrument identity: 0=Synth, 1=Sampler, -1=plugin/unknown, -2=no instrument.</summary>
    public int TrackInstrumentKind(int trackId) { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.InstrumentKind ?? -2; }
    public long TrackInstrumentId(int trackId) { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.InstrumentId ?? 0; }
    public bool TrackInstrumentSupportsMpe(int trackId) { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.InstrumentSupportsMpe ?? false; }

    /// <summary>Built-in device kind (0=EQ,1=Comp,2=Reverb,3=Delay,4=Utility) or -1 for a plugin.</summary>
    public int TrackDeviceBuiltinKind(int trackId, int deviceIndex) { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.GetAudioEffectBuiltinKind(deviceIndex) ?? -1; }
    public long TrackDeviceId(int trackId, int deviceIndex) { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.GetAudioEffectId(deviceIndex) ?? 0; }

    /// <summary>Stable identifier of a track's plugin instrument (empty if it isn't a plugin, M7-6c).</summary>
    public string TrackInstrumentPluginId(int trackId) { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.InstrumentPluginId ?? ""; }

    /// <summary>Stable identifier of a track's plugin effect (empty if it isn't a plugin, M7-6c).</summary>
    public string TrackDevicePluginId(int trackId, int deviceIndex) { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.GetAudioEffectPluginId(deviceIndex) ?? ""; }

    // --- hosted-plugin parameters (M9-B). deviceIndex < 0 = the instrument. ---
    public int PluginParamCount(int trackId, int deviceIndex)
    { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.GetPluginParameterCount(deviceIndex) ?? 0; }
    /// <summary>Where a param index saved before Nota Twin's layout grew (#531) sits today;
    /// any other device's index comes back unchanged.</summary>
    public int PluginParamIndexFromV1(int trackId, int deviceIndex, int paramIndex)
    { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.GetPluginParameterIndexFromV1(deviceIndex, paramIndex) ?? paramIndex; }
    public string PluginParamId(int trackId, int deviceIndex, int paramIndex)
    { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.GetPluginParameterId(deviceIndex, paramIndex) ?? ""; }
    public string PluginParamName(int trackId, int deviceIndex, int paramIndex)
    { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.GetPluginParameterName(deviceIndex, paramIndex) ?? ""; }
    public string PluginParamText(int trackId, int deviceIndex, int paramIndex)
    { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.GetPluginParameterText(deviceIndex, paramIndex) ?? ""; }
    public int PluginParamSteps(int trackId, int deviceIndex, int paramIndex)
    { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.GetPluginParameterSteps(deviceIndex, paramIndex) ?? 0; }
    public string PluginParamStepText(int trackId, int deviceIndex, int paramIndex, int step)
    { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.GetPluginParameterStepText(deviceIndex, paramIndex, step) ?? ""; }
    public float PluginParamDefault(int trackId, int deviceIndex, int paramIndex)
    { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.GetPluginParameterDefault(deviceIndex, paramIndex) ?? 0; }
    public float PluginParamGet(int trackId, int deviceIndex, int paramIndex)
    { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.GetPluginParameter(deviceIndex, paramIndex) ?? 0; }
    public void PluginParamSet(int trackId, int deviceIndex, int paramIndex, float normalized)
    { ThrowIfDisposed(); InvokeEngine(() => RequireTrack(trackId).Devices.SetPluginParameter(deviceIndex, paramIndex, normalized)); }
    public int AddPluginAutomationLane(int trackId, int deviceIndex, string paramId)
    { ThrowIfDisposed(); return TryTrack(trackId)?.Automation.AddPluginLane(deviceIndex, paramId) ?? -1; }
    public string AutomationLaneParamId(int trackId, int laneIndex)
    { ThrowIfDisposed(); return TryTrack(trackId)?.Automation.GetParameterId(laneIndex) ?? ""; }
    public (int Chain, int Slot) AutomationLanePath(int trackId, int laneIndex)
    {
        ThrowIfDisposed();
        return TryTrack(trackId) is { } track && track.Automation.TryGetPath(laneIndex, out int chain, out int slot)
            ? (chain, slot) : (-1, -1);
    }
    public int AddNestedAutomationLane(int trackId, AutomationTarget target, int deviceIndex, int chain, int slot, int paramIndex, string? paramId)
    {
        ThrowIfDisposed();
        return TryTrack(trackId)?.Automation.AddNested((EngineAutomationTarget)target, deviceIndex, chain, slot, paramIndex, paramId) ?? -1;
    }
    public int PluginLastTouchedParam(int trackId, int deviceIndex)
    { ThrowIfDisposed(); return TryTrack(trackId)?.Devices.GetPluginLastTouchedParameter(deviceIndex) ?? -1; }
}
