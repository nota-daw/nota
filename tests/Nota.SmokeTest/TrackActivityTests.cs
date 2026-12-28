// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Deactivated tracks (specs/153, #545) through the C ABI: the state and its undo step, the
// project file, and an export. The engine's own rules are tested in test_track_activity.cpp.

using Nota.Application;
using Nota.Engine;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class TrackActivityTests
{
    public static IEnumerable<(bool, string)> Run()
    {
        foreach (var r in State()) yield return r;
        foreach (var r in Persisted()) yield return r;
        yield return HardwareNote();
    }

    private static IEnumerable<(bool, string)> State()
    {
        using var e = new Nota.Engine.Engine();
        var a = e.Tracks.AddAudio();
        var b = e.Tracks.AddInstrument();
        var group = e.Tracks.Group([a.Id, b.Id])!;
        yield return (a.IsActive && !a.IsOff && group.IsActive, "a new track is on");
        yield return (e.Tracks.SetActive([a.Id, b.Id], false) && a.IsOff && b.IsOff && !group.IsOff, "several tracks go off in one call");
        yield return (e.History.Undo() && !a.IsOff && !b.IsOff, "that is one undo step");
        yield return (e.Tracks.SetActive([group.Id], false) && a.IsOff && a.IsActive, "a group takes its members along; they keep their own state");
        yield return (a.LoadingPlugins == 0, "a track without plug-ins loads none");
        var ret = e.Tracks.AddReturn();
        yield return (!e.Tracks.SetActive([ret.Id], false) && !ret.IsOff, "a return can't be switched off");
        yield return (!e.Tracks.SetActive([e.Tracks.Master.Id], false) && !e.Tracks.SetActive([99999], false) && !e.Tracks.SetActive([], false),
            "nor the Master, an unknown track or nothing");
        e.Tracks.SetActive([group.Id], true);   // an armed track that is off records nothing
        b.SetArmed(true);
        e.Recorder.Start();
        yield return (e.Recorder.IsRecording && !e.Tracks.SetActive([a.Id], false) && a.IsActive, "no track goes off while recording");
        e.Recorder.Stop();
        yield return (e.Tracks.SetActive([a.Id], false) && a.IsOff, "it does once the recording ends");
    }

    // The synth is outside, so a note is only let go by a message: the second way off, a redo, sends it too.
    private static (bool, string) HardwareNote()
    {
        const string port = "track-activity";
        using var e = new Nota.Engine.Engine();
        e.Midi.AddTestPort(port);
        var track = e.Tracks.AddInstrument(InstrumentKind.ExternalMidi);
        track.SetExternalMidi("test:" + port, 1);
        var buffer = new float[512];
        List<byte[]> Sent()
        {
            for (int i = 0; i < 4; i++) { e.RenderOffline(buffer, 256, 48000); e.Poll(); }
            return e.Midi.ReadTestOutput(port).Select(m => m.Bytes).ToList();
        }
        Sent();
        e.Tracks.SetActive([track.Id], false);
        Sent();
        e.History.Undo();
        e.Midi.NoteOn(track, 60, 0.8f);
        bool on = Sent().Any(b => b[0] == 0x90 && b[1] == 60 && b[2] > 0);
        e.History.Redo();
        var after = Sent();
        // A note-off, or all notes off (CC 123).
        bool released = after.Any(b => (b[0] & 0xf0) == 0x80 && b[1] == 60 || b[0] == 0x90 && b[1] == 60 && b[2] == 0 || b[0] == 0xb0 && b[1] == 123);
        return (on && track.IsOff && released, $"a redo that switches a track off lets a hardware synth's note go ({on}, {after.Count} messages)");
    }

    private static IEnumerable<(bool, string)> Persisted()
    {
        using var src = new Nota.Engine.Engine();
        var a = src.Tracks.AddAudio();
        var b = src.Tracks.AddInstrument();
        var c = src.Tracks.AddAudio();
        var group = src.Tracks.Group([a.Id, b.Id])!;
        a.SetMute(true);
        src.Tracks.SetActive([group.Id, c.Id], false);
        var doc = ProjectService.Capture(src.Project(), new TransportState(120.0, 1.0, false, false), new List<string>());
        yield return (doc.Tracks.Count(t => t.Active == false) == 2 && doc.Tracks.Count(t => t.Active is null) == doc.Tracks.Count - 2,
            "only the tracks switched off themselves write Active");
        yield return (doc.FormatVersion >= 41, "in a format older builds refuse, or they would play them");
        string dir = Path.Combine(Path.GetTempPath(), "nota-smoke-activity-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            using (var dst = new Nota.Engine.Engine())
            {
                ProjectService.Apply(doc, dst.Project(), dir);
                var t = All(dst);
                yield return (t.Count(x => x.IsOff) == 4 && t.Count(x => !x.IsActive) == 2, "the state survives save and load, group and members");
                yield return (t.Count(x => x.TryGetSnapshot(out var s) && s.IsMuted) == 1, "and mute beside it");
            }
            foreach (var t in doc.Tracks) t.Active = null;   // as written before specs/153
            using (var old = new Nota.Engine.Engine())
            {
                ProjectService.Apply(doc, old.Project(), dir);
                yield return (All(old).Count == 4 && All(old).All(x => !x.IsOff), "an older project opens with every track on");
            }
        }
        finally { Directory.Delete(dir, true); }
    }

    private static List<Nota.Engine.Track> All(Nota.Engine.Engine e)
        => Enumerable.Range(0, e.Tracks.Count).Select(i => e.Tracks.At(i)!).ToList();
}
