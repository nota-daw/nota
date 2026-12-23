// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Session launches and recording input (milestone 0.58.1): a clip launched on a muted,
// solo-gated or looped track starts on time instead of waiting forever (#343), an audio take
// in a Session slot replaces the clip its track was playing (#337), and an audio track can
// take one channel of a stereo input as a mono source in the middle (#340), and a plain click
// on an arm button arms that track alone, ⌘-click more than one, and selecting an instrument
// track arms it (#332), and disarming a track while a key is held releases its note (#366).

using Nota.Application;
using Nota.Infrastructure;
using Nota.Presentation;

namespace Nota.SmokeTest;

internal static class SessionInputTests
{
    private const double Sr = 48000.0;
    private const double Spb = Sr * 60.0 / 120.0;   // frames per beat at 120 BPM
    private const int Chunk = 256;

    public static IEnumerable<(bool, string)> Run()
    {
        foreach (var r in LaunchWhileSilent()) yield return r;
        foreach (var r in LaunchInsideShortLoop()) yield return r;
        foreach (var r in AudioTakeReplacesPlayingSlot()) yield return r;
        foreach (var r in MonoInput()) yield return r;
        foreach (var r in ExclusiveArm()) yield return r;
        foreach (var r in DisarmReleasesHeldNotes()) yield return r;
        foreach (var r in DisarmKeepsKeyForOtherTrack()) yield return r;
        foreach (var r in DisarmSparesClipNotes()) yield return r;
        foreach (var r in DisarmAfterEditAndInSession()) yield return r;
        foreach (var r in LiveNotesOverPlayingSlot()) yield return r;
        foreach (var r in DisarmReleasesHeldPedal()) yield return r;
    }

    // An armed track plays live over its own Session clip, with Record off and on, and the take
    // holds what was played (#1405). An empty clip, so the live notes are all there is to hear.
    private static IEnumerable<(bool, string)> LiveNotesOverPlayingSlot()
    {
        using var e = new Nota.Engine.Engine();
        e.Transport.SetBpm(120);
        e.Transport.SetMetronome(false);
        e.Transport.SetCountIn(0);
        e.Session.SetLaunchQuantization(0.0);
        var keys = e.Tracks.AddInstrument();
        keys.Devices.TrySetBuiltinInstrument(0);
        e.Session.AddMidiClip(keys, 0);
        TrackArm.Set(e.Tracks, e.Recorder, keys.Id, true, additive: false);
        e.Session.LaunchSlot(keys, 0);
        Beats(e, 1.0);
        float before = Peak(e, 0.5);
        e.Midi.NoteOn(60, 0.9f);
        float live = Peak(e, 0.5);
        e.Midi.NoteOff(60);
        Beats(e, 2.0);
        yield return (before < 1e-4f && live > 0.01f, $"an armed track is heard over its playing Session clip (peak {before:G2} → {live:F3})");

        e.Midi.SendController(MidiController.ModWheel, 0.7f);
        e.Midi.SendController(MidiController.Sustain, 1f);
        Beats(e, 0.1);
        float mod = e.Midi.GetDeliveredController(keys.Id, MidiController.ModWheel);
        float pedal = e.Midi.GetDeliveredController(keys.Id, MidiController.Sustain);
        e.Midi.SendController(MidiController.Sustain, 0f);
        Beats(e, 1.0);
        yield return (Math.Abs(mod - 0.7f) < 0.01f && pedal > 0.5f, $"…with its mod wheel and sustain pedal ({mod:F2}, {pedal:F2})");

        e.Recorder.Start();
        Beats(e, 0.5);
        e.Midi.NoteOn(64, 0.9f);
        float recorded = Peak(e, 0.5);
        e.Midi.NoteOff(64);
        Beats(e, 1.0);
        e.Poll();
        e.Recorder.Stop();
        e.Poll();
        var pitches = new List<int>();
        for (int c = 0; keys.Clips.TryGetSnapshot(c, out _); c++) pitches.AddRange(keys.Clips.GetNotes(c).Select(x => x.Pitch));
        yield return (recorded > 0.01f, $"…and while Record is on (peak {recorded:F3})");
        yield return (pitches.Contains(64), $"…and the pass keeps the note on the Arrangement ({string.Join(",", pitches)})");

        TrackArm.Set(e.Tracks, e.Recorder, keys.Id, false, additive: false);
        Beats(e, 2.0);
        e.Midi.NoteOn(67, 0.9f);
        float disarmed = Peak(e, 0.5);
        e.Midi.NoteOff(67);
        yield return (disarmed < 1e-4f, $"a disarmed track stays silent over its clip (peak {disarmed:G2})");
    }

