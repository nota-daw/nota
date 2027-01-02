// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Finds the one automation lane an MCP call means (specs/142): by its id, by what it controls, or
// (deprecated) by its position. Anything that names no lane, or two, throws before an edit starts.

using Nota.Engine;

namespace Nota.Mcp.Tools;

internal readonly record struct LaneAddress(int? Id, string? Target, int? DeviceIndex, int? ParamIndex, string? ParamId, string? Ctl, int? ReturnTrackId, int? Index)
{
    private const string Targets = "volume, pan, send, device_param, midi_param, plugin_param, cv_param, tempo or midi_cc";

    public (AutomationLanes Lanes, int Index) Resolve(TrackCollection tracks, int trackId)
    {
        var lanes = tracks.FindById(trackId)?.Automation ?? throw new ArgumentException($"No track {trackId}.");
        int? byId = Id is { } id ? ById(lanes, trackId, id) : null;
        int? byTarget = Target is null && DeviceIndex is null && ParamIndex is null && ParamId is null && Ctl is null && ReturnTrackId is null
            ? null : ByTarget(lanes, trackId);
        int? byIndex = Index is { } at
            ? at >= 0 && at < lanes.Count ? at : throw new ArgumentException($"Track {trackId} has no automation lane at laneIndex {at}.")
            : null;
        int found = byId ?? byTarget ?? byIndex
            ?? throw new ArgumentException("Which lane? Give laneId, or target with its device and parameter.");
        if ((byTarget ?? found) != found || (byIndex ?? found) != found)
            throw new ArgumentException("laneId, target and laneIndex name different lanes; give one of them.");
        return (lanes, found);
    }

    private static int ById(AutomationLanes lanes, int trackId, int id) =>
        lanes.IndexOf(id) is >= 0 and var i ? i : throw new ArgumentException($"Track {trackId} has no automation lane with laneId {id}.");

    private int ByTarget(AutomationLanes lanes, int trackId)
    {
        string name = Target?.ToLowerInvariant() ?? throw new ArgumentException($"target is missing ({Targets}).");
        var (target, device, param, paramId) = name switch
        {
            "volume" => (AutomationTarget.Volume, -1, -1, ""),
            "pan" => (AutomationTarget.Pan, -1, -1, ""),
            "tempo" => (AutomationTarget.Tempo, -1, -1, ""),
            "device_param" => (AutomationTarget.DeviceParameter, Need(DeviceIndex, "deviceIndex"), Need(ParamIndex, "paramIndex"), ""),
            "midi_param" => (AutomationTarget.MidiEffectParameter, Need(DeviceIndex, "deviceIndex"), Need(ParamIndex, "paramIndex"), ""),
            "cv_param" => (AutomationTarget.ModulatorParameter, Need(DeviceIndex, "deviceIndex (the node's id)"), Need(ParamIndex, "paramIndex"), ""),
            "plugin_param" => (AutomationTarget.PluginParameter, Need(DeviceIndex, "deviceIndex (-1 = the instrument)"), -1,
                ParamId is { Length: > 0 } p ? p : throw Missing("paramId")),
            "midi_cc" => (AutomationTarget.MidiController, -1, Controller(), ""),
            "send" => (AutomationTarget.Send, Need(ReturnTrackId, "returnTrackId"), -1, ""),
            _ => throw new ArgumentException($"\"{Target}\" is not an automation lane target ({Targets})."),
        };
        int found = -1;
        for (int i = 0; i < lanes.Count; i++)
        {
            // A lane inside a rack shares its rack's device index: it is reached by id only.
            if (!lanes.TryGetInfo(i, out var info) || info.Target != target || lanes.TryGetPath(i, out int chain, out _) && chain >= 0) continue;
            bool match = target switch
            {
                AutomationTarget.PluginParameter => info.DeviceIndex == device && lanes.GetParameterId(i) == paramId,
                AutomationTarget.DeviceParameter or AutomationTarget.MidiEffectParameter or AutomationTarget.ModulatorParameter => info.DeviceIndex == device && info.ParameterIndex == param,
                AutomationTarget.MidiController => info.ParameterIndex == param,
                AutomationTarget.Send => lanes.GetReturnId(i) == device,
                _ => true,
            };
            if (!match) continue;
            if (found >= 0) throw new ArgumentException($"Track {trackId} has more than one such {name} lane; give its laneId (list_automation).");
            found = i;
        }
        return found >= 0 ? found : throw new ArgumentException($"Track {trackId} has no such {name} lane.");
    }

    private int Controller()
    {
        if (Ctl is not { Length: > 0 } name) return Need(ParamIndex, "ctl");
        int ctl = MidiTools.ResolveCtl(name);
        return ParamIndex is null || ParamIndex == ctl ? ctl
            : throw new ArgumentException($"ctl \"{name}\" and paramIndex {ParamIndex} name different controllers; give ctl alone.");
    }

    private int Need(int? value, string name) => value ?? throw Missing(name);
    private ArgumentException Missing(string name) => new($"target \"{Target}\" also needs {name}.");
}
