// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// MCP tools — the Session (clip-launcher) view: a grid of slots (scene × track). A slot holds a
// looping MIDI or audio clip you launch/stop live; launches quantise to the global launch grid
// (or the clip's own quantum). Clips carry a name, colour and launch properties (launch mode,
// legato, loop, follow actions); scenes carry a name, colour, tempo / signature and a scene
// follow action. Slot state: 0 empty, 1 filled, 2 queued (about to start), 3 playing,
// 4 recording, 5 record pending (a retried / quantized take waiting for its launch quantum).

using System.ComponentModel;
using ModelContextProtocol.Server;
using Nota.Application;

namespace Nota.Mcp.Tools;

[McpServerToolType]
public sealed class SessionTools(IAudioEngine engine, IEngineDispatch dispatch, IArrangementRefresh refresh)
    : EngineTools(engine, dispatch, refresh)
{
    public sealed record Note(int Pitch, double Start, double Length, float Velocity,
        [property: Description("Articulation id in the track's articulation map, 0 = none. Keep the value get_session_notes returned when you write a note back.")] int Articulation = 0);
    public sealed record FollowAction(string Action, int Chance);
    public sealed record Slot(int TrackId, int Scene, string State, double LengthBeats, string Name, int Color,
        string LaunchMode, double? QuantBeats, bool Legato, bool Loop, float VelocityAmount,
        FollowAction A, FollowAction B, double FollowBeats, int JumpScene,
        [property: Description("True = this clip's follow actions are bypassed (held) while their settings stay as shown.")] bool FollowBypass);
    public sealed record Scene(int Index, string Name, int Color, double? Tempo, string? Signature, double? FollowNextAfterBeats);
    public sealed record TrackState(int TrackId, int PlayingScene, double PositionBeats);
    public sealed record SlotRef(int TrackId, int Scene);
    public sealed record PreparedSlot(int TrackId, int Scene,
        [property: Description("\"open\" (records until stopped) or \"fixed\" (bars + beats).")] string Mode, int Bars, int Beats,
        [property: Description("Beats the next take into this slot would record now (0 = until stopped).")] double ResolvedBeats);
    public sealed record SessionSnapshot(int SceneCount, double LaunchQuantBeats, bool FollowActions, double RecordLengthBeats,
        Scene[] Scenes, Slot[] FilledSlots, TrackState[] Playing, SlotRef[] NoStopButton,
        [property: Description("Empty slots with a next-take length of their own (the rest follow RecordLengthBeats).")] PreparedSlot[] PreparedSlots,
        [property: Description("Slots with a landing rule: what launches once a fresh take recorded into the slot is ready to play.")] LandingRule[] LandingRules);
    public sealed record LandingRule(int TrackId, int Scene,
        [property: Description("\"next_scene\" (wraps to the first) or \"scene\".")] string Action,
        [property: Description("The scene launched when Action is \"scene\".")] int TargetScene,
        [property: Description("Launch quantum in beats; -1 = the global launch quantization, 0 = at once.")] double QuantBeats);

    private static readonly string[] TakeModes = { "global", "open", "fixed" };
    private static readonly string[] LandingActions = { "off", "next_scene", "scene" };

    private static readonly string[] Modes = { "trigger", "gate", "toggle", "repeat" };
    private static readonly string[] Actions = { "none", "stop", "again", "previous", "next", "first", "last", "any", "other", "jump" };

    private static string StateName(int s) => s switch { 5 => "record pending", 4 => "recording", 3 => "playing", 2 => "queued", 1 => "filled", _ => "empty" };
    // The articulation travels both ways, so a get → edit → set round trip keeps it (specs/085).
    private static NotaNote ToEngine(Note n) => new(n.Pitch, n.Start, n.Length, Math.Clamp(n.Velocity, 0f, 1f)) { ArticulationId = Math.Max(0, n.Articulation) };
    private static Note FromEngine(NotaNote n) => new(n.Pitch, n.StartBeat, n.LengthBeats, n.Velocity, n.ArticulationId);

    private static int Parse(string? value, string[] names, string what)
    {
        int i = Array.IndexOf(names, (value ?? "").Trim().ToLowerInvariant());
        if (i < 0) throw new ArgumentException($"Unknown {what} \"{value}\" — use one of: {string.Join(", ", names)}.");
        return i;
    }

    [McpServerTool(Name = "get_session"), ToolSafety(Safety.Read), Description(
        "Snapshot of the Session (clip-launcher) grid: scene count + scene names/colours/tempo/signature/follow, "
        + "the launch quantum, the global follow-action switch, the fixed record length, every non-empty slot "
        + "(track id, scene, state, loop length in beats, name, colour, launch mode, quantum, legato, loop, velocity "
        + "amount, follow actions A/B with chances and time), which scene each track is playing (with its position "
        + "in the loop), empty slots whose stop button was removed, empty slots with a next-take length of their own, "
        + "and slots with a landing rule (the scene a freshly recorded take launches once it is ready to play). "
        + "Call before launching or filling slots.")]
    public Task<SessionSnapshot> GetSession() => Read(() =>
    {
        int scenes = E.SceneCount, n = E.TrackCount;
        var slots = new List<Slot>();
        var playing = new List<TrackState>();
        var noStop = new List<SlotRef>();
        var prepared = new List<PreparedSlot>();
        var landings = new List<LandingRule>();
        for (int i = 0; i < n; i++)
        {
            if (!E.TryGetTrackInfo(i, out var ti) || ti.IsReturn || ti.IsGroup) continue;
            int p = E.SessionPlayingSlot(ti.Id);
            if (p >= 0) playing.Add(new TrackState(ti.Id, p, Math.Round(E.SessionSlotPosition(ti.Id), 3)));
            for (int s = 0; s < scenes; s++)
            {
                if (E.TryGetSessionSlotLandingRule(ti.Id, s, out var lr) && lr.LandingAction != SlotLandingAction.Off)
                    landings.Add(new LandingRule(ti.Id, s, LandingActions[lr.Action], lr.Scene, lr.IsGlobalQuant ? -1 : lr.QuantBeats));
                int st = E.SessionSlotState(ti.Id, s);
                if (st == 0)
                {
                    if (!E.GetSessionSlotStopButton(ti.Id, s)) noStop.Add(new SlotRef(ti.Id, s));
                    if (E.TryGetSessionSlotTakeLength(ti.Id, s, out var take) && take.TakeMode != SlotTakeMode.Global)
                        prepared.Add(new PreparedSlot(ti.Id, s, TakeModes[take.Mode], take.Bars, take.Beats, E.SessionSlotTakeBeats(ti.Id, s)));
                    continue;
                }
                E.TryGetSessionClipProps(ti.Id, s, out var c);
                slots.Add(new Slot(ti.Id, s, StateName(st), E.SessionSlotLength(ti.Id, s), E.GetSessionClipName(ti.Id, s), c.Color,
                    Modes[Math.Clamp(c.LaunchMode, 0, 3)], c.QuantBeats < 0 ? null : c.QuantBeats, c.Legato != 0, c.Loop != 0, c.VelocityAmount,
                    new FollowAction(Actions[Math.Clamp(c.FollowA, 0, 9)], c.ChanceA), new FollowAction(Actions[Math.Clamp(c.FollowB, 0, 9)], c.ChanceB),
                    c.FollowBeats, c.JumpScene, c.FollowBypass != 0));
            }
        }
        var sceneList = new List<Scene>();
        for (int s = 0; s < scenes; s++)
        {
            E.TryGetSceneProps(s, out var p);
            sceneList.Add(new Scene(s, E.GetSceneName(s), p.Color, p.Tempo > 0 ? p.Tempo : null,
                p.SigNum > 0 && p.SigDen > 0 ? $"{p.SigNum}/{p.SigDen}" : null, p.Follow != 0 ? p.FollowBeats : null));
        }
        return new SessionSnapshot(scenes, E.LaunchQuant, E.SessionFollow, E.SessionRecordLength,
            sceneList.ToArray(), slots.ToArray(), playing.ToArray(), noStop.ToArray(), prepared.ToArray(), landings.ToArray());
    });

    // ---- slots -------------------------------------------------------------------------------

    [McpServerTool(Name = "add_session_midi_clip"), ToolSafety(Safety.Change), Description("Create an empty looping MIDI clip in a slot (track × scene) of the given length in beats.")]
    public Task AddSessionMidiClip(int trackId, int scene, double lengthBeats = 4.0)
        => Mutate(() => E.AddSessionMidiClip(trackId, scene, Math.Max(0.25, lengthBeats)));

    [McpServerTool(Name = "add_session_audio_file"), ToolSafety(Safety.Change), Description("Load an audio file (WAV/FLAC/MP3) into a session slot as a looping clip.")]
    public Task<bool> AddSessionAudioFile(int trackId, int scene, string path) => Mutate(() => E.AddSessionAudioFile(trackId, scene, path));

    [McpServerTool(Name = "clear_session_slot"), ToolSafety(Safety.Destroy), Description("Delete the clip in a session slot (stops it first if it is playing). Returns false if the slot was already empty.")]
    public Task<bool> ClearSessionSlot(int trackId, int scene) => Mutate(() => E.ClearSessionSlot(trackId, scene));

    [McpServerTool(Name = "copy_session_slot"), ToolSafety(Safety.Destroy), Description(
        "Copy a slot's clip (notes or audio, name, colour, launch properties) onto another slot, overwriting it. "
        + "Both tracks must be the same kind (MIDI→MIDI, audio→audio). move=true clears the source afterwards. One undo step.")]
    public Task<bool> CopySessionSlot(int srcTrackId, int srcScene, int dstTrackId, int dstScene, bool move = false) => Mutate(() =>
    {
        E.BeginUndoGroup();
        try
        {
            bool ok = E.CopySessionSlot(srcTrackId, srcScene, dstTrackId, dstScene);
            if (ok && move && (srcTrackId, srcScene) != (dstTrackId, dstScene)) E.ClearSessionSlot(srcTrackId, srcScene);
            return ok;
        }
        finally { E.EndUndoGroup(); }
    });

    [McpServerTool(Name = "get_session_notes"), ToolSafety(Safety.Read), Description("Get the notes of a session MIDI slot (pitch, start, length in beats, velocity).")]
    public Task<Note[]> GetSessionNotes(int trackId, int scene)
        => Read(() => Array.ConvertAll(E.GetSessionNotes(trackId, scene), FromEngine));

    [McpServerTool(Name = "set_session_notes"), ToolSafety(Safety.Destroy), Description("Replace all notes in a session MIDI slot (the slot must already hold a MIDI clip).")]
    public Task SetSessionNotes(int trackId, int scene, Note[] notes)
        => Mutate(() => E.SetSessionNotes(trackId, scene, Array.ConvertAll(notes, ToEngine)));

    [McpServerTool(Name = "set_session_slot_length"), ToolSafety(Safety.Change), Description("Set a session slot's loop length in beats.")]
    public Task SetSessionSlotLength(int trackId, int scene, double lengthBeats)
        => Mutate(() => E.SetSessionSlotLength(trackId, scene, Math.Max(0.25, lengthBeats)));

    [McpServerTool(Name = "set_session_clip"), ToolSafety(Safety.Change), Description(
        "Edit a filled session slot's clip; omit any argument to leave it unchanged. name: the clip name (empty = unnamed). "
        + "color: a track-palette index (base*3+shade, 0..23), -1 = the track's colour. launchMode: trigger | gate (plays while "
        + "held) | toggle (second launch stops) | repeat (retriggers each quantum while held). quantBeats: the clip's own launch "
        + "quantum in beats (0 = immediate), -1 = global. legato: start at the outgoing clip's position. loop: false = one-shot. "
        + "velocityAmount 0..1: how far launch velocity scales the clip. followA/followB: none | stop | again | previous | next | "
        + "first | last | any | other | jump; chanceA/chanceB: relative weights 0..100; followBeats: when the follow action fires "
        + "(0 = after one pass); jumpScene: the target of 'jump'. followBypass: true holds this clip's follow actions without "
        + "changing them (other clips keep following); false restores them, and the action then fires at the next multiple of "
        + "the follow time since the clip launched, never as a catch-up. Follow actions run only while the global switch is on.")]
    public Task SetSessionClip(int trackId, int scene, string? name = null, int? color = null, string? launchMode = null,
        double? quantBeats = null, bool? legato = null, bool? loop = null, float? velocityAmount = null,
        string? followA = null, int? chanceA = null, string? followB = null, int? chanceB = null,
        double? followBeats = null, int? jumpScene = null, bool? followBypass = null) => Mutate(() =>
    {
        if (!E.TryGetSessionClipProps(trackId, scene, out var p))
            throw new ArgumentException($"Slot (track {trackId}, scene {scene}) is empty.");
        E.BeginUndoGroup();
        try
        {
            if (name is not null) E.SetSessionClipName(trackId, scene, name);
            if (color is { } c) p.Color = c;
            if (launchMode is not null) p.LaunchMode = Parse(launchMode, Modes, "launch mode");
            if (quantBeats is { } q) p.QuantBeats = q < 0 ? -1 : q;
            if (legato is { } l) p.Legato = l ? 1 : 0;
            if (loop is { } lp) p.Loop = lp ? 1 : 0;
            if (velocityAmount is { } v) p.VelocityAmount = Math.Clamp(v, 0f, 1f);
            if (followA is not null) p.FollowA = Parse(followA, Actions, "follow action");
            if (followB is not null) p.FollowB = Parse(followB, Actions, "follow action");
            if (chanceA is { } ca) p.ChanceA = Math.Clamp(ca, 0, 100);
            if (chanceB is { } cb) p.ChanceB = Math.Clamp(cb, 0, 100);
            if (followBeats is { } fb) p.FollowBeats = Math.Max(0, fb);
            if (jumpScene is { } js) p.JumpScene = Math.Max(0, js);
            if (followBypass is { } fy) p.FollowBypass = fy ? 1 : 0;
            E.SetSessionClipProps(trackId, scene, p);
        }
        finally { E.EndUndoGroup(); }
    });

    [McpServerTool(Name = "set_session_slot_stop_button"), ToolSafety(Safety.Change), Description(
        "An EMPTY slot's stop button. on=true (default): launching that scene stops the track. on=false: the scene leaves "
        + "the track playing — e.g. keep the drums going while scenes change.")]
    public Task SetSessionSlotStopButton(int trackId, int scene, bool on) => Mutate(() => E.SetSessionSlotStopButton(trackId, scene, on));

    [McpServerTool(Name = "set_session_slot_take_length"), ToolSafety(Safety.Change), Description(
        "Prepare how long the next take recorded into an EMPTY Session slot runs (#503): mode \"global\" follows the "
        + "session record length (set_session_record_length), \"open\" records until stopped, \"fixed\" records bars + "
        + "beats of the current meter (1 beat to 64 bars). It does not change clips, the tempo or the global length; "
        + "the value stays with the slot after the take.")]
    public Task SetSessionSlotTakeLength(int trackId, int scene, string mode, int bars = 0, int beats = 0) => Mutate(() =>
    {
        var m = (SlotTakeMode)Parse(mode, TakeModes, "take length mode");
        if (scene < 0 || scene >= E.SceneCount) throw new ArgumentException($"No scene {scene}.");
        if (E.SessionSlotState(trackId, scene) != 0)
            throw new ArgumentException($"Slot (track {trackId}, scene {scene}) is not empty: its next-take length applies to an empty slot.");
        if (!E.SetSessionSlotTakeLength(trackId, scene, new NotaSlotTakeLength(m, bars, beats)))
            throw new ArgumentException(m == SlotTakeMode.Fixed
                ? "A fixed take length is 1 beat to 64 bars: bars 0-64, beats 0-31 (keep them below one bar of the meter)."
                : $"No track {trackId}.");
    });

    [McpServerTool(Name = "set_session_slot_landing_rule"), ToolSafety(Safety.Change), Description(
        "Set what happens once a take recorded into a Session slot is ready to play (#481): action \"next_scene\" launches "
        + "the scene below (wrapping to the first), \"scene\" launches targetScene, \"off\" removes the rule. It fires once "
        + "per take, on the next launch boundary — the global launch quantization (quantBeats -1, default) or quantBeats "
        + "(0 = at once, up to 32). Only a fresh take into an empty slot fires it, never a cancelled, discarded or empty "
        + "take, a global stop, or with follow actions off. The rule stays with the slot.")]
    public Task SetSessionSlotLandingRule(int trackId, int scene, string action, int targetScene = 0, double quantBeats = -1) => Mutate(() =>
    {
        var a = (SlotLandingAction)Parse(action, LandingActions, "landing action");
        if (scene < 0 || scene >= E.SceneCount) throw new ArgumentException($"No scene {scene}.");
        if (a == SlotLandingAction.Scene && (targetScene < 0 || targetScene >= E.SceneCount))
            throw new ArgumentException($"No scene {targetScene} to launch (scenes 0-{E.SceneCount - 1}).");
        if (double.IsNaN(quantBeats) || quantBeats > NotaSlotLandingRule.MaxQuantBeats)
            throw new ArgumentException("quantBeats is -1 (global launch quantization), 0 (at once) or up to 32 beats.");
        if (!E.SetSessionSlotLandingRule(trackId, scene, new NotaSlotLandingRule(a, targetScene, quantBeats)))
            throw new ArgumentException($"No track {trackId} with Session slots.");
    });

    // ---- scenes ------------------------------------------------------------------------------

    [McpServerTool(Name = "set_scene"), ToolSafety(Safety.Change), Description(
        "Edit a scene row; omit any argument to leave it unchanged. name (empty = unnamed). color: a track-palette index, "
        + "-1 = none. tempo: BPM applied when the scene launches (0 = no change). signature: \"3/4\" etc. applied on launch "
        + "(\"\" = no change). followNextAfterBeats: launch the next scene this many beats after this one starts (0 = off).")]
    public Task SetScene(int scene, string? name = null, int? color = null, double? tempo = null, string? signature = null,
        double? followNextAfterBeats = null) => Mutate(() =>
    {
        if (!E.TryGetSceneProps(scene, out var p)) throw new ArgumentException($"No scene {scene}.");
        E.BeginUndoGroup();
        try
        {
            if (name is not null) E.SetSceneName(scene, name);
            if (color is { } c) p.Color = c;
            if (tempo is { } t) p.Tempo = Math.Max(0, t);
            if (signature is not null)
            {
                var parts = signature.Split('/');
                if (signature.Trim().Length == 0) { p.SigNum = 0; p.SigDen = 0; }
                else if (parts.Length == 2 && int.TryParse(parts[0], out int num) && int.TryParse(parts[1], out int den)) { p.SigNum = num; p.SigDen = den; }
                else throw new ArgumentException($"Signature \"{signature}\" should look like 3/4.");
            }
            if (followNextAfterBeats is { } f) { p.Follow = f > 0 ? 1 : 0; if (f > 0) p.FollowBeats = f; }
            E.SetSceneProps(scene, p);
        }
        finally { E.EndUndoGroup(); }
    });

    [McpServerTool(Name = "insert_scene"), ToolSafety(Safety.Change), Description("Insert an empty scene row at index `at` (later rows shift down; playing clips keep playing). Returns the new row.")]
    public Task<int> InsertScene(int at) => Mutate(() => E.InsertScene(at));

    [McpServerTool(Name = "duplicate_scene"), ToolSafety(Safety.Change), Description("Copy a scene row (its clips and properties) to a new row just below it. Returns the new row.")]
    public Task<int> DuplicateScene(int scene) => Mutate(() => E.DuplicateScene(scene));

    [McpServerTool(Name = "capture_scene"), ToolSafety(Safety.Change), Description("Capture and insert scene: a new row at `at` holding the clips playing right now. Returns the new row.")]
    public Task<int> CaptureScene(int at) => Mutate(() => E.CaptureScene(at));

    [McpServerTool(Name = "move_scene"), ToolSafety(Safety.Change), Description("Move a scene row (its clips on every track and its properties) to another index.")]
    public Task<bool> MoveScene(int from, int to) => Mutate(() => E.MoveScene(from, to));

    [McpServerTool(Name = "delete_scene"), ToolSafety(Safety.Destroy), Description("Delete a scene row and its clips (at least one scene always stays).")]
    public Task<bool> DeleteScene(int scene) => Mutate(() => E.RemoveScene(scene));

    // ---- launching ---------------------------------------------------------------------------

    [McpServerTool(Name = "set_launch_quant"), ToolSafety(Safety.Change), Description("Set the global launch quantisation in beats (e.g. 4 = 1 bar, 1 = 1 beat, 0 = off).")]
    public Task SetLaunchQuant(double beats) => Mutate(() => E.SetLaunchQuant(Math.Max(0, beats)));

    [McpServerTool(Name = "set_session_follow"), ToolSafety(Safety.Change), Description("Turn follow actions on or off for every clip and scene (the global Follow switch).")]
    public Task SetSessionFollow(bool on) => Mutate(() => E.SessionFollow = on);

    [McpServerTool(Name = "launch_slot"), ToolSafety(Safety.Change), Description(
        "Launch (start) the clip in a slot; obeys its launch quantum. velocity 0..1 scales the clip by its velocity amount. "
        + "Launching an empty slot stops the track. A gate / repeat clip keeps playing until release_slot.")]
    public Task LaunchSlot(int trackId, int scene, float velocity = 1f) => Mutate(() => E.LaunchSlotVelocity(trackId, scene, Math.Clamp(velocity, 0f, 1f)));

    [McpServerTool(Name = "release_slot"), ToolSafety(Safety.Change), Description("Release a slot's launch button: stops a gate or repeat clip (no effect on other launch modes).")]
    public Task ReleaseSlot(int trackId, int scene) => Mutate(() => E.ReleaseSlot(trackId, scene));

    [McpServerTool(Name = "stop_slot"), ToolSafety(Safety.Change), Description("Stop the currently-playing session clip on a track.")]
    public Task StopSlot(int trackId) => Mutate(() => E.StopSlot(trackId));

    [McpServerTool(Name = "launch_scene"), ToolSafety(Safety.Change), Description(
        "Launch a whole scene (row) — every filled slot in that scene starts together; tracks with an empty slot stop "
        + "unless that slot's stop button was removed. The scene's tempo / signature apply as it starts.")]
    public Task LaunchScene(int scene) => Mutate(() => E.LaunchScene(scene));

    [McpServerTool(Name = "stop_scene"), ToolSafety(Safety.Change), Description("Stop every session clip in a scene (row).")]
    public Task StopScene(int scene) => Mutate(() => E.StopScene(scene));

    [McpServerTool(Name = "cancel_slot_launch"), ToolSafety(Safety.Change), Description(
        "Cancel a slot's queued launch before its launch point (a slot in state \"queued\"): it never starts and the "
        + "track keeps playing what it plays now, unbroken. Returns false if nothing was queued there — a launch that "
        + "already started is stopped with stop_slot instead. Launching a queued slot again keeps it queued.")]
    public Task<bool> CancelSlotLaunch(int trackId, int scene) => Mutate(() => E.CancelSlotLaunch(trackId, scene));

    [McpServerTool(Name = "cancel_scene_launch"), ToolSafety(Safety.Change), Description(
        "Cancel a queued scene launch before its launch point: its clips never start, tracks it would have stopped "
        + "keep playing, and its follow action and tempo / signature change are dropped. Returns false if nothing of "
        + "that scene was queued.")]
    public Task<bool> CancelSceneLaunch(int scene) => Mutate(() => E.CancelSceneLaunch(scene));

    [McpServerTool(Name = "stop_all_session"), ToolSafety(Safety.Change), Description("Stop all playing session clips on every track.")]
    public Task StopAllSession() => Mutate(() => E.StopAllSession());

    [McpServerTool(Name = "back_to_arrangement"), ToolSafety(Safety.Change), Description(
        "Hand tracks back to the Arrangement. With a trackId: stop just that track's session clip now. Without: stop every "
        + "session clip and re-activate the Arrangement timeline.")]
    public Task BackToArrangement(int? trackId = null) => Mutate(() =>
    {
        if (trackId is { } id) E.TrackBackToArrangement(id);
        else E.BackToArrangement();
    });

    // ---- recording ---------------------------------------------------------------------------

    [McpServerTool(Name = "record_session_slot"), ToolSafety(Safety.Change), Description(
        "Record a take into a session slot (MIDI: overdub, or a fresh take in an empty slot; audio: capture the track's input). "
        + "A fresh take runs until stop_session_record and is cut to whole bars, or to the fixed record length.")]
    public Task RecordSessionSlot(int trackId, int scene) => Mutate(() => E.RecordSessionSlot(trackId, scene));

    [McpServerTool(Name = "record_session_scene"), ToolSafety(Safety.Change), Description(
        "Session Record: record into the first armed track that has an empty slot in this scene. Returns that track id, or 0 "
        + "if no armed track has room.")]
    public Task<int> RecordSessionScene(int scene) => Mutate(() => E.RecordSessionScene(scene));

    [McpServerTool(Name = "set_session_record_length"), ToolSafety(Safety.Change), Description("Fixed session record length in beats (e.g. 16 = 4 bars; 0 = off): a take stops by itself after it.")]
    public Task SetSessionRecordLength(double beats) => Mutate(() => E.SessionRecordLength = Math.Max(0, beats));

    [McpServerTool(Name = "stop_session_record_slot"), ToolSafety(Safety.Change), Description("Stop recording one track's slot and keep its take; other slots recording audio in the same take keep going.")]
    public Task StopSessionRecordSlot(int trackId) => Mutate(() => E.StopSessionRecordSlot(trackId));

    [McpServerTool(Name = "stop_session_record"), ToolSafety(Safety.Change), Description("Stop the in-progress session slot recording and keep the take.")]
    public Task StopSessionRecord() => Mutate(() => E.StopSessionRecord());

    // ---- transfer ----------------------------------------------------------------------------

    [McpServerTool(Name = "session_slot_to_arrangement"), ToolSafety(Safety.Change), Description("Copy a session slot's clip (MIDI or audio, with its name) into the arrangement timeline at startBeat. Returns the new clip index.")]
    public Task<int> SessionSlotToArrangement(int trackId, int scene, double startBeat)
        => Mutate(() => E.SessionSlotToArrangement(trackId, scene, Math.Max(0, startBeat)));

    [McpServerTool(Name = "arrangement_clip_to_session"), ToolSafety(Safety.Change), Description("Copy an arrangement clip (MIDI or audio, with its name) into a session slot (track × scene).")]
    public Task<bool> ArrangementClipToSession(int trackId, int clipIndex, int scene) => Mutate(() =>
    {
        if (E.TryGetClipInfo(trackId, clipIndex, out var ci) && !ci.IsMidi) return E.ArrangementAudioClipToSession(trackId, clipIndex, scene);
        E.ArrangementClipToSession(trackId, clipIndex, scene);
        return E.SessionSlotState(trackId, scene) != 0;
    });
}