    // The sustain pedal held on an armed track, then the track disarmed before it comes up:
    // disarming lets the pedal go with the keys, over a Session clip and in the Arrangement (#1405).
    private static IEnumerable<(bool, string)> DisarmReleasesHeldPedal()
    {
        foreach (bool session in new[] { true, false })
        {
            using var e = new Nota.Engine.Engine();
            e.Transport.SetBpm(120);
            e.Transport.SetMetronome(false);
            e.Session.SetLaunchQuantization(0.0);
            var keys = e.Tracks.AddInstrument();
            keys.Devices.TrySetBuiltinInstrument(0);
            TrackArm.Set(e.Tracks, e.Recorder, keys.Id, true, additive: false);
            if (session)
            {
                e.Session.AddMidiClip(keys, 0);
                e.Session.LaunchSlot(keys, 0);
                Beats(e, 0.5);
            }
            float Pedal() => e.Midi.GetDeliveredController(keys.Id, MidiController.Sustain);
            e.Midi.SendController(MidiController.Sustain, 1f);
            e.Midi.NoteOn(60, 0.9f);
            Beats(e, 0.5);
            e.Midi.NoteOff(60);
            float ringing = Peak(e, 0.25), down = Pedal();
            TrackArm.Set(e.Tracks, e.Recorder, keys.Id, false, additive: false);
            Beats(e, 2.0);                     // past the release, the pedal still down
            float after = Peak(e, 0.5), up = Pedal();
            e.Midi.SendController(MidiController.Sustain, 0f);
            Beats(e, 0.1);
            TrackArm.Set(e.Tracks, e.Recorder, keys.Id, true, additive: false);
            e.Midi.SendController(MidiController.Sustain, 1f);
            Beats(e, 0.1);
            float again = Pedal();
            e.Midi.SendController(MidiController.Sustain, 0f);
            Beats(e, 0.1);
            string where = session ? "over a Session clip" : "in the Arrangement";
            yield return (ringing > 0.01f && down > 0.5f && after < 1e-4f && up < 0.5f,
                $"disarming with the sustain pedal down lets it go {where} (pedal {down:F0} → {up:F0}, peak {ringing:F3} → {after:G2})");
            yield return (again > 0.5f && Pedal() < 0.5f, $"…and the pedal works again once re-armed ({again:F0} → {Pedal():F0})");
        }
    }

    private static void Beats(Nota.Engine.Engine e, double beats, float[]? keep = null)
    {
        var b = keep ?? new float[Chunk * 2];
        int frames = (int)Math.Round(beats * Spb);
        for (int done = 0; done < frames; done += Chunk) e.RenderOffline(b, Chunk, Sr);
    }

    private static float Peak(Nota.Engine.Engine e, double beats)
    {
        var b = new float[Chunk * 2];
        float peak = 0;
        int frames = (int)Math.Round(beats * Spb);
        for (int done = 0; done < frames; done += Chunk)
        {
            e.RenderOffline(b, Chunk, Sr);
            foreach (var x in b) peak = Math.Max(peak, Math.Abs(x));
        }
        return peak;
    }

    // A rolling engine (1-bar launch quantum) with one instrument track holding a 4-beat clip.
    private static Nota.Engine.Engine Rolling(out int track)
    {
        var e = new Nota.Engine.Engine();
        e.Transport.SetBpm(120);
        e.Transport.SetMetronome(false);
        e.Transport.SetCountIn(0);
        e.Session.SetLaunchQuantization(4.0);
        track = e.Tracks.AddInstrument().Id;
        e.Session.AddMidiClip(e.Tracks.FindById(track)!, 0, 4.0);
        e.Session.SetNotes(e.Tracks.FindById(track)!, 0, new[] { new Nota.Engine.MidiNote(60, 0.0, 1.0, 0.9f) });
        e.Transport.Seek(0.0);
        e.Transport.Play();
        Beats(e, 1.0);   // past the start, so a launch waits for the next bar line
        return e;
    }

