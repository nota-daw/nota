// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// A free-running LFO sounds the same in playback and in the export (#1187). It used to carry its
// phase over from earlier plays, while an export re-prepared the devices and started it from phase
// 0 (Auto Filter, Orbit, Chorus, Phaser, Flanger) or from wherever the last run left it (Forge,
// Vintage, Shutter), and S&H drew new random values every time. Now a free LFO takes, on a play
// start or a jump, the phase it would have at that point of the song had it run from the start.
//
// The effects run on a fixed noise clip, so the output is the same sample for sample when the LFO
// is: a play from bar 1 on a fresh engine is the reference, and a play after playing elsewhere, a
// Stop → Play with no block between, a play from a later point and an export in 8192-frame blocks
// must match it. Volt's and Aurora's free LFOs (on Level) are compared by their loudness contour,
// their oscillators being free-running.

using Nota.Engine;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class EffectLfoExportTests
{
    private const int Sr = 48000;
    private const double Bpm = 120;
    private const int Seconds = 6;

    private const int AutoFilter = 7, Vintage = 8, Orbit = 9, Forge = 17, Shutter = 19, Flanger = 23, Phaser = 24,
        Chorus = 25;

    // All: every render matches the reference. BarOne: the case draws noise (hiss, crackle, flutter
    // wander), which can only repeat from the same start, so only the renders from bar 1 are held to
    // it. Retrig: the LFO restarts at play, so a play from beat 5 is held to the export from beat 5,
    // and the onset retrig the input level history may add allows a little more.
    private enum Compare { All, BarOne, Retrig }

    private sealed record Case(string Name, int Kind, (int Param, float Value)[] Params, Compare How = Compare.All);

    // Shutter: an 8-step pattern of open and closed steps on Volume.
    private static readonly (int, float)[] ShutterSteps =
        Enumerable.Range(0, 8).Select(k => (28 + k, k % 2 == 0 ? 1f : 0f)).ToArray();

    // Each case runs one LFO free, at a rate that doesn't divide the beat, at full depth.
    private static readonly Case[] Cases =
    {
        new("Auto Filter, free sine", AutoFilter, new[] { (0, 0.5f), (9, 1f), (10, 0.47f), (11, 0f), (16, 1f), (15, 0f), (19, 0f) }),
        new("Auto Filter, free S&H", AutoFilter, new[] { (0, 0.5f), (9, 1f), (10, 0.55f), (11, 1f), (16, 1f), (15, 0f), (19, 0f) }),
        new("Auto Filter, synced S&H", AutoFilter, new[] { (0, 0.5f), (9, 1f), (10, 4f / 7f), (11, 1f), (16, 1f), (15, 0f), (19, 1f) }),
        new("Auto Filter, free sine with Retrig", AutoFilter,
            new[] { (0, 0.5f), (9, 1f), (10, 0.47f), (11, 0f), (16, 1f), (15, 0f), (19, 0f), (25, 1f) }, Compare.Retrig),
        new("Orbit, free sine", Orbit, new[] { (0, 0.47f), (1, 1f), (2, 0f), (5, 1f), (6, 0f) }),
        new("Orbit, free S&H", Orbit, new[] { (0, 0.55f), (1, 1f), (2, 1f), (5, 1f), (6, 0f) }),
        new("Chorus, free", Chorus, new[] { (0, 0.6f), (2, 0f), (6, 1f), (10, 0.5f) }),
        new("Phaser, free", Phaser, new[] { (0, 0.6f), (2, 1f), (4, 0.5f), (6, 0f) }),
        new("Flanger, free", Flanger, new[] { (0, 0.6f), (2, 1f), (4, 0.5f), (6, 0f) }),
        new("Forge, free LFO on drive", Forge, new[] { (0, 0.7f), (7, 1f), (9, 0.55f), (10, 0f) }),
        new("Vintage, free wow and flutter", Vintage,
            new[] { (3, 1f), (4, 0.6f), (5, 0f), (6, 0f), (7, 0f), (16, 0.55f), (17, 0.4f), (18, 0f) }),
        new("Vintage, hiss, crackle and flutter wander", Vintage,
            new[] { (3, 1f), (4, 0.6f), (5, 0.3f), (6, 0.4f), (7, 0.6f), (16, 0.55f), (17, 0.4f), (18, 0f) }, Compare.BarOne),
        new("Shutter, free pattern", Shutter,
            new[] { (0, 0f), (16, 0.5f), (17, 0.25f), (18, 1f), (19, 0f), (22, 0f) }.Concat(ShutterSteps).ToArray()),
    };

    private static float[] Noise()
    {
        var x = new float[(Seconds * 3 + 4) * Sr];
        uint s = 0x12345678u;
        for (int i = 0; i < x.Length; i++)
        {
            s = s * 1664525u + 1013904223u;
            x[i] = ((s >> 8) / 16777216f * 2f - 1f) * 0.3f;
        }
        return x;
    }

    private static string WriteWav(float[] mono)
    {
        var path = Path.Combine(Path.GetTempPath(), $"nota-lfo-export-{Guid.NewGuid():N}.wav");
        var inter = new float[mono.Length * 2];
        for (int i = 0; i < mono.Length; i++) inter[2 * i] = inter[2 * i + 1] = mono[i];
        using (var w = new Nota.Infrastructure.WavWriter(path, Sr, 2, WavBitDepth.Float32)) w.WriteFrames(inter, mono.Length);
        return path;
    }

    private static Nota.Engine.Engine MakeEffect(string wav, Case c) => MakeEffect(wav, c, out _, out _);

    private static Nota.Engine.Engine MakeEffect(string wav, Case c, out Track t, out int d, string? wav2 = null, double beat2 = 0)
    {
        var e = new Nota.Engine.Engine();
        e.Transport.SetBpm(Bpm);
        t = e.Tracks.AddAudio();
        t.Clips.AddAudio(wav, 0.0);
        if (wav2 != null) t.Clips.AddAudio(wav2, beat2);
        d = t.Devices.AddAudioEffectIndex(c.Kind);
        foreach (var (p, v) in c.Params) t.Devices.SetAudioEffectParameter(d, p, v);
        e.RenderOffline(new float[128], 64, Sr); // the device's rate
        return e;
    }

    private static int Pi(Track t, string id)
    {
        int n = t.Devices.GetPluginParameterCount(-1);
        for (int i = 0; i < n; i++) if (t.Devices.GetPluginParameterId(-1, i) == id) return i;
        throw new InvalidOperationException($"no param {id}");
    }

    // Volt or Aurora holding a C4 for the whole song, LFO 1 on Level at full depth: free at 2 Hz, or
    // synced to one cycle per beat.
    private static Nota.Engine.Engine MakeSynth(bool aurora, float shape, bool synced = false)
    {
        var e = new Nota.Engine.Engine();
        e.Transport.SetBpm(Bpm);
        var t = e.Tracks.AddInstrument(aurora ? InstrumentKind.WavetableSynth : InstrumentKind.VoltSynth);
        void P(string id, float v) => t.Devices.SetPluginParameter(-1, Pi(t, id), v);
        P("lfo1depth", 1f);
        P("lfo1shape", shape);
        P("lfo1sync", synced ? 3f / 7f : 0f); // 3/7: one beat
        P("lfo1rate", (float)(Math.Log(40) / Math.Log(400))); // 2 Hz: one cycle per beat
        P("mtx2_5", 0f); // LFO 1 → Level, full
        // One plain oscillator, so no detuned beating moves the level besides the LFO.
        foreach (var id in aurora
                     ? new[] { "osc2on", "sublevel", "unison", "fxchoruson", "fxreverbon" }
                     : new[] { "osc2level", "unison", "vibamt", "noise" })
            P(id, 0f);
        int c = t.Clips.AddMidi(0, 64);
        t.Clips.SetNotes(c, [new MidiNote(60, 0, 64, 1f)]);
        e.RenderOffline(new float[128], 64, Sr);
        return e;
    }

    private static float[] Render(Nota.Engine.Engine e, bool export, int frames, Action? readPreview = null)
    {
        int block = export ? 8192 : 512;
        var all = new float[frames * 2];
        var buf = new float[block * 2];
        bool first = true;
        for (int done = 0; done < frames;)
        {
            readPreview?.Invoke();
            int m = Math.Min(block, frames - done);
            if (!export) e.Diagnostics.RenderDeviceBlock(buf, m);
            else if (first) { e.RenderOffline(buf, m, Sr); first = false; } // an export re-prepares at its rate
            else e.RenderOffline(buf, m, sampleRate: null);
            Array.Copy(buf, 0, all, done * 2, m * 2);
            done += m;
        }
        return all;
    }

    private static void Play(Nota.Engine.Engine e, double beat) { e.Transport.Stop(); e.Transport.Seek(beat); e.Transport.Play(); }

    // The renders of one case: a reference play from bar 1 on a fresh engine, then the others, each
    // with the song second its buffer starts at.
    private static List<(string Label, float[] Out, double Start)> Renders(Func<Nota.Engine.Engine> make, int seconds = Seconds)
    {
        var r = new List<(string, float[], double)>();
        using (var e = make())
        {
            Play(e, 0);
            r.Add(("play from bar 1", Render(e, false, seconds * Sr), 0));
            Render(e, false, 777); // stop off the beat …
            Play(e, 0);            // … and play again with no block between
            r.Add(("Stop → Play", Render(e, false, seconds * Sr), 0));
            Play(e, 0);
            r.Add(("export", Render(e, true, seconds * Sr), 0));
        }
        using (var e = make())
        {
            Play(e, 10);
            Render(e, false, (int)(1.37 * Sr)); // played elsewhere first
            Play(e, 0);
            r.Add(("play after playing elsewhere", Render(e, false, seconds * Sr), 0));
        }
        using (var e = make())
        {
            Play(e, 5); // from 2.5 s, off the bar
            r.Add(("play from beat 5", Render(e, false, (seconds - 2) * Sr), 2.5));
        }
        using (var e = make())
        {
            Play(e, 5);
            r.Add(("export from beat 5", Render(e, true, (seconds - 2) * Sr), 2.5));
        }
        return r;
    }

    // RMS of the difference over the RMS of the reference, from song second `from` to `to`.
    private static double Mismatch(float[] refOut, float[] other, double otherStart, double from, double to)
    {
        int a = (int)(from * Sr), b = (int)(to * Sr), o = (int)Math.Round(otherStart * Sr);
        double d = 0, n = 0;
        for (int i = a; i < b; i++)
            for (int ch = 0; ch < 2; ch++)
            {
                double x = refOut[i * 2 + ch], y = other[(i - o) * 2 + ch];
                d += (x - y) * (x - y);
                n += x * x;
            }
        return n > 0 ? Math.Sqrt(d / n) : 1.0;
    }

    // A synth's level over the beat (64 bins, averaged over the beats from `fromBeat` to `toBeat`)
    // and beat by beat, each normalized to its mean: averaging over beats keeps the oscillators'
    // own beating out of it, and the LFO runs one cycle per beat.
    private static (double[] InBeat, double[] PerBeat) Profile(float[] st, double startBeat, int fromBeat, int toBeat)
    {
        double spb = Sr * 60.0 / Bpm;
        int win = (int)(spb / 64);
        var inBeat = new double[64];
        var perBeat = new double[toBeat - fromBeat];
        for (int b = fromBeat; b < toBeat; b++)
            for (int k = 0; k < 64; k++)
            {
                int s0 = (int)Math.Round((b - startBeat) * spb) + k * win;
                double sum = 0;
                for (int i = s0; i < s0 + win; i++) sum += st[i * 2] * st[i * 2] + st[i * 2 + 1] * st[i * 2 + 1];
                inBeat[k] += sum;
                perBeat[b - fromBeat] += sum;
            }
        static double[] Norm(double[] v) { double m = v.Average(); return m > 0 ? v.Select(x => x / m).ToArray() : v; }
        return (Norm(inBeat), Norm(perBeat));
    }

    private static double Rms(double[] a, double[] b) => Math.Sqrt(a.Zip(b, (x, y) => (x - y) * (x - y)).Average());

    public static IEnumerable<(bool, string)> Run()
    {
        string wav = WriteWav(Noise());
        try
        {
            foreach (var result in AutoFilterPreview(wav)) yield return result;
            foreach (var result in DevicePreviews(wav)) yield return result;
            foreach (var c in Cases)
            {
                var r = Renders(() => MakeEffect(wav, c));
                var refOut = r[0].Out;
                double level = Math.Sqrt(refOut.Skip(Sr * 2).Take(Sr * 4).Average(v => (double)v * v));
                var checks = new List<(string Label, double M)>();
                foreach (var x in r.Skip(1))
                {
                    bool fromBarOne = x.Start == 0;
                    if (c.How == Compare.BarOne && !fromBarOne) continue;
                    if (c.How == Compare.Retrig && !fromBarOne)
                    {
                        if (x.Label.StartsWith("export")) // a restart at beat 5: the play from there is its reference
                            checks.Add(($"{x.Label} against the play from beat 5", Mismatch(r[4].Out, x.Out, 0, 0.5, Seconds - 2)));
                        continue;
                    }
                    // From 20 ms after the start: the opening must match too (an earlier play's audio
                    // can only linger in the delay lines for those few ms).
                    checks.Add((x.Label, Mismatch(refOut, x.Out, x.Start, x.Start + 0.02, Seconds)));
                }
                double tol = c.How == Compare.Retrig ? 0.05 : 0.01;
                var off = checks.Where(x => x.M > tol).ToList();
                yield return (level > 1e-3 && off.Count == 0,
                    $"{c.Name}: playback and export match after any history{(c.How == Compare.BarOne ? "" : " and from any start")} (worst {checks.Max(x => x.M):E1} of the level{(off.Count > 0 ? "; differ: " + string.Join(", ", off.Select(o => $"{o.Label} {o.M:0.00}")) : "")}{(level <= 1e-3 ? "; silent" : "")})");
            }

            // The renders from bar 1 are compared from the first beat, so the opening cycle counts too
            // (a synced S&H once held 0 there on a fresh engine and its own step after other plays).
            foreach (var (aurora, shape, synced, name) in new[] { (false, 0f, false, "Volt, free sine LFO"),
                         (false, 1f, false, "Volt, free S&H LFO"), (false, 1f, true, "Volt, synced S&H LFO"),
                         (true, 0f, false, "Aurora, free sine LFO"), (true, 1f, false, "Aurora, free S&H LFO"),
                         (true, 1f, true, "Aurora, synced S&H LFO") })
            {
                var r = Renders(() => MakeSynth(aurora, shape, synced), 8);
                var refAll = Profile(r[0].Out, 0, 0, 16);
                var refP = Profile(r[0].Out, 0, 6, 16);
                double swing = Math.Max(refP.InBeat.Max() - refP.InBeat.Min(), refP.PerBeat.Max() - refP.PerBeat.Min());
                var checks = r.Skip(1).Select(x =>
                {
                    bool fromBarOne = x.Start == 0;
                    var rp = fromBarOne ? refAll : refP;
                    var p = Profile(x.Out, x.Start * Bpm / 60.0, fromBarOne ? 0 : 6, 16);
                    return (x.Label, M: Math.Max(Rms(rp.InBeat, p.InBeat), Rms(rp.PerBeat, p.PerBeat)));
                }).ToList();
                var off = checks.Where(x => x.M > 0.02).ToList();
                yield return (swing > 0.3 && off.Count == 0,
                    $"{name}: the level moves alike in playback and export, after any history and from any start (worst {checks.Max(x => x.M):0.000}, swing {swing:0.00}{(off.Count > 0 ? "; differ: " + string.Join(", ", off.Select(o => $"{o.Label} {o.M:0.00}")) : "")})");
            }
        }
        finally { try { File.Delete(wav); } catch { } }

        foreach (var check in QuietGapChecks()) yield return check;
        foreach (var check in SkippedChainChecks()) yield return check;
        yield return RateChangeCheck();
    }

    private static IEnumerable<(bool, string)> AutoFilterPreview(string wav)
    {
        using var e = MakeEffect(wav, Cases[0], out var track, out int device);
        var chain = track.Devices;
        void Set(int parameter, float value) => chain.SetAudioEffectParameter(device, parameter, value);
        float[] raw = new float[129], left = new float[129], right = new float[129];
        Set(10, 0);              // one cycle in two bars
        Set(19, 1);              // sync
        Set(24, 0.25f);          // quarter-cycle offset
        Set(20, 1);              // half-cycle stereo offset
        Set(23, 0);              // smoothing off
        var preview = chain.ReadAutoFilterLfoPreview(device, raw, left, right);
        yield return (preview is { Count: 129, Cycles: 1, Seconds: 4, Synced: true, Stereo: true }
            && Math.Abs(raw[0] - 1) < 1e-6f && raw.SequenceEqual(left) && Math.Abs(right[0] + 1) < 1e-6f,
            "Auto Filter preview: the synced window and stereo offsets use the device's LFO phase rules");

        Set(11, 1);              // Sample & Hold
        Set(10, 3f / 7f);        // one beat per cycle
        chain.ReadAutoFilterLfoPreview(device, raw, left, right);
        bool held = raw.Take(16).All(v => v == raw[0]) && raw[0] != raw[16] && raw.SequenceEqual(right);
        Set(23, 1);
        var smoothed = chain.ReadAutoFilterLfoPreview(device, raw, left, right);
        yield return (held && smoothed.Count == raw.Length && left.SequenceEqual(right) && !raw.SequenceEqual(left),
            "Auto Filter preview: Sample & Hold changes on cycle boundaries and shares the native smoother between channels");

        Set(23, 0);              // smoothing off
        Set(24, 0);              // offset 0
        Set(20, 0);              // mono
        Set(25, 1);              // retrig on
        Play(e, 0);
        Render(e, false, (int)(1.5 * Sr));
        var liveSh = chain.ReadAutoFilterLfoPreview(device, raw, left, right);
        yield return (liveSh.Phase >= 0 && Math.Abs(raw[0] - liveSh.Value) < 1e-5f,
            "Auto Filter preview: live Sample & Hold matches the current cycle and retrigger epoch");

        var rack = chain.EffectRackAt(chain.AddAudioEffectIndex(5));
        int pad = rack.AddChain();
        int slot = rack.AddAudioEffect(pad, AutoFilter);
        var target = rack.GetChainDeviceTarget(pad, slot)!;
        target.TrySetParameter(16, 1);
        var child = target.AudioEffect!;
        bool bound = child.ReadAutoFilterLfoPreview(raw, left, right).Count == raw.Length;
        rack.RemoveChainDevice(pad, slot);
        yield return (bound && child.ReadAutoFilterLfoPreview(raw, left, right).Count == 0,
            "Auto Filter preview: rack children follow the captured effect identity");

        var rhythm = e.Tracks.AddInstrument(InstrumentKind.RhythmMachine).Rhythm;
        int voiceSlot = rhythm.AddVoiceDevice(0, AutoFilter);
        var voice = rhythm.GetVoiceDeviceTarget(0, voiceSlot)!;
        voice.TrySetParameter(16, 1);
        yield return (voice.AudioEffect!.ReadAutoFilterLfoPreview(raw, left, right).Count == raw.Length,
            "Auto Filter preview: the same effect capability resolves a Rhythm voice effect");
    }

    private static IEnumerable<(bool, string)> DevicePreviews(string wav)
    {
        float[] left = new float[129], right = new float[129], chorus = new float[129 * 3];
        var orbit = Cases.Single(c => c.Name == "Orbit, free S&H");
        using (var engine = MakeEffect(wav, orbit, out var track, out int slot))
        {
            var devices = track.Devices;
            devices.SetAudioEffectParameter(slot, 3, 0);    // no glide
            devices.SetAudioEffectParameter(slot, 4, 0.5f); // half-cycle stereo offset
            var scope = new float[32];
            int count = devices.ReadAudioEffectScope(slot, scope, scope.Length);
            StereoLfoPreview preview = devices.ReadStereoLfoPreview(slot, left, right);
            yield return (count == scope.Length && preview.Count == left.Length
                && Math.Abs(preview.Phase - scope[6]) < 1e-6f
                && Math.Abs(left[0] - (1 + scope[13]) * 0.5f) < 1e-6f
                && left.Take(64).All(v => v == left[0]) && left[64] != left[0]
                && right[0] == left[0] && right[32] == left[64],
                "Orbit preview: both channels use the engine's Sample & Hold steps and window position");
        }

        var chorusCase = Cases.Single(c => c.Kind == Chorus);
        using (var engine = MakeEffect(wav, chorusCase, out var track, out int slot))
        {
            var devices = track.Devices;
            devices.SetAudioEffectParameter(slot, 1, 0.5f); // Ensemble (three voices)
            int voices = devices.ReadChorusLfoPreview(slot, false, chorus);
            bool delay = voices == 3 && chorus[0] == 12 && chorus[1] > 12 && chorus[2] < 12;
            voices = devices.ReadChorusLfoPreview(slot, true, chorus);
            yield return (delay && voices == 3 && chorus[0] < 0 && chorus[1] > 0 && chorus[2] > 0,
                "Chorus preview: Ensemble exposes the three native delay and detune curves");
        }

        foreach (var effect in Cases.Where(c => c == orbit || c.Kind is Flanger or Phaser or Chorus))
        {
            using var reference = MakeEffect(wav, effect);
            using var inspected = MakeEffect(wav, effect, out var track, out int slot);
            bool available = true;
            void ReadPreview()
            {
                available &= effect.Kind == Chorus
                    ? track.Devices.ReadChorusLfoPreview(slot, true, chorus) > 0
                    : track.Devices.ReadStereoLfoPreview(slot, left, right).Count == left.Length;
            }
            foreach (bool export in new[] { false, true })
            {
                Play(reference, 0);
                Play(inspected, 0);
                var expected = Render(reference, export, Sr);
                var actual = Render(inspected, export, Sr, ReadPreview);
                yield return (available && actual.SequenceEqual(expected),
                    $"{effect.Name}: reading previews preserves {(export ? "export" : "playback")} sample for sample");
            }
        }

        using (var engine = new Nota.Engine.Engine())
        {
            var track = engine.Tracks.AddInstrument(InstrumentKind.Keys);
            var instrument = track.Devices.EditInstrument();
            var trace = new float[97];
            var preview = instrument.ReadLfoPreview(0, trace);
            yield return (preview.Count == trace.Length && Math.Abs(preview.Phase - 1f / 3) < 1e-6f
                && Math.Abs(trace[32] - preview.Value) < 1e-5f && trace.Min() < -0.99f && trace.Max() > 0.99f
                && instrument.ReadLfoPreview(1, trace).Count == 0,
                "Keys tremolo preview: the playhead lies over the native waveform value");
        }

        using (var engine = new Nota.Engine.Engine())
        {
            var track = engine.Tracks.AddInstrument(InstrumentKind.Twin);
            var instrument = track.Devices.EditInstrument();
            track.Devices.SetPluginParameter(-1, Pi(track, "up.b.modfxtype"), 1);
            track.Devices.SetPluginParameter(-1, Pi(track, "up.b.modfxdepth"), 1);
            int voices = instrument.ReadModulationEffectPreview(chorus, part: 1, side: 1);
            bool ensemble = voices == 3 && chorus[0] == 0 && chorus[1] > 0.8f && chorus[2] < -0.8f;
            yield return (ensemble && instrument.ReadModulationEffectPreview(chorus, part: 1, side: 0) == 1
                && instrument.ReadModulationEffectPreview(chorus, part: 2, side: 0) == 0,
                "Twin Mod FX preview: the selected part and side use the device's Ensemble voice phases");
        }
    }

    // A quiet stretch: a clip ends, nothing plays for 2 s and the engine lets the effect's chain sleep,
    // then another clip starts. The LFO re-anchors to the song on waking, so after the gap it sounds as
    // in a play started right there (it used to wake where it had stalled), live (512) and in the
    // export (8192) alike.
    private const double GapFrom = 1.5, GapTo = 3.5;

    private static IEnumerable<(bool, string)> QuietGapChecks()
    {
        string wav = WriteWav(Noise().Take((int)(GapFrom * Sr)).ToArray());
        string wav2 = WriteWav(Noise());
        double beat2 = GapTo * Bpm / 60.0;
        try
        {
            foreach (var c in Cases.Where(c => c.How != Compare.Retrig))
            {
                float[] live, export, there;
                using (var e = MakeEffect(wav, c, out _, out _, wav2, beat2)) { Play(e, 0); live = Render(e, false, Seconds * Sr); }
                using (var e = MakeEffect(wav, c, out _, out _, wav2, beat2)) { Play(e, 0); export = Render(e, true, Seconds * Sr); }
                using (var e = MakeEffect(wav, c, out _, out _, wav2, beat2)) { Play(e, beat2); there = Render(e, false, (int)((Seconds - GapTo) * Sr)); }
                var checks = new List<(string Label, double M)> { ("export", Mismatch(live, export, 0, GapTo + 0.02, Seconds)) };
                // Noise (hiss) keeps Vintage's chain awake through the gap, so its streams aren't re-seeded there.
                if (c.How != Compare.BarOne)
                {
                    checks.Add(("playback against a play from the gap's end", Mismatch(live, there, GapTo, GapTo + 0.02, Seconds)));
                    checks.Add(("export against a play from the gap's end", Mismatch(export, there, GapTo, GapTo + 0.02, Seconds)));
                }
                var off = checks.Where(x => x.M > 0.01).ToList();
                yield return (off.Count == 0, $"{c.Name}: after a quiet gap playback and export pick up where the song is (worst {checks.Max(x => x.M):E1} of the level{(off.Count > 0 ? "; differ: " + string.Join(", ", off.Select(o => $"{o.Label} {o.M:0.00}")) : "")})");
            }
        }
        finally { try { File.Delete(wav); File.Delete(wav2); } catch { } }
    }

    // The engine's own sleep: on an instrument track that goes quiet, the engine stops running the
    // instrument and its whole chain (an effect on an audio track keeps being run and idles itself).
    // Volt plays beats 0–2 and from beat 7; a free Phaser sits after it. The Phaser's LFO stands still
    // while the chain is skipped and must, after it wakes, be where the song puts it: at 5.12 s its
    // phase is the same live, in the export and in a play started at beat 7.
    private static IEnumerable<(bool, string)> SkippedChainChecks()
    {
        var ph = Cases.First(c => c.Kind == Phaser);
        const double At = 5.12; // a multiple of both block sizes
        Nota.Engine.Engine Make(out Track t, out int d)
        {
            var e = new Nota.Engine.Engine();
            e.Transport.SetBpm(Bpm);
            t = e.Tracks.AddInstrument(InstrumentKind.VoltSynth);
            int clip = t.Clips.AddMidi(0, 16);
            t.Clips.SetNotes(clip, [new MidiNote(60, 0, 2, 1f), new MidiNote(60, 7, 5, 1f)]);
            d = t.Devices.AddAudioEffectIndex(Phaser);
            foreach (var (p, v) in ph.Params) t.Devices.SetAudioEffectParameter(d, p, v);
            e.RenderOffline(new float[128], 64, Sr);
            return e;
        }
        double PhaseAt(bool export, double startBeat)
        {
            using var e = Make(out var t, out int d);
            Play(e, startBeat);
            Render(e, export, (int)Math.Round((At - startBeat * 60.0 / Bpm) * Sr));
            return LfoPhase(t, d);
        }

        double a, b;
        using (var e = Make(out var t, out int d))
        {
            Play(e, 0);
            Render(e, false, (int)(2.6 * Sr));
            a = LfoPhase(t, d);
            Render(e, false, Sr / 2);
            b = LfoPhase(t, d);
        }
        yield return (a == b, $"a quiet Volt track's chain sleeps: its Phaser's LFO stands still in the gap ({a:0.0000} → {b:0.0000})");

        double live = PhaseAt(false, 0), export = PhaseAt(true, 0), there = PhaseAt(false, 7);
        double worst = Math.Max(Math.Abs(live - there), Math.Abs(export - there));
        yield return (worst < 1e-6,
            $"after the chain wakes, its free LFO is where the song puts it, live and in the export (phase {live:0.0000} / {export:0.0000}, a play from beat 7 {there:0.0000})");
    }

    // The LFO phase in the telemetry: Auto Filter's S_LfoPhase (0..1) and Phaser's S_WinPhase (0..2) are both slot 5.
    private static double LfoPhase(Track t, int d)
    {
        var s = new float[64];
        t.Devices.ReadAudioEffectScope(d, s, s.Length);
        return s[5];
    }

    // Moving the rate during continuous playback doesn't restart the LFO: only a start or a jump
    // re-anchors it, so its phase runs on from where it was, by about one block at the new rate.
    private static (bool, string) RateChangeCheck()
    {
        string wav = WriteWav(Noise());
        try
        {
            var af = Cases[0];
            using var e = MakeEffect(wav, af, out var t, out int d);
            Play(e, 0);
            Render(e, false, 2 * Sr);
            double before = LfoPhase(t, d);
            const float newRate = 0.6f; // 0.49 → 1.45 Hz
            t.Devices.SetAudioEffectParameter(d, 10, newRate);
            Render(e, false, 512);
            double after = LfoPhase(t, d);
            double step = ((after - before) % 1.0 + 1.0) % 1.0;
            double lo = 512 * 0.01 * Math.Pow(4000, 0.47) / Sr, hi = 512 * 0.01 * Math.Pow(4000, newRate) / Sr;
            bool ok = step > lo * 0.5 && step < hi * 1.5;
            return (ok, $"moving Auto Filter's LFO rate while playing doesn't restart the LFO (phase moved {step:0.0000} in a block, {lo:0.0000}–{hi:0.0000} expected)");
        }
        finally { try { File.Delete(wav); } catch { } }
    }
}
