// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The on-screen MIDI controller (specs/151). Runs alone with `--onscreen-controller`.
// Sounding notes: the pitches a track's instrument is held on, read for drawing the lit keys.

using System.Numerics;
using Nota.Engine;
using Nota.Presentation.OnScreenController;

namespace Nota.SmokeTest;

internal static class OnScreenControllerTests
{
    private const int Rate = 48000, Block = 256, Chord = 1;
    private const int BeatBlocks = Rate / 2 / Block;   // at 120 BPM, rounded down

    public static IEnumerable<(bool, string)> Run()
    {
        foreach (var r in ClipNotes()) yield return r;
        foreach (var r in LiveNotes()) yield return r;
        foreach (var r in EffectsAndRoutes()) yield return r;
        foreach (var r in SilentTracks()) yield return r;
        foreach (var r in BypassedInstruments()) yield return r;
        foreach (var r in EmptyTracks()) yield return r;
        foreach (var r in Recording()) yield return r;
        foreach (var r in Expression()) yield return r;
    }

    private static Nota.Engine.Engine Engine()
    {
        var e = new Nota.Engine.Engine();
        e.Audio.Stop();
        e.Transport.SetBpm(120);
        e.Transport.SetMetronome(false);
        return e;
    }

    private static void Render(Nota.Engine.Engine e, int blocks = 2)
    {
        var buf = new float[Block * 2];
        for (int i = 0; i < blocks; i++) e.RenderOffline(buf, Block, Rate);
    }

    // The held pitches as "60,64", checked against the count the call returns.
    private static string Held(Track t)
    {
        int n = t.ReadSoundingNotes(out ulong low, out ulong high);
        var pitches = Enumerable.Range(0, 128).Where(p => ((p < 64 ? low : high) >> (p % 64) & 1) != 0).ToList();
        string held = string.Join(",", pitches);
        return n == pitches.Count && n == BitOperations.PopCount(low) + BitOperations.PopCount(high) ? held : $"{held} but count {n}";
    }

    private static IEnumerable<(bool, string)> ClipNotes()
    {
        using var e = Engine();
        var t = e.Tracks.AddInstrument();
        t.Clips.AddMidi(0, 4);
        t.Clips.SetNotes(0, new[] { new MidiNote(60, 0, 1, 0.9f), new MidiNote(64, 0, 3, 0.9f), new MidiNote(100, 0, 3, 0.9f) });
        string before = Held(t);
        e.Transport.Play();
        Render(e, BeatBlocks / 2);
        string first = Held(t);
        Render(e, BeatBlocks);
        string second = Held(t);
        yield return (before == "" && first == "60,64,100" && second == "64,100",
            $"sounding notes: a clip's notes show while they last, low and high ({first} → {second})");
        e.Transport.Stop();
        Render(e);
        yield return (Held(t) == "", "sounding notes: stopping the transport clears them");

        var s = e.Tracks.AddInstrument();
        e.Session.AddMidiClip(s, 0, 4);
        e.Session.SetNotes(s, 0, new[] { new MidiNote(67, 0, 4, 0.9f) });
        e.Transport.Seek(0);
        e.Transport.Play();
        e.Session.LaunchSlot(s, 0);
        Render(e, BeatBlocks * 5);   // past a launch waiting for the next bar
        string playing = Held(s);
        e.Session.StopSlot(s);
        Render(e, BeatBlocks * 5);
        yield return (playing == "67" && Held(s) == "", $"sounding notes: a Session clip's note shows and goes with the clip ({playing})");
    }

    private static IEnumerable<(bool, string)> LiveNotes()
    {
        using var e = Engine();
        var a = e.Tracks.AddInstrument();
        var b = e.Tracks.AddInstrument();
        e.Midi.SendTrackNoteOn(a.Id, 62, 0.8f);
        Render(e);
        string onA = Held(a), onB = Held(b);
        e.Midi.SendTrackNoteOff(a.Id, 62);
        Render(e);
        yield return (onA == "62" && onB == "" && Held(a) == "", $"sounding notes: a live note to one track shows on that track only ({onA})");
    }

    private static int Clips(Track t) => t.TryGetSnapshot(out var info) ? info.ClipCount : -1;