    // #343: the launch used to apply only on tracks that rendered this block, so a muted track
    // (or one gated by another track's solo) kept it queued forever.
    private static IEnumerable<(bool, string)> LaunchWhileSilent()
    {
        using (var e = Rolling(out int t))
        {
            e.Tracks.FindById(t)?.SetMute(true);
            e.Session.LaunchSlot(e.Tracks.FindById(t)!, 0);
            Beats(e, 3.5);   // over the bar line at beat 4
            yield return (e.Session.GetSlotState(e.Tracks.FindById(t)!, 0) == Nota.Engine.SlotState.Playing, $"a muted track's launch starts on the bar (state {(int)e.Session.GetSlotState(e.Tracks.FindById(t)!, 0)})");
            Beats(e, 2.0);
            double pos = e.Session.GetSlotPosition(e.Tracks.FindById(t)!);
            yield return (Math.Abs(pos - 2.5) < 0.1, $"…and its clip keeps time while muted (at {pos:F2} of 4 beats, want 2.5)");
        }
        using (var e = Rolling(out int t))
        {
            // The clip's note (beats 0–1) ends while the track is muted: it mustn't sound on
            // once the track is heard again.
            e.Session.LaunchSlot(e.Tracks.FindById(t)!, 0);
            Beats(e, 3.5);   // launched at beat 4, now half a beat into the note
            float sounding = Peak(e, 0.25);
            e.Tracks.FindById(t)?.SetMute(true);
            Beats(e, 1.5);   // past the note's end
            e.Tracks.FindById(t)?.SetMute(false);
            Beats(e, 0.5);   // the release tail
            float after = Peak(e, 0.5);
            yield return (sounding > 0.01f && after < sounding * 0.05f,
                $"a note that ends while muted doesn't sound on after unmute (peak {after:F4} vs {sounding:F4} playing)");
        }
        using (var e = Rolling(out int t))
        {
            int other = e.Tracks.AddInstrument().Id;
            e.Tracks.FindById(other)?.SetSolo(true);
            e.Session.LaunchSlot(e.Tracks.FindById(t)!, 0);
            Beats(e, 3.5);
            yield return (e.Session.GetSlotState(e.Tracks.FindById(t)!, 0) == Nota.Engine.SlotState.Playing, $"a launch starts while another track is soloed (state {(int)e.Session.GetSlotState(e.Tracks.FindById(t)!, 0)})");
            e.Session.StopSlot(e.Tracks.FindById(t)!);
            Beats(e, 4.0);
            yield return (e.Session.GetSlotState(e.Tracks.FindById(t)!, 0) == Nota.Engine.SlotState.Filled, $"…and so does its stop (state {(int)e.Session.GetSlotState(e.Tracks.FindById(t)!, 0)})");
        }
    }

    // #343: a transport loop holding no bar line (here beats 4.5–7.5 with a 1-bar quantum)
    // never reached a launch point; the loop's wrap now counts as one.
    private static IEnumerable<(bool, string)> LaunchInsideShortLoop()
    {
        using var e = Rolling(out int t);
        e.Transport.SetLoop(true, 4.5, 7.5);
        e.Transport.Seek(4.5);
        Beats(e, 0.5);
        e.Session.LaunchSlot(e.Tracks.FindById(t)!, 0);
        Beats(e, 3.0);   // one wrap
        yield return (e.Session.GetSlotState(e.Tracks.FindById(t)!, 0) == Nota.Engine.SlotState.Playing, $"a launch inside a loop without a bar line starts at the wrap (state {(int)e.Session.GetSlotState(e.Tracks.FindById(t)!, 0)})");
    }

