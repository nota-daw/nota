// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Lanes by id and by what they control, and send lanes bound to their return (specs/142, #636).
// Also runnable alone: `dotnet run --project tests/Nota.SmokeTest -- --lane-ids`.

using System.Text.Json.Nodes;
using Nota.Engine;
using Nota.Infrastructure;
using Nota.Mcp.Tools;

namespace Nota.SmokeTest;

internal static class AutomationLaneIdTests
{
    private const int Utility = 4;

    public static IEnumerable<(bool ok, string label)> Run()
    {
        foreach (var r in Ids()) yield return r;
        foreach (var r in ClearedInstrument()) yield return r;
        foreach (var r in Tools()) yield return r;
        foreach (var r in Returns()) yield return r;
        foreach (var r in Clipboard()) yield return r;
        foreach (var r in SaveAndReopen()) yield return r;
        foreach (var r in OldProject()) yield return r;
    }

    private static AutomationPoint[] At(float value) => [new(0, value, 0), new(4, value, 0)];

    private static float First(AutomationLanes lanes, int id) =>
        lanes.GetPoints(lanes.IndexOf(id)) is { Length: > 0 } p ? p[0].Value : float.NaN;

    // What each send lane of a track points at: return track id -> the value drawn on it.
    private static Dictionary<int, float> Sends(Track track)
    {
        var lanes = track.Automation;
        var sends = new Dictionary<int, float>();
        for (int i = 0; i < lanes.Count; i++)
            if (lanes.GetReturnId(i) is > 0 and var r) sends[r] = lanes.GetPoints(i) is { Length: > 0 } p ? p[0].Value : float.NaN;
        return sends;
    }

    private static bool Same(Dictionary<int, float> a, params (int Return, float Value)[] b) =>
        a.Count == b.Length && b.All(x => a.TryGetValue(x.Return, out float v) && Math.Abs(v - x.Value) < 1e-6f);

    private static void AddSend(Track track, Track ret, float value)
    {
        int i = track.Automation.AddSend(ret.Id);
        track.Automation.SetPoints(i, At(value));
    }

    // Every lane in the project, to show a refused call changed nothing.
    private static string Dump(Nota.Engine.Engine eng)
    {
        var doc = ProjectService.Capture(eng.Project(), new TransportState(120, 1, false, false), new List<string>());
        return System.Text.Json.JsonSerializer.Serialize(new { doc.Tracks, doc.Master, doc.NextLaneId });
    }

    private static string? Refusal(Func<Task> call)
    {
        try { call().GetAwaiter().GetResult(); return null; }
        catch (ArgumentException ex) { return ex.Message; }
    }