    // The controller plays one track by its id, armed or not (specs/151 FR-011).
    private static IEnumerable<(bool, string)> Recording()
    {
        using var e = Engine();
        var armed = e.Tracks.AddInstrument();
        var other = e.Tracks.AddInstrument();
        armed.SetArmed(true);
        e.Recorder.Start();
        Render(e, BeatBlocks);
        e.Midi.SendTrackNoteOn(armed.Id, 62, 0.5f);
        e.Midi.SendTrackNoteOn(other.Id, 65, 0.5f);
        Render(e, BeatBlocks);
        string heard = Held(other);
        e.Midi.SendTrackNoteOff(armed.Id, 62);
        e.Midi.SendTrackNoteOff(other.Id, 65);
        Render(e, BeatBlocks);
        e.Recorder.Stop();
        var notes = Clips(armed) == 1 ? armed.Clips.GetNotes(0) : [];
        double block = Block / (Rate / 2.0);
        bool right = notes.Length == 1 && notes[0].Pitch == 62 && Math.Abs(notes[0].Velocity - 0.5f) < 0.01
                     && Math.Abs(notes[0].StartBeat - BeatBlocks * block) <= 2 * block && Math.Abs(notes[0].LengthBeats - BeatBlocks * block) <= 2 * block;
        yield return (right, $"on-screen controller: an armed track records the note, its time, length and velocity ({string.Join("; ", notes)})");
        yield return (heard == "65" && Clips(other) == 0, $"on-screen controller: a track that is not armed sounds and records nothing ({heard}, {Clips(other)} clips)");
    }

    // Bend, modulation and sustain are in the take, and the take plays them back (SC-008): also a
    // wheel that is held still for a beat and then let go at once.
    private static IEnumerable<(bool, string)> Expression()
    {
        using var e = Engine();
        var t = e.Tracks.AddInstrument();
        t.SetArmed(true);
        const int Middle = BeatBlocks / 2;   // read in the middle of a beat, away from the moves
        const int bend = PlayExpression.PitchWheel, mod = PlayExpression.Modulation;
        var play = new PlayExpression(e.Midi.SendTrackController);
        play.SetTrack(t.Id);
        float[] Now() => [.. new[] { bend, mod, PlayExpression.Pedal }.Select(c => e.Midi.GetDeliveredController(t.Id, c)).Select(v => float.IsNaN(v) ? 0 : v)];
        // Four bars, a hand's move on every other beat.
        Action[] moves =
        [
            () => play.SetSustain(true),
            () => { play.Touch(bend, true); Beat(1); play.SetBend(1); },
            () => { play.SetBend(0); play.Touch(bend, false); },
            () => { play.Touch(mod, true); Beat(1); play.SetMod(0.4); },
            () => play.SetMod(0.8),
            () => { play.Touch(mod, false); play.SetSustain(false); },
            () => { play.Touch(bend, true); Beat(1); play.SetBend(-0.5); },
            () => { play.SetBend(0); play.Touch(bend, false); },
        ];
        // The view repeats a held wheel on its tick, a few blocks apart.
        void Beat(int blocks)
        {
            for (int done = 0; done < blocks; done += 4)
            {
                play.Hold();
                Render(e, Math.Min(4, blocks - done));
            }
        }

        var live = new List<float[]>();
        e.Recorder.Start();
        e.Midi.SendTrackNoteOn(t.Id, 60, 0.8f);
        foreach (var move in moves)
        {
            Beat(BeatBlocks);
            move();
            Beat(Middle);
            live.Add(Now());
            Beat(BeatBlocks - Middle);
        }
        e.Midi.SendTrackNoteOff(t.Id, 60);
        Render(e);
        e.Recorder.Stop();
        Render(e);

        t.SetArmed(false);
        play.SetMod(0);   // the take begins with it at rest
        int[] curves = Clips(t) == 1 ? t.Clips.GetMidiControllers(0) : [];
        var back = new List<float[]>();
        e.Transport.Seek(0);
        e.Transport.Play();
        for (int move = 0; move < moves.Length; move++)
        {
            Render(e, BeatBlocks + Middle);
            back.Add(Now());
            Render(e, BeatBlocks - Middle);
        }
        e.Transport.Stop();
        bool same = live.Zip(back).All(p => p.First.Zip(p.Second).All(v => Math.Abs(v.First - v.Second) < 0.02f));
        static string Text(List<float[]> steps) => string.Join(" ", steps.Select(s => string.Join("/", s.Select(v => Math.Round(v, 2)))));
        yield return (curves.Order().SequenceEqual([1, 64, 128]) && same,
            $"on-screen controller: a four-bar take plays bend, modulation and sustain back as they were played ({Text(live)} → {Text(back)}, curves {string.Join(",", curves)})");
    }