    // #337: an audio take into an empty slot left the track's playing clip running until the
    // take stopped. A track plays one slot at a time.
    private static IEnumerable<(bool, string)> AudioTakeReplacesPlayingSlot()
    {
        string wav = Path.Combine(Path.GetTempPath(), "nota_smoke_session_take.wav");
        WavWriter.WriteSine(wav, 2.0, 220.0, 48000);
        using var e = new Nota.Engine.Engine();
        e.Transport.SetBpm(120);
        e.Transport.SetMetronome(false);
        e.Transport.SetCountIn(0);
        e.Session.SetLaunchQuantization(0.0);
        int src = e.Tracks.AddInstrument().Id;   // an internal source: no capture device needed
        int aud = e.Tracks.AddAudio().Id;
        e.Tracks.FindById(aud)?.RecordInputSource = src;
        e.Tracks.FindById(aud)?.SetArmed(true);
        yield return (e.Session.AddAudioFile(e.Tracks.FindById(aud)!, 0, wav) != 0, "audio slot filled");
        e.Session.LaunchSlot(e.Tracks.FindById(aud)!, 0);
        Beats(e, 1.0);
        yield return (e.Session.GetSlotState(e.Tracks.FindById(aud)!, 0) == Nota.Engine.SlotState.Playing, "the audio clip plays");
        e.Recorder.RecordSlot(e.Tracks.FindById(aud)!, 1);
        Beats(e, 0.25);
        yield return (e.Session.GetSlotState(e.Tracks.FindById(aud)!, 1) == Nota.Engine.SlotState.Recording, $"the next slot records (state {(int)e.Session.GetSlotState(e.Tracks.FindById(aud)!, 1)})");
        yield return (e.Session.GetSlotState(e.Tracks.FindById(aud)!, 0) == Nota.Engine.SlotState.Filled, $"…and the playing clip stopped when the take began (state {(int)e.Session.GetSlotState(e.Tracks.FindById(aud)!, 0)})");
        e.Recorder.StopSessionRecording();
        e.Transport.Stop();
        File.Delete(wav);
    }

    // #340: a mic on input 1 of a stereo device was recorded and heard on the left only.
    private static IEnumerable<(bool, string)> MonoInput()
    {
        using (var e = new Nota.Engine.Engine())
        {
            var monitor = e.Tracks.AddAudio();
            yield return ((InputChannels)monitor.InputChannels == InputChannels.Mono1, "a new audio track takes input 1 (mono)");
            var leftOnly = new float[8192 * 2];
            for (int i = 0; i < 8192; i++) leftOnly[i * 2] = 0.5f * MathF.Sin(2f * MathF.PI * 440f * i / 48000f);
            e.Diagnostics.PushTestMonitorFrames(leftOnly, 8192);   // test hook: no capture device is opened
            monitor.RecordInputSource = 0;
            monitor.Monitor = true;
            var buf = new float[2048 * 2];
            (double L, double R) Heard()
            {
                e.Diagnostics.PushTestMonitorFrames(leftOnly, 8192);
                e.RenderOffline(buf, 2048, Sr);   // the ring keeps only a short cushion: measure this block
                double l = 0, r = 0;
                for (int i = 0; i < 2048; i++) { l += buf[i * 2] * (double)buf[i * 2]; r += buf[i * 2 + 1] * (double)buf[i * 2 + 1]; }
                return (Math.Sqrt(l / 2048), Math.Sqrt(r / 2048));
            }
            var mono = Heard();
            yield return (mono.R > 0.1 && Math.Abs(mono.L - mono.R) < 0.02 * mono.L,
                $"input 1 is heard on both sides (L {mono.L:F3}, R {mono.R:F3})");
            monitor.InputChannels = (int)InputChannels.Stereo;
            var pair = Heard();
            yield return (pair.L > 0.1 && pair.R < 1e-4, $"the stereo pair keeps the sides apart (L {pair.L:F3}, R {pair.R:F5})");
            monitor.InputChannels = (int)InputChannels.Mono2;
            var two = Heard();
            yield return (two.L < 1e-4 && two.R < 1e-4, $"input 2 alone hears the silent right input (L {two.L:F5}, R {two.R:F5})");
        }

        // Saved with the project; a project from before the setting keeps the stereo pair.
        using var src = new Nota.Engine.Engine();
        src.Tracks.AddAudio().InputChannels = (int)InputChannels.Mono2;
        var doc = ProjectService.Capture(src.Project(), new TransportState(120.0, 1.0, false, false), new List<string>());
        string dir = Path.Combine(Path.GetTempPath(), "nota-smoke-input-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            using (var dst = new Nota.Engine.Engine())
            {
                ProjectService.Apply(doc, dst.Project(), dir);
                var restored = FirstAudio(dst.Tracks);
                yield return (restored?.InputChannels == (int)InputChannels.Mono2, $"input 2 survives save and load ({restored?.InputChannels})");
            }
            foreach (var t in doc.Tracks) { t.InputChannels = null; t.InputFirst = null; t.InputWidth = null; }   // as written before 0.58
            using (var old = new Nota.Engine.Engine())
            {
                ProjectService.Apply(doc, old.Project(), dir);
                var restored = FirstAudio(old.Tracks);
                yield return (restored?.InputChannels == (int)InputChannels.Stereo, $"an older project keeps the stereo pair ({restored?.InputChannels})");
            }
        }
        finally { Directory.Delete(dir, true); }
    }

