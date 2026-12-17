// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// A tempo-synced LFO in Nota Aurora and Nota Volt follows the song position while the
// transport plays (#676), as the effects' LFOs do. Its phase used to free-run from whatever
// played before, so a pulse on the beat while working landed somewhere else in the export.
// Each check routes a synced LFO to Level on a held note and finds where in the beat the dip
// lands: on the expected place after any history, from any start point, at any block size and
// sample rate, also when events split the blocks. With the transport stopped a synced LFO
// still moves.

using Nota.Engine;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class SynthLfoSyncTests
{
    private const int Sr = 48000;
    private const double Bpm = 120;
    private const int Bins = 64; // dip position resolution: 1/64 beat

    private static int Pi(Track t, string id)
    {
        int n = t.Devices.GetPluginParameterCount(-1);
        for (int i = 0; i < n; i++) if (t.Devices.GetPluginParameterId(-1, i) == id) return i;
        throw new InvalidOperationException($"no param {id}");
    }

    // A held C3 for 64 beats with LFO `lfo` (1 or 2) synced to one beat, sine, full depth, on Level.
    // With `events` the note carries pitch-bend expression points every 0.37 beat (a hundredth of
    // a semitone, inaudible): the engine renders a block in slices up to each event, so the LFO
    // must carry on from where the block's earlier slices ended.
    private static Nota.Engine.Engine Make(bool aurora, int lfo, out Track t, bool events = false)
    {
        var e = new Nota.Engine.Engine();
        e.Transport.SetBpm(Bpm);
        var track = e.Tracks.AddInstrument(aurora ? InstrumentKind.WavetableSynth : InstrumentKind.VoltSynth);
        t = track;
        void P(string id, float v) => track.Devices.SetPluginParameter(-1, Pi(track, id), v);
        P($"lfo{lfo}depth", 1f);
        P($"lfo{lfo}shape", 0f);
        P($"lfo{lfo}sync", 3f / 7f);                // 1 beat
        P($"mtx{lfo + 1}_5", 0f);                  // LFO → Level, full
        int c = t.Clips.AddMidi(0, 64);
        int expr = events
            ? e.Midi.CreateNoteExpression(Enumerable.Range(0, 170)
                .Select(i => new ExpressionPoint((int)ExpressionDimension.Bend, i * 0.37f, i % 2 == 0 ? 0f : 0.01f)).ToArray())
            : 0;
        var note = new MidiNote(48, 0, 64, 1f, ExpressionId: expr);
        t.Clips.SetNotes(c, new[] { note });
        return e;
    }

    private static float[] Render(Nota.Engine.Engine e, bool offline, int block, int frames, int sr = 0)
    {
        var all = new float[frames * 2];
        var buf = new float[block * 2];
        for (int done = 0; done < frames;)
        {
            int m = Math.Min(block, frames - done);
            if (!offline) e.Diagnostics.RenderDeviceBlock(buf, m);
            else if (sr > 0) { e.RenderOffline(buf, m, sr); sr = 0; }
            else e.RenderOffline(buf, m, null);
            Array.Copy(buf, 0, all, done * 2, m * 2);
            done += m;
        }
        return all;
    }

    // Where in the beat (0..1) the dip lands, over beats [from, from + 12) of a render that
    // started at beat `startBeat`; with the quietest / loudest 1/64-beat energy ratio and the
    // loudest bin's mean square, so silence or a missing dip can't pass as "in sync".
    private static (double Phase, double Depth, double Level) DipPhase(float[] st, int sr, double startBeat, int from)
    {
        double spb = sr * 60.0 / Bpm;
        var acc = new double[Bins];
        int win = (int)(spb / Bins);
        for (int b = from; b < from + 12; b++)
            for (int k = 0; k < Bins; k++)
            {
                int s0 = (int)Math.Round((b - startBeat) * spb) + k * win;
                double sum = 0;
                for (int i = s0; i < s0 + win; i++) sum += st[i * 2] * st[i * 2];
                acc[k] += sum;
            }
        int best = 0, loud = 0;
        for (int k = 1; k < Bins; k++)
        {
            if (acc[k] < acc[best]) best = k;
            if (acc[k] > acc[loud]) loud = k;
        }
        double level = acc[loud] / (12.0 * win);
        return (best / (double)Bins, acc[loud] > 0 ? acc[best] / acc[loud] : 1.0, level);
    }

    // Distance between two beat fractions, around the cycle.
    private static double Apart(double a, double b) { double d = Math.Abs(a - b) % 1.0; return Math.Min(d, 1.0 - d); }

    private static void Play(Nota.Engine.Engine e, double beat) { e.Transport.Stop(); e.Transport.Seek(beat); e.Transport.Play(); }

    public static IEnumerable<(bool, string)> Run()
    {
        foreach (var result in AuroraPreview()) yield return result;
        foreach (var result in SamplerPreview()) yield return result;
        foreach (var result in TwinPreview()) yield return result;
        const double Tol = 1.5 / Bins;
        foreach (var (aurora, lfo, events) in new[] { (true, 1, false), (true, 2, false), (false, 1, false), (false, 2, false), (true, 1, true), (false, 1, true) })
        {
            string name = $"{(aurora ? "Aurora" : "Volt")} LFO {lfo}{(events ? ", events inside the blocks" : "")}";
            // Where a sine LFO at full depth on Level dips: Aurora's Level slot pulls down on
            // the sine's crest (a quarter beat in), Volt's on its trough (three quarters in).
            double want = aurora ? 0.25 : 0.75;
            var seen = new List<(string Label, (double Phase, double Depth, double Level) M)>();
            // Histories: none, then plays that stop off the beat, so a free-running phase drifts.
            foreach (double pre in new[] { 0.0, 1.37, 2.91 })
            {
                using var e = Make(aurora, lfo, out _, events);
                e.RenderOffline(new float[128], 64, Sr); // the device's rate
                if (pre > 0) { Play(e, 10); Render(e, false, 512, (int)(pre * Sr)); }
                Play(e, 0);
                seen.Add(($"play after {pre:0.00} s", DipPhase(Render(e, false, 512, Sr * 14), Sr, 0, 8)));
                Render(e, false, 512, 777); // stop off the beat
                Play(e, 0);
                seen.Add(($"play again after {pre:0.00} s", DipPhase(Render(e, false, 512, Sr * 14), Sr, 0, 8)));
                Play(e, 9.5);                             // start mid-song, off the beat
                seen.Add(($"play from beat 9.5 after {pre:0.00} s", DipPhase(Render(e, false, 512, Sr * 10), Sr, 9.5, 12)));
                Play(e, 0);                               // an export: 8192-frame blocks at 44.1 kHz
                seen.Add(($"export after {pre:0.00} s", DipPhase(Render(e, true, 8192, 44100 * 14, 44100), 44100, 0, 8)));
            }
            var quiet = seen.Where(x => x.M.Level < 1e-5 || x.M.Depth > 0.25).ToList();
            yield return (quiet.Count == 0,
                $"{name}: every play and export sounds and dips (weakest: level {seen.Min(x => x.M.Level):E1}, quietest/loudest {seen.Max(x => x.M.Depth):0.00}){(quiet.Count > 0 ? "; flat: " + string.Join(", ", quiet.Select(q => q.Label)) : "")}");
            var off = seen.Where(x => Apart(x.M.Phase, want) > Tol).ToList();
            yield return (off.Count == 0,
                $"{name} synced to the beat: the pulse lands {want:0.00} into the beat after any history, from any start, in an export{(off.Count > 0 ? "; off: " + string.Join(", ", off.Select(o => $"{o.Label} {o.M.Phase:0.000}")) : "")}");
        }

        // With the transport stopped a synced LFO keeps moving (a note played from the keyboard).
        foreach (bool aurora in new[] { true, false })
        {
            using var e = Make(aurora, 1, out var t);
            e.RenderOffline(new float[128], 64, Sr);
            e.Midi.NoteOn(t, 48, 1f);
            var st = Render(e, false, 512, Sr * 3);
            double spb = Sr * 60.0 / Bpm, lo = double.MaxValue, hi = 0;
            for (int k = 0; k < 16; k++)
            {
                int s0 = (int)(spb * 2 + k * spb / 16);
                double sum = 0;
                for (int i = s0; i < s0 + (int)(spb / 16); i++) sum += st[i * 2] * st[i * 2];
                lo = Math.Min(lo, sum); hi = Math.Max(hi, sum);
            }
            e.Midi.NoteOff(t, 48);
            yield return (hi > 0 && lo < hi * 0.5,
                $"{(aurora ? "Aurora" : "Volt")}: a synced LFO still moves with the transport stopped (quietest/loudest 1/16 beat {lo / Math.Max(hi, 1e-30):0.00})");
        }
    }

    private static IEnumerable<(bool, string)> AuroraPreview()
    {
        using var e = Make(true, 1, out var track);
        var edit = track.Devices.EditInstrument();
        void Set(string id, float value) => edit.Set(Pi(track, id), value);
        var samples = new float[65];
        Set("lfo1depth", 0.5f);
        Set("lfo1sync", 1f / 7f);
        int count = edit.ReadLfoPreview(0, samples).Count;
        yield return (count == samples.Length && Math.Abs(samples[0]) < 1e-6f
            && Math.Abs(samples[16] - 0.5f) < 1e-6f && Math.Abs(samples[48] + 0.5f) < 1e-6f,
            "Aurora preview: the synced sine spans the configured cycle at the configured depth");

        Set("lfo1shape", 1);
        Set("lfo1sync", 3f / 7f);
        Set("lfo2shape", 1);
        Set("lfo2sync", 3f / 7f);
        Set("lfo2depth", 0.5f);
        var held = new float[samples.Length];
        var second = new float[samples.Length];
        edit.ReadLfoPreview(0, held);
        edit.ReadLfoPreview(1, second);
        Play(e, 1.25);
        Render(e, true, 256, 4096, Sr);
        edit.ReadLfoPreview(0, samples);
        yield return (held.SequenceEqual(samples) && held.Take(16).All(v => v == held[0])
            && held[0] != held[16] && !held.SequenceEqual(second) && held.All(v => Math.Abs(v) <= 0.5f),
            "Aurora preview: Sample & Hold uses one stable value per cycle and a separate sequence for each LFO");

        using var reference = Make(true, 1, out _);
        using var inspected = Make(true, 1, out var inspectedTrack);
        var inspectedEdit = inspectedTrack.Devices.EditInstrument();
        Play(reference, 0);
        Play(inspected, 0);
        Render(reference, true, 256, 4096, Sr);
        Render(inspected, true, 256, 4096, Sr);
        inspectedEdit.ReadLfoPreview(0, samples);
        yield return (Render(reference, true, 256, 4096).SequenceEqual(Render(inspected, true, 256, 4096)),
            "Aurora preview: reading the waveform leaves the audible modulation phase intact");

        var rack = e.Tracks.AddInstrument(InstrumentKind.InstrumentRack).Rack;
        int chain = rack.AddChain((int)InstrumentKind.WavetableSynth);
        var child = rack.GetChainInstrumentTarget(chain)!.Instrument!.Edit();
        int depth = Enumerable.Range(0, child.Count).Single(i => child.Id(i) == "lfo1depth");
        child.Set(depth, 0);
        yield return (child.ReadLfoPreview(0, samples).Count == samples.Length && samples.All(v => v == 0),
            "Aurora preview: rack cards read the captured child instrument");
        rack.SetChainInstrument(chain, (int)InstrumentKind.WavetableSynth);
        yield return (child.ReadLfoPreview(0, samples).Count == 0 && edit.ReadLfoPreview(2, samples).Count == 0,
            "Aurora preview: stale rack bindings and invalid LFO selectors return no points");
    }

    private static IEnumerable<(bool, string)> SamplerPreview()
    {
        string path = Path.Combine(Path.GetTempPath(), $"nota-sampler-lfo-{Guid.NewGuid():N}.wav");
        WavWriter.WriteStereo(path, 1, Sr, i => (0.03 * Math.Sin(2 * Math.PI * 220 * i / Sr), 0.0));
        try
        {
            using var engine = new Nota.Engine.Engine();
            var track = engine.Tracks.AddInstrument(InstrumentKind.Sampler);
            bool loaded = track.SetSamplerSample(path);
            var edit = track.Devices.EditInstrument();
            void Set(string id, float value) => edit.Set(Pi(track, id), value);
            var samples = new float[64];
            Set("lfoshape", 0.25f);
            var triangle = edit.ReadLfoPreview(0, samples);
            yield return (loaded && triangle is { Count: 64, Phase: < 0 } && samples[0] == -1 && samples[32] == 1,
                "Sampler preview: the native triangle is available with no active voice");

            Set("lfoshape", 1f);
            Set("lforetrig", 1f);
            var idle = edit.ReadLfoPreview(0, samples);
            bool held = samples.All(v => v == samples[0]);
            engine.Midi.NoteOn(track, 60, 1);
            var audio = Render(engine, true, 256, 4096, Sr);
            var first = edit.ReadLfoPreview(0, samples);
            var again = edit.ReadLfoPreview(0, samples);
            held &= samples.All(v => v == again.Value);
            Render(engine, true, 256, 8192);
            var later = edit.ReadLfoPreview(0, samples);
            yield return (idle.Phase < 0 && held && first is { Count: 64, Phase: >= 0 and < 1 }
                && first == again && later.Phase >= 0 && later.Phase != first.Phase && audio.Max(Math.Abs) > 0.001f,
                "Sampler preview: Sample & Hold and its playhead use the sounding voice without advancing its LFO");
        }
        finally { File.Delete(path); }
    }

    private static IEnumerable<(bool, string)> TwinPreview()
    {
        using var engine = new Nota.Engine.Engine();
        var track = engine.Tracks.AddInstrument(InstrumentKind.Twin);
        var edit = track.Devices.EditInstrument();
        void Set(string id, float value) => edit.Set(Pi(track, id), value);
        var samples = new float[64];
        var other = new float[64];
        Set("up.b.lfo3shape", 0.2f);
        Set("up.b.lfo3sym", 0.25f);
        Set("up.b.lfo3curve", 0.75f);
        var triangle = edit.ReadLfoPreview(2, samples, part: 1, side: 1);
        int otherCount = edit.ReadLfoPreview(2, other, part: 1, side: 0).Count;
        yield return (triangle is { Count: 64, Phase: < 0 } && otherCount == 64 && !other.SequenceEqual(samples)
            && samples[0] == -1 && samples[16] == 1 && Math.Abs(samples[32] - 1f / 9) < 1e-6f,
            "Twin preview: LFO 3 uses the selected part and side with native symmetry and curvature");

        Set("lo.a.lfo1shape", 0.8f);
        edit.ReadLfoPreview(0, samples);
        bool held = samples.All(v => v == samples[0]);
        edit.ReadLfoPreview(0, other);
        var invalid = edit.ReadLfoPreview(0, other, part: 2);
        yield return (held && samples.SequenceEqual(other) && invalid.Count == 0,
            "Twin preview: Sample & Hold is stable across reads and invalid parts return no samples");

        Set("lo.a.lfo1rate", 0.7f);
        engine.Midi.NoteOn(track, 60, 1);
        Render(engine, true, 256, 8192, Sr);
        var liveA = edit.ReadLfoPreview(0, samples);
        bool matchA = samples.All(v => Math.Abs(v - liveA.Value) < 1e-5f);
        bool changed = false;
        for (int step = 0; step < 8 && !changed; step++)
        {
            Render(engine, true, 256, 4096);
            var liveB = edit.ReadLfoPreview(0, other);
            matchA &= other.All(v => Math.Abs(v - liveB.Value) < 1e-5f);
            changed = !samples.SequenceEqual(other);
        }
        yield return (liveA.Phase >= 0 && matchA && changed,
            "Twin preview: live Sample & Hold tracks the sounding random cycle");
    }
}
