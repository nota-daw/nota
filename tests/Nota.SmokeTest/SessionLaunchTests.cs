// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// A Session slot or scene launched by a mapped pad or button (#601, specs/108): SessionLaunch does
// what a click on that launch button does, through the engine alone. A clip launches and its
// release stops a Gate clip (a Trigger clip plays on); an empty slot stops its track only with its
// stop button; an armed empty slot records and a second press stops the take; a scene launches its
// row; a row past the last one, or a track that is gone, does nothing.

using Nota.Application;
using Nota.Application.Controllers;
using Nota.Engine;

namespace Nota.SmokeTest;

internal static class SessionLaunchTests
{
    private const double Sr = 48000.0;
    private const int Chunk = 256;
    private const double Bar = 4.0; // launch quantum, beats

    public static IEnumerable<(bool, string)> Run()
    {
        foreach (var r in ClipLaunchAndRelease()) yield return r;
        foreach (var r in GateAndRepeatRelease()) yield return r;
        foreach (var r in EmptySlots()) yield return r;
        foreach (var r in RecordAndStop()) yield return r;
        foreach (var r in Scenes()) yield return r;
        foreach (var r in MissingRowsAndTracks()) yield return r;
        foreach (var r in AudioTakeWaitsForQuantum()) yield return r;
    }

    // An audio take's press waits for its launch quantum like a MIDI slot's launch does (#1440):
    // the slot reads RecordPending until the playhead crosses the boundary, then the take starts
    // there. A press on a boundary, with the quantum off, starts at once, as before.
    private static IEnumerable<(bool, string)> AudioTakeWaitsForQuantum()
    {
        using var e = new Nota.Engine.Engine();
        e.Transport.SetBpm(120);
        e.Transport.SetMetronome(false);
        e.Transport.SetCountIn(0);
        e.Session.SetLaunchQuantization(4.0);
        var src = e.Tracks.AddInstrument(InstrumentKind.BassSynth);
        int mc = src.Clips.AddMidi(0, 64);
        src.Clips.SetNotes(mc, [new MidiNote(36, 0.0, 64.0, 1.0f)]);
        var rec = e.Tracks.AddAudio();
        rec.RecordInputSource = src.Id;
        rec.SetArmed(true);
        e.Transport.Stop();
        e.RenderOffline(new float[Chunk * 2], Chunk, Sr);
        e.Transport.Play();
        Advance(e, 1.0); // mid-quantum, not a boundary
        e.Recorder.RecordSlot(rec, 0);
        Advance(e, 0.5);
        bool pending = e.Session.GetSlotState(rec, 0) == SlotState.RecordPending;
        bool waiting = e.Session.TryGetRecordTarget(out _, out _, out double el) && Near(el, 0.0);
        Advance(e, 3.0); // past the boundary at beat 4
        bool recording = e.Session.GetSlotState(rec, 0) == SlotState.Recording;
        yield return (pending && waiting && recording,
            $"an audio take's press waits for the quantum (pending {pending}, target elapsed {el:F2}, recording {recording})");
        e.Session.StopAll();
        e.Transport.Stop();
    }

    private static void Advance(Nota.Engine.Engine e, double beats)
    {
        var b = new float[Chunk * 2];
        int frames = (int)Math.Round(beats * Sr * 60.0 / 120.0);
        for (int done = 0; done < frames; done += Chunk) { e.RenderOffline(b, Chunk, Sr); e.Poll(); }
    }

    private static bool Near(double a, double b, double tol = 0.05) => Math.Abs(a - b) <= tol;

