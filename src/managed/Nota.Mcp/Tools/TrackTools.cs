// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// MCP tools — tracks: add/remove, mixer state, grouping, sends.

using System.ComponentModel;
using ModelContextProtocol.Server;
using Nota.Application;
using Nota.Application.Editing;
using Nota.Engine;

namespace Nota.Mcp.Tools;

[McpServerToolType]
public sealed class TrackTools(TrackCollection tracks, Mixer mixer, EditHistory history, IEngineDispatch dispatch, IArrangementRefresh refresh)
    : ToolGroup(dispatch, refresh, history.BeginGroup, history.EndGroup)
{
    [McpServerTool(Name = "add_audio_track"), ToolSafety(Safety.Change), Description("Add an audio track. Returns its track id.")]
    public Task<int> AddAudioTrack() => Mutate(() => tracks.AddAudio().Id);

    [McpServerTool(Name = "add_return_track"), ToolSafety(Safety.Change), Description("Add a return (aux/FX) bus. Returns its track id (0 if all return slots are used).")]
    public Task<int> AddReturnTrack() => Mutate(() => tracks.AddReturn()?.Id ?? 0);

    [McpServerTool(Name = "add_group_track"), ToolSafety(Safety.Change), Description("Add an empty group (submix) track. Returns its track id.")]
    public Task<int> AddGroupTrack() => Mutate(() => AddGroup());

    [McpServerTool(Name = "remove_track"), ToolSafety(Safety.Destroy), Description("Remove a track by id. This is also how an instrument is deleted: an instrument track never stands without one (set_track_instrument swaps it).")]
    public Task<bool> RemoveTrack([Description("Track id")] int trackId) => Mutate(() => tracks.FindById(trackId) is { } track && tracks.Remove(track));

    [McpServerTool(Name = "rename_track"), ToolSafety(Safety.Change), Description("Set a track's display name.")]
    public Task RenameTrack(int trackId, string name) => Mutate(() => SetTrack(trackId, track => track.Name = name));

    [McpServerTool(Name = "set_track_color"), ToolSafety(Safety.Change), Description("Set a track's colour palette index (0..7).")]
    public Task SetTrackColor(int trackId, int colorIndex) => Mutate(() => SetTrack(trackId, track => track.ColorIndex = colorIndex));

    [McpServerTool(Name = "set_piano_fold"), ToolSafety(Safety.Change), Description("Fold a track's piano roll on or off: folded, it shows only the scale's notes (or, on a Drum Rack, one named row per pad), plus any pitch a note sits on.")]
    public Task SetPianoFold(int trackId, bool on) => Mutate(() => SetTrack(trackId, track => track.IsPianoFolded = on));

    [McpServerTool(Name = "get_piano_fold"), ToolSafety(Safety.Read), Description("Whether a track's piano roll is folded.")]
    public Task<bool> GetPianoFold(int trackId) => Read(() => tracks.FindById(trackId)?.IsPianoFolded ?? false);

    [McpServerTool(Name = "set_group_link"), ToolSafety(Safety.Change), Description("Link a group's tracks for editing and recording (Link): arming one arms them all, and clips selected or edited in the Arrangement take the clips at the same position on the other tracks along. One undo step. MCP edits are not linked; they act on the clips they name. Returns false when the track is not a group.")]
    public Task<bool> SetGroupLink([Description("Group track id")] int trackId, bool on) => Mutate(() => tracks.FindById(trackId)?.SetEditLink(on) ?? false);

    [McpServerTool(Name = "get_group_link"), ToolSafety(Safety.Read), Description("Whether a group's Link is on.")]
    public Task<bool> GetGroupLink([Description("Group track id")] int trackId) => Read(() => tracks.FindById(trackId)?.IsEditLinked ?? false);

    [McpServerTool(Name = "set_track_volume"), ToolSafety(Safety.Change), Description("Set a track's fader level (0..1 linear).")]
    public Task SetTrackVolume(int trackId, [Description("Linear gain 0..1")] float volume)
        => Mutate(() => MixEdit.Step(mixer, () => SetTrack(trackId, track => track.SetVolume(Math.Clamp(volume, 0f, 1f))), MixGestureTarget.Volume(trackId)));   // one undo step

    [McpServerTool(Name = "set_track_pan"), ToolSafety(Safety.Change), Description("Set a track's pan (-1 left .. 0 centre .. +1 right).")]
    public Task SetTrackPan(int trackId, float pan)
        => Mutate(() => MixEdit.Step(mixer, () => SetTrack(trackId, track => track.SetPan(Math.Clamp(pan, -1f, 1f))), MixGestureTarget.Pan(trackId)));   // one undo step

    [McpServerTool(Name = "set_track_mute"), ToolSafety(Safety.Change), Description("Mute a track.")]
    public Task SetTrackMute(int trackId, bool mute) => Mutate(() => SetTrack(trackId, track => track.SetMute(mute)));

    [McpServerTool(Name = "set_track_solo"), ToolSafety(Safety.Change), Description("Solo a track. safe: heard while others are soloed.")]
    public Task SetTrackSolo(int trackId, bool? solo = null, bool? safe = null) => Mutate(() => SetTrack(trackId, track =>
    {
        if (solo is { } s) track.SetSolo(s);
        if (safe is { } keep) track.SetSoloSafe(keep);
    }));

    [McpServerTool(Name = "set_track_arm"), ToolSafety(Safety.Change), Description("Arm a track for recording.")]
    public Task SetTrackArm(int trackId, bool armed) => Mutate(() => SetTrack(trackId, track => track.SetArmed(armed)));

    [McpServerTool(Name = "move_track"), ToolSafety(Safety.Change), Description("Move a (non-return) track to an index in the track list.")]
    public Task MoveTrack(int trackId, int toIndex) => Mutate(() => SetTrack(trackId, track => tracks.TryMove(track, toIndex)));

    [McpServerTool(Name = "group_tracks"), ToolSafety(Safety.Change), Description("Group the given tracks under a new group track. Returns the group track id (or -1).")]
    public Task<int> GroupTracks(int[] trackIds) => Mutate(() => tracks.Group(trackIds)?.Id ?? -1);

    [McpServerTool(Name = "ungroup"), ToolSafety(Safety.Change), Description("Dissolve a group; its children reparent up one level.")]
    public Task Ungroup(int groupId) => Mutate(() => SetTrack(groupId, group => tracks.TryUngroup(group)));

    [McpServerTool(Name = "set_track_group"), ToolSafety(Safety.Change), Description("Move a track into a group (groupId = -1 for top level).")]
    public Task SetTrackGroup(int trackId, int groupId) => Mutate(() => SetGroup(trackId, groupId));

    [McpServerTool(Name = "set_send"), ToolSafety(Safety.Change), Description("Set a track's post-fader send level (0..1) to a return bus (0-based). One undo step.")]
    public Task SetSend(int trackId, int returnBus, [Description("0..1")] float level) => Mutate(() => MixEdit.Step(mixer, () => SetTrack(trackId, track => track.SetSend(returnBus, Math.Clamp(level, 0f, 1f))), MixGestureTarget.Send(trackId, returnBus)));   // one undo step

    private void SetTrack(int trackId, Action<Track> action)
    {
        if (tracks.FindById(trackId) is { } track) action(track);
    }

    private void SetGroup(int trackId, int groupId)
    {
        var group = groupId >= 0 ? tracks.FindById(groupId) : null;
        if ((groupId < 0 || group is not null) && tracks.FindById(trackId) is { } track)
            tracks.TrySetGroup(track, group);
    }

    private int AddGroup()
    {
        try { return tracks.AddGroup().Id; }
        catch (InvalidOperationException) { return -1; }
    }

}