    private static IEnumerable<(bool, string)> Ids()
    {
        using var eng = new Nota.Engine.Engine();
        var track = eng.Tracks.AddInstrument();
        var lanes = track.Automation;
        int device = track.Devices.AddAudioEffectIndex(Utility);
        int[] ids =
        [
            lanes.GetId(lanes.Add(AutomationTarget.Volume)),
            lanes.GetId(lanes.Add(AutomationTarget.Pan)),
            lanes.GetId(lanes.Add(AutomationTarget.DeviceParameter, device, 0)),
            lanes.GetId(lanes.Add(AutomationTarget.DeviceParameter, device, 1)),
            lanes.GetId(lanes.Add(AutomationTarget.MidiController, -1, 11)),
        ];
        yield return (ids.All(i => i > 0) && ids.Distinct().Count() == 5 && lanes.GetId(lanes.Add(AutomationTarget.Pan)) == ids[1]
                      && lanes.GetId(99) == 0 && lanes.IndexOf(9999) == -1,
            $"lane ids: each new lane has its own, adding a target again gives the same one ({string.Join(",", ids)})");

        // SC-001: remove in a scrambled order, writing to every survivor by id after each removal.
        var left = ids.ToList();
        bool exact = true;
        foreach (int gone in new[] { ids[1], ids[4], ids[0], ids[2] })
        {
            lanes.Remove(lanes.IndexOf(gone));
            left.Remove(gone);
            foreach (int id in left) lanes.SetPoints(lanes.IndexOf(id), At(id / 100f));
            exact &= lanes.IndexOf(gone) == -1 && lanes.Count == left.Count && left.All(id => Math.Abs(First(lanes, id) - id / 100f) < 1e-6f);
        }
        yield return (exact, "lane ids: writes by id land on their lane while others are removed");

        int again = lanes.GetId(lanes.Add(AutomationTarget.Pan));
        yield return (again > ids.Max(), $"lane ids: a removed lane's id isn't given to a new one ({again})");

        int kept = left[0], at = lanes.IndexOf(kept);
        lanes.SetPoints(at, At(.9f));
        bool undone = eng.History.Undo() && Math.Abs(First(lanes, kept) - kept / 100f) < 1e-6f;
        bool redone = eng.History.Redo() && Math.Abs(First(lanes, kept) - .9f) < 1e-6f;
        yield return (undone && redone, "lane ids: undo and redo of an edit reach the same lane by id");

        // The device moves along the chain: its lane follows it, under the same id.
        track.Devices.AddAudioEffectIndex(2);
        track.Devices.MoveAudioEffect(0, 1);
        bool followed = lanes.TryGetInfo(lanes.IndexOf(kept), out var moved) && moved.DeviceIndex == 1;
        var copy = eng.Tracks.Duplicate(track)!;
        var all = new[] { track, copy }.SelectMany(t => Enumerable.Range(0, t.Automation.Count).Select(t.Automation.GetId)).ToList();
        yield return (followed && copy.Automation.Count == lanes.Count && all.All(i => i > 0) && all.Distinct().Count() == all.Count
                      && lanes.IndexOf(kept) >= 0,
            "lane ids: a moved device keeps its lane's id; a duplicated track's lanes get new ids");
    }

    // Removing the instrument (#451) takes its lane out of the middle: the rest keep their ids.
    private static IEnumerable<(bool, string)> ClearedInstrument()
    {
        using var eng = new Nota.Engine.Engine();
        var track = eng.Tracks.AddInstrument();
        var lanes = track.Automation;
        int device = track.Devices.AddAudioEffectIndex(Utility);
        int volume = lanes.GetId(lanes.Add(AutomationTarget.Volume));
        int inst = lanes.GetId(lanes.Add(AutomationTarget.PluginParameter, -1, 0));
        int param = lanes.GetId(lanes.Add(AutomationTarget.DeviceParameter, device, 1));
        foreach (int id in new[] { volume, inst, param }) lanes.SetPoints(lanes.IndexOf(id), At(id / 100f));
        bool Holds(AutomationLanes l, params int[] ids) =>
            l.Count == ids.Length && ids.All(id => Math.Abs(First(l, id) - id / 100f) < 1e-6f);

        bool cleared = track.Devices.ClearInstrument() && Holds(lanes, volume, param) && lanes.IndexOf(inst) == -1;
        bool undone = eng.History.Undo() && Holds(lanes, volume, inst, param);
        bool redone = eng.History.Redo() && Holds(lanes, volume, param);
        yield return (cleared && undone && redone,
            $"lane ids: removing the instrument, undo and redo keep every other lane's id ({cleared}/{undone}/{redone})");

        var doc = ProjectService.Capture(eng.Project(), new TransportState(120, 1, false, false), new List<string>());
        using var again = new Nota.Engine.Engine();
        var warnings = ProjectService.Apply(doc, again.Project(), "");
        var loaded = again.Tracks.At(0)!;
        yield return (warnings.Count == 0 && !loaded.Devices.HasInstrument && Holds(loaded.Automation, volume, param),
            $"lane ids: an empty instrument track opens with its lanes' ids ({string.Join("; ", warnings)})");
    }

