// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// MPE: the MIDI decoder (zones, member/master channels, RPN bend range, MCM — the native
// self-test), and per-note expression reaching the built-in synths that take it: a note bent
// an octave sounds an octave up, only that note bends, pressure is louder, a fresh note-on
// starts unbent, and the whole-instrument wheel bends by the synth's range.

using Nota.Application;
using Nota.Application.Samples;
using Nota.Engine;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class MpeTests
{
    // Built-in kinds that take per-note expression, and one that doesn't.
    private static readonly (int Kind, string Name)[] Synths =
    {
        (0, "Nota Synth"), (6, "Nota Volt"), (5, "Nota Aurora"), (9, "Nota Operator"), (14, "Nota Pentad"), (2, "Nota Physical"),
        (16, "Nota Keys"),
    };
    private const int NotMpeKind = 13;   // Nota Monolith (mono)

    private const int Block = 512;

    private static float[] Render(Nota.Engine.Engine e, int blocks)
    {
        var all = new float[blocks * Block];
        var b = new float[Block * 2];
        for (int k = 0; k < blocks; k++)
        {
            e.RenderOffline(b, Block, 48000);
            for (int i = 0; i < Block; i++) all[k * Block + i] = (b[i * 2] + b[i * 2 + 1]) * 0.5f;
        }
        return all;
    }

    private static double Rms(float[] x) { double s = 0; foreach (var v in x) s += v * (double)v; return Math.Sqrt(s / x.Length); }

    // Energy at one frequency (Goertzel), 48 kHz.
    private static double At(float[] x, double hz)
    {
        double w = 2 * Math.PI * hz / 48000.0, c = 2 * Math.Cos(w), s1 = 0, s2 = 0;
        foreach (var v in x) { double s0 = v + c * s1 - s2; s2 = s1; s1 = s0; }
        return s1 * s1 + s2 * s2 - c * s1 * s2;
    }

    // One note on a fresh track of `kind`: optionally bent / pressed right after its note-on.
    private static float[] Note(int kind, int pitch, float bend = 0, float pressure = 0, int blocks = 12)
    {
        using var e = new Nota.Engine.Engine();
        var t = e.Tracks.AddInstrument();
        t.Devices.SetInstrument(kind);
        Render(e, 2);
        e.Midi.NoteOn(t, pitch, 0.8f);
        if (bend != 0) e.Midi.SendExpression(t, pitch, ExpressionDimension.Bend, bend);
        if (pressure != 0) e.Midi.SendExpression(t, pitch, ExpressionDimension.Pressure, pressure);
        Render(e, 2);   // skip the attack
        return Render(e, blocks);
    }

    public static IEnumerable<(bool, string)> Run()
    {
        int st = MidiIo.RunMpeSelfTest();
        yield return (st == 0, $"MPE decoder: zones, member/master channels, RPN 0, MCM, initial state (self-test {st})");

        foreach (var (kind, name) in Synths)
        {
            // An octave of bend moves the energy from A3 to A4.
            var plain = Note(kind, 57);
            var bent = Note(kind, 57, bend: 12f);
            double p220 = At(plain, 220), p440 = At(plain, 440), b220 = At(bent, 220), b440 = At(bent, 440);
            yield return (b440 > 4 * b220 && b440 > p440 && p220 > b220 * 4,
                $"{name}: a note bent +12 st sounds an octave up (220/440 Hz energy {p220:E1}/{p440:E1} → {b220:E1}/{b440:E1})");

            var loud = Note(kind, 57, pressure: 1f);
            double r0 = Rms(plain), r1 = Rms(loud);
            yield return (r1 > r0 * 1.15, $"{name}: pressure makes the note louder (rms {r0:F4} → {r1:F4})");
        }

        // Pressure bows Nota Physical: a held, pressed note sustains — and stays bounded.
        {
            var bowed = Note(2, 57, pressure: 1f, blocks: 400);   // ~4 s
            var tail = bowed[^(Block * 20)..];
            double rTail = Rms(tail);
            var struck = Note(2, 57, blocks: 400)[^(Block * 20)..];
            yield return (bowed.All(float.IsFinite) && rTail < 0.5 && rTail > Rms(struck) * 2,
                $"Nota Physical: pressure bows a held note — it sustains and stays bounded (tail rms {Rms(struck):F4} struck → {rTail:F4} bowed)");
        }

        // Only the addressed note bends: two notes, bend one, its partner stays put.
        {
            using var e = new Nota.Engine.Engine();
            var t = e.Tracks.AddInstrument();
            t.Devices.SetInstrument(0);
            Render(e, 2);
            e.Midi.NoteOn(t, 57, 0.8f);
            e.Midi.NoteOn(t, 64, 0.8f);
            Render(e, 1);   // separate blocks: a note-on and its expression share one in practice, not two notes
            e.Midi.SendExpression(t, 57, ExpressionDimension.Bend, -12f);
            Render(e, 2);
            var x = Render(e, 12);
            double a110 = At(x, 110), a220 = At(x, 220), e330 = At(x, 329.63);
            yield return (a110 > a220 * 2 && e330 > a220, $"per-note bend moves only its note (110/220/330 Hz {a110:E1}/{a220:E1}/{e330:E1})");
        }

        // A note-on starts unbent even though the previous note on that pitch was bent.
        {
            using var e = new Nota.Engine.Engine();
            var t = e.Tracks.AddInstrument();
            t.Devices.SetInstrument(0);
            Render(e, 2);
            e.Midi.NoteOn(t, 57, 0.8f);
            e.Midi.SendExpression(t, 57, ExpressionDimension.Bend, 12f);
            Render(e, 4);
            e.Midi.NoteOff(t, 57);
            Render(e, 60);
            e.Midi.NoteOn(t, 57, 0.8f);
            Render(e, 2);
            var x = Render(e, 12);
            yield return (At(x, 220) > At(x, 440), "a fresh note-on resets the note's expression");
        }

        // The whole-instrument wheel (a keyboard's pitch bend): +1 = +2 st on Nota Synth.
        {
            using var e = new Nota.Engine.Engine();
            var t = e.Tracks.AddInstrument();
            t.Devices.SetInstrument(0);
            Render(e, 2);
            e.Midi.NoteOn(t, 57, 0.8f);
            e.Midi.SendExpression(t, -1, ExpressionDimension.Bend, 1f);
            Render(e, 2);
            var x = Render(e, 12);
            double b247 = At(x, 246.94), b220 = At(x, 220);
            yield return (b247 > b220 * 4, $"the instrument-wide wheel bends by its range (247/220 Hz {b247:E1}/{b220:E1})");
        }

        // Supports-MPE is reported per instrument; a rack of MPE synths takes it too.
        {
            using var e = new Nota.Engine.Engine();
            var a = e.Tracks.AddInstrument();
            var b = e.Tracks.AddInstrument();
            a.Devices.SetInstrument(0);
            b.Devices.SetInstrument(NotMpeKind);
            yield return (a.Devices.InstrumentSupportsMpe && !b.Devices.InstrumentSupportsMpe,
                "MPE support is reported per instrument (Synth yes, Monolith no)");
        }

        // Expression addressed to one track never reaches another.
        {
            using var e = new Nota.Engine.Engine();
            var a = e.Tracks.AddInstrument();
            var b = e.Tracks.AddInstrument();
            a.Devices.SetInstrument(0); b.Devices.SetInstrument(0);
            Render(e, 2);
            e.Midi.NoteOn(a, 57, 0.8f); e.Midi.NoteOn(b, 57, 0.8f);
            e.Midi.SendExpression(a, 57, ExpressionDimension.Bend, 12f);
            a.SetMute(true);
            Render(e, 2);
            var x = Render(e, 12);
            yield return (At(x, 220) > At(x, 440), "track-addressed expression stays on its track");
        }

        foreach (var r in Recording()) yield return r;

        // The MPE preference round-trips through the staged MIDI config.
        {
            using var e = new Nota.Engine.Engine();
            var (on0, r0) = e.Midi.GetMpe();
            e.Midi.SetMpe(false, 24);
            var (on1, r1) = e.Midi.GetMpe();
            e.Midi.SetMpe(on0, r0);
            yield return (!on1 && r1 == 24, $"the MPE setting stages (default {(on0 ? "on" : "off")} ±{r0})");
        }
    }

    // ---- recorded MPE: into the take, back out of the clip, through edits and save/load ----

    private static float[] PlayFrom(Nota.Engine.Engine e, int skipBlocks = 2, int blocks = 12)
    {
        e.Transport.Stop(); e.Transport.Seek(0); e.Transport.Play();
        Render(e, skipBlocks);
        return Render(e, blocks);
    }

    private static IEnumerable<(bool, string)> Recording()
    {
        // The store: a curve goes in, the same curve comes out, sorted per dimension.
        using (var e = new Nota.Engine.Engine())
        {
            int id = e.Midi.CreateNoteExpression(new[]
            {
                new ExpressionPoint((int)ExpressionDimension.Bend, 0.5f, 2f), new ExpressionPoint((int)ExpressionDimension.Bend, 0f, 0f),
                new ExpressionPoint((int)ExpressionDimension.Pressure, 0f, 0.7f),
            });
            var back = e.Midi.GetNoteExpression(id);
            yield return (id > 0 && back.Length == 3 && back[0].Dimension == (int)ExpressionDimension.Bend && back[0].Beat == 0f && back[1].Value == 2f
                          && back[2].Dimension == (int)ExpressionDimension.Pressure && e.Midi.GetNoteExpression(0).Length == 0,
                "the expression store returns a curve as given, sorted per dimension");
        }

        // The block-local segment cursor must skip dense breakpoints and restart after a seek.
        static float[] RenderRamp(int segments)
        {
            using var engine = new Nota.Engine.Engine();
            engine.Transport.SetBpm(120);
            var track = engine.Tracks.AddInstrument();
            track.Devices.SetInstrument(0);
            int clip = track.Clips.AddMidi(0, 4);
            var ramp = Enumerable.Range(0, segments + 1).Select(i =>
                new ExpressionPoint((int)ExpressionDimension.Bend, (float)i / segments, 12f * i / segments)).ToArray();
            // Five simultaneous bends give five interleaved runs of eight events per block.
            int expression = engine.Midi.CreateNoteExpression(ramp);
            var chord = new[] { 45, 52, 57, 60, 64 }.Select(p =>
                new MidiNote(p, 0, 2, 0.15f) { ExpressionId = expression }).ToArray();
            track.Clips.SetNotes(clip, chord);
            _ = PlayFrom(engine, 0, 18);
            return PlayFrom(engine, 0, 55);
        }
        var sparse = RenderRamp(1);
        yield return (sparse.Any(v => v != 0) && sparse.SequenceEqual(RenderRamp(1024)),
            "dense and sparse pitch ramps render identically across blocks and a transport restart");

        // Record: a note bent smoothly up an octave and pressed, on the armed track.
        using var r = new Nota.Engine.Engine();
        r.Transport.SetBpm(120);
        var t = r.Tracks.AddInstrument();
        t.Devices.SetInstrument(0);
        t.SetArmed(true);
        r.Recorder.Start();
        Render(r, 4);
        eNoteOn(r, t, 57, 0.8f);
        r.Midi.SendExpression(t, 57, ExpressionDimension.Bend, 0f);
        r.Midi.SendExpression(t, 57, ExpressionDimension.Slide, 0.5f);   // resting: not kept
        for (int k = 1; k <= 40; k++)
        {
            r.Midi.SendExpression(t, 57, ExpressionDimension.Bend, Math.Min(12f, k * 0.6f));
            r.Midi.SendExpression(t, 57, ExpressionDimension.Pressure, 0.8f);
            Render(r, 1);
        }
        Render(r, 20);   // hold the octave
        r.Midi.NoteOff(t, 57);
        Render(r, 4);
        r.Recorder.Stop();
        r.Poll();
        MidiNote? rec = null; int recClip = -1;
        if (r.Tracks.TryGetSnapshot(0, out var ti))
            for (int c = 0; c < ti.ClipCount && rec is null; c++)
                foreach (var n in t.Clips.GetNotes(c)) if (n.Pitch == 57) { rec = n; recClip = c; }
        var curve = rec is { } rn ? r.Midi.GetNoteExpression(rn.ExpressionId) : Array.Empty<ExpressionPoint>();
        var bend = curve.Where(p => p.Dimension == (int)ExpressionDimension.Bend).ToArray();
        yield return (rec is { ExpressionId: > 0 } && bend.Length >= 2 && Math.Abs(bend[^1].Value - 12f) < 0.1f && bend[0].Value < 1f,
            $"a recorded note keeps its bend (points {bend.Length}, {(bend.Length > 0 ? bend[0].Value : -1):F1} → {(bend.Length > 0 ? bend[^1].Value : -1):F1} st)");
        yield return (bend.Length < 12, $"the recorded curve is thinned to its shape (a 40-step ramp → {bend.Length} points)");
        yield return (curve.Any(p => p.Dimension == (int)ExpressionDimension.Pressure && Math.Abs(p.Value - 0.8f) < 0.01f) && !curve.Any(p => p.Dimension == (int)ExpressionDimension.Slide),
            "pressure is kept; a dimension that stayed at rest is not");
        if (rec is null) yield break;

        // Play the take back: the note ends an octave up (its last stretch is held at +12).
        var outp = PlayFrom(r, skipBlocks: 2 + 4 + 40, blocks: 12);
        double a220 = At(outp, 220), a440 = At(outp, 440);
        yield return (a440 > a220 * 4, $"playback replays the recorded bend (220/440 Hz {a220:E1}/{a440:E1})");

        // A piano-roll edit (move the note, push the whole set back) keeps the curve.
        var notes = t.Clips.GetNotes(recClip);
        for (int i = 0; i < notes.Length; i++) notes[i] = notes[i] with { StartBeat = notes[i].StartBeat + 0.0 };   // same position, round-tripped
        t.Clips.SetNotes(recClip, notes);
        var again = t.Clips.GetNotes(recClip).First(n => n.Pitch == 57);
        yield return (again.ExpressionId == rec.Value.ExpressionId, "pushing the notes back from the editor keeps their expression");

        // A note given an expression plays it from the clip: +12 st from its start.
        using (var e = new Nota.Engine.Engine())
        {
            e.Transport.SetBpm(120);
            var u = e.Tracks.AddInstrument();
            u.Devices.SetInstrument(0);
            int c = u.Clips.AddMidi(0, 4);
            ExpressionPoint[] take =
            [
                new((int)ExpressionDimension.Bend, 0f, 12f),
                new((int)ExpressionDimension.BendRoute, 0f, NoteBendRoute.Encode(16, 2, 21)),
                new((int)ExpressionDimension.LiltVibrato, 1f, -0.42f),
                new((int)ExpressionDimension.LiltExpression, 0.25f, 1.2f),
                new((int)ExpressionDimension.LiltRelease, 3.75f, -1.2f),
                new((int)ExpressionDimension.LiltDrift, 2f, -0.1f),
                new((int)ExpressionDimension.LiltSettings, 12f, 16777215f),
            ];
            var n = new MidiNote(57, 0, 4, 0.8f) { ExpressionId = e.Midi.CreateNoteExpression(take) };
            var m = new MidiNote(64, 0, 4, 0.8f);
            u.Clips.SetNotes(c, new[] { n, m });
            var x = PlayFrom(e);
            double b220 = At(x, 220), b440 = At(x, 440), e330 = At(x, 329.63);
            yield return (b440 > b220 * 4 && e330 > b220 * 4, $"a clip note plays its curve; its neighbour stays put (220/440/330 Hz {b220:E1}/{b440:E1}/{e330:E1})");

            // Save and load: the curve is in the project file and comes back on the note.
            e.Transport.Stop();
            var doc = ProjectService.Capture(e.Project(), new TransportState(120.0, 1.0, false, false), new List<string>());
            string bundle = Path.Combine(Path.GetTempPath(), "nota-mpe-" + Guid.NewGuid().ToString("N") + ".nota");
            ProjectService.Save(doc, bundle, e.Audio);
            using var e2 = new Nota.Engine.Engine();
            ProjectService.Apply(ProjectService.Load(bundle), e2.Project(), bundle);
            MidiNote? loaded = null;
            for (int i = 0; i < e2.Tracks.Count; i++)
                if (e2.Tracks.TryGetSnapshot(i, out var lti) && lti.Kind == TrackKind.Instrument && lti.ClipCount > 0 && e2.Tracks.FindById(lti.Id) is { } lt)
                    foreach (var ln in lt.Clips.GetNotes(0)) if (ln.Pitch == 57) loaded = ln;
            var lc = loaded is { } l ? e2.Midi.GetNoteExpression(l.ExpressionId) : Array.Empty<ExpressionPoint>();
            yield return (lc.SequenceEqual(take) && NoteBendRoute.Decode(lc[1].Value) == (16, 2, 21),
                "recorded MPE, note routing, signed LILT components and retake settings survive save and load");
            try { Directory.Delete(bundle, true); } catch { /* temp */ }
        }

        static void eNoteOn(Nota.Engine.Engine eng, Track tr, int pitch, float vel) => eng.Midi.NoteOn(tr, pitch, vel);
    }
}
