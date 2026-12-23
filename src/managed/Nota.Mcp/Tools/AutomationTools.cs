// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// MCP tools — parameter automation lanes. A point's Value is in the target's native units
// (Volume: 0..1 linear, Pan: -1..1, DeviceParam: the param's own range, PluginParam: 0..1,
// a MIDI controller: a CC 0..1, the pitch wheel -1..1);
// Curve shapes the segment to the next point (0 linear, -1..1).

using System.ComponentModel;
using ModelContextProtocol.Server;
using Nota.Application;
using Nota.Engine;
using EngineAutomationPoint = Nota.Engine.AutomationPoint;
using EngineAutomationTarget = Nota.Engine.AutomationTarget;

namespace Nota.Mcp.Tools;

[McpServerToolType]
public sealed class AutomationTools(TrackCollection tracks, EditHistory history, IEngineDispatch dispatch, IArrangementRefresh refresh)
    : ToolGroup(dispatch, refresh, history.BeginGroup, history.EndGroup)
{
    public sealed record Lane(int Index, string Target, int DeviceIndex, int ParamIndex, int PointCount,
        [property: Description("For a midi_cc lane: the controller's name (Sustain, Mod wheel, CC 74); paramIndex is its id")] string? Controller = null,
        [property: Description("A hand move took the lane over (record off): it doesn't play until reenable_automation")] bool Overridden = false);
    public sealed record Point(double Beat, float Value, float Curve);

    private static string TargetName(EngineAutomationTarget t) => t switch
    { EngineAutomationTarget.Volume => "volume", EngineAutomationTarget.Pan => "pan", EngineAutomationTarget.DeviceParameter => "device_param",
      EngineAutomationTarget.PluginParameter => "plugin_param", EngineAutomationTarget.MidiEffectParameter => "midi_param",
      EngineAutomationTarget.Send => "send", EngineAutomationTarget.Tempo => "tempo", EngineAutomationTarget.MidiController => "midi_cc",
      _ => t.ToString() };

    // The targets add_automation_lane takes (#627): anything else is refused instead of quietly
    // becoming a volume lane. The names and their meanings live in the tool's description; the
    // refusal itself carries the rest, so the tool list every client loads stays in its budget.
    private const string LaneTargets = "volume, pan, device_param, midi_param, tempo or midi_cc";

    [McpServerTool(Name = "list_automation"), ToolSafety(Safety.Read), Description("List a track's automation lanes (index, target, device/param index, point count).")]
    public Task<Lane[]> ListAutomation(int trackId) => Read(() =>
    {
        if (tracks.FindById(trackId) is not { } track) return [];
        int c = track.Automation.Count;
        var lanes = new Lane[c];
        for (int i = 0; i < c; i++)
        {
            track.Automation.TryGetInfo(i, out var li);
            lanes[i] = new Lane(i, TargetName(li.Target), li.DeviceIndex, li.ParameterIndex, li.PointCount,
                li.Target == EngineAutomationTarget.MidiController ? MidiController.Name(li.ParameterIndex) : null,
                track.Automation.IsOverridden(i));
        }
        return lanes;
    });

    [McpServerTool(Name = "get_automation_points"), ToolSafety(Safety.Read), Description("Get the breakpoints of an automation lane (beat, value in native units, curve).")]
    public Task<Point[]> GetAutomationPoints(int trackId, int laneIndex)
        => Read(() => tracks.FindById(trackId) is { } track
            ? Array.ConvertAll(track.Automation.GetPoints(laneIndex), p => new Point(p.Beat, p.Value, p.Curve))
            : []);

    [McpServerTool(Name = "set_automation_points"), ToolSafety(Safety.Change), Description("Replace an automation lane's breakpoints (sorted by beat).")]
    public Task SetAutomationPoints(int trackId, int laneIndex, Point[] points)
        => Mutate(() => tracks.FindById(trackId)?.Automation.SetPoints(laneIndex, Array.ConvertAll(points, p => new EngineAutomationPoint(p.Beat, p.Value, p.Curve))));

    [McpServerTool(Name = "add_automation_lane"), ToolSafety(Safety.Change), Description(
        "Add an automation lane. target: \"volume\", \"pan\", \"device_param\" (with deviceIndex+paramIndex) or "
        + "\"midi_param\" (a MIDI effect: deviceIndex = its index from list_midi_fx, paramIndex from describe_device). "
        + "A send is not an automation target: \"send\" returns -1. "
        + "\"tempo\" (BPM 20–300) only on the master (get_overview masterTrackId): it is the project tempo — "
        + "its points (a pair on one beat is a jump, curve shapes a ramp) drive playback, the grid and export. "
        + "The master (masterTrackId) also takes \"pan\" and \"device_param\" on its own devices; its volume "
        + "is not a lane here (returns -1) and it has no MIDI effects. "
        + "\"midi_cc\" (instrument tracks only) automates a MIDI controller sent to the instrument: ctl is its number "
        + "(0..127, 128 pitch wheel, 129 channel pressure) or name (sustain, mod_wheel, pitch_wheel, channel_pressure, "
        + "expression, breath, cc74); values are a CC 0..1 (pedals down at >= 0.5) or the wheel -1..1. Where the lane has "
        + "points it overrides the clips' data for that controller. "
        + "Returns the lane index.")]
    public Task<int> AddAutomationLane(int trackId, string target, int deviceIndex = -1, int paramIndex = -1,
        [Description("For target midi_cc: the controller, a number or a name")] string? ctl = null) => Mutate(() =>
    {
        if (target.Equals("send", StringComparison.OrdinalIgnoreCase)) return -1;   // specs/069
        if (tracks.FindById(trackId) is not { } track) return -1;
        if (target.Equals("midi_cc", StringComparison.OrdinalIgnoreCase))
            return track.Automation.Add(EngineAutomationTarget.MidiController, -1,
                ctl is { Length: > 0 } ? MidiTools.ResolveCtl(ctl) : paramIndex);
        // #627: an unknown target is refused with the valid names; it never falls back to volume.
        var t = target.ToLowerInvariant() switch
        { "volume" => EngineAutomationTarget.Volume, "pan" => EngineAutomationTarget.Pan,
          "device_param" => EngineAutomationTarget.DeviceParameter, "midi_param" => EngineAutomationTarget.MidiEffectParameter,
          "tempo" => EngineAutomationTarget.Tempo,
          _ => throw new ArgumentException($"\"{target}\" is not an automation lane target ({LaneTargets}; a hosted plug-in's parameter: add_plugin_param_automation).") };
        return track.Automation.Add(t, deviceIndex, paramIndex);
    });

    [McpServerTool(Name = "add_instrument_param_automation"), ToolSafety(Safety.Change), Description("Add an automation lane for a track-instrument parameter (by its stable id from get_instrument_params). Returns the lane index.")]
    public Task<int> AddInstrumentParamAutomation(int trackId, string paramId) => Mutate(() => tracks.FindById(trackId)?.Automation.AddPluginLane(-1, paramId) ?? -1);

    [McpServerTool(Name = "add_plugin_param_automation"), ToolSafety(Safety.Change), Description(
        "Add an automation lane for a parameter of a hosted plug-in effect (deviceIndex in the track's effect chain, "
        + "paramId = its stable id from describe_device). Works on the master (masterTrackId) too. Returns the lane index, -1 if not found.")]
    public Task<int> AddPluginParamAutomation(int trackId, int deviceIndex, string paramId)
        => Mutate(() => deviceIndex < 0 ? -1 : tracks.FindById(trackId)?.Automation.AddPluginLane(deviceIndex, paramId) ?? -1);

    [McpServerTool(Name = "reenable_automation"), ToolSafety(Safety.Change), Description(
        "Hand overridden automation back to playback: a lane a hand move took over (list_automation overridden) "
        + "plays its points again. With laneIndex, that lane only; without, every overridden lane on the track. "
        + "Returns how many lanes were re-enabled.")]
    public Task<int> ReenableAutomation(int trackId, int laneIndex = -1) => Mutate(() =>
    {
        if (tracks.FindById(trackId)?.Automation is not { } lanes) return 0;
        if (laneIndex >= 0) return lanes.Reenable(laneIndex) ? 1 : 0;
        int n = 0;
        for (int i = 0; i < lanes.Count; i++) n += lanes.Reenable(i) ? 1 : 0;
        return n;
    });

    [McpServerTool(Name = "remove_automation_lane"), ToolSafety(Safety.Destroy), Description("Remove an automation lane by index.")]
    public Task RemoveAutomationLane(int trackId, int laneIndex) => Mutate(() => tracks.FindById(trackId)?.Automation.Remove(laneIndex));
}
