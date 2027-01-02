// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// What one control automates (specs/138). A control says what it drives through its MIDI Learn
// binding; this turns that into the automation lane it would have, so the right-click menu, the
// override markers and "Show automation" all ask the same question the same way.

using System;
using System.Collections.Generic;
using Nota.Engine;

namespace Nota.App;

/// <summary>An automation target on a track: the lane a control's parameter has (or would have).
/// Chain / Slot address a device inside a rack (−1 = a track-level lane).</summary>
public readonly record struct AutomationAddress(
    int TrackId, AutomationTarget Target, int DeviceIndex, int ParamIndex, string ParamId, int Chain = -1, int Slot = -1)
{
    internal bool IsMasterVolume(TrackCollection tracks) => TrackId == tracks.Master.Id && Target == AutomationTarget.Volume;

    public bool IsNested => Chain >= 0;

    /// <summary>The address <paramref name="c"/> drives, by its MIDI Learn binding, its master target or its send.</summary>
    public static AutomationAddress? Of(Avalonia.Controls.Control c, TrackCollection tracks)
        => MidiLearn.GetBinding(c) is { } b ? FromMidiTarget(b.Target, tracks)
            : AutomationMarker.GetMasterTarget(c) is { } master ? new(tracks.Master.Id, master, -1, -1, "")
            : AutomationMarker.GetSendTarget(c) is { } send ? OfSend(send.TrackId, tracks.GetReturnIndex(send.ReturnId)) : null;

    // A send by its bus now; null when its return is gone.
    private static AutomationAddress? OfSend(int trackId, int bus)
        => bus >= 0 ? new(trackId, AutomationTarget.Send, bus, -1, "") : null;

    /// <summary>The address a mapped control drives, or null when it has no automation lane
    /// (mute, solo, transport, session launch, a user tool…).</summary>
    public static AutomationAddress? FromMidiTarget(MidiTarget t, TrackCollection tracks)
    {
        switch (t.Kind)
        {
            case MidiTargetKind.MasterVolume:
                return new(tracks.Master.Id, AutomationTarget.Volume, -1, -1, "");
            case MidiTargetKind.TrackVolume:
                return new(t.TrackId, AutomationTarget.Volume, -1, -1, "");
            case MidiTargetKind.TrackPan:
                return new(t.TrackId, AutomationTarget.Pan, -1, -1, "");
            case MidiTargetKind.TrackSend:
                return OfSend(t.TrackId, t.ParamIndex);
            case MidiTargetKind.DeviceParam:
                return new(t.TrackId, AutomationTarget.DeviceParameter, t.DeviceIndex, t.ParamIndex, "");
            case MidiTargetKind.MidiDeviceParam:
                return new(t.TrackId, AutomationTarget.MidiEffectParameter, t.DeviceIndex, t.ParamIndex, "");
            case MidiTargetKind.ModulatorParam:
                return new(t.TrackId, AutomationTarget.ModulatorParameter, t.DeviceIndex, t.ParamIndex, "");
            case MidiTargetKind.PluginParam:
            {
                // Plug-in (and built-in instrument, device −1) lanes are keyed by the stable id.
                if (tracks.FindById(t.TrackId) is not { } track) return null;
                string id = track.Devices.GetPluginParameterId(t.DeviceIndex, t.ParamIndex);
                return string.IsNullOrEmpty(id) ? null : new(t.TrackId, AutomationTarget.PluginParameter, t.DeviceIndex, -1, id);
            }
            case MidiTargetKind.RackChainDeviceParam when t.DeviceIndex is >= -1 or (> InstrumentRack.NestedRackBase and <= MidiEffectRack.AddressBase):
            {
                var (chain, slot) = t.ChainSlot;
                if (t.DeviceIndex <= MidiEffectRack.AddressBase)
                    return new(t.TrackId, AutomationTarget.MidiEffectParameter, t.DeviceIndex, t.ParamIndex, "", chain, RackMapping.MidiDeviceAddress(slot));
                return new(t.TrackId, AutomationTarget.DeviceParameter, t.DeviceIndex, t.ParamIndex, "", chain, slot);
            }
            default:
                // Other rack addresses have no nested write path yet.
                return null;
        }
    }

    /// <summary>The index of this address's lane on its track, or −1 when it has none. A plug-in
    /// parameter matches by id, so it survives the plug-in reordering its parameters.</summary>
    public int FindLane(AutomationLanes lanes) => FindLane(LaneSnapshot.Read(lanes));

    /// <summary>As above, on lanes read once (the markers look up many controls per track).</summary>
    public int FindLane(IReadOnlyList<LaneSnapshot> lanes)
    {
        for (int i = 0; i < lanes.Count; i++)
        {
            if (Matches(lanes[i])) return i;
        }
        return -1;
    }

    /// <summary>Whether <paramref name="l"/> is this address's lane.</summary>
    public bool Matches(LaneSnapshot l) => l.Info.Target == Target && l.Chain == Chain && l.Slot == Slot && Matches(l.Info, l.ParamId);

    private bool Matches(AutomationLaneInfo info, string laneParamId)
    {
        if (IsNested) return info.DeviceIndex == DeviceIndex && info.ParameterIndex == ParamIndex;
        return Target switch
        {
            AutomationTarget.DeviceParameter or AutomationTarget.MidiEffectParameter or AutomationTarget.ModulatorParameter =>
                info.DeviceIndex == DeviceIndex && info.ParameterIndex == ParamIndex,
            AutomationTarget.PluginParameter => info.DeviceIndex == DeviceIndex && laneParamId == ParamId,
            AutomationTarget.Send => info.DeviceIndex == DeviceIndex,
            AutomationTarget.MidiController => info.ParameterIndex == ParamIndex,
            _ => true,
        };
    }

    /// <summary>Whether this address has a lane with points.</summary>
    public bool HasAutomation(TrackCollection tracks, out int lane)
    {
        lane = -1;
        if (tracks.FindById(TrackId)?.Automation is not { } lanes) return false;
        lane = FindLane(lanes);
        return lane >= 0 && lanes.TryGetInfo(lane, out var info) && info.PointCount > 0;
    }
}

/// <summary>One lane as read from the engine: what it targets, where in a rack, and its plug-in id.</summary>
public readonly record struct LaneSnapshot(AutomationLaneInfo Info, int Chain, int Slot, string ParamId)
{
    public static List<LaneSnapshot> Read(AutomationLanes lanes)
    {
        int n = lanes.Count;
        var list = new List<LaneSnapshot>(n);
        for (int i = 0; i < n; i++)
        {
            lanes.TryGetInfo(i, out var info);
            int chain = -1, slot = -1;
            if (lanes.TryGetPath(i, out int c, out int s)) (chain, slot) = (c, s);
            list.Add(new(info, chain, slot, info.Target == AutomationTarget.PluginParameter ? lanes.GetParameterId(i) : ""));
        }
        return list;
    }
}
