// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// MCP tools — tracks: add/remove, mixer state, grouping, sends.

using System.ComponentModel;
using ModelContextProtocol.Server;
using Nota.Application;
using Nota.Application.Editing;

namespace Nota.Mcp.Tools;

[McpServerToolType]
public sealed class TrackTools(IAudioEngine engine, IEngineDispatch dispatch, IArrangementRefresh refresh)
    : EngineTools(engine, dispatch, refresh)
{
    [McpServerTool(Name = "add_audio_track"), ToolSafety(Safety.Change), Description("Add an audio track. Returns its track id.")]
    public Task<int> AddAudioTrack() => Mutate(() => E.AddAudioTrack());

    [McpServerTool(Name = "add_return_track"), ToolSafety(Safety.Change), Description("Add a return (aux/FX) bus. Returns its track id (0 if all return slots are used).")]
    public Task<int> AddReturnTrack() => Mutate(() => E.AddReturnTrack());

    [McpServerTool(Name = "add_group_track"), ToolSafety(Safety.Change), Description("Add an empty group (submix) track. Returns its track id.")]
    public Task<int> AddGroupTrack() => Mutate(() => E.AddGroupTrack());

    [McpServerTool(Name = "remove_track"), ToolSafety(Safety.Destroy), Description("Remove a track by id. This is also how an instrument is deleted: an instrument track never stands without one (set_track_instrument swaps it).")]
    public Task<bool> RemoveTrack([Description("Track id")] int trackId) => Mutate(() => E.RemoveTrack(trackId));

    [McpServerTool(Name = "rename_track"), ToolSafety(Safety.Change), Description("Set a track's display name.")]
    public Task RenameTrack(int trackId, string name) => Mutate(() => E.SetTrackName(trackId, name));

    [McpServerTool(Name = "set_track_color"), ToolSafety(Safety.Change), Description("Set a track's colour palette index (0..7).")]
    public Task SetTrackColor(int trackId, int colorIndex) => Mutate(() => E.SetTrackColorIndex(trackId, colorIndex));

    [McpServerTool(Name = "set_piano_fold"), ToolSafety(Safety.Change), Description("Fold a track's piano roll on or off: folded, it shows only the scale's notes (or, on a Drum Rack, one named row per pad), plus any pitch a note sits on.")]
    public Task SetPianoFold(int trackId, bool on) => Mutate(() => E.SetTrackPianoFold(trackId, on));

    [McpServerTool(Name = "get_piano_fold"), ToolSafety(Safety.Read), Description("Whether a track's piano roll is folded.")]
    public Task<bool> GetPianoFold(int trackId) => Read(() => E.GetTrackPianoFold(trackId));

    [McpServerTool(Name = "set_group_link"), ToolSafety(Safety.Change), Description("Link a group's tracks for editing and recording (Link): arming one arms them all, and clips selected or edited in the Arrangement take the clips at the same position on the other tracks along. One undo step. MCP edits are not linked; they act on the clips they name. Returns false when the track is not a group.")]
    public Task<bool> SetGroupLink([Description("Group track id")] int trackId, bool on) => Mutate(() => E.SetTrackEditLink(trackId, on));

    [McpServerTool(Name = "get_group_link"), ToolSafety(Safety.Read), Description("Whether a group's Link is on.")]
    public Task<bool> GetGroupLink([Description("Group track id")] int trackId) => Read(() => E.GetTrackEditLink(trackId));

    [McpServerTool(Name = "set_track_volume"), ToolSafety(Safety.Change), Description("Set a track's fader level (0..1 linear).")]
    public Task SetTrackVolume(int trackId, [Description("Linear gain 0..1")] float volume)
        => Mutate(() => MixEdit.Step(E, () => E.SetTrackVolume(trackId, Math.Clamp(volume, 0f, 1f)), MixTarget.Volume(trackId)));   // one undo step

    [McpServerTool(Name = "set_track_pan"), ToolSafety(Safety.Change), Description("Set a track's pan (-1 left .. 0 centre .. +1 right).")]
    public Task SetTrackPan(int trackId, [Description("-1..1")] float pan)
        => Mutate(() => MixEdit.Step(E, () => E.SetTrackPan(trackId, Math.Clamp(pan, -1f, 1f)), MixTarget.Pan(trackId)));   // one undo step

    [McpServerTool(Name = "set_track_mute"), ToolSafety(Safety.Change), Description("Mute or unmute a track.")]
    public Task SetTrackMute(int trackId, bool mute) => Mutate(() => E.SetTrackMute(trackId, mute));

    [McpServerTool(Name = "set_track_solo"), ToolSafety(Safety.Change), Description("Solo or unsolo a track.")]
    public Task SetTrackSolo(int trackId, bool solo) => Mutate(() => E.SetTrackSolo(trackId, solo));

    [McpServerTool(Name = "set_track_arm"), ToolSafety(Safety.Change), Description("Arm or disarm a track for recording.")]
    public Task SetTrackArm(int trackId, bool armed) => Mutate(() => E.SetTrackArmed(trackId, armed));

    [McpServerTool(Name = "move_track"), ToolSafety(Safety.Change), Description("Reorder a (non-return) track to a new index within the regular track list.")]
    public Task MoveTrack(int trackId, int toIndex) => Mutate(() => E.MoveTrack(trackId, toIndex));

    [McpServerTool(Name = "group_tracks"), ToolSafety(Safety.Change), Description("Group the given tracks under a new group track. Returns the group track id (or -1).")]
    public Task<int> GroupTracks(int[] trackIds) => Mutate(() => E.CreateGroup(trackIds));

    [McpServerTool(Name = "ungroup"), ToolSafety(Safety.Change), Description("Dissolve a group; its children reparent up one level.")]
    public Task Ungroup(int groupId) => Mutate(() => E.Ungroup(groupId));

    [McpServerTool(Name = "set_track_group"), ToolSafety(Safety.Change), Description("Move a track into a group (groupId = -1 for top level).")]
    public Task SetTrackGroup(int trackId, int groupId) => Mutate(() => E.SetTrackGroup(trackId, groupId));

    [McpServerTool(Name = "set_send"), ToolSafety(Safety.Change), Description("Set a track's post-fader send level (0..1) to a return bus (0-based). Not an undo step.")]
    public Task SetSend(int trackId, int returnBus, [Description("0..1")] float level) => Mutate(() => E.SetTrackSend(trackId, returnBus, Math.Clamp(level, 0f, 1f)));   // a live level, not an undo step (specs/069)
}
