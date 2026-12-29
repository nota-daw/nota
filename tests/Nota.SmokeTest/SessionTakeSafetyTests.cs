// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// What a take has recorded stays recorded, whatever is pressed next to it:
//  - stopping one track's Session slot never ends another track's take (#1052);
//  - Record Here on an audio slot never clears a running Arrangement audio take (#1026);
//  - a Session clip played into an Arrangement take is written as it played, wherever its slot
//    went since (#1024).
// Device-free: a pretend input device, offline render at 48 kHz, 120 BPM.

using Nota.Application;
using Nota.Engine;

namespace Nota.SmokeTest;

internal static class SessionTakeSafetyTests
{
    private const double Sr = 48000.0;
    private const int Beat = 24000;   // frames per beat at 120 BPM / 48 kHz
    private const int Chunk = 256;
    private const int Inputs = 4;
    private const int ArrangementTakeRunning = 4;   // RecordingStartStatus

    public static IEnumerable<(bool, string)> Run()
    {
        foreach (var r in RepeatedAudioStop()) yield return r;
        foreach (var r in RepeatedMidiStop()) yield return r;
        foreach (var r in StopOfIdleTrackInCountIn()) yield return r;
        foreach (var r in SlotDuringArrangementInputTake()) yield return r;
        foreach (var r in SlotDuringInternalTake()) yield return r;
        foreach (var r in PlayedClipSurvivesEdits()) yield return r;
        foreach (var r in EditedWhilePlaying()) yield return r;
        foreach (var r in PlayedAudioClipCleared()) yield return r;
        foreach (var r in UndoBringsAnotherClip()) yield return r;
        foreach (var r in KeptClipIsReadable()) yield return r;
        foreach (var r in EditedBeforeThePoll()) yield return r;
    }

    // ---- helpers -----------------------------------------------------------------------------

    private static Nota.Engine.Engine NewEngine(double launchQuant)
    {
        var e = new Nota.Engine.Engine();
        e.Transport.SetBpm(120);
        e.Transport.SetMetronome(false);
        e.Transport.SetCountIn(0);
        e.Session.SetLaunchQuantization(launchQuant);
        return e;
    }

    private static float Level(int channel) => (channel + 1) / 8f;

    private static void Feed(Nota.Engine.Engine e, int beats)
    {
        int frames = beats * Beat;
        var buf = new float[frames * Inputs];
        for (int f = 0; f < frames; f++)
            for (int c = 0; c < Inputs; c++) buf[f * Inputs + c] = Level(c);
        e.Diagnostics.FeedTestInput(buf, frames, Inputs);
    }

    private static void Render(Nota.Engine.Engine e, double beats)
    {
        var b = new float[Chunk * 2];
        for (long done = 0, n = (long)(beats * Beat); done < n; done += Chunk) { e.RenderOffline(b, Chunk, Sr); e.Poll(); }
    }

    private static Track Input(Nota.Engine.Engine e, int channel)
    {
        var t = e.Tracks.AddAudio();
        t.SetInput(channel, 1);
        return t;
    }

    private static bool Recording(Nota.Engine.Engine e, Track t, int scene = 0) => e.Session.GetSlotState(t, scene) == SlotState.Recording;

    private static bool Near(double a, double b, double tol = 1e-6) => Math.Abs(a - b) <= tol;

    // ---- #1052 -------------------------------------------------------------------------------

    private static IEnumerable<(bool, string)> RepeatedAudioStop()
    {
        using var e = NewEngine(0.0);
        e.Diagnostics.SetTestInputDevice(Inputs);
        Render(e, 0.1);
        var a = Input(e, 0); var b = Input(e, 1); var idle = Input(e, 2);
        a.SetArmed(true); b.SetArmed(true);
        e.Recorder.RecordSlot(a, 0);
        e.Recorder.RecordSlot(b, 0);
        Feed(e, 2);
        e.Session.StopRecordingSlot(b);
        yield return (Recording(e, a) && !Recording(e, b), "#1052 stopping one audio slot leaves the other recording");
        e.Session.StopRecordingSlot(b);
        yield return (Recording(e, a), "#1052 stopping the same audio slot again leaves the other recording");
        e.Session.StopRecordingSlot(idle);
        yield return (Recording(e, a), "#1052 stopping a track that records nothing leaves the take recording");
        Feed(e, 2);
        e.Session.StopRecordingSlot(a);
        long frames = e.Session.TryGetAudioSlot(a, 0, out var s) && e.Audio.TryGetSampleInfo(s.SampleId, out var i) ? i.Frames : 0;
        yield return (!e.Recorder.IsRecording && frames == 4 * Beat,
            $"#1052 the last slot's own stop ends the take with all of it ({frames / (double)Beat} of 4 beats)");
    }