    private static IEnumerable<(bool, string)> EffectsAndRoutes()
    {
        using var e = Engine();
        var source = e.Tracks.AddInstrument();
        var receiver = e.Tracks.AddInstrument();
        source.Devices.AddMidiEffect(Chord);
        receiver.SetMidiSources([source.Id]);
        e.Midi.SendTrackNoteOn(source.Id, 60, 0.8f);
        Render(e, BeatBlocks);   // the effect strums: its notes come in one after another
        string chord = Held(source), routed = Held(receiver);
        e.Midi.SendTrackNoteOn(receiver.Id, 40, 0.8f);
        Render(e);
        string both = Held(receiver);
        yield return (chord.StartsWith("60,", StringComparison.Ordinal), $"sounding notes: a Chord effect's added notes are included ({chord})");
        yield return (routed == chord && both == "40," + chord && Held(source) == chord,
            $"sounding notes: a track shows what is routed to it beside its own ({both})");
        e.Midi.SendTrackNoteOff(source.Id, 60);
        e.Midi.SendTrackNoteOff(receiver.Id, 40);
        Render(e, BeatBlocks);
        yield return (Held(source) == "" && Held(receiver) == "", "sounding notes: they end on both tracks when the keys go up");
    }

    private static IEnumerable<(bool, string)> SilentTracks()
    {
        using var e = Engine();
        var t = e.Tracks.AddInstrument();
        t.Clips.AddMidi(0, 4);
        t.Clips.SetNotes(0, new[] { new MidiNote(60, 0, 4, 0.9f) });
        long left = t.BeginFreeze(4);
        e.Transport.Seek(0);
        e.Transport.Play();
        for (var buf = new float[4096 * 2]; left > 0; left -= 4096) e.RenderOffline(buf, (int)Math.Min(4096, left), sampleRate: null);
        e.Transport.Stop();
        t.EndFreeze();
        e.Transport.Seek(0);
        e.Transport.Play();
        Render(e, 8);
        yield return (t.IsFrozen && Held(t) == "" && Held(e.Tracks.AddAudio()) == "",
            "sounding notes: a frozen track and an audio track have none");
    }

    // A bypassed instrument drops its notes, but the track still sends them on.
    private static IEnumerable<(bool, string)> BypassedInstruments()
    {
        using var e = Engine();
        var source = e.Tracks.AddInstrument();
        var receiver = e.Tracks.AddInstrument();
        receiver.SetMidiSources([source.Id]);
        e.Midi.SendTrackNoteOn(source.Id, 60, 0.8f);
        Render(e);
        string before = Held(source);
        source.Devices.SetAudioEffectBypassed(-1, true);   // -1 is the instrument
        Render(e);
        yield return (before == "60" && Held(source) == "" && Held(receiver) == "60",
            $"sounding notes: a bypassed instrument holds none, and the track it is routed to still does ({before}, {Held(receiver)})");
    }

    // A track may have no instrument (#451): nothing sounds on it, but it still plays what it is routed to.
    private static IEnumerable<(bool, string)> EmptyTracks()
    {
        using var e = Engine();
        var empty = e.Tracks.AddInstrument();
        var receiver = e.Tracks.AddInstrument();
        receiver.SetMidiSources([empty.Id]);
        e.Midi.SendTrackNoteOn(empty.Id, 60, 0.8f);
        Render(e);
        string before = Held(empty);
        bool cleared = empty.Devices.ClearInstrument();
        Render(e);
        string without = Held(empty), routed = Held(receiver);
        e.Midi.SendTrackNoteOff(empty.Id, 60);
        Render(e);
        yield return (cleared && before == "60" && without == "" && routed == "60" && Held(receiver) == "",
            $"sounding notes: a track without an instrument has none, and its notes still show where they are routed ({before}, {routed})");
        e.History.Undo();
        Render(e);
        yield return (Held(empty) == "", "sounding notes: an instrument that comes back starts with none held");
    }
}
