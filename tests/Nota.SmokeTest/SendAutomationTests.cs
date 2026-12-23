// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Sends stay live levels (specs/069-arrangement-header-sends, #143): moving a send is not an
// undo step, from the plain setter, a mix gesture or MCP set_send, and a send is not an
// automation target. Also runnable alone: `dotnet run --project tests/Nota.SmokeTest -- --sends`.

using Nota.Engine;
using Nota.Application;
using Nota.Application.Editing;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class SendAutomationTests
{
    public static IEnumerable<(bool ok, string label)> Run()
    {
        foreach (var r in NotUndo()) yield return r;
        foreach (var r in NotAutomation()) yield return r;
    }

    private static float Volume(Nota.Engine.Track track) =>
        track.TryGetSnapshot(out var info) ? info.Volume : 0;

    // ---- not an undo step ----------------------------------------------------------------

    private static IEnumerable<(bool, string)> NotUndo()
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
        g.Change(0.55f, v => track.SetSend(0, v));
        g.End();
        yield return (Math.Abs(track.GetSend(0) - 0.55f) < 1e-6f && !eng.History.CanUndo && !g.IsOpen,
            "sends: a send gesture records nothing");

        MixEdit.Step(eng.Mixer, () => track.SetSend(0, 0.2f), Nota.Engine.MixGestureTarget.Send(t, 0));
        yield return (Math.Abs(track.GetSend(0) - 0.2f) < 1e-6f && !eng.History.CanUndo,
            "sends: MixEdit.Step on a send adds no step");

        var tools = new Nota.Mcp.Tools.TrackTools(eng.Tracks, eng.Mixer, eng.History, new SyncDispatch(), new NoRefresh());
        tools.SetSend(t, 0, 0.75f).GetAwaiter().GetResult();
        yield return (Math.Abs(track.GetSend(0) - 0.75f) < 1e-6f && !eng.History.CanUndo,
            "sends: an MCP set_send call is not an undo step");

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

    // ---- not an automation target -------------------------------------------------------

    private static IEnumerable<(bool, string)> NotAutomation()
    {
        using var eng = new Nota.Engine.Engine();
        var track = eng.Tracks.AddInstrument();
        int t = track.Id;
        eng.Tracks.AddReturn();
        int lane = track.Automation.Add(AutomationTarget.Send, 0, -1);
        int vol = track.Automation.Add(AutomationTarget.Volume, -1, -1);
        yield return (lane < 0 && vol >= 0 && track.Automation.Count == 1
                      && track.Automation.TryGetInfo(vol, out var initialLane) && initialLane.Target == AutomationTarget.Volume,
            $"sends: a send lane is refused and a volume lane still opens ({lane}/{vol})");

        track.SetSend(0, 0.3f);
        eng.Automation.IsRecording = true;
        eng.Automation.BeginWrite(track, AutomationTarget.Send, 0, -1, "");
        track.SetSend(0, 0.8f);
        eng.Automation.EndWrite(track, AutomationTarget.Send, 0, -1, "");
        eng.Automation.IsRecording = false;
        bool noLane = track.Automation.Count == 1
                      && track.Automation.TryGetInfo(0, out var remainingLane) && remainingLane.Target == AutomationTarget.Volume
                      && Math.Abs(track.GetSend(0) - 0.8f) < 1e-6f;
        yield return (noLane, "sends: recording a send writes no lane");

        var tools = new Nota.Mcp.Tools.AutomationTools(eng.Tracks, eng.History, new SyncDispatch(), new NoRefresh());
        int mcp = tools.AddAutomationLane(t, "send", 0, -1).GetAwaiter().GetResult();
        yield return (mcp < 0 && track.Automation.Count == 1,
            "sends: MCP add_automation_lane \"send\" returns -1");
    }
}