    // #332: a plain arm click picks the one track the keyboard plays; ⌘-click adds tracks.
    private static IEnumerable<(bool, string)> ExclusiveArm()
    {
        using var e = new Nota.Engine.Engine();
        int keys = e.Tracks.AddInstrument().Id, drums = e.Tracks.AddInstrument().Id, aud = e.Tracks.AddAudio().Id;
        bool Armed(int id) => e.Tracks.FindById(id) is { } track && track.TryGetSnapshot(out var info) && info.IsArmed;
        TrackArm.Set(e.Tracks, e.Recorder, keys, true, additive: false);
        bool changed = TrackArm.Set(e.Tracks, e.Recorder, drums, true, additive: false);
        yield return (changed && Armed(drums) && !Armed(keys), "a plain arm click arms that track alone");
        TrackArm.Set(e.Tracks, e.Recorder, aud, true, additive: true);
        yield return (Armed(drums) && Armed(aud), "⌘-click arms another track and keeps the first");
        TrackArm.Set(e.Tracks, e.Recorder, aud, false, additive: false);
        yield return (Armed(drums) && !Armed(aud), "disarming leaves the other tracks armed");

        // Arm-on-select: the selection moves the one arm to the instrument track you're on…
        TrackArm.Set(e.Tracks, e.Recorder, drums, false, additive: false);
        yield return (TrackArm.FollowSelection(e.Tracks, e.Recorder, keys) && Armed(keys), "selecting an instrument track arms it");
        yield return (TrackArm.FollowSelection(e.Tracks, e.Recorder, drums) && Armed(drums) && !Armed(keys), "…and selecting another moves the arm to it");
        // …but leaves alone an audio track, and a set armed by hand.
        yield return (!TrackArm.FollowSelection(e.Tracks, e.Recorder, aud) && !Armed(aud) && Armed(drums), "selecting an audio track doesn't arm it");
        TrackArm.Set(e.Tracks, e.Recorder, keys, true, additive: true);
        yield return (!TrackArm.FollowSelection(e.Tracks, e.Recorder, drums) && Armed(keys) && Armed(drums), "two armed tracks stay armed when the selection moves");
        int synth = e.Tracks.AddInstrument().Id;
        yield return (!TrackArm.FollowSelection(e.Tracks, e.Recorder, synth) && !Armed(synth), "…and a new track doesn't take the arm from them");
        TrackArm.Set(e.Tracks, e.Recorder, keys, false, additive: false);
        TrackArm.Set(e.Tracks, e.Recorder, drums, false, additive: false);
        TrackArm.Set(e.Tracks, e.Recorder, aud, true, additive: false);
        yield return (!TrackArm.FollowSelection(e.Tracks, e.Recorder, synth) && Armed(aud), "an armed audio track keeps its arm");
    }

    // A key held on an armed track, then the track disarmed (by its button, or by the arm moving
    // to another selected track) before the key comes up: disarming releases the note (#366).
    private static IEnumerable<(bool, string)> DisarmReleasesHeldNotes()
    {
        foreach (bool bySelection in new[] { false, true })
        {
            using var e = new Nota.Engine.Engine();
            int keys = e.Tracks.AddInstrument().Id, other = e.Tracks.AddInstrument().Id;
            e.Tracks.FindById(keys)?.Devices.TrySetBuiltinInstrument(0);
            e.Tracks.FindById(other)?.Devices.TrySetBuiltinInstrument(0);
            TrackArm.Set(e.Tracks, e.Recorder, keys, true, additive: false);
            e.Midi.NoteOn(60, 0.9f);
            float held = Peak(e, 0.5);
            if (bySelection) TrackArm.FollowSelection(e.Tracks, e.Recorder, other);
            else TrackArm.Set(e.Tracks, e.Recorder, keys, false, additive: false);
            Beats(e, 2.0);                     // past the release, the key still down
            float after = Peak(e, 0.5);
            e.Midi.NoteOff(60);
            float released = Peak(e, 0.5);
            string how = bySelection ? "the arm moving to another track" : "its arm button";
            yield return (held > 0.01f && after < 1e-4f && released < 1e-4f,
                $"disarming by {how} while a key is held releases the note (peak {held:F3} → {after:G2})");
        }
    }

