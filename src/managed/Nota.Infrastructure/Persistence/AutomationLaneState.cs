// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Saves a track's automation lanes and puts them back: the lane ids an agent holds stay good
// after a reopen, and a send lane finds its return again (specs/142).

using System.Collections.Generic;
using System.Linq;
using Nota.Engine;

namespace Nota.Infrastructure;

internal sealed class AutomationLaneState
{
    private readonly TrackCollection _tracks;
    private readonly List<string> _warnings;
    private readonly int _next;
    private readonly Dictionary<int, Dictionary<int, int>> _modulators = [];   // track id -> saved node id -> its id now

    /// <summary>Starts a load. New lanes take ids past every saved one, so none is in the way when a
    /// lane gets its own back.</summary>
    public AutomationLaneState(TrackCollection tracks, ProjectDocument? doc, List<string> warnings)
    {
        (_tracks, _warnings) = (tracks, warnings);
        // Template insertions allocate fresh lane ids in the destination project.
        if (doc is null) return;
        int top = doc.Tracks.SelectMany(t => t.Automation).Concat(doc.Master?.Automation ?? [])
            .Select(l => l.Id ?? 0).DefaultIfEmpty(0).Max();
        _next = System.Math.Max(doc.NextLaneId ?? 1, top + 1);
        tracks.NextAutomationLaneId = _next;
    }

    /// <summary>Every lane is back: the next new one takes the id it would have taken before the save.</summary>
    public void Finish() => _tracks.NextAutomationLaneId = _next;

    /// <summary>CV nodes get new ids on load: their lanes follow them (specs/164).</summary>
    public void UseModulators(Track track, Dictionary<int, int> savedToNew) => _modulators[track.Id] = savedToNew;

    /// <param name="track">The track, or the master.</param>
    /// <param name="idToIndex">Live track id to document index.</param>
    public static List<AutomationLaneDto> Capture(Track track, IReadOnlyDictionary<int, int> idToIndex)
    {
        var lanes = new List<AutomationLaneDto>();
        var automation = track.Automation;
        int laneCount = automation.Count;
        for (int l = 0; l < laneCount; l++)
        {
            if (!automation.TryGetInfo(l, out var info)) continue;
            bool send = info.Target == AutomationTarget.Send;
            bool nested = automation.TryGetPath(l, out int laneChain, out int laneSlot);
            lanes.Add(new AutomationLaneDto
            {
                Id = automation.GetId(l),
                Chain = nested && laneChain >= 0 ? laneChain : null,
                Slot = nested && laneChain >= 0 ? laneSlot : null,
                Target = (int)info.Target,
                DeviceIndex = send ? -1 : info.DeviceIndex,
                ReturnTrack = send && idToIndex.TryGetValue(automation.GetReturnId(l), out int ret) ? ret : null,
                // A send lane from an older project stays silent until the user turns it on (specs/166).
                Overridden = send && automation.IsOverridden(l) ? true : null,
                ParamIndex = info.ParameterIndex,
                PluginParamId = info.Target == AutomationTarget.PluginParameter ? automation.GetParameterId(l) : null,
                Points = System.Array.ConvertAll(automation.GetPoints(l), AutomationPointDto.FromEngine),
            });
        }
        return lanes;
    }

    /// <summary>Recreates saved lanes on a track (or the master) whose devices are already rebuilt, so
    /// DeviceParam lanes resolve to the same chain positions; plugin-param lanes by stable id; send
    /// lanes by the return at their document index in <paramref name="loaded"/>.</summary>
    public void Apply(Track track, IEnumerable<AutomationLaneDto> saved, IReadOnlyList<Track?>? loaded = null)
    {
        var automation = track.Automation;
        var devices = track.Devices;
        foreach (var lane in saved)
        {
            int li;
            if (lane.Chain is int lc) // a lane on a device grouped into a rack (specs/044)
            {
                li = automation.AddNested((AutomationTarget)lane.Target, lane.DeviceIndex, lc, lane.Slot ?? 0,
                                          lane.ParamIndex, lane.PluginParamId);
                if (li < 0) { _warnings.Add("Couldn't recreate an automation lane on a device in a rack."); continue; }
            }
            else if ((AutomationTarget)lane.Target == AutomationTarget.Send)
            {
                li = lane.ReturnTrack is int r && r >= 0 && r < (loaded?.Count ?? 0) && loaded![r] is { } ret
                    ? lane.Overridden == true ? automation.AddSilentSend(ret.Id) : automation.AddSend(ret.Id) : -1;
                if (li < 0) { _warnings.Add("Couldn't recreate a send automation lane: its return is missing."); continue; }
            }
            else if ((AutomationTarget)lane.Target == AutomationTarget.PluginParameter)
            {
                string pid = lane.PluginParamId ?? "";
                li = automation.AddPluginLane(lane.DeviceIndex, pid);
                if (li < 0) { _warnings.Add("Couldn't recreate a plugin-param automation lane."); continue; }
                // Keep the data, but flag if the id no longer maps to a live param
                // (plugin updated/replaced): the envelope stays saved, just inert.
                if (!PluginParamExists(devices, lane.DeviceIndex, pid))
                    _warnings.Add($"Plugin parameter \"{pid}\" not found — its automation was kept but is inactive.");
            }
            else if ((AutomationTarget)lane.Target == AutomationTarget.ModulatorParameter)
            {
                li = _modulators.GetValueOrDefault(track.Id)?.TryGetValue(lane.DeviceIndex, out int node) == true
                    ? automation.Add(AutomationTarget.ModulatorParameter, node, lane.ParamIndex) : -1;
                if (li < 0) { _warnings.Add("Couldn't recreate an automation lane on a CV node."); continue; }
            }
            else
            {
                li = automation.Add((AutomationTarget)lane.Target, lane.DeviceIndex, lane.ParamIndex);
                if (li < 0) { _warnings.Add("Couldn't recreate an automation lane."); continue; }
            }
            // An older project has no ids: its lanes keep the ones they were just given.
            if (_next != 0 && lane.Id is > 0 and int id) automation.RestoreId(li, id);
            if (lane.Points.Length > 0)
                try { automation.SetPoints(li, System.Array.ConvertAll(lane.Points, p => p.ToEnginePoint())); }
                catch (EngineException) when ((AutomationTarget)lane.Target == AutomationTarget.Send)
                {
                    automation.Remove(li);
                    _warnings.Add("Left out a send automation lane: the send would feed back into itself.");
                    continue;
                }
        }
    }

    // Does a hosted plugin still expose a parameter with this stable id? (M9-B4)
    private static bool PluginParamExists(DeviceChain devices, int deviceIndex, string paramId)
    {
        // Still loading (specs/113): its lanes resolve when it attaches; nothing to warn about yet.
        if (devices.GetPluginLoadStatus(deviceIndex).State != Nota.Engine.PluginLoadState.Loaded) return true;
        int n = devices.GetPluginParameterCount(deviceIndex);
        for (int i = 0; i < n; i++)
            if (devices.GetPluginParameterId(deviceIndex, i) == paramId) return true;
        return false;
    }
}