    // Two tracks: drum has clips in rows 0 and 2; bass has clips in rows 1 and 2. Row 0 of bass and
    // row 1 of drum are empty.
    private sealed class Rig : IDisposable
    {
        public readonly Nota.Engine.Engine Engine = new();
        public readonly Track Drum, Bass;
        private readonly float[] _buf = new float[Chunk * 2];
        public Rig(double quantum = Bar)
        {
            Engine.Transport.SetBpm(120);
            var session = Engine.Session;
            session.SetLaunchQuantization(quantum);
            Drum = Engine.Tracks.AddInstrument();
            Bass = Engine.Tracks.AddInstrument();
            while (session.SceneCount < 4) session.AddScene();
            session.AddMidiClip(Drum, 0, 4.0);
            session.AddMidiClip(Drum, 2, 4.0);
            session.AddMidiClip(Bass, 1, 4.0);
            session.AddMidiClip(Bass, 2, 4.0);
            session.SetNotes(Drum, 0, [new MidiNote(36, 0.0, 0.5, 0.9f)]);
            session.SetNotes(Bass, 1, [new MidiNote(40, 0.0, 1.0, 0.9f)]);
            Engine.Transport.Stop();
            Engine.Transport.Seek(0);
            Engine.RenderOffline(_buf, 64, Sr);
        }
        public void Block() { Engine.RenderOffline(_buf, Chunk, Sr); Engine.Poll(); }
        // Render until the transport reaches `beat`.
        public void To(double beat)
        {
            for (int g = 0; g < 200000 && Engine.Transport.PositionBeats < beat; g++) Block();
        }
        public void Dispose() => Engine.Dispose();
    }

    private static void Mode(Session session, Track track, int scene, SessionLaunchMode mode)
    {
        session.TryGetClipProps(track, scene, out var props);
        session.SetClipProps(track, scene, props with { LaunchMode = (int)mode });
    }

    private static IEnumerable<(bool, string)> ClipLaunchAndRelease()
    {
        using var r = new Rig();
        var e = r.Engine;
        var session = e.Session;
        SessionLaunch.Press(session, e.Tracks, e.Recorder, r.Drum.Id, 0, 100 / 127f);
        yield return (session.GetSlotState(r.Drum, 0) == SlotState.Queued, $"session launch: a pad queues its clip (state {session.GetSlotState(r.Drum, 0)})");
        r.To(0.5);
        yield return (session.GetPlayingSlot(r.Drum) == 0, $"session launch: the clip plays (slot {session.GetPlayingSlot(r.Drum)})");
        SessionLaunch.Release(session, e.Tracks, r.Drum.Id, 0);
        r.To(1.0);
        yield return (session.GetPlayingSlot(r.Drum) == 0, "session launch: a Trigger clip plays on after the pad is let go");

        Mode(session, r.Bass, 1, SessionLaunchMode.Gate);
        SessionLaunch.Press(session, e.Tracks, e.Recorder, r.Bass.Id, 1);
        r.To(Bar + 0.5);
        yield return (session.GetPlayingSlot(r.Bass) == 1, $"session launch: a Gate clip plays while its pad is held (slot {session.GetPlayingSlot(r.Bass)})");
        SessionLaunch.Release(session, e.Tracks, r.Bass.Id, 1);
        r.To(2 * Bar + 0.5);   // the stop waits for the launch quantum, as the on-screen button's does
        yield return (session.GetPlayingSlot(r.Bass) == -1, $"session launch: letting go of the pad stops the Gate clip (slot {session.GetPlayingSlot(r.Bass)})");
        yield return (session.GetPlayingSlot(r.Drum) == 0, "session launch: the other track plays on");
    }

