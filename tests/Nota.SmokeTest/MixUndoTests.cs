// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Undo for volume and pan (specs/009-mix-param-undo): a gesture is one exact undo step, a
// no-change gesture is none, mix steps keep their place among structural steps, automation
// playback and loads never add steps, automation recording undoes with its value, and the
// MCP / Remote / MIDI sources each make one step. Also runnable alone:
// `dotnet run --project tests/Nota.SmokeTest -- --mixundo`.

using Nota.Engine;
using Nota.Application;
using Nota.Application.Editing;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class MixUndoTests
{
    public static IEnumerable<(bool ok, string label)> Run()
    {
        foreach (var r in Gestures()) yield return r;
        foreach (var r in OneHistory()) yield return r;
        foreach (var r in NotEdits()) yield return r;
        foreach (var r in Mcp()) yield return r;
        foreach (var r in McpTrackOperations()) yield return r;
    }

    // ---- US3: an MCP call is one step -------------------------------------------------

    private static IEnumerable<(bool, string)> Mcp()
    {
        using var eng = new Nota.Engine.Engine();
        int t = eng.Tracks.AddAudio().Id;
        eng.History.Clear();
        float v0 = Vol(eng, t), p0 = Pan(eng, t);
        var tools = new Nota.Mcp.Tools.TrackTools(eng.Tracks, eng.Mixer, eng.History, new SyncDispatch(), new NoRefresh());
        tools.SetTrackVolume(t, 0.3f).GetAwaiter().GetResult();
        tools.SetTrackPan(t, -0.5f).GetAwaiter().GetResult();
        eng.History.Undo(); bool panBack = Pan(eng, t) == p0 && Vol(eng, t) == 0.3f;
        eng.History.Undo();
        yield return (panBack && Vol(eng, t) == v0 && !eng.History.CanUndo, "mix undo: each MCP set_track_volume / set_track_pan call is one step");
    }

    private static IEnumerable<(bool, string)> McpTrackOperations()
    {
        using var eng = new Nota.Engine.Engine();
        var tools = new Nota.Mcp.Tools.TrackTools(eng.Tracks, eng.Mixer, eng.History, new SyncDispatch(), new NoRefresh());
        int first = tools.AddAudioTrack().GetAwaiter().GetResult();
        int second = tools.AddAudioTrack().GetAwaiter().GetResult();
        int group = tools.GroupTracks([first, second]).GetAwaiter().GetResult();
        var track = eng.Tracks.FindById(first)!;
        bool grouped = track.TryGetSnapshot(out var snapshot) && snapshot.GroupId == group;
        tools.SetTrackGroup(first, int.MaxValue).GetAwaiter().GetResult();
        bool invalidGroupIgnored = track.TryGetSnapshot(out snapshot) && snapshot.GroupId == group;
        tools.SetGroupLink(group, true).GetAwaiter().GetResult();
        bool linked = tools.GetGroupLink(group).GetAwaiter().GetResult();
        tools.Ungroup(group).GetAwaiter().GetResult();
        bool ungrouped = track.TryGetSnapshot(out snapshot) && snapshot.GroupId < 0;
        bool missing = !tools.RemoveTrack(int.MaxValue).GetAwaiter().GetResult()
                       && !tools.GetPianoFold(int.MaxValue).GetAwaiter().GetResult();
        yield return (grouped && invalidGroupIgnored && linked && ungrouped && missing,
            "MCP tracks: grouping, link, ungroup and unknown ids use the managed engine");
    }

    // ---- US4: playback, loads, freeze make no steps; recording merges --------------------


    private static IEnumerable<(bool, string)> NotEdits()
    {
        var buf = new float[512 * 2];

        // Automation playback (read mode) moves volume and pan without a single step.
        using (var eng = new Nota.Engine.Engine())
        {
            eng.Transport.SetBpm(120);
            int t = eng.Tracks.AddInstrument().Id;
            int lv = eng.Tracks.FindById(t)?.Automation.Add(AutomationTarget.Volume, -1, -1) ?? -1;
            eng.Tracks.FindById(t)!.Automation.SetPoints(lv, new[] { new AutomationPoint(0, 0.1f), new AutomationPoint(8, 0.5f) });
            int lp = eng.Tracks.FindById(t)?.Automation.Add(AutomationTarget.Pan, -1, -1) ?? -1;
            eng.Tracks.FindById(t)!.Automation.SetPoints(lp, new[] { new AutomationPoint(0, -1f), new AutomationPoint(4, 1f) });
            eng.History.Clear();
            eng.Transport.Seek(0); eng.Transport.Play();
            float vStart = Vol(eng, t);
            for (int i = 0; i < 200; i++) eng.RenderOffline(buf, 512, 48000);   // ≈ 2 s
            eng.Transport.Stop();
            yield return (!eng.History.CanUndo && Vol(eng, t) != vStart,
                $"mix undo: 2 s of automation playback moves the fader ({vStart} → {Vol(eng, t)}) and adds no step");
        }

        // A new project and a project load leave no volume/pan steps behind.
        using (var eng = new Nota.Engine.Engine())
        {
            ProjectTemplate.ApplyDefault(eng.Tracks, eng.Mixer, eng.History);
            yield return (!eng.History.CanUndo, "mix undo: a new project has nothing to undo");
            int t = eng.Tracks.AddAudio().Id;
            eng.Tracks.FindById(t)?.SetVolume(0.42f);
            eng.Tracks.FindById(t)?.SetPan(0.3f);
            string dir = Path.Combine(Path.GetTempPath(), "nota-mixundo-" + Guid.NewGuid().ToString("N"));
            try
            {
                var store = eng.ProjectStore();
                store.Save(new TransportState(120, 1, false, false), dir);
                using var e2 = new Nota.Engine.Engine();
                e2.ProjectStore().Load(dir);
                var vols = Enumerable.Range(0, e2.Tracks.Count).Select(i => e2.Tracks.TryGetSnapshot(i, out var ti) ? (ti.Id, ti.Volume, ti.Pan) : default).ToList();
                bool same = true;
                for (int i = 0; i < 300 && e2.History.CanUndo; i++)
                {
                    e2.History.Undo();
                    foreach (var (id, v, pn) in vols)
                        if (Info(e2, id).Id == id && (Vol(e2, id) != v || Pan(e2, id) != pn)) same = false;
                }
                yield return (same, "mix undo: undoing after a load never changes a loaded volume or pan");
            }
            finally { try { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); } catch (IOException) { } }
        }

        // Freezing a track makes no volume step.
        using (var eng = new Nota.Engine.Engine())
        {
            eng.Transport.SetBpm(120);
            int t = eng.Tracks.AddInstrument().Id;
            int c = eng.Tracks.FindById(t)!.Clips.AddMidi(0, 2);
            eng.Tracks.FindById(t)!.Clips.SetNotes(c, new[] { new Nota.Engine.MidiNote(60, 0, 2, 0.9f) });
            eng.Tracks.FindById(t)?.SetVolume(0.6f);
            eng.History.Clear();
            new TrackFreezer().Freeze(eng, t, 2.0, restoreLoop: false, restoreMetronome: false);
            bool same = true;
            for (int i = 0; i < 20 && eng.History.CanUndo; i++) { eng.History.Undo(); if (Info(eng, t).Id == t && Vol(eng, t) != 0.6f) same = false; }
            yield return (same, "mix undo: freezing a track adds no volume step");
        }

        // Automation recording: the lane edit and the value are one step (FR-009). Offline
        // rendering doesn't sample live writes (that needs the audio clock), but starting the
        // write already creates the lane — the structural checkpoint the value must join.
        using (var eng = new Nota.Engine.Engine())
        {
            eng.Transport.SetBpm(120);
            int t = eng.Tracks.AddInstrument().Id;
            eng.History.Clear();
            float v0 = Vol(eng, t);
            int p0 = eng.Tracks.FindById(t)?.Automation.Count ?? 0;
            eng.Automation.IsRecording = true;
            eng.Transport.Seek(0); eng.Transport.Play();
            int h = eng.Mixer.BeginMixGesture(Nota.Engine.MixGestureTarget.Volume(t));   // before the automation write, as the UI does
            eng.Automation.BeginWrite(eng.Tracks.FindById(t)!, AutomationTarget.Volume, -1, -1, "");
            for (int i = 0; i < 40; i++) { eng.Tracks.FindById(t)?.SetVolume(0.2f + i * 0.01f); eng.RenderOffline(buf, 512, 48000); }
            eng.Automation.EndWrite(eng.Tracks.FindById(t)!, AutomationTarget.Volume, -1, -1, "");
            eng.Mixer.EndMixGesture(h);
            eng.Transport.Stop();
            eng.Automation.IsRecording = false;
            int p1 = eng.Tracks.FindById(t)?.Automation.Count ?? 0;
            float v1 = Vol(eng, t);
            eng.History.Undo();
            bool undone = (eng.Tracks.FindById(t)?.Automation.Count ?? 0) == p0 && Vol(eng, t) == v0 && !eng.History.CanUndo;
            eng.History.Redo();
            yield return (p1 > p0 && undone && (eng.Tracks.FindById(t)?.Automation.Count ?? 0) == p1 && Vol(eng, t) == v1,
                $"mix undo: the recorded lane and the value undo and redo together ({p0}→{p1} lanes, {v0}→{v1})");
        }
    }

    // ---- US2: one ordered history (contracts/c-abi-mix-undo.md) --------------------------

    private static void Gesture(Nota.Engine.Engine e, Nota.Engine.MixGestureTarget t, Action set)
    {
        int h = e.Mixer.BeginMixGesture(t);
        set();
        e.Mixer.EndMixGesture(h);
    }

    private static IEnumerable<(bool, string)> OneHistory()
    {
        using var eng = new Nota.Engine.Engine();
        int a = eng.Tracks.AddAudio().Id;
        eng.History.Clear();
        // State 0 → add track (1) → volume a (2) → pan law (3) → pan a (4)
        float vol0 = Vol(eng, a), pan0 = Pan(eng, a);
        int b = eng.Tracks.AddAudio().Id;
        Gesture(eng, Nota.Engine.MixGestureTarget.Volume(a), () => eng.Tracks.FindById(a)?.SetVolume(0.3f));
        eng.Mixer.SetPanLaw(Nota.Engine.PanLaw.Stereo, true);
        Gesture(eng, Nota.Engine.MixGestureTarget.Pan(a), () => eng.Tracks.FindById(a)?.SetPan(-0.7f));
        bool s4 = eng.Tracks.Count == 2 && Vol(eng, a) == 0.3f && eng.Mixer.PanLaw == Nota.Engine.PanLaw.Stereo && Pan(eng, a) == -0.7f;
        eng.History.Undo(); bool s3 = Pan(eng, a) == pan0 && eng.Mixer.PanLaw == Nota.Engine.PanLaw.Stereo && Vol(eng, a) == 0.3f;
        eng.History.Undo(); bool s2 = eng.Mixer.PanLaw == Nota.Engine.PanLaw.Balance && Vol(eng, a) == 0.3f && eng.Tracks.Count == 2;
        eng.History.Undo(); bool s1 = Vol(eng, a) == vol0 && eng.Tracks.Count == 2;
        eng.History.Undo(); bool s0 = eng.Tracks.Count == 1 && !eng.History.CanUndo;
        yield return (s4 && s3 && s2 && s1 && s0, $"mix undo: four mixed edits undo in reverse order ({s4},{s3},{s2},{s1},{s0})");
        eng.History.Redo(); eng.History.Redo(); eng.History.Redo(); eng.History.Redo();
        yield return (eng.Tracks.Count == 2 && Vol(eng, a) == 0.3f && eng.Mixer.PanLaw == Nota.Engine.PanLaw.Stereo && Pan(eng, a) == -0.7f && !eng.History.CanRedo,
            "mix undo: …and redo replays them in order");
        eng.History.Undo(); eng.History.Undo();
        Gesture(eng, Nota.Engine.MixGestureTarget.Volume(a), () => eng.Tracks.FindById(a)?.SetVolume(0.9f));
        yield return (!eng.History.CanRedo, "mix undo: a new edit after undos drops the redo branch");
        GC.KeepAlive(b);

        // A track removed while a gesture on it is open: no mix step, the removal is the step.
        using var e2 = new Nota.Engine.Engine();
        int t = e2.Tracks.AddAudio().Id, keep = e2.Tracks.AddAudio().Id;
        e2.History.Clear();
        int h = e2.Mixer.BeginMixGesture(Nota.Engine.MixGestureTarget.Volume(t));
        e2.Tracks.FindById(t)?.SetVolume(0.2f);
        e2.Tracks.Remove(e2.Tracks.FindById(t)!);
        e2.Mixer.EndMixGesture(h);
        e2.History.Undo();
        yield return (e2.Tracks.Count == 2 && !e2.History.CanUndo, "mix undo: a track removed mid-gesture leaves only the removal step");

        // Volume of t, then remove t: undo brings t back first, then its volume.
        e2.History.Clear();
        float tv0 = Vol(e2, t);
        Gesture(e2, Nota.Engine.MixGestureTarget.Volume(t), () => e2.Tracks.FindById(t)?.SetVolume(0.4f));
        e2.Tracks.Remove(e2.Tracks.FindById(t)!);
        e2.History.Undo(); bool back = e2.Tracks.Count == 2 && Vol(e2, t) == 0.4f;
        e2.History.Undo();
        yield return (back && Vol(e2, t) == tv0, $"mix undo: undo restores a removed track, then its volume ({Vol(e2, t)})");

        // Two gestures open at once on different tracks: two steps, in end order.
        e2.History.Clear();
        float k0 = Vol(e2, keep), t0 = Vol(e2, t);
        int h1 = e2.Mixer.BeginMixGesture(Nota.Engine.MixGestureTarget.Volume(t));
        int h2 = e2.Mixer.BeginMixGesture(Nota.Engine.MixGestureTarget.Volume(keep));
        e2.Tracks.FindById(t)?.SetVolume(0.11f); e2.Tracks.FindById(keep)?.SetVolume(0.22f);
        e2.Mixer.EndMixGesture(h2); e2.Mixer.EndMixGesture(h1);
        e2.History.Undo(); bool firstUndo = Vol(e2, t) == t0 && Vol(e2, keep) == 0.22f;
        e2.History.Undo();
        yield return (firstUndo && Vol(e2, keep) == k0, "mix undo: overlapping gestures make two steps, undone in reverse end order");

        // An undo group around two gestures on the same track: one step, first before → last after.
        e2.History.Clear();
        float g0 = Vol(e2, t);
        e2.History.BeginGroup();
        Gesture(e2, Nota.Engine.MixGestureTarget.Volume(t), () => e2.Tracks.FindById(t)?.SetVolume(0.6f));
        Gesture(e2, Nota.Engine.MixGestureTarget.Volume(t), () => e2.Tracks.FindById(t)?.SetVolume(0.7f));
        e2.History.EndGroup();
        e2.History.Undo();
        bool grouped = Vol(e2, t) == g0 && !e2.History.CanUndo;
        e2.History.Redo();
        yield return (grouped && Vol(e2, t) == 0.7f, "mix undo: an undo group of two gestures is one step");

        // A group that starts with a gesture and then makes a structural edit keeps the graph.
        e2.History.Clear();
        int n0 = e2.Tracks.Count;
        e2.History.BeginGroup();
        Gesture(e2, Nota.Engine.MixGestureTarget.Volume(t), () => e2.Tracks.FindById(t)?.SetVolume(0.33f));
        e2.Tracks.AddAudio();
        e2.History.EndGroup();
        e2.History.Undo();
        yield return (e2.Tracks.Count == n0 && Vol(e2, t) == 0.7f && !e2.History.CanUndo,
            $"mix undo: a group of a gesture then a track add undoes both ({e2.Tracks.Count} tracks, vol {Vol(e2, t)})");
    }

    private static Nota.Engine.TrackSnapshot Info(Nota.Engine.Engine e, int id)
    {
        for (int i = 0; i < e.Tracks.Count; i++)
            if (e.Tracks.TryGetSnapshot(i, out var t) && t.Id == id) return t;
        return default;
    }
    private static float Vol(Nota.Engine.Engine e, int id) => Info(e, id).Volume;
    private static float Pan(Nota.Engine.Engine e, int id) => Info(e, id).Pan;

    // ---- the engine API (contracts/c-abi-mix-undo.md) ---------------------------------

    private static IEnumerable<(bool, string)> Gestures()
    {
        using var eng = new Nota.Engine.Engine();
        int t = eng.Tracks.AddAudio().Id;
        eng.History.Clear();
        eng.Tracks.FindById(t)?.SetVolume(0.8f);   // a plain set: never a step
        yield return (!eng.History.CanUndo, "mix undo: a plain volume set makes no step");

        float start = Vol(eng, t);
        int h = eng.Mixer.BeginMixGesture(Nota.Engine.MixGestureTarget.Volume(t));
        for (int i = 1; i <= 50; i++) eng.Tracks.FindById(t)?.SetVolume(0.8f + i * 0.0137f);
        float last = Vol(eng, t);
        eng.Mixer.EndMixGesture(h);
        bool one = eng.History.CanUndo;
        eng.History.Undo();
        bool back = Vol(eng, t) == start && !eng.History.CanUndo;
        eng.History.Redo();
        yield return (h > 0 && one && back && Vol(eng, t) == last,
            $"mix undo: a 50-value drag is one step, undo restores exactly {start}, redo exactly {last} (now {Vol(eng, t)})");

        eng.History.Clear();
        eng.Mixer.EndMixGesture(eng.Mixer.BeginMixGesture(Nota.Engine.MixGestureTarget.Pan(t)));
        yield return (!eng.History.CanUndo, "mix undo: a gesture without a change makes no step");

        float pan0 = Pan(eng, t);
        h = eng.Mixer.BeginMixGesture(Nota.Engine.MixGestureTarget.Pan(t));
        eng.Tracks.FindById(t)?.SetPan(0.4f);
        eng.Tracks.FindById(t)?.SetPan(pan0);
        eng.Mixer.EndMixGesture(h);
        yield return (!eng.History.CanUndo, "mix undo: a drag back to the start value makes no step");

        eng.Mixer.SetMasterVolume(1f);
        h = eng.Mixer.BeginMixGesture(Nota.Engine.MixGestureTarget.Master);
        eng.Mixer.SetMasterVolume(0.5f);
        eng.Mixer.EndMixGesture(h);
        eng.History.Undo();
        bool masterBack = eng.Mixer.MasterVolume == 1f;
        eng.History.Redo();
        yield return (masterBack && eng.Mixer.MasterVolume == 0.5f, $"mix undo: master volume undoes and redoes ({eng.Mixer.MasterVolume})");

        eng.History.Clear();
        h = eng.Mixer.BeginMixGesture(Nota.Engine.MixGestureTarget.Volume(t));
        eng.Tracks.FindById(t)?.SetVolume(0.3f);
        eng.Reset();
        eng.Mixer.EndMixGesture(h);
        yield return (!eng.History.CanUndo, "mix undo: ending a gesture after a reset makes no step");

        yield return (eng.Mixer.BeginMixGesture(Nota.Engine.MixGestureTarget.Volume(9999)) == 0, "mix undo: a gesture on a missing track is refused");
        yield return (eng.Mixer.RunMixUndoSelfTest(), "mix undo: undo/redo pass over a step whose track is gone (FR-010)");

        int t2 = eng.Tracks.AddAudio().Id;
        eng.History.Clear();
        float v2 = Vol(eng, t2);
        var track = eng.Tracks.FindById(t2)!;
        MixEdit.Step(eng.Mixer, () => track.SetVolume(0.25f), Nota.Engine.MixGestureTarget.Volume(t2));
        bool stepped = eng.History.CanUndo;
        eng.History.Undo();
        yield return (stepped && Vol(eng, t2) == v2 && !eng.History.CanUndo, $"mix undo: MixEdit.Step is one step (back to {Vol(eng, t2)}, want {v2})");

        // A drag allocates nothing per move (plan: performance): 1000 values inside an open gesture.
        var drag = new MixGesture(eng.Mixer, Nota.Engine.MixGestureTarget.Volume(t2));
        Action<double> setter = v => { if (track.IsAvailable) track.SetVolume((float)v); };
        drag.Begin();
        drag.Change(0.5, setter);   // warm up the path (JIT, P/Invoke stub)
        long bytes0 = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 1000; i++) drag.Change(0.4 + i * 1e-4, setter);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - bytes0;
        drag.End();
        eng.History.Undo();
        yield return (allocated == 0, $"mix undo: 1000 values in an open gesture allocate {allocated} bytes");

        // A controller stream: one step per movement, ended by the pause (US3 scenario 3).
        eng.History.Clear();
        float c0 = Vol(eng, t2);
        var knob = new MixMovement(eng.Mixer, Nota.Engine.MixGestureTarget.Volume(t2), TimeSpan.FromSeconds(1));
        knob.Touch(() => track.SetVolume(0.3f), 0);
        knob.Touch(() => track.SetVolume(0.35f), 400);
        knob.Poll(1300);                                 // 900 ms since the last touch: still moving
        bool stillOpen = knob.IsOpen && !eng.History.CanUndo;
        knob.Poll(1400);                                 // 1 s: the movement ends → one step
        knob.Touch(() => track.SetVolume(0.6f), 3000);
        knob.Poll(4100);
        eng.History.Undo(); bool first = Vol(eng, t2) == 0.35f;
        eng.History.Undo();
        yield return (stillOpen && first && Vol(eng, t2) == c0 && !eng.History.CanUndo,
            $"mix undo: two controller movements 1.6 s apart are two steps, a continuous one is one ({Vol(eng, t2)}, want {c0})");
    }
}