    private static IEnumerable<(bool, string)> RepeatedMidiStop()
    {
        using var e = NewEngine(0.0);
        Render(e, 0.1);
        var a = e.Tracks.AddInstrument(); var b = e.Tracks.AddInstrument(); var idle = e.Tracks.AddInstrument();
        a.SetArmed(true); b.SetArmed(true);
        e.Recorder.RecordSlot(a, 0); Render(e, 1);
        e.Recorder.RecordSlot(b, 0); Render(e, 1);
        bool both = Recording(e, a) && Recording(e, b);
        e.Session.StopRecordingSlot(b); Render(e, 0.5);
        e.Session.StopRecordingSlot(b);
        e.Session.StopRecordingSlot(idle); Render(e, 0.5);
        yield return (both && Recording(e, a) && !Recording(e, b), "#1052 a repeated or idle stop leaves the other MIDI slot recording");
        e.Recorder.StopSessionRecording();
        yield return (!e.Recorder.IsRecording, "#1052 the global stop still ends the whole take");
    }

    private static IEnumerable<(bool, string)> StopOfIdleTrackInCountIn()
    {
        using var e = NewEngine(0.0);
        Render(e, 0.1);
        var a = e.Tracks.AddInstrument(); var idle = e.Tracks.AddInstrument();
        a.SetArmed(true);
        e.Transport.SetCountIn(1);
        e.Recorder.RecordSlot(a, 0); Render(e, 1);
        e.Session.StopRecordingSlot(idle);
        bool waits = e.Recorder.IsRecording;
        Render(e, 5);
        yield return (waits && Recording(e, a), "#1052 stopping an idle track leaves a take in its count-in");
        e.Session.StopRecordingSlot(a);
        yield return (!e.Recorder.IsRecording, "#1052 the recording track's own stop ends it");
    }

    // ---- #1026 -------------------------------------------------------------------------------

    private static IEnumerable<(bool, string)> SlotDuringArrangementInputTake()
    {
        using var e = NewEngine(0.0);
        e.Diagnostics.SetTestInputDevice(Inputs);
        Render(e, 0.1);
        e.Transport.Seek(0); Render(e, 0.02);
        var a = Input(e, 0); var b = Input(e, 1);
        a.SetArmed(true);
        e.Recorder.Start();
        Feed(e, 2);
        e.Recorder.RecordSlot(b, 0);
        yield return ((int)e.Recorder.StartStatus == ArrangementTakeRunning, $"#1026 the slot reports why it doesn't record ({(int)e.Recorder.StartStatus})");
        yield return (e.Recorder.GetRecordingTrackIds() is [var id] && id == a.Id && !Recording(e, b), "#1026 the Arrangement audio take goes on alone");
        yield return (e.Session.RecordScene(0) == 0, "#1026 Session Record into a scene is refused the same way");
        Feed(e, 2);
        e.Recorder.Stop();
        bool ok = a.Clips.TryGetSnapshot(0, out var clip) && !a.Clips.TryGetSnapshot(1, out _);
        yield return (ok && Near(clip.LengthBeats, 4, 1e-3), $"#1026 the take holds everything from before and after ({(ok ? clip.LengthBeats : 0):0.##} of 4 beats)");
        e.Transport.Stop(); Render(e, 0.02);
        e.Recorder.RecordSlot(b, 0);
        yield return (Recording(e, b) && e.Recorder.StartStatus == RecordingStartStatus.Started, "#1026 with the take over the slot records");
        e.Recorder.StopSessionRecording();

        // Refused once more, then asked for with nothing armed: the old reason must not stay.
        a.SetArmed(true);
        e.Recorder.Start();
        e.Recorder.RecordSlot(b, 1);
        bool refused = (int)e.Recorder.StartStatus == ArrangementTakeRunning;
        e.Recorder.Stop();
        a.SetArmed(false); b.SetArmed(false);
        yield return (refused && e.Session.RecordScene(1) == 0 && (int)e.Recorder.StartStatus != ArrangementTakeRunning,
            $"#1026 a scene with no armed track doesn't repeat an earlier refusal ({(int)e.Recorder.StartStatus})");
    }