    // A track edited while a key is held (its object replaced), a Session overdub, a routed
    // track whose source's instrument was replaced, and many tracks disarmed at once still
    // release the held note (#366).
    private static IEnumerable<(bool, string)> DisarmAfterEditAndInSession()
    {
        using (var e = new Nota.Engine.Engine())
        {
            int keys = e.Tracks.AddInstrument().Id;
            e.Tracks.FindById(keys)?.Devices.TrySetBuiltinInstrument(0);
            int clip = e.Tracks.FindById(keys)!.Clips.AddMidi(16.0, 4.0);
            TrackArm.Set(e.Tracks, e.Recorder, keys, true, additive: false);
            e.Midi.NoteOn(60, 0.9f);
            float held = Peak(e, 0.5);
            e.Tracks.FindById(keys)!.Clips.SetNotes(clip, new[] { new Nota.Engine.MidiNote(67, 0.0, 1.0, 0.8f) });
            Beats(e, 0.5);
            TrackArm.Set(e.Tracks, e.Recorder, keys, false, additive: false);
            Beats(e, 2.0);
            float after = Peak(e, 0.5);
            e.Midi.NoteOff(60);
            yield return (held > 0.01f && after < 1e-4f,
                $"a track edited while a key is held still releases it on disarm (peak {held:F3} → {after:G2})");
        }
        using (var e = new Nota.Engine.Engine())
        {
            e.Transport.SetBpm(120);
            e.Transport.SetMetronome(false);
            e.Session.SetLaunchQuantization(0.0);
            int keys = e.Tracks.AddInstrument().Id;
            e.Tracks.FindById(keys)?.Devices.TrySetBuiltinInstrument(0);
            TrackArm.Set(e.Tracks, e.Recorder, keys, true, additive: false);
            e.Transport.Seek(0);
            Beats(e, 0.01);
            e.Recorder.RecordSlot(e.Tracks.FindById(keys)!, 0);
            Beats(e, 1.0);
            e.Midi.NoteOn(64, 0.9f);
            float held = Peak(e, 0.5);
            TrackArm.Set(e.Tracks, e.Recorder, keys, false, additive: false);
            Beats(e, 2.0);
            float after = Peak(e, 0.5);
            e.Midi.NoteOff(64);
            Beats(e, 0.2);
            e.Recorder.StopSessionRecording();
            e.Session.StopAll();
            e.Transport.Stop();
            yield return (held > 0.01f && after < 1e-4f,
                $"disarming during a Session overdub releases the held note (peak {held:F3} → {after:G2})");
        }
        using (var e = new Nota.Engine.Engine())
        {
            int src = e.Tracks.AddInstrument().Id, dst = e.Tracks.AddInstrument().Id;
            e.Tracks.FindById(src)?.Devices.TrySetBuiltinInstrument(0);
            e.Tracks.FindById(dst)?.Devices.TrySetBuiltinInstrument(0);
            e.Tracks.FindById(dst)?.SetMidiSource(src);
            TrackArm.Set(e.Tracks, e.Recorder, src, true, additive: false);
            e.Midi.NoteOn(60, 0.9f);
            float held = Peak(e, 0.5);
            e.Tracks.FindById(src)?.Devices.TrySetBuiltinInstrument(0);           // the source's instrument replaced
            Beats(e, 0.5);
            TrackArm.Set(e.Tracks, e.Recorder, src, false, additive: false);
            Beats(e, 2.0);
            float after = Peak(e, 0.5);
            e.Midi.NoteOff(60);
            yield return (held > 0.01f && after < 1e-4f,
                $"a routed track still releases after its source's instrument is replaced (peak {held:F3} → {after:G2})");
        }
        using (var e = new Nota.Engine.Engine())
        {
            var all = new List<int>();
            for (int k = 0; k < 70; k++)
            {
                int t = e.Tracks.AddInstrument().Id;
                e.Tracks.FindById(t)?.Devices.TrySetBuiltinInstrument(0);
                TrackArm.Set(e.Tracks, e.Recorder, t, true, additive: k > 0);
                all.Add(t);
            }
            int last = e.Tracks.AddInstrument().Id;
            e.Midi.NoteOn(60, 0.5f);
            float held = Peak(e, 0.5);
            TrackArm.Set(e.Tracks, e.Recorder, last, true, additive: false); // disarms all seventy at once (past one block's 64 releases)
            Beats(e, 1.0);
            float after = Peak(e, 0.5);
            e.Midi.NoteOff(60);
            yield return (held > 0.01f && after < 1e-4f,
                $"seventy tracks disarmed at once all release the held note (peak {held:F3} → {after:G2})");
        }
    }

