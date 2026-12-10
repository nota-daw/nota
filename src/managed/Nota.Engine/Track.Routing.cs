// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Engine.Interop;

namespace Nota.Engine;

public sealed partial class Track
{
    /// <summary>Route the track output to another existing track.</summary>
    public RoutingResult RouteOutputTo(Track destination)
    {
        ArgumentNullException.ThrowIfNull(destination);
        destination.EnsureOwnedBy(_engine);
        return SetMainOutput(destination.Id);
    }

    public RoutingResult RouteOutputToMaster() => SetMainOutput(_engine.MasterTrackId);
    public RoutingResult FollowGroupOutput() => SetMainOutput(-2);
    public RoutingResult DisconnectOutput() => SetMainOutput(-1);

    public RoutingResult SetMainOutput(int destinationTrackId)
    {
        EnsureAvailable();
        return (RoutingResult)NativeMethods.SetTrackMainOutput(_engine.Handle, Id, destinationTrackId);
    }

    public int GetMainOutput()
    {
        EnsureAvailable();
        return NativeMethods.TrackMainOutput(_engine.Handle, Id);
    }

    public bool SetSendConnections(int[] returnTrackIds, float[] levels)
    {
        ArgumentNullException.ThrowIfNull(returnTrackIds);
        ArgumentNullException.ThrowIfNull(levels);
        EnsureAvailable();
        return returnTrackIds.Length == levels.Length
            && NativeMethods.SetTrackSendConnections(_engine.Handle, Id, returnTrackIds, levels, returnTrackIds.Length) == EngineResult.Ok;
    }

    public bool SetMidiSources(int[] sourceTrackIds)
    {
        ArgumentNullException.ThrowIfNull(sourceTrackIds);
        EnsureAvailable();
        return NativeMethods.SetTrackMidiSources(_engine.Handle, Id, sourceTrackIds, sourceTrackIds.Length) == EngineResult.Ok;
    }

    public int[] GetMidiSources()
    {
        EnsureAvailable();
        EngineHandle handle = _engine.Handle;
        int count = NativeMethods.TrackMidiSourceCount(handle, Id);
        if (count <= 0)
            return [];
        var ids = new int[count];
        for (int i = 0; i < count; i++)
            ids[i] = NativeMethods.TrackMidiSourceAt(handle, Id, i);
        return ids;
    }

    public void SetMidiSource(int sourceTrackId)
    {
        EnsureAvailable();
        NativeMethods.TrackSetMidiSource(_engine.Handle, Id, sourceTrackId);
    }

    public int GetMidiSource()
    {
        EnsureAvailable();
        return NativeMethods.TrackGetMidiSource(_engine.Handle, Id);
    }

    public void SetMidiOffsetMs(double milliseconds)
    {
        EnsureAvailable();
        NativeMethods.TrackSetMidiOffsetMs(_engine.Handle, Id, milliseconds);
    }

    public double GetMidiOffsetMs()
    {
        EnsureAvailable();
        return NativeMethods.TrackGetMidiOffsetMs(_engine.Handle, Id);
    }

    public ulong GetRoutingMidiOutputSerial(ulong identity)
    {
        EnsureAvailable();
        return NativeMethods.RoutingMidiOutputSerial(_engine.Handle, Id, identity);
    }

    public ulong GetRoutingObjectId(int rackAddress, int chain, int kind, int slot)
    {
        EnsureAvailable();
        return NativeMethods.RoutingObjectId(_engine.Handle, Id, rackAddress, chain, kind, slot);
    }

    public void ReadRoutingOutputActivity(int rackAddress, int chain, int kind, int slot, ulong identity, out float peak, out ulong midi)
    {
        EnsureAvailable();
        NativeMethods.RoutingOutputActivity(_engine.Handle, Id, rackAddress, chain, kind, slot, identity, out peak, out midi);
    }

    public void ReadRoutingKeyActivity(int rackAddress, int chain, int kind, int slot, ulong identity, out float peak, out ulong midi)
    {
        EnsureAvailable();
        NativeMethods.RoutingKeyActivity(_engine.Handle, Id, rackAddress, chain, kind, slot, identity, out peak, out midi);
    }

    public int GetRoutingSidechainKind(int rackAddress, int chain, int kind, int slot)
    {
        EnsureAvailable();
        return NativeMethods.RoutingSidechainKind(_engine.Handle, Id, rackAddress, chain, kind, slot);
    }

    public int SetRoutingSidechain(int rackAddress, int chain, int kind, int slot, SidechainSettings settings)
    {
        EnsureAvailable();
        return NativeMethods.SetRoutingSidechain(_engine.Handle, Id, rackAddress, chain, kind, slot,
            settings.Source, settings.Part, settings.TapPre ? 1 : 0, settings.GainDb, settings.Mix);
    }

    public bool TryGetRoutingSidechain(int rackAddress, int chain, int kind, int slot, out SidechainSettings settings)
    {
        EnsureAvailable();
        bool ok = NativeMethods.RoutingSidechain(_engine.Handle, Id, rackAddress, chain, kind, slot,
            out int source, out int part, out int pre, out float gain, out float mix) != 0;
        settings = new SidechainSettings(source, part, pre != 0, gain, mix);
        return ok;
    }
}

public enum RoutingResult { Ok = 0, InvalidSource = 1, InvalidDestination = 2, IncompatibleDestination = 3, Cycle = 4 }
public readonly record struct SidechainSettings(int Source, int Part, bool TapPre, float GainDb, float Mix);