    // Engine timing for #1102. CommandsChecks.SessionRelease covers keyboard routing.
    // A Gate clip stops with the key, a Repeat clip stops retriggering with it, a Trigger clip
    // keeps playing, and a release before the pending boundary withdraws the launch.
    private static IEnumerable<(bool, string)> GateAndRepeatRelease()
    {
        using var r = new Rig(1.0);   // the issue's one-beat launch quantum
        var e = r.Engine;
        var session = e.Session;

        // Gate: the clip plays while the key is held; the release stops it, at the quantum.
        Mode(session, r.Bass, 1, SessionLaunchMode.Gate);
        session.LaunchSlot(r.Bass, 1);
        r.To(1.5);
        yield return (session.GetPlayingSlot(r.Bass) == 1, $"slot release: a Gate clip plays while the key is held (slot {session.GetPlayingSlot(r.Bass)})");
        session.ReleaseSlot(r.Bass, 1);
        r.To(2.5);
        yield return (session.GetPlayingSlot(r.Bass) == -1, $"slot release: release stops the Gate clip (slot {session.GetPlayingSlot(r.Bass)})");

        // Repeat: the clip retriggers every quantum while the key is held; the release ends the
        // retriggering and the clip stays.
        Mode(session, r.Drum, 0, SessionLaunchMode.Repeat);
        session.LaunchSlot(r.Drum, 0);
        r.To(4.5);
        double held = session.GetSlotPosition(r.Drum);
        yield return (held < 0.75, $"slot release: a Repeat clip retriggers every beat while the key is held ({held:F2})");
        session.ReleaseSlot(r.Drum, 0);
        r.To(7.5);
        yield return (session.GetPlayingSlot(r.Drum) == -1 && session.GetSlotState(r.Drum, 0) == SlotState.Filled,
            $"slot release: release ends the retriggering (playing {session.GetPlayingSlot(r.Drum)}, state {session.GetSlotState(r.Drum, 0)})");

        // Release before the boundary: the queued launch never starts.
        Mode(session, r.Bass, 2, SessionLaunchMode.Gate);
        session.LaunchSlot(r.Bass, 2);
        session.ReleaseSlot(r.Bass, 2);
        r.To(8.5);
        yield return (session.GetPlayingSlot(r.Bass) == -1, $"slot release: a release before the boundary withdraws the launch (slot {session.GetPlayingSlot(r.Bass)})");

        // Trigger: the release changes nothing — the clip plays on, as the shortcut always did.
        // A fresh rig: the repeat case above left the drum track stopped. The clip loops, so the
        // release check past its first pass still reads a playing slot.
        using var rt = new Rig(1.0);
        var te = rt.Engine;
        te.Session.LaunchSlot(rt.Bass, 1);
        rt.To(1.5);
        yield return (te.Session.GetPlayingSlot(rt.Bass) == 1, $"slot release: a Trigger clip plays (slot {te.Session.GetPlayingSlot(rt.Bass)})");
        te.Session.ReleaseSlot(rt.Bass, 1);
        rt.To(5.0);
        yield return (te.Session.GetPlayingSlot(rt.Bass) == 1, "slot release: a Trigger clip plays on after release");
    }

    private static IEnumerable<(bool, string)> EmptySlots()
    {
        using var r = new Rig();
        var e = r.Engine;
        var session = e.Session;
        session.LaunchSlot(r.Drum, 0);
        r.To(0.5);
        session.SetSlotStopButton(r.Drum, 1, false);
        SessionLaunch.Press(session, e.Tracks, e.Recorder, r.Drum.Id, 1);
        r.To(Bar + 0.5);
        yield return (session.GetPlayingSlot(r.Drum) == 0,
            $"session launch: an empty slot without its stop button leaves the track playing (slot {session.GetPlayingSlot(r.Drum)})");
        session.SetSlotStopButton(r.Drum, 1, true);
        SessionLaunch.Press(session, e.Tracks, e.Recorder, r.Drum.Id, 1);
        r.To(2 * Bar + 0.5);
        yield return (session.GetPlayingSlot(r.Drum) == -1,
            $"session launch: an empty slot with its stop button stops the track (slot {session.GetPlayingSlot(r.Drum)})");
        yield return (session.GetSlotState(r.Drum, 1) == SlotState.Empty, "session launch: the empty slot stays empty");
    }

