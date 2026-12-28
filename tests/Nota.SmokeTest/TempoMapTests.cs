// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Engine;
using Nota.Application.Editing;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class TempoMapTests
{
    private const int Sr = 48000;
    private static float[] Render(Nota.Engine.Engine e, int frames)
    {
        var output = new float[frames * 2]; e.RenderOffline(output, frames, Sr); return output;
    }
    private static double Energy(float[] x, double from, double to)
    {
        int a = Math.Max(0, (int)(from * Sr) * 2), b = Math.Min(x.Length, (int)(to * Sr) * 2);
        double sum = 0; for (int i = a; i < b; ++i) sum += x[i] * x[i];
        return sum;
    }
    public static IEnumerable<(bool, string)> Run()
    {
        using var e = new Nota.Engine.Engine();
        // Tempo is the master Tempo lane (specs/099); TempoLane writes these maps into it.
        var steps = new[] { new TempoPoint(0, 120), new TempoPoint(4, 60), new TempoPoint(8, 180) };
        e.SetTempoPoints(steps); Render(e, 1);
        yield return (Math.Abs(e.Transport.BeatToSeconds(8) - 6) < 1e-10 && Math.Abs(e.Transport.SecondsToBeat(3) - 5) < 1e-10,
            "tempo: stepped beat/seconds conversion includes all earlier sections");
        e.SetTempoPoints(new[] { new TempoPoint(0, 120, TempoShape.Linear), new TempoPoint(8, 240) });
        yield return (Math.Abs(e.Transport.BeatToSeconds(8) - 4 * Math.Log(2)) < 1e-7,
            "tempo: linear BPM integrates reciprocal tempo accurately");
        var curved = new[] { new TempoPoint(0, 70, TempoShape.Curve, .6f), new TempoPoint(12, 210, TempoShape.Curve, -.5f), new TempoPoint(24, 95) };
        e.SetTempoPoints(curved);
        bool roundTrip = true, monotonic = true; double previous = -1;
        for (int i = 0; i < 2400; ++i)
        {
            double beat = i / 80.0, seconds = e.Transport.BeatToSeconds(beat);
            roundTrip &= Math.Abs(e.Transport.SecondsToBeat(seconds) - beat) < 1e-9;
            monotonic &= seconds > previous; previous = seconds;
        }
        yield return (roundTrip && monotonic, "tempo: curved and trailing conversions are monotonic and invertible");
        // specs/099: the tempo follows the lane's own curve — what is drawn is what plays.
        yield return (Enumerable.Range(0, 96).All(i =>
            {
                double b = i / 4.0;
                var (a, z) = b < 12 ? (curved[0], curved[1]) : (curved[1], curved[2]);
                double want = AutomationCurve.Lerp(a.Bpm, z.Bpm, (b - a.Beat) / (z.Beat - a.Beat), a.Curve);
                return Math.Abs(e.Transport.TempoAt(b) - want) < 1e-3;
            }), "tempo: the map follows the Tempo lane's automation curve");

        // Tempo lives on the master only, and a lane value never leaves 20–300 BPM.
        int track0 = e.Tracks.AddAudio().Id;
        yield return ((e.Tracks.FindById(track0)?.Automation.Add(Nota.Engine.AutomationTarget.Tempo, -1, -1) ?? -1) < 0,
            "tempo: a Tempo lane is refused on any track but the master");
        e.Tracks.Remove(e.Tracks.FindById(track0)!);
        bool nanRejected = false;
        try { e.SetTempoPoints(new[] { new TempoPoint(0, double.NaN) }); } catch (Nota.Engine.EngineException) { nanRejected = true; }
        yield return (nanRejected && TempoLane.Holds(e, curved), "tempo: a non-finite tempo is rejected without changing the project");
        e.SetTempoPoints(new[] { new TempoPoint(0, 999), new TempoPoint(4, 5) });
        var limited = TempoLane.Points(e);
        yield return (limited[0].Value == 300 && limited[^1].Value == 20 && Math.Abs(e.Transport.TempoAt(0) - 300) < 1e-9,
            "tempo: lane values are limited to 20–300 BPM");

        // A multi-point edit of the lane is one undo step.
        e.SetTempoPoints(steps); e.History.Clear();
        var remaining = new[] { steps[0] };
        e.SetTempoPoints(remaining);
        yield return (e.History.Undo() && TempoLane.Holds(e, steps) && !e.History.CanUndo,
            "tempo: a multi-point delete undoes in one step");
        yield return (e.History.Redo() && TempoLane.Holds(e, remaining), "tempo: …and redoes as one operation");
        yield return (e.Transport.IsTempoAutomated && e.History.Undo() && Math.Abs(e.Transport.BeatToSeconds(8) - 6) < 1e-10,
            "tempo: undo restores the map with the lane");

        e.SetTempoPoints(steps); e.Transport.Seek(0); e.Transport.Play(); Render(e, Sr * 3);
        yield return (Math.Abs(e.Transport.PositionBeats - 5) < 1e-8, "tempo: playback advances through step changes using integrated time");
        e.Transport.SetLoop(true, 3, 5); e.Transport.Seek(3); Render(e, Sr * 3);
        Render(e, 1); // the seam is consumed when the next sample is requested
        yield return (Math.Abs(e.Transport.PositionBeats - 3 - 1.0 / 24000) < 1e-6, "tempo: loop crossing a tempo change wraps at the correct physical sample");
        e.Transport.SetLoop(false, 0, 0); e.Transport.Stop(); Render(e, 1);
        e.SetTempoPoints(Array.Empty<TempoPoint>()); e.Transport.SetBpm(120); e.Transport.SetMetronome(true); e.Transport.Seek(.5); e.Transport.Play();
        var silent = Render(e, 512);
        yield return (silent.All(v => v == 0), "tempo: starting between beats does not emit an extra metronome click");
        e.Transport.Seek(1); var clicked = Render(e, 512);
        yield return (clicked.Any(v => Math.Abs(v) > .001), "tempo: seeking exactly onto a beat still emits its click");

        using (var countIn = new Nota.Engine.Engine())
        {
            countIn.Transport.SetBpm(120); countIn.Transport.SetTimeSignature(6, 8); countIn.Transport.SetCountIn(1); countIn.Transport.PlayWithCountIn();
            Render(countIn, Sr * 5 / 4);
            bool heldForFiveEighths = Math.Abs(countIn.Transport.PositionBeats) < 1e-9 && Math.Abs(countIn.Transport.CountInBeats - 1) < .02;
            Render(countIn, Sr / 3);
            yield return (heldForFiveEighths && countIn.Transport.PositionBeats > 0 && countIn.Transport.CountInBeats == 0,
                "tempo: a 6/8 count-in lasts six eighth notes before playback starts");
        }

        using (var clock = new Nota.Engine.Engine())
        {
            foreach (var (rate, bpm) in new[] { (44100, 90.0), (96000, 137.5), (48000, 120.0) })
            {
                clock.Transport.SetBpm(bpm); clock.Transport.Seek(2); clock.Transport.Play();
                clock.RenderOffline(new float[rate * 2], rate, rate);
                yield return (Math.Abs(clock.Transport.PositionBeats - 2 - bpm / 60) < 1e-9,
                    $"tempo: fixed clock follows BPM and sample-rate changes at {rate} Hz / {bpm} BPM");
                clock.Transport.Stop(); clock.RenderOffline(new float[2], 1, rate);
                yield return (Math.Abs(clock.Transport.PositionBeats - 2) < 1e-9,
                    "tempo: fixed clock retains its stop anchor after conversion-factor changes");
            }
            clock.SetTempoPoints(steps); clock.Transport.Seek(4); clock.Transport.Play(); Render(clock, Sr);
            yield return (Math.Abs(clock.Transport.PositionBeats - 5) < 1e-9,
                "tempo: fixed clock switches to mapped timing after sample-rate changes");
            clock.SetTempoPoints(Array.Empty<TempoPoint>());
            clock.Transport.SetBpm(150); clock.Transport.Seek(2); Render(clock, Sr);
            yield return (Math.Abs(clock.Transport.PositionBeats - 4.5) < 1e-9 && Math.Abs(clock.Transport.Bpm - 150) < 1e-9,
                "tempo: removing the map restores the updated fixed conversion factor and BPM");
            clock.Transport.SetLoop(true, 2, 4); clock.Transport.Seek(3); Render(clock, Sr * 3 / 5);
            yield return (Math.Abs(clock.Transport.PositionBeats - 2.5) < 1e-9,
                "tempo: fixed loop endpoints use the updated conversion factor");
        }

        using (var midi = new Nota.Engine.Engine())
        {
            midi.SetTempoPoints(steps);
            int track = midi.Tracks.AddInstrument().Id, clip = midi.Tracks.FindById(track)!.Clips.AddMidi(0, 12);
            midi.Tracks.FindById(track)!.Clips.SetNotes(clip, new[] { new Nota.Engine.MidiNote(60, 5, .25, 1) });
            midi.Transport.Seek(0); midi.Transport.Play(); var sound = Render(midi, Sr * 4);
            yield return (Energy(sound, 0, 2.99) == 0 && Energy(sound, 3, 3.2) > .001,
                "tempo: MIDI note at beat 5 sounds at integrated time 3 seconds");
        }

        string temp = Path.Combine(Path.GetTempPath(), "nota-tempo-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        try
        {
            string wav = Path.Combine(temp, "reference.wav"), bundle = Path.Combine(temp, "roundtrip.nota");
            WavWriter.WriteSine(wav, .15, 330, Sr);
            using var audio = new Nota.Engine.Engine();
            audio.Transport.SetBpm(120); Render(audio, 1);
            var track = audio.Tracks.AddAudio();
            int clip = track.Clips.AddAudio(wav, 2);
            audio.SetTempoPoints(new[] { new TempoPoint(0, 60), new TempoPoint(4, 90) });
            audio.Tracks.TryGetClipSnapshot(track.Id, clip, out var info);
            yield return (Math.Abs(audio.Transport.BeatToSeconds(info.StartBeat) - 1) < 1e-9,
                "tempo: mapping leaves reference audio at its original physical time");
            audio.Transport.Seek(0); audio.Transport.Play(); var sound = Render(audio, Sr * 2);
            yield return (Energy(sound, 0, .99) == 0 && Energy(sound, 1, 1.14) > .001 && Energy(sound, 1.3, 2) == 0,
                "tempo: reference audio plays at natural rate without moving or stretching");
            audio.SetTempoPoints(curved);
            var doc = ProjectService.Capture(audio.Project(), new TransportState(120, 1, false, false), new List<string>());
            ProjectService.Save(doc, bundle, audio.Audio);
            using var restored = new Nota.Engine.Engine();
            ProjectService.Apply(ProjectService.Load(bundle), restored.Project(), bundle);
            yield return (TempoLane.Holds(restored, curved) && Math.Abs(restored.Transport.BeatToSeconds(9) - audio.Transport.BeatToSeconds(9)) < 1e-12,
                "tempo: save/reload preserves the Tempo lane and its timing");
        }
        finally { Directory.Delete(temp, recursive: true); }
    }
}
