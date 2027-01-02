// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Sends in undo and automation (specs/166-send-automation, #637): a hand or MCP move of a send is
// one undo step while the plain setter makes none, and a send has a lane per return that plays,
// records and gives way to the hand as the volume's does. Also runnable alone:
// `dotnet run --project tests/Nota.SmokeTest -- --sends`.

using Nota.Engine;
using Nota.Application;
using Nota.Application.Editing;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class SendAutomationTests
{
    public static IEnumerable<(bool ok, string label)> Run()
    {
        foreach (var r in Undo()) yield return r;
        foreach (var r in Recording()) yield return r;
        foreach (var r in Playback()) yield return r;
        foreach (var r in Returns()) yield return r;
        foreach (var r in Loops()) yield return r;
        foreach (var r in Pasted()) yield return r;
        foreach (var r in SilentLoops()) yield return r;
        foreach (var r in Tools()) yield return r;
    }

    private static float Volume(Nota.Engine.Track track) =>
        track.TryGetSnapshot(out var info) ? info.Volume : 0;

    // ---- undo ----------------------------------------------------------------------------

    private static IEnumerable<(bool, string)> Undo()
    {
        using var eng = new Nota.Engine.Engine();
        var track = eng.Tracks.AddInstrument();
        int t = track.Id;
        var firstReturn = eng.Tracks.AddReturn()!;
        var secondReturn = eng.Tracks.AddReturn()!;
        eng.History.Clear();

        track.SetSend(1, 0.4f);
        yield return (Math.Abs(track.GetSend(1) - 0.4f) < 1e-6f && !eng.History.CanUndo,
            "sends: SetTrackSend changes the level and adds no undo step");

        // A volume step, then a send, then undo: the volume returns and the send stays.
        float vol0 = Volume(track);
        MixEdit.Step(eng.Mixer, () => track.SetVolume(0.5f), Nota.Engine.MixGestureTarget.Volume(t));
        track.SetSend(1, 0.7f);
        bool undone = eng.History.CanUndo && eng.History.Undo()
                      && Math.Abs(Volume(track) - vol0) < 1e-4f
                      && Math.Abs(track.GetSend(1) - 0.7f) < 1e-6f
                      && !eng.History.CanUndo;
        yield return (undone, "sends: undo after a send restores the volume and leaves the send");

        eng.History.Clear();
        var g = new MixGesture(eng.Mixer, Nota.Engine.MixGestureTarget.Send(t, 0));
        g.Begin();
        g.Change(0.3f, v => track.SetSend(0, v));
        g.Change(0.55f, v => track.SetSend(0, v));
        g.End();
        bool oneStep = eng.History.Undo() && track.GetSend(0) == 0 && !eng.History.CanUndo
                       && eng.History.Redo() && Math.Abs(track.GetSend(0) - 0.55f) < 1e-6f;
        yield return (oneStep, "sends: a gesture of many moves is one undo step, and redo brings it back");

        eng.History.Clear();
        g.Begin();
        g.Change(0.9f, v => track.SetSend(0, v));
        g.Change(0.55f, v => track.SetSend(0, v));
        g.End();
        yield return (!eng.History.CanUndo, "sends: a gesture that ends where it began adds no step");

        MixEdit.Step(eng.Mixer, () => track.SetSend(0, 0.2f), Nota.Engine.MixGestureTarget.Send(t, 0));
        yield return (eng.History.Undo() && Math.Abs(track.GetSend(0) - 0.55f) < 1e-6f && !eng.History.CanUndo,
            "sends: a typed value or a reset is one step");

        eng.History.Clear();
        var tools = new Nota.Mcp.Tools.TrackTools(eng.Tracks, eng.Mixer, eng.History, new SyncDispatch(), new NoRefresh());
        tools.SetSend(t, 0, 0.75f).GetAwaiter().GetResult();
        tools.SetSend(t, 0, 0.75f).GetAwaiter().GetResult();
        bool mcp = Math.Abs(track.GetSend(0) - 0.75f) < 1e-6f && eng.History.Undo()
                   && Math.Abs(track.GetSend(0) - 0.55f) < 1e-6f && !eng.History.CanUndo;
        yield return (mcp, "sends: an MCP set_send call is one undo step, and none for the same level");

        // The step is the return's, not the bus's: the bus moves between the gesture and its end.
        eng.History.Clear();
        float firstLevel = track.GetSend(0);
        var held = new MixGesture(eng.Mixer, Nota.Engine.MixGestureTarget.Send(t, 1));
        held.Begin();
        track.SetSend(1, 0.33f);
        eng.Tracks.Remove(firstReturn);
        held.End();
        bool followed = eng.Tracks.GetReturnIndex(secondReturn.Id) == 0 && Math.Abs(track.GetSend(0) - 0.33f) < 1e-6f;
        while (eng.History.CanUndo) eng.History.Undo();
        followed &= Math.Abs(track.GetSend(0) - firstLevel) < 1e-6f && Math.Abs(track.GetSend(1) - 0.7f) < 1e-6f;
        yield return (followed, $"sends: undo finds the return after another one is deleted ({track.GetSend(0)}/{track.GetSend(1)})");

        // A rename snapshots the track, sends included. Undoing it must not put the send back.
        eng.History.Clear();
        track.Name = "Bass";
        track.SetSend(0, 0.42f);
        bool undoneName = eng.History.Undo() && track.Name != "Bass"
                          && Math.Abs(track.GetSend(0) - 0.42f) < 1e-6f;
        track.SetSend(0, 0.2f);
        bool redoneName = eng.History.Redo() && track.Name == "Bass"
                          && Math.Abs(track.GetSend(0) - 0.2f) < 1e-6f;
        yield return (undoneName && redoneName,
            "sends: undo and redo of a rename leave the send");

        // Deleting the first return slides the survivor down a bus. Undoing that puts
        // each level back on its own return, not on the bus the survivor just left.
        eng.History.Clear();
        track.SetSend(0, 0.25f);
        track.SetSend(1, 0.8f);
        bool deleted = eng.Tracks.Remove(firstReturn) && eng.Tracks.GetReturnIndex(secondReturn.Id) == 0
                       && Math.Abs(track.GetSend(0) - 0.8f) < 1e-6f;
        track.SetSend(0, 0.15f);
        bool restored = deleted && eng.History.Undo()
                        && eng.Tracks.GetReturnIndex(firstReturn.Id) == 0 && eng.Tracks.GetReturnIndex(secondReturn.Id) == 1
                        && Math.Abs(track.GetSend(0) - 0.25f) < 1e-6f
                        && Math.Abs(track.GetSend(1) - 0.8f) < 1e-6f;
        yield return (restored, "sends: undo of a deleted return puts each send back on its return");
    }

    // ---- recording and override ---------------------------------------------------------

    private static IEnumerable<(bool, string)> Recording()
    {
        using var eng = new Nota.Engine.Engine();
        var track = eng.Tracks.AddInstrument();
        var first = eng.Tracks.AddReturn()!;
        var second = eng.Tracks.AddReturn()!;
        yield return (track.Automation.Add(AutomationTarget.Send, 0, -1) < 0 && track.Automation.Count == 0,
            "sends: a lane is not added by position, only by its return");

        var buffer = new float[1024];
        foreach (bool returns in new[] { false, true })   // the move ends elsewhere, or where it began
        {
            track.SetSend(1, 0.3f);
            eng.History.Clear();
            eng.Automation.IsRecording = true;
            eng.Transport.Play();
            var g = new MixGesture(eng.Mixer, Nota.Engine.MixGestureTarget.Send(track.Id, 1));
            g.Begin();
            eng.Automation.BeginWrite(track, AutomationTarget.Send, 1, -1, "");
            for (int i = 1; i <= 20; i++)
            {
                track.SetSend(1, 0.3f + i * 0.025f);
                eng.Diagnostics.RenderDeviceBlock(buffer, 512);
                Thread.Sleep(10);
            }
            if (returns) track.SetSend(1, 0.3f);
            eng.Automation.EndWrite(track, AutomationTarget.Send, 1, -1, "");
            g.End();
            eng.Automation.IsRecording = false;
            eng.Transport.Stop();
            string move = returns ? "recorded move back to its first level" : "recorded move";
            bool written = track.Automation.Count == 1 && track.Automation.GetReturnId(0) == second.Id
                           && track.Automation.GetPoints(0) is { Length: >= 2 } p && (returns || p.Max(x => x.Value) > 0.7f);
            yield return (written, $"sends: a {move} writes the lane of its return");
            bool together = eng.History.Undo() && track.Automation.Count == 0 && Math.Abs(track.GetSend(1) - 0.3f) < 1e-4f && !eng.History.CanUndo;
            yield return (together, $"sends: one undo takes back a {move}, envelope and level ({track.Automation.Count}/{track.GetSend(1)})");
        }

        // A touch that changes nothing leaves the steps made during it alone.
        string named = track.Name;
        eng.History.Clear();
        var touch = new MixGesture(eng.Mixer, Nota.Engine.MixGestureTarget.Send(track.Id, 1));
        touch.Begin();
        track.Name = "One";
        track.Name = "Two";
        touch.End();
        bool apart = eng.History.Undo() && track.Name == "One" && eng.History.Undo() && track.Name == named && !eng.History.CanUndo;
        yield return (apart, "sends: other edits during an unchanged touch stay steps of their own");

        // Not recording: the hand takes the send over until it is re-enabled.
        int lane = track.Automation.AddSend(first.Id);
        track.Automation.SetPoints(lane, [new(0, 0.5f), new(64, 0.5f)]);
        eng.Transport.Play();
        eng.Diagnostics.RenderDeviceBlock(buffer, 512);
        bool played = Math.Abs(track.GetSend(0) - 0.5f) < 1e-4f;
        eng.Automation.BeginWrite(track, AutomationTarget.Send, 0, -1, "");
        track.SetSend(0, 0.9f);
        eng.Automation.EndWrite(track, AutomationTarget.Send, 0, -1, "");
        for (int i = 0; i < 4; i++) eng.Diagnostics.RenderDeviceBlock(buffer, 512);
        bool held = track.Automation.IsOverridden(lane) && Math.Abs(track.GetSend(0) - 0.9f) < 1e-4f;
        bool back = track.Automation.Reenable(lane);
        for (int i = 0; i < 4; i++) eng.Diagnostics.RenderDeviceBlock(buffer, 512);
        back &= !track.Automation.IsOverridden(lane) && Math.Abs(track.GetSend(0) - 0.5f) < 1e-4f;
        yield return (played && held && back, $"sends: a hand move overrides the lane until it is re-enabled ({played}/{held}/{back})");
    }

    // ---- what the return receives ---------------------------------------------------------

    private enum From { Track, Group, Return }

    private static IEnumerable<(bool, string)> Playback()
    {
        string path = Path.Combine(Path.GetTempPath(), $"nota-send-automation-{Guid.NewGuid():N}.wav");
        try
        {
            WavWriter.WriteStereo(path, 2, 48000, _ => (.2, .2));
            foreach (var from in Enum.GetValues<From>())
            foreach (bool offline in new[] { false, true })
            {
                // The lane starts at 0 and jumps to 0.5 at beat 0.5, then falls to 0 over the next beat.
                // Measured against a send held at 0.5, which passes the same pans and returns.
                float[] dry = Render(path, from, 0f, false, offline), half = Render(path, from, .5f, false, offline),
                    wet = Render(path, from, 0f, true, offline);
                double Level(double beat) { int i = (int)(beat * 24000) * 2; return .5 * (wet[i] - dry[i]) / (half[i] - dry[i]); }
                double a = Level(.25), b = Level(.502), c = Level(1.0), d = Level(1.6);
                bool ok = Math.Abs(a) < 1e-3 && Math.Abs(b - .5) < 5e-3 && Math.Abs(c - .25) < 5e-3 && Math.Abs(d) < 1e-3;
                yield return (ok, $"sends: a lane on a {from} drives what its return gets, {(offline ? "export" : "live")} ({a:F3} {b:F3} {c:F3} {d:F3})");
            }
        }
        finally { File.Delete(path); }
    }

    private static float[] Render(string path, From from, float send, bool lane, bool offline)
    {
        using var e = new Nota.Engine.Engine();
        e.Transport.SetBpm(120);
        var audio = e.Tracks.AddAudio();
        audio.Clips.AddAudio(path, 0);
        var source = audio;
        if (from == From.Group) { source = e.Tracks.AddGroup()!; e.Tracks.SetGroup(audio, source); }
        if (from == From.Return) { source = e.Tracks.AddReturn()!; audio.SetSend(0, 1f); }
        var ret = e.Tracks.AddReturn()!;
        source.SetSend(e.Tracks.GetReturnIndex(ret.Id), send);
        if (lane)
            source.Automation.SetPoints(source.Automation.AddSend(ret.Id),
                [new(0, 0f), new(.5, 0f), new(.5, .5f), new(1.5, 0f)]);
        e.RenderOffline(new float[1024], 512, 48000);
        e.Transport.Play();
        const int frames = 48000, block = 500;
        var pcm = new float[frames * 2];
        var buffer = new float[block * 2];
        for (int at = 0; at < frames; at += block)
        {
            if (offline) e.RenderOffline(buffer, block, sampleRate: null);
            else e.Diagnostics.RenderDeviceBlock(buffer, block);
            buffer.CopyTo(pcm, at * 2);
        }
        return pcm;
    }

    // ---- the lane plays on its own return --------------------------------------------------

    private static IEnumerable<(bool, string)> Returns()
    {
        using var eng = new Nota.Engine.Engine();
        var track = eng.Tracks.AddInstrument();
        var r = Enumerable.Range(0, 4).Select(_ => eng.Tracks.AddReturn()!).ToArray();
        for (int i = 0; i < 4; i++) track.Automation.SetPoints(track.Automation.AddSend(r[i].Id), [new(0, (i + 1) / 10f)]);
        var buffer = new float[1024];
        // The level each living return gets while the song plays, against the one drawn for it.
        bool Plays(Nota.Engine.Engine e, Nota.Engine.Track t, params (int Return, float Level)[] want)
        {
            e.Transport.Play();
            for (int i = 0; i < 4; i++) e.Diagnostics.RenderDeviceBlock(buffer, 512);
            bool ok = want.All(w => Math.Abs(t.GetSend(e.Tracks.GetReturnIndex(w.Return)) - w.Level) < 1e-4f);
            e.Transport.Stop();
            return ok;
        }
        var all = r.Select((x, i) => (x.Id, (i + 1) / 10f)).ToArray();
        bool played = Plays(eng, track, all);
        for (int gone = 0; gone < 4; gone++)
        {
            var rest = all.Where((_, i) => i != gone).ToArray();
            played &= eng.Tracks.Remove(r[gone]) && Plays(eng, track, rest) && eng.History.Undo() && Plays(eng, track, all)
                      && eng.History.Redo() && Plays(eng, track, rest) && eng.History.Undo();
        }
        yield return (played, "sends: each of four lanes plays on its own return after any return is deleted, undone and redone");

        string temp = Directory.CreateTempSubdirectory("nota-send-").FullName;
        try
        {
            string bundle = Path.Combine(temp, "sends.nota");
            eng.Tracks.Remove(r[1]);
            ProjectService.Save(ProjectService.Capture(eng.Project(), new TransportState(120, 1, false, false), new List<string>()), bundle, eng.Audio);
            using var back = new Nota.Engine.Engine();
            ProjectService.Apply(ProjectService.Load(bundle), back.Project(), bundle);
            var returns = Enumerable.Range(0, back.Tracks.Count).Select(i => back.Tracks.At(i)!).Where(t => back.Tracks.GetReturnIndex(t.Id) >= 0)
                .OrderBy(t => back.Tracks.GetReturnIndex(t.Id)).ToArray();
            yield return (returns.Length == 3 && !back.Automation.IsOverridden
                          && Plays(back, back.Tracks.At(0)!, (returns[0].Id, .1f), (returns[1].Id, .3f), (returns[2].Id, .4f)),
                "sends: and after save and reopen");
        }
        finally { Directory.Delete(temp, recursive: true); }

        // The return goes away under the hand: nothing lands on the one that takes its place.
        using var held = new Nota.Engine.Engine();
        var source = held.Tracks.AddInstrument();
        var first = held.Tracks.AddReturn()!;
        var second = held.Tracks.AddReturn()!;
        held.Automation.IsRecording = true;
        held.Transport.Play();
        var g = new MixGesture(held.Mixer, Nota.Engine.MixGestureTarget.Send(source.Id, 0));
        g.Begin();
        held.Automation.BeginWrite(source, AutomationTarget.Send, 0, -1, "");
        source.SetSend(0, .6f);
        held.Diagnostics.RenderDeviceBlock(buffer, 512);
        held.Tracks.Remove(first);
        for (int i = 0; i < 4; i++) { held.Diagnostics.RenderDeviceBlock(buffer, 512); Thread.Sleep(5); }
        g.End();
        held.Transport.Stop();
        held.Automation.IsRecording = false;
        yield return (source.Automation.Count == 0 && source.GetSend(held.Tracks.GetReturnIndex(second.Id)) == 0 && !held.Automation.IsOverridden,
            "sends: a return deleted while its send is recorded leaves the other return alone");
    }

    // ---- feedback -------------------------------------------------------------------------

    private static IEnumerable<(bool, string)> Loops()
    {
        using var eng = new Nota.Engine.Engine();
        var a = eng.Tracks.AddReturn()!;
        var b = eng.Tracks.AddReturn()!;
        int there = a.Automation.AddSend(b.Id);
        int back = b.Automation.AddSend(a.Id);     // both empty: neither connects yet
        a.Automation.SetPoints(there, [new(0, 0.5f)]);
        bool refused = false;
        try { b.Automation.SetPoints(back, [new(0, 0.5f)]); }
        catch (EngineException) { refused = true; }
        yield return (there >= 0 && back >= 0 && refused && b.Automation.GetPoints(back).Length == 0,
            "sends: the first points of a lane that would feed back are refused");

        // Recorded points go in past that check, so the write asks for itself: a write that starts
        // on the empty lane, and one that had started before the other way got its points.
        var buffer = new float[1024];
        eng.Automation.IsRecording = true;
        eng.Transport.Play();
        eng.Automation.BeginWrite(b, AutomationTarget.Send, 0, -1, "");
        for (int i = 0; i < 4; i++) { eng.Diagnostics.RenderDeviceBlock(buffer, 512); Thread.Sleep(5); }
        eng.Automation.EndWrite(b, AutomationTarget.Send, 0, -1, "");
        bool late = b.Automation.GetPoints(back).Length == 0;
        a.Automation.SetPoints(there, []);
        eng.Automation.BeginWrite(b, AutomationTarget.Send, 0, -1, "");
        a.Automation.SetPoints(there, [new(0, 0.5f)]);
        for (int i = 0; i < 4; i++) { eng.Diagnostics.RenderDeviceBlock(buffer, 512); Thread.Sleep(5); }
        eng.Automation.EndWrite(b, AutomationTarget.Send, 0, -1, "");
        eng.Transport.Stop();
        eng.Automation.IsRecording = false;
        yield return (late && b.Automation.GetPoints(back).Length == 0 && a.Automation.GetPoints(there).Length == 1,
            "sends: recording never gives a lane that would feed back its first points");
        b.Automation.Remove(back);
        yield return (b.Automation.AddSend(a.Id) < 0 && a.Automation.AddSend(a.Id) < 0,
            "sends: a lane that would feed back is not added");
        a.Automation.Remove(there);
        a.SetSend(1, 0);                            // the level its lane played
        yield return (b.Automation.AddSend(a.Id) >= 0, "sends: it is added once the other way is gone");
    }

    // Two tracks, each fed by the return the other one is about to send to: one envelope of the pasted
    // block may land, both would close a loop and silence everything.
    private static IEnumerable<(bool, string)> Pasted()
    {
        string path = Path.Combine(Path.GetTempPath(), $"nota-send-paste-{Guid.NewGuid():N}.wav");
        try
        {
            WavWriter.WriteStereo(path, 1, 48000, _ => (.2, .2));
            foreach (bool paste in new[] { true, false })
            {
                using var eng = new Nota.Engine.Engine();
                var t = Enumerable.Range(0, 4).Select(_ => eng.Tracks.AddAudio()).ToArray();
                var a = eng.Tracks.AddReturn()!;
                var b = eng.Tracks.AddReturn()!;
                t[0].Clips.AddAudio(path, 0);
                t[1].Clips.AddAudio(path, 0);
                t[0].Automation.SetPoints(t[0].Automation.AddSend(a.Id), [new(0, .5f), new(1, .5f)]);
                t[1].Automation.SetPoints(t[1].Automation.AddSend(b.Id), [new(0, .5f), new(1, .5f)]);
                bool routed = a.SetMainOutput(t[3].Id) == RoutingResult.Ok && b.SetMainOutput(t[2].Id) == RoutingResult.Ok;
                if (paste)
                {
                    eng.Tracks.CopyClipBlock([new(t[0].Id, 0), new(t[1].Id, 0)]);
                    eng.Tracks.PasteClipBlock(0, t[2].Id);
                }
                else eng.Tracks.CopyClipBlockAt([new(t[0].Id, 0, t[2].Id, 0), new(t[1].Id, 0, t[3].Id, 0)]);
                int clips = new[] { t[2], t[3] }.Count(x => x.Clips.TryGetAudioClipInfo(0, out _));
                int sends = new[] { t[2], t[3] }.Sum(x => Enumerable.Range(0, x.Automation.Count).Count(i => x.Automation.GetPoints(i).Length > 0));
                eng.Transport.Play();
                var buffer = new float[1024];
                float peak = 0;
                for (int i = 0; i < 8; i++) { eng.Diagnostics.RenderDeviceBlock(buffer, 512); peak = Math.Max(peak, buffer.Max(Math.Abs)); }
                yield return (routed && clips == 2 && sends == 1 && peak > .1f,
                    $"sends: a {(paste ? "pasted" : "copied")} block leaves out the envelope that would close a loop ({routed}/{clips}/{sends}/{peak:F2})");
            }
        }
        finally { File.Delete(path); }
    }

    // A send lane that never played in an older project must not change how its tracks are connected.
    private static IEnumerable<(bool, string)> SilentLoops()
    {
        string temp = Directory.CreateTempSubdirectory("nota-send-v42-").FullName;
        try
        {
            using var eng = new Nota.Engine.Engine();
            var group = eng.Tracks.AddGroup()!;
            var ret = eng.Tracks.AddReturn()!;
            group.Automation.SetPoints(group.Automation.AddSend(ret.Id), [new(0, .5f)]);
            string bundle = Path.Combine(temp, "old.nota");
            ProjectService.Save(ProjectService.Capture(eng.Project(), new TransportState(120, 1, false, false), new List<string>()), bundle, eng.Audio);
            string manifest = Path.Combine(bundle, ProjectService.ManifestName);
            var root = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(manifest))!.AsObject();
            root["formatVersion"] = 42;
            root["tracks"]![1]!["mainOutput"] = 0;   // the return plays into the group
            File.WriteAllText(manifest, root.ToJsonString());

            using var back = new Nota.Engine.Engine();
            var warnings = ProjectService.Apply(ProjectService.Load(bundle), back.Project(), bundle);
            var g = back.Tracks.At(0)!;
            var r = back.Tracks.At(1)!;
            var lanes = g.Automation;
            yield return (warnings.Count == 0 && r.GetMainOutput() == g.Id && lanes.Count == 1 && lanes.IsOverridden(0) && lanes.GetPoints(0).Length == 1,
                $"sends: an older project's silent lane leaves its routing alone ({string.Join(" ", warnings)})");
            bool refused = !lanes.Reenable(0) && lanes.IsOverridden(0);
            back.Automation.ReenableAll();
            refused &= lanes.IsOverridden(0) && r.GetMainOutput() == g.Id;
            r.RouteOutputToMaster();
            yield return (refused && lanes.Reenable(0) && !lanes.IsOverridden(0) && r.SetMainOutput(g.Id) != RoutingResult.Ok,
                "sends: it is re-enabled only once it no longer feeds back, and then connects");
        }
        finally { Directory.Delete(temp, recursive: true); }
    }

    // ---- MCP ------------------------------------------------------------------------------

    private static string Refusal(Func<Task> call)
    {
        try { call().GetAwaiter().GetResult(); return ""; }
        catch (Exception e) { return e.Message; }
    }

    private static IEnumerable<(bool, string)> Tools()
    {
        using var eng = new Nota.Engine.Engine();
        var track = eng.Tracks.AddInstrument();
        var a = eng.Tracks.AddReturn()!;
        var b = eng.Tracks.AddReturn()!;
        var tools = new Nota.Mcp.Tools.AutomationTools(eng.Tracks, eng.History, new SyncDispatch(), new NoRefresh());
        int id = tools.AddAutomationLane(track.Id, "send", returnTrackId: b.Id).GetAwaiter().GetResult();
        int again = tools.AddAutomationLane(track.Id, "send", returnTrackId: b.Id).GetAwaiter().GetResult();
        yield return (id > 0 && again == id && track.Automation.Count == 1 && track.Automation.GetReturnId(0) == b.Id,
            "sends: MCP adds a send lane once, for the return named");

        string missing = Refusal(() => tools.AddAutomationLane(track.Id, "send"));
        string notReturn = Refusal(() => tools.AddAutomationLane(track.Id, "send", returnTrackId: track.Id));
        string master = Refusal(() => tools.AddAutomationLane(eng.Tracks.Master.Id, "send", returnTrackId: b.Id));
        string loop = Refusal(() => tools.AddAutomationLane(b.Id, "send", returnTrackId: b.Id));
        yield return (missing.Contains("returnTrackId") && notReturn.Contains("not a return") && master.Contains("no sends")
                      && loop.Contains("feed back") && track.Automation.Count == 1,
            $"sends: MCP says why a send lane is refused ({missing} | {notReturn} | {master} | {loop})");

        string other = Refusal(() => tools.GetAutomationPoints(track.Id, target: "send", returnTrackId: a.Id));
        string found = Refusal(() => tools.GetAutomationPoints(track.Id, target: "send", returnTrackId: b.Id));
        string both = Refusal(() => tools.RemoveAutomationLane(track.Id, target: "send", returnTrackId: b.Id));
        yield return (other.Contains("no such send lane") && found == "" && both == "" && track.Automation.Count == 0,
            $"sends: MCP reaches a lane by its return ({other} | {found} | {both})");
    }
}