    private static IEnumerable<(bool, string)> RecordAndStop()
    {
        using var r = new Rig();
        var e = r.Engine;
        var session = e.Session;
        session.SetLaunchQuantization(0.0);
        session.LaunchSlot(r.Drum, 0);   // the transport rolls: the take starts without a count-in
        r.To(0.5);
        r.Bass.SetArmed(true);
        SessionLaunch.Press(session, e.Tracks, e.Recorder, r.Bass.Id, 0);
        r.To(1.0);
        bool rec = session.TryGetRecordTarget(out int rt, out int rs, out _);
        yield return (rec && rt == r.Bass.Id && rs == 0,
            $"session launch: an armed track's empty slot records (target {(rec ? $"{rt}/{rs}" : "none")})");
        e.Midi.NoteOn(60, 0.8f);
        r.To(1.5);
        e.Midi.NoteOff(60);
        r.To(2.0);
        SessionLaunch.Press(session, e.Tracks, e.Recorder, r.Bass.Id, 0);
        r.To(2.5);
        yield return (!session.TryGetRecordTarget(out _, out _, out _), "session launch: a second press stops the take");
        yield return (session.GetSlotState(r.Bass, 0) != SlotState.Empty, $"session launch: the take is kept in the slot (state {session.GetSlotState(r.Bass, 0)})");
        yield return (session.GetPlayingSlot(r.Drum) == 0, "session launch: recording leaves the other track playing");
    }

    private static IEnumerable<(bool, string)> Scenes()
    {
        using var r = new Rig();
        var e = r.Engine;
        var session = e.Session;
        session.LaunchSlot(r.Drum, 0);
        r.To(0.5);
        SessionLaunch.Scene(session, 1);   // bass row 1, drum's empty slot stops it
        yield return (session.IsSceneQueued(1), "session launch: a scene button queues its row");
        r.To(Bar + 0.5);
        yield return (session.GetPlayingSlot(r.Bass) == 1 && session.GetPlayingSlot(r.Drum) == -1,
            $"session launch: the row starts (bass {session.GetPlayingSlot(r.Bass)}, drum {session.GetPlayingSlot(r.Drum)})");
        SessionLaunch.Scene(session, 2);
        r.To(2 * Bar + 0.5);
        yield return (session.GetPlayingSlot(r.Bass) == 2 && session.GetPlayingSlot(r.Drum) == 2,
            $"session launch: the next scene button starts its whole row (bass {session.GetPlayingSlot(r.Bass)}, drum {session.GetPlayingSlot(r.Drum)})");
    }

    private static IEnumerable<(bool, string)> MissingRowsAndTracks()
    {
        using var r = new Rig();
        var e = r.Engine;
        var session = e.Session;
        session.LaunchSlot(r.Drum, 0);
        session.LaunchSlot(r.Bass, 1);
        r.To(0.5);
        int past = session.SceneCount;
        SessionLaunch.Press(session, e.Tracks, e.Recorder, r.Drum.Id, past);
        SessionLaunch.Press(session, e.Tracks, e.Recorder, r.Drum.Id, -1);
        SessionLaunch.Scene(session, past);
        SessionLaunch.Release(session, e.Tracks, r.Drum.Id, past);
        r.To(Bar + 0.5);
        yield return (session.GetPlayingSlot(r.Drum) == 0 && session.GetPlayingSlot(r.Bass) == 1 && !session.IsSceneQueued(past - 1),
            $"session launch: a row past the last one does nothing (drum {session.GetPlayingSlot(r.Drum)}, bass {session.GetPlayingSlot(r.Bass)})");
        int gone = Math.Max(r.Drum.Id, r.Bass.Id) + 1000;
        SessionLaunch.Press(session, e.Tracks, e.Recorder, gone, 0);
        SessionLaunch.Release(session, e.Tracks, gone, 0);
        r.To(2 * Bar + 0.5);
        yield return (session.GetPlayingSlot(r.Drum) == 0 && session.GetPlayingSlot(r.Bass) == 1,
            "session launch: a track that is gone does nothing");
    }
}
