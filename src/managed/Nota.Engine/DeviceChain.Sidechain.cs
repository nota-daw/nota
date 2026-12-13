// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Engine.Interop;

namespace Nota.Engine;

public sealed partial class DeviceChain
{
    public int PartCount => NativeMethods.TrackPartCount(Handle, _track.Id);

    public string GetPartName(int index)
    {
        EngineHandle handle = Handle;
        return NativeText.ReadUtf8((b, c) => NativeMethods.TrackPartName(handle, _track.Id, index, b, c));
    }

    public void SetAudioEffectSidechainSource(int deviceIndex, int sourceTrackId) =>
        NativeMethods.DeviceSetSidechainSource(Handle, _track.Id, deviceIndex, sourceTrackId);

    public int GetAudioEffectSidechainSource(int deviceIndex) =>
        NativeMethods.DeviceSidechainSource(Handle, _track.Id, deviceIndex);

    public bool DoesAudioEffectAcceptSidechain(int deviceIndex) =>
        NativeMethods.DeviceAcceptsSidechain(Handle, _track.Id, deviceIndex) != 0;

    /// <summary>Point the detector at a track (<see cref="SidechainKey.WholeTrack"/>) or instrument part.
    /// Returns 0 on success, -1 for an invalid address or part, or -2 when no sidechain route is free (leaving the key unchanged).</summary>
    public int SetAudioEffectSidechainKey(int deviceIndex, int sourceTrackId, int part) =>
        NativeMethods.DeviceSetSidechainKey(Handle, _track.Id, deviceIndex, sourceTrackId, part);

    public SidechainKey? GetAudioEffectSidechainKey(int deviceIndex) =>
        NativeMethods.DeviceSidechainKey(Handle, _track.Id, deviceIndex, out int src, out int part) == 0
            ? new SidechainKey(src, part) : null;

    public void SetAudioEffectSidechainGain(int deviceIndex, float gainDb) =>
        NativeMethods.DeviceSetSidechainGain(Handle, _track.Id, deviceIndex, gainDb);

    public float GetAudioEffectSidechainGain(int deviceIndex) =>
        NativeMethods.DeviceSidechainGain(Handle, _track.Id, deviceIndex);

    public void SetAudioEffectSidechainMix(int deviceIndex, float mix) =>
        NativeMethods.DeviceSetSidechainMix(Handle, _track.Id, deviceIndex, mix);

    public float GetAudioEffectSidechainMix(int deviceIndex) =>
        NativeMethods.DeviceSidechainMix(Handle, _track.Id, deviceIndex);

    public void SetAudioEffectSidechainTapPre(int deviceIndex, bool tapPre) =>
        NativeMethods.DeviceSetSidechainTapPre(Handle, _track.Id, deviceIndex, tapPre ? 1 : 0);

    public bool GetAudioEffectSidechainTapPre(int deviceIndex) =>
        NativeMethods.DeviceSidechainTapPre(Handle, _track.Id, deviceIndex) != 0;

    public void SetInstrumentSidechainSource(int sourceTrackId) =>
        NativeMethods.TrackSetInstrumentSidechainSource(Handle, _track.Id, sourceTrackId);

    public int GetInstrumentSidechainSource() =>
        NativeMethods.TrackInstrumentSidechainSource(Handle, _track.Id);

    public bool DoesInstrumentAcceptSidechain() =>
        NativeMethods.TrackInstrumentAcceptsSidechain(Handle, _track.Id) != 0;

    /// <summary>Point the instrument's React detector at a track (<see cref="SidechainKey.WholeTrack"/>) or part.
    /// Returns 0 on success, -1 for an invalid address or part, or -2 when no sidechain route is free.</summary>
    public int SetInstrumentSidechainKey(int sourceTrackId, int part) =>
        NativeMethods.TrackSetInstrumentSidechainKey(Handle, _track.Id, sourceTrackId, part);

    public SidechainKey? GetInstrumentSidechainKey() =>
        NativeMethods.TrackInstrumentSidechainKey(Handle, _track.Id, out int src, out int part) == 0
            ? new SidechainKey(src, part) : null;

    public NestedCcDestination? GetRackChainMidiCcDestination(int rackAddress, int chain, int index) =>
        NativeMethods.RackChainMidiCcDest(Handle, _track.Id, rackAddress, chain, index,
            out int dev, out int dc, out int ds, out int param, out float depth) == 0
            ? new NestedCcDestination(dev, dc, ds, param, depth) : null;

    public bool SetRackChainMidiCcDestination(int rackAddress, int chain, int index, NestedCcDestination destination) =>
        NativeMethods.RackChainMidiSetCcDest(Handle, _track.Id, rackAddress, chain, index,
            destination.Device, destination.Chain, destination.Slot, destination.Parameter, destination.Depth) == 0;

    public NestedSidechainInfo? GetRackChainSidechain(int rackAddress, int chain, int slot) =>
        NativeMethods.RackChainSidechain(Handle, _track.Id, rackAddress, chain, slot,
            out int src, out int pre, out float gain, out float mix) == 0
            ? new NestedSidechainInfo(src, pre != 0, gain, mix) : null;

    public bool DoesRackChainAcceptSidechain(int rackAddress, int chain, int slot) =>
        NativeMethods.RackChainAcceptsSidechain(Handle, _track.Id, rackAddress, chain, slot) != 0;

    public int SetRackChainSidechain(int rackAddress, int chain, int slot, NestedSidechainInfo settings) =>
        NativeMethods.RackChainSetSidechain(Handle, _track.Id, rackAddress, chain, slot,
            settings.SourceTrack, settings.TapPre ? 1 : 0, settings.GainDb, settings.Mix);

    public int GetRackChainSidechainPart(int rackAddress, int chain, int slot, int defaultPart) =>
        NativeMethods.RackChainSidechainPart(Handle, _track.Id, rackAddress, chain, slot, out int part) == 0
            ? part : defaultPart;

    public int SetRackChainSidechainKey(int rackAddress, int chain, int slot, NestedSidechainInfo settings, int part) =>
        NativeMethods.RackChainSetSidechainKey(Handle, _track.Id, rackAddress, chain, slot,
            settings.SourceTrack, part, settings.TapPre ? 1 : 0, settings.GainDb, settings.Mix);

    public int SetRackChainSidechainPart(int rackAddress, int chain, int slot, int part) =>
        NativeMethods.RackChainSetSidechainPart(Handle, _track.Id, rackAddress, chain, slot, part);

    public int SidechainRouteCapacity => NativeMethods.SidechainRouteCapacity(_engine.Handle);
    public int SidechainRoutesFree => NativeMethods.SidechainRoutesFree(_engine.Handle);
    public bool IsSidechainRouteInUse(int sourceTrackId, int part) =>
        NativeMethods.SidechainRouteInUse(_engine.Handle, sourceTrackId, part) != 0;
}

public readonly record struct NestedCcDestination(int Device, int Chain, int Slot, int Parameter, float Depth);
public readonly record struct NestedSidechainInfo(int SourceTrack, bool TapPre, float GainDb, float Mix);

/// <summary>A track or part selected as a sidechain source.</summary>
public readonly record struct SidechainKey(int SourceTrackId, int Part)
{
    public const int WholeTrack = -1;
    public const int Missing = -2;
    public static readonly SidechainKey None = new(-1, WholeTrack);
}