    private static IEnumerable<(bool, string)> Tools()
    {
        using var eng = new Nota.Engine.Engine();
        var track = eng.Tracks.AddInstrument();
        var other = eng.Tracks.AddInstrument();
        int t = track.Id, device = track.Devices.AddAudioEffectIndex(Utility);
        var tools = new AutomationTools(eng.Tracks, eng.History, new SyncDispatch(), new NoRefresh());
        AutomationTools.Point[] Pts(float v) => [new(0, v, 0), new(4, v, 0)];

        int volume = tools.AddAutomationLane(t, "volume").Result;
        int param = tools.AddAutomationLane(t, "device_param", device, 1).Result;
        int cc = tools.AddAutomationLane(t, "midi_cc", ctl: "expression").Result;
        int inst = tools.AddInstrumentParamAutomation(t, "gone").Result;
        var listed = tools.ListAutomation(t).Result;
        yield return (listed.Select(l => l.Id).SequenceEqual([volume, param, cc, inst]) && listed[3].ParamId == "gone"
                      && tools.AddAutomationLane(t, "device_param", device, 1).Result == param,
            "MCP lanes: every add call returns the id list_automation shows, also for a lane already there");

        tools.RemoveAutomationLane(t, volume).Wait();
        tools.SetAutomationPoints(t, Pts(.25f), param).Wait();
        bool byId = track.Automation.Count == 3 && tools.GetAutomationPoints(t, param).Result is [{ Value: .25f }, _]
                    && tools.GetAutomationPoints(t, cc).Result.Length == 0;
        tools.SetAutomationPoints(t, Pts(.5f), target: "device_param", deviceIndex: device, paramIndex: 1).Wait();
        tools.SetAutomationPoints(t, Pts(.75f), target: "midi_cc", ctl: "expression").Wait();
        tools.SetAutomationPoints(t, Pts(.125f), target: "plugin_param", deviceIndex: -1, paramId: "gone").Wait();
        bool byTarget = First(track.Automation, param) == .5f && First(track.Automation, cc) == .75f && First(track.Automation, inst) == .125f;
        bool byIndex = tools.GetAutomationPoints(t, laneIndex: 0).Result is [{ Value: .5f }, _]
                       && tools.GetAutomationPoints(t, param, "device_param", device, 1, laneIndex: 0).Result.Length == 2;
        yield return (byId && byTarget && byIndex, $"MCP lanes: reached by id, by target and by the old laneIndex ({byId}/{byTarget}/{byIndex})");

        string before = Dump(eng);
        int steps = 0;
        var refused = new (string Want, string? Got)[]
        {
            ("laneId 9999", Refusal(() => tools.SetAutomationPoints(t, Pts(1), 9999))),
            ($"laneId {volume}", Refusal(() => tools.RemoveAutomationLane(t, volume))),
            ($"laneId {param}", Refusal(() => tools.SetAutomationPoints(other.Id, Pts(1), param))),
            ("no such pan", Refusal(() => tools.GetAutomationPoints(t, target: "pan"))),
            ("no such pan", Refusal(() => tools.RemoveAutomationLane(t, target: "pan"))),
            ("needs deviceIndex", Refusal(() => tools.SetAutomationPoints(t, Pts(1), target: "device_param", paramIndex: 1))),
            ("needs paramIndex", Refusal(() => tools.SetAutomationPoints(t, Pts(1), target: "device_param", deviceIndex: 0))),
            ("needs paramId", Refusal(() => tools.SetAutomationPoints(t, Pts(1), target: "plugin_param", deviceIndex: -1))),
            ("needs ctl", Refusal(() => tools.SetAutomationPoints(t, Pts(1), target: "midi_cc"))),
            ("different lanes", Refusal(() => tools.SetAutomationPoints(t, Pts(1), cc, "device_param", device, 1))),
            ("different lanes", Refusal(() => tools.SetAutomationPoints(t, Pts(1), cc, laneIndex: 0))),
            ("different controllers", Refusal(() => tools.SetAutomationPoints(t, Pts(1), target: "midi_cc", ctl: "expression", paramIndex: 1))),
            ("volume, pan", Refusal(() => tools.SetAutomationPoints(t, Pts(1), target: "cutoff"))),
            ("target is missing", Refusal(() => tools.SetAutomationPoints(t, Pts(1), deviceIndex: 0, paramIndex: 1))),
            ("Which lane", Refusal(() => tools.RemoveAutomationLane(t))),
            ("laneIndex 7", Refusal(() => tools.RemoveAutomationLane(t, laneIndex: 7))),
            ("No track", Refusal(() => tools.GetAutomationPoints(999, param))),
        };
        foreach (var (want, got) in refused)
            if (got?.Contains(want, StringComparison.Ordinal) == true) steps++;
            else yield return (false, $"MCP lanes: a call should be refused with \"{want}\", got \"{got}\"");
        yield return (steps == refused.Length && Dump(eng) == before, $"MCP lanes: {steps} wrong calls are refused and change nothing");
    }