    // The key stays down for the other armed track: a take started there while it's still held
    // records it (#366).
    private static IEnumerable<(bool, string)> DisarmKeepsKeyForOtherTrack()
    {
        using var e = new Nota.Engine.Engine();
        e.Transport.SetBpm(120);
        e.Transport.SetMetronome(false);
        e.Transport.SetCountIn(0);
        int a = e.Tracks.AddInstrument().Id, b = e.Tracks.AddInstrument().Id;
        e.Tracks.FindById(a)?.Devices.TrySetBuiltinInstrument(0);
        e.Tracks.FindById(b)?.Devices.TrySetBuiltinInstrument(0);
        TrackArm.Set(e.Tracks, e.Recorder, a, true, additive: false);
        TrackArm.Set(e.Tracks, e.Recorder, b, true, additive: true);
        e.Transport.Play();
        Beats(e, 1.0);
        e.Midi.NoteOn(62, 0.8f);
        Beats(e, 0.5);
        TrackArm.Set(e.Tracks, e.Recorder, a, false, additive: true);
        Beats(e, 0.5);
        e.Recorder.Start();              // the take goes to b, the key still down
        Beats(e, 1.0);
        e.Midi.NoteOff(62);
        Beats(e, 0.2);
        e.Poll();
        e.Recorder.Stop();
        e.Poll();
        bool got = false;
        for (int c = 0; c < 8 && e.Tracks.TryGetClipSnapshot(b, c, out _); c++)
            got |= (e.Tracks.FindById(b)?.Clips.GetNotes(c) ?? []).Any(n => n.Pitch == 62);
        yield return (got, "disarming one track leaves the key held for a take started on another armed track");
        e.Transport.Stop();
    }

    // Disarming releases only the live notes that track was sounding: its clip's note on a
    // pitch another track holds from Nota Remote keeps playing (#366).
    private static IEnumerable<(bool, string)> DisarmSparesClipNotes()
    {
        using var e = new Nota.Engine.Engine();
        e.Transport.SetBpm(120);
        e.Transport.SetMetronome(false);
        int a = e.Tracks.AddInstrument().Id, b = e.Tracks.AddInstrument().Id;
        e.Tracks.FindById(a)?.Devices.TrySetBuiltinInstrument(0);
        e.Tracks.FindById(b)?.Devices.TrySetBuiltinInstrument(0);
        int clip = e.Tracks.FindById(a)!.Clips.AddMidi(0.0, 8.0);
        e.Tracks.FindById(a)!.Clips.SetNotes(clip, new[] { new Nota.Engine.MidiNote(64, 0.0, 8.0, 0.8f) });
        TrackArm.Set(e.Tracks, e.Recorder, a, true, additive: false);
        e.Transport.Seek(0.0);
        e.Transport.Play();
        Beats(e, 0.5);
        e.Midi.SendTrackNoteOn(b, 64, 0.8f);
        Beats(e, 0.5);
        TrackArm.Set(e.Tracks, e.Recorder, a, false, additive: false);
        float peak = 0;
        var buf = new float[Chunk * 2];
        for (int k = 0; k < 64; k++)
        {
            e.RenderOffline(buf, Chunk, Sr);
            if (k >= 8 && e.Mixer.TryReadTrackMeter(a, out var m)) peak = Math.Max(peak, Math.Max(m.PeakLeft, m.PeakRight));
        }
        e.Midi.SendTrackNoteOff(b, 64);
        yield return (peak > 0.01f, $"disarming leaves the track's clip note sounding (peak {peak:F3})");
        e.Transport.Stop();
    }

    private static Nota.Engine.Track? FirstAudio(Nota.Engine.TrackCollection tracks)
    {
        for (int i = 0; i < tracks.Count; i++)
            if (tracks.TryGetSnapshot(i, out var track) && track.Kind == Nota.Engine.TrackKind.Audio)
                return tracks.At(i);
        return null;
    }
}