    // The issue's own case: tracks recording another track's output, where one take has one source.
    private static IEnumerable<(bool, string)> SlotDuringInternalTake()
    {
        using var e = NewEngine(0.0);
        var src = e.Tracks.AddInstrument();
        var a = e.Tracks.AddAudio(); var b = e.Tracks.AddAudio();
        a.RecordInputSource = src.Id;
        b.RecordInputSource = src.Id;
        a.SetArmed(true);
        Render(e, 0.02);   // the engine runs at 48 kHz from here
        e.Transport.Seek(0); Render(e, 0.02);
        e.Recorder.Start();
        Render(e, 2);
        e.Recorder.RecordSlot(b, 0);
        Render(e, 2);
        e.Recorder.Stop();
        bool ok = a.Clips.TryGetSnapshot(0, out var clip);
        yield return (ok && Near(clip.StartBeat, 0) && Near(clip.LengthBeats, 4, 0.05),
            $"#1026 a take of another track's output keeps its start and length ({(ok ? $"{clip.StartBeat:0.##}+{clip.LengthBeats:0.##}" : "no clip")})");
    }

    // ---- #1024 -------------------------------------------------------------------------------

    // Track t: note 60 in scene 0, note 72 in scene 1. An armed track elsewhere carries the take.
    private static Nota.Engine.Engine TwoClips(out Track t)
    {
        var e = NewEngine(4.0);
        t = e.Tracks.AddInstrument();
        var arm = e.Tracks.AddInstrument();
        while (e.Session.SceneCount < 3) e.Session.AddScene();
        int[] pitch = [60, 72];
        for (int s = 0; s < 2; s++)
        {
            e.Session.AddMidiClip(t, s, 4.0);
            e.Session.SetNotes(t, s, [new MidiNote(pitch[s], 0.0, 0.5, 0.8f), new MidiNote(pitch[s], 2.0, 0.5, 0.8f)]);
        }
        arm.SetArmed(true);
        e.Transport.Stop();
        Render(e, 0.02);
        return e;
    }

    private sealed record Written(double Start, double End, int[] Pitches);

    private static List<Written> Clips(Track t)
    {
        var l = new List<Written>();
        for (int k = 0; t.Clips.TryGetSnapshot(k, out var c); k++)
            l.Add(new Written(c.StartBeat, c.StartBeat + c.LengthBeats, t.Clips.GetNotes(k).Select(n => n.Pitch).Distinct().Order().ToArray()));
        return l;
    }

    private static string Show(List<Written> l) =>
        l.Count == 0 ? "nothing" : string.Join(" ", l.Select(c => $"{c.Start:0.##}..{c.End:0.##}[{string.Join(",", c.Pitches)}]"));

    private static IEnumerable<(bool, string)> PlayedClipSurvivesEdits()
    {
        (string Name, int Pitch, Action<Nota.Engine.Engine, Track> Edit)[] cases =
        [
            ("no edit", 60, (_, _) => { }),
            ("its slot cleared", 60, (e, t) => e.Session.ClearSlot(t, 0)),
            ("its scene moved past the other", 60, (e, _) => e.Session.MoveScene(0, 1)),
            ("a scene inserted above", 60, (e, _) => e.Session.InsertScene(0)),
            ("its scene removed", 60, (e, _) => e.Session.RemoveScene(0)),
            ("another clip copied over it", 60, (e, t) => e.Session.CopySlot(t, 1, t, 0)),
            ("its scene moved and the move undone", 60, (e, _) => { e.Session.MoveScene(0, 1); e.History.Undo(); }),
            ("its scene moved, undone and redone", 60, (e, _) => { e.Session.MoveScene(0, 1); e.History.Undo(); e.History.Redo(); }),
            ("its slot cleared and the clear undone", 60, (e, t) => { e.Session.ClearSlot(t, 0); e.History.Undo(); }),
            ("its note changed in place", 62, (e, t) => e.Session.SetNotes(t, 0, [new MidiNote(62, 0.0, 0.5, 0.8f)])),
            ("its scene moved, then its note changed", 62, (e, t) =>
            {
                e.Session.MoveScene(0, 1);
                e.Session.SetNotes(t, 1, [new MidiNote(62, 0.0, 0.5, 0.8f)]);
            }),
        ];
        foreach (var (name, pitch, edit) in cases)
        {
            using var e = TwoClips(out var t);
            e.Recorder.Start();
            Render(e, 1); e.Session.LaunchSlot(t, 0);   // → beat 4
            Render(e, 5); e.Session.StopSlot(t);        // → beat 8
            Render(e, 4);
            edit(e, t);
            Render(e, 1);
            e.Recorder.Stop();
            e.Transport.Stop();
            var c = Clips(t);
            yield return (c.Count == 1 && Near(c[0].Start, 4) && Near(c[0].End, 8) && c[0].Pitches is [var p] && p == pitch,
                $"#1024 played, then {name}: beats 4..8 hold note {pitch} ({Show(c)})");
        }
    }

    // Edited while it still sounds: what was heard up to the edit is kept, then what plays on.
    private static IEnumerable<(bool, string)> EditedWhilePlaying()
    {
        (string Name, int[] After, Action<Nota.Engine.Engine, Track> Edit)[] cases =
        [
            ("cleared", [], (e, t) => e.Session.ClearSlot(t, 0)),
            ("its scene removed", [], (e, _) => e.Session.RemoveScene(0)),
            ("replaced by the other clip", [72], (e, t) => e.Session.CopySlot(t, 1, t, 0)),
            ("its scene moved", [60], (e, _) => e.Session.MoveScene(0, 1)),
        ];
        foreach (var (name, after, edit) in cases)
        {
            using var e = TwoClips(out var t);
            e.Recorder.Start();
            Render(e, 1); e.Session.LaunchSlot(t, 0);   // → beat 4
            Render(e, 8);                               // beat 9
            edit(e, t);
            Render(e, 4); e.Session.StopSlot(t);        // → beat 16
            Render(e, 5);
            e.Recorder.Stop();
            e.Transport.Stop();
            var c = Clips(t);
            bool head = c.Count > 0 && Near(c[0].Start, 4) && c[0].Pitches is [60];
            double end = c.Count > 0 ? c[^1].End : 0;
            bool tail = after.Length == 0 ? c.Count == 1 && Near(end, 9, 0.05)
                : after[0] == 60 ? c.Count == 1 && Near(end, 16)
                : c.Count == 2 && Near(c[0].End, 9, 0.05) && Near(c[1].Start, c[0].End) && Near(end, 16) && c[1].Pitches is [72];
            yield return (head && tail, $"#1024 {name} while it plays: kept as heard ({Show(c)})");
        }
    }

    // The slot is never empty and no row moves, but Undo puts another clip in it.
    private static IEnumerable<(bool, string)> UndoBringsAnotherClip()
    {
        foreach (bool redo in new[] { false, true })
        {
            using var e = TwoClips(out var t);
            e.Session.CopySlot(t, 1, t, 0);             // note 72 over note 60
            if (redo) e.History.Undo();
            e.Recorder.Start();
            Render(e, 1); e.Session.LaunchSlot(t, 0);   // → beat 4
            Render(e, 5); e.Session.StopSlot(t);        // → beat 8
            Render(e, 4);
            if (redo) e.History.Redo(); else e.History.Undo();
            Render(e, 1);
            e.Recorder.Stop();
            e.Transport.Stop();
            var c = Clips(t);
            int want = redo ? 60 : 72;
            yield return (c.Count == 1 && Near(c[0].Start, 4) && Near(c[0].End, 8) && c[0].Pitches is [var p] && p == want,
                $"#1024 played, then {(redo ? "Redo" : "Undo")} puts another clip in its slot: beats 4..8 hold note {want} ({Show(c)})");
        }
    }

    // The launch is still queued, not read by a poll, when the rows change: it is mapped once.
    private static IEnumerable<(bool, string)> EditedBeforeThePoll()
    {
        (string Name, bool Ends, Action<Nota.Engine.Engine, Track> Edit)[] cases =
        [
            ("its scene moves down", false, (e, _) => e.Session.MoveScene(0, 1)),
            ("its scene moves to the end", false, (e, _) => e.Session.MoveScene(0, 2)),
            ("a scene is inserted above", false, (e, _) => e.Session.InsertScene(0)),
            ("its scene is removed", true, (e, _) => e.Session.RemoveScene(0)),
            ("its slot is cleared", true, (e, t) => e.Session.ClearSlot(t, 0)),
        ];
        foreach (var (name, ends, edit) in cases)
        {
            using var e = TwoClips(out var t);
            e.Recorder.Start();
            Render(e, 1); e.Session.LaunchSlot(t, 0);   // → beat 4
            Render(e, 2.9);
            var b = new float[Chunk * 2];
            for (int done = 0; done < Beat; done += Chunk) e.RenderOffline(b, Chunk, Sr);   // past beat 4, no poll
            edit(e, t);
            Render(e, 2); e.Session.StopSlot(t);        // → beat 8
            Render(e, 4);
            e.Recorder.Stop();
            e.Transport.Stop();
            var c = Clips(t);
            yield return (c.Count == 1 && Near(c[0].Start, 4) && Near(c[0].End, ends ? 4.9 : 8, 0.05) && c[0].Pitches is [60],
                $"#1024 launched, then {name} before the next poll: note 60 as heard ({Show(c)})");
        }
    }

    // The Arrangement draws the running take: a clip that left its slot is still read whole.
    private static IEnumerable<(bool, string)> KeptClipIsReadable()
    {
        using (var e = TwoClips(out var t))
        {
            e.Session.SetClipName(t, 0, "Riff");
            e.Recorder.Start();
            Render(e, 1); e.Session.LaunchSlot(t, 0);
            Render(e, 5); e.Session.StopSlot(t);
            Render(e, 4);
            e.Session.ClearSlot(t, 0);
            var spans = new SessionPassSpan[4];
            int n = e.Session.ReadPassSpans(spans);
            int slot = n > 0 ? spans[0].Slot : 0;
            var notes = e.Session.GetNotes(t, slot);
            yield return (n == 1 && slot <= -2 && e.Session.GetSlotLength(t, slot) == 4.0 && e.Session.GetClipName(t, slot) == "Riff"
                && notes.Length == 2 && notes[0].Pitch == 60, $"#1024 a cleared clip is still read for the preview (slot {slot}, {notes.Length} notes)");
            e.Recorder.Stop();
            yield return (e.Session.GetNotes(t, slot).Length == 0, "#1024 after the take nothing is kept");
        }
        using var a = NewEngine(4.0);
        var audio = a.Tracks.AddAudio();
        a.Tracks.AddInstrument().SetArmed(true);
        var pcm = new float[4 * Beat * 2];
        Array.Fill(pcm, 0.25f);
        int ci = audio.PasteAudioFrames(pcm, 4 * Beat, 200.0, "Tone");
        a.Session.CopyAudioFromArrangement(audio, ci, 0);
        a.Transport.Stop(); Render(a, 0.02);
        a.Recorder.Start();
        Render(a, 1); a.Session.LaunchSlot(audio, 0);
        Render(a, 5); a.Session.StopSlot(audio);
        Render(a, 4);
        a.Session.ClearSlot(audio, 0);
        var heard = new SessionPassSpan[4];
        int count = a.Session.ReadPassSpans(heard);
        var peaks = new float[64];
        int got = count > 0 ? a.Session.ReadSlotPeaks(audio, heard[0].Slot, peaks, 32) : 0;
        yield return (got == 32 && Near(peaks[31], 0.25, 1e-3), $"#1024 a cleared audio clip keeps its waveform in the preview ({got} points)");
        a.Recorder.Stop();
    }

    private static IEnumerable<(bool, string)> PlayedAudioClipCleared()
    {
        using var e = NewEngine(4.0);
        var t = e.Tracks.AddAudio();
        var arm = e.Tracks.AddInstrument();
        arm.SetArmed(true);
        var pcm = new float[4 * Beat * 2];
        for (int i = 0; i < pcm.Length; i++) pcm[i] = 0.25f;
        int ci = t.PasteAudioFrames(pcm, 4 * Beat, 200.0, "Tone");
        bool made = ci >= 0 && e.Session.CopyAudioFromArrangement(t, ci, 0);
        if (made) t.Clips.Delete(ci);
        e.Transport.Stop();
        Render(e, 0.02);
        e.Recorder.Start();
        Render(e, 1); e.Session.LaunchSlot(t, 0);   // → beat 4
        Render(e, 5); e.Session.StopSlot(t);        // → beat 8
        Render(e, 4);
        e.Session.ClearSlot(t, 0);
        e.Recorder.Stop();
        e.Transport.Stop();
        bool ok = t.Clips.TryGetSnapshot(0, out var c);
        yield return (made && ok && Near(c.StartBeat, 4) && Near(c.LengthBeats, 4, 1e-3) && c.Kind == ClipKind.Audio,
            $"#1024 a played audio clip stays after its slot is cleared ({(ok ? $"{c.StartBeat:0.##}+{c.LengthBeats:0.##}" : "nothing")})");
    }
}