    private static IEnumerable<(bool, string)> Returns()
    {
        // SC-003: four returns, a lane to each; delete any one, undo, redo.
        bool ok = true;
        for (int gone = 0; gone < 4; gone++)
        {
            using var eng = new Nota.Engine.Engine();
            var track = eng.Tracks.AddInstrument();
            var r = Enumerable.Range(0, 4).Select(_ => eng.Tracks.AddReturn()!).ToArray();
            for (int i = 0; i < 4; i++) AddSend(track, r[i], (i + 1) / 10f);
            int volume = track.Automation.GetId(track.Automation.Add(AutomationTarget.Volume));
            var all = Enumerable.Range(0, 4).Select(i => (r[i].Id, (i + 1) / 10f)).ToArray();
            var rest = all.Where((_, i) => i != gone).ToArray();
            ok &= Same(Sends(track), all) && eng.Tracks.Remove(r[gone]) && Same(Sends(track), rest)
                  && track.Automation.IndexOf(volume) == 3 && eng.History.Undo() && Same(Sends(track), all)
                  && eng.History.Redo() && Same(Sends(track), rest);
            // The survivors report their return's position now, and a new return takes none of them.
            for (int i = 0; i < track.Automation.Count; i++)
                if (track.Automation.GetReturnId(i) is > 0 and var id && track.Automation.TryGetInfo(i, out var info))
                    ok &= info.DeviceIndex == eng.Tracks.GetReturnIndex(id);
            ok &= eng.Tracks.AddReturn() is not null && Same(Sends(track), rest);
        }
        yield return (ok, "send lanes: deleting any of four returns takes its lane only; undo, redo and a new return keep the rest");

        using var e = new Nota.Engine.Engine();
        var instrument = e.Tracks.AddInstrument();
        e.Tracks.AddReturn();
        yield return (instrument.Automation.AddSend(instrument.Id) == -1 && instrument.Automation.AddSend(999) == -1 && instrument.Automation.Count == 0,
            "send lanes: only a return can be the target");

        // A hand move holds the volume lane; deleting the return ahead of it in the list keeps it held.
        var ret = e.Tracks.AddReturn()!;
        AddSend(instrument, ret, .5f);
        int vol = instrument.Automation.Add(AutomationTarget.Volume);
        instrument.Automation.SetPoints(vol, At(.5f));
        instrument.Automation.BeginWrite(AutomationTarget.Volume, -1, -1, "");
        instrument.Automation.EndWrite(AutomationTarget.Volume, -1, -1, "");
        bool held = instrument.Automation.IsOverridden(1);
        e.Tracks.Remove(ret);
        yield return (held && instrument.Automation.Count == 1 && instrument.Automation.IsOverridden(0),
            "send lanes: a deleted return's lane doesn't shift another lane's override");

        // A running write stays on its lane through undo and redo. Were it left on the restored send
        // lane, the volume lane would pass for one taken over by hand.
        using var w = new Nota.Engine.Engine();
        var written = w.Tracks.AddInstrument();
        var bus = w.Tracks.AddReturn()!;
        AddSend(written, bus, .5f);
        w.Automation.IsRecording = true;
        written.Automation.BeginWrite(AutomationTarget.Volume, -1, -1, "", latch: false);
        w.Tracks.Remove(bus);
        bool removed = written.Automation.Count == 1 && !w.Automation.IsOverridden;
        bool undone = w.History.Undo() && written.Automation.Count == 2 && !w.Automation.IsOverridden;
        bool redone = w.History.Redo() && written.Automation.Count == 1 && !w.Automation.IsOverridden;
        w.History.Undo();
        written.Automation.EndWrite(AutomationTarget.Volume, -1, -1, "");
        w.Automation.IsRecording = false;
        w.History.Undo();
        w.History.Redo();
        yield return (removed && undone && redone && !w.Automation.IsOverridden,
            $"send lanes: a running write stays on its own lane when a return's deletion is undone and redone ({removed}/{undone}/{redone})");
    }

    private static IEnumerable<(bool, string)> Clipboard()
    {
        using var eng = new Nota.Engine.Engine();
        var a = eng.Tracks.AddInstrument();
        var b = eng.Tracks.AddInstrument();
        var r = Enumerable.Range(0, 3).Select(_ => eng.Tracks.AddReturn()!).ToArray();
        AddSend(a, r[1], .2f);
        AddSend(a, r[2], .3f);
        a.Clips.AddMidi(0, 4);
        bool copied = a.Clips.Copy(0);
        eng.Tracks.Remove(r[0]); // both returns move down a position after the copy
        b.Clips.Paste(0);
        yield return (copied && Same(Sends(b), (r[1].Id, .2f), (r[2].Id, .3f)),
            $"send lanes: a clip pasted on another track brings its envelopes to the same returns ({string.Join(" ", Sends(b))})");
        a.Clips.Paste(8);
        yield return (a.Automation.Count == 2 && a.Automation.GetPoints(0).Length == 4,
            "send lanes: pasting on the same track adds to its own lanes");

        eng.Tracks.Copy(a);
        eng.Tracks.Remove(r[1]);
        var pasted = eng.Tracks.Paste()!;
        var twin = eng.Tracks.Duplicate(a)!;
        yield return (Same(Sends(pasted), (r[2].Id, .3f)) && Same(Sends(twin), (r[2].Id, .3f)) && pasted.TryGetSnapshot(out var info) && info.ClipCount == 2,
            "send lanes: a pasted track leaves out the envelope of a deleted return and keeps the rest");

        // The same return ids exist in the next project, but they are other returns.
        a.Clips.Copy(0);
        eng.Tracks.Copy(a);
        eng.Reset();
        var fresh = eng.Tracks.AddInstrument();
        while (eng.Tracks.AddReturn() is not null) { }
        fresh.Clips.Paste(0);
        var foreign = eng.Tracks.Paste();
        yield return (Sends(fresh).Count == 0 && (foreign is null || Sends(foreign).Count == 0),
            "send lanes: nothing pasted into another project lands on its returns");
    }

    private static IEnumerable<(bool, string)> SaveAndReopen()
    {
        string temp = Directory.CreateTempSubdirectory("nota-lane-ids-").FullName;
        try
        {
            using var eng = new Nota.Engine.Engine();
            var track = eng.Tracks.AddInstrument();
            var r = Enumerable.Range(0, 3).Select(_ => eng.Tracks.AddReturn()!).ToArray();
            int device = track.Devices.AddAudioEffectIndex(Utility);
            var lanes = track.Automation;
            int gone = lanes.GetId(lanes.Add(AutomationTarget.Volume));
            AddSend(track, r[2], .3f);
            int param = lanes.GetId(lanes.Add(AutomationTarget.DeviceParameter, device, 1));
            lanes.SetPoints(lanes.IndexOf(param), At(.4f));
            var master = eng.MasterTrack.Automation;
            int tempo = master.GetId(master.Add(AutomationTarget.Tempo));
            master.SetPoints(0, At(100));
            int last = lanes.GetId(lanes.Add(AutomationTarget.Pan));
            lanes.Remove(lanes.IndexOf(last));
            lanes.Remove(lanes.IndexOf(gone));
            eng.Tracks.Remove(r[0]);
            int next = eng.Tracks.NextAutomationLaneId;
            int[] order = Enumerable.Range(0, lanes.Count).Select(lanes.GetId).ToArray();

            string bundle = Path.Combine(temp, "ids.nota");
            ProjectService.Save(ProjectService.Capture(eng.Project(), new TransportState(120, 1, false, false), new List<string>()), bundle, eng.Audio);
            using var back = new Nota.Engine.Engine();
            var warnings = ProjectService.Apply(ProjectService.Load(bundle), back.Project(), bundle);
            var again = back.Tracks.At(0)!;
            var returns = Enumerable.Range(0, back.Tracks.Count).Select(i => back.Tracks.At(i)!).Where(t => back.Tracks.GetReturnIndex(t.Id) >= 0).ToArray();
            yield return (warnings.Count == 0 && Enumerable.Range(0, again.Automation.Count).Select(again.Automation.GetId).SequenceEqual(order)
                          && Math.Abs(First(again.Automation, param) - .4f) < 1e-6f && back.MasterTrack.Automation.IndexOf(tempo) == 0,
                $"lane ids: the same after save and reopen, the master's too ({string.Join(" ", warnings)})");
            yield return (returns.Length == 2 && Same(Sends(again), (returns[1].Id, .3f)), "send lanes: bound to the same return after save and reopen");
            yield return (back.Tracks.NextAutomationLaneId == next && again.Automation.GetId(again.Automation.Add(AutomationTarget.Pan)) == next,
                $"lane ids: an id used before the save isn't given out after a reopen (next {back.Tracks.NextAutomationLaneId}, was {next})");
        }
        finally { Directory.Delete(temp, recursive: true); }
    }

    private static IEnumerable<(bool, string)> OldProject()
    {
        string temp = Directory.CreateTempSubdirectory("nota-lane-v39-").FullName;
        try
        {
            using var eng = new Nota.Engine.Engine();
            var track = eng.Tracks.AddInstrument();
            for (int i = 0; i < 2; i++) eng.Tracks.AddReturn();
            track.Automation.Add(AutomationTarget.Volume);
            string bundle = Path.Combine(temp, "old.nota"), manifest = Path.Combine(bundle, ProjectService.ManifestName);
            ProjectService.Save(ProjectService.Capture(eng.Project(), new TransportState(120, 1, false, false), new List<string>()), bundle, eng.Audio);

            // The project as v39 wrote it: no ids, a send lane by its return's position, one past the last return.
            var root = JsonNode.Parse(File.ReadAllText(manifest))!.AsObject();
            root["formatVersion"] = 39;
            root.Remove("nextLaneId");
            var saved = root["tracks"]![0]!["automation"]!.AsArray();
            saved[0]!.AsObject().Remove("id");
            foreach (int bus in new[] { 1, 3 })
                saved.Add(new JsonObject
                {
                    ["target"] = 5, ["deviceIndex"] = bus, ["paramIndex"] = -1,
                    ["points"] = new JsonArray(new JsonObject { ["beat"] = 0, ["value"] = .6f, ["curve"] = 0 }),
                });
            File.WriteAllText(manifest, root.ToJsonString());

            using var back = new Nota.Engine.Engine();
            var warnings = ProjectService.Apply(ProjectService.Load(bundle), back.Project(), bundle);
            var again = back.Tracks.At(0)!;
            var second = Enumerable.Range(0, back.Tracks.Count).Select(i => back.Tracks.At(i)!).First(t => back.Tracks.GetReturnIndex(t.Id) == 1);
            int[] ids = Enumerable.Range(0, again.Automation.Count).Select(again.Automation.GetId).ToArray();
            yield return (warnings.Count == 1 && ids.Length == 2 && ids.All(i => i > 0) && ids.Distinct().Count() == 2 && Same(Sends(again), (second.Id, .6f)),
                $"send lanes: an older project's lane is bound to the return at its saved position ({warnings.Count} left out)");
            var resaved = ProjectService.Capture(back.Project(), new TransportState(120, 1, false, false), new List<string>());
            yield return (resaved.Tracks[0].Automation[1] is { ReturnTrack: 2, DeviceIndex: -1, Id: > 0 }, "send lanes: it is saved in the new form");

            // It never played, so it stays silent, also after a save, until it is re-enabled (specs/166).
            bool silent = again.Automation.IsOverridden(1) && resaved.Tracks[0].Automation[1].Overridden == true;
            string saved43 = Path.Combine(temp, "new.nota");
            ProjectService.Save(resaved, saved43, back.Audio);
            using var later = new Nota.Engine.Engine();
            ProjectService.Apply(ProjectService.Load(saved43), later.Project(), saved43);
            var lanes = later.Tracks.At(0)!.Automation;
            silent &= lanes.IsOverridden(1) && lanes.Reenable(1);
            var enabled = ProjectService.Capture(later.Project(), new TransportState(120, 1, false, false), new List<string>());
            yield return (silent && enabled.Tracks[0].Automation[1].Overridden is null,
                "send lanes: an older project's lane stays silent until it is re-enabled");
        }
        finally { Directory.Delete(temp, recursive: true); }
    }
}
