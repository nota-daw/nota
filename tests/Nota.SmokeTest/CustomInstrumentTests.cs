// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Custom instruments (specs/127, delivery step 6, T116): the compiler's voice entries, the
// voice's note record and sample slots, then scripts playing on a track — an 8-note chord on 8
// voices and a 9th note stealing the oldest, MPE bend moving only its own note, a sample loaded,
// saved with the project and played again after it opens, and Apply as one undo step. Runs as
// part of `--custom-devices`.

using Nota.Engine;
using Nota.Infrastructure;
using Nota.Scripting.Devices;
using Nota.Scripting.Dsp;
using Nota.Scripting.Trust;

namespace Nota.SmokeTest;

internal static class CustomInstrumentTests
{
    private const int Sr = 48000;
    private const int Beat = Sr / 2;   // 120 BPM
    private const int Dev = CustomDeviceService.InstrumentDevice;

    public static IEnumerable<(bool, string)> Run(string dir)
    {
        foreach (var r in Compiler()) yield return r;
        foreach (var r in Voices(dir)) yield return r;
        foreach (var r in Mpe(dir)) yield return r;
        foreach (var r in Samples(dir)) yield return r;
        foreach (var r in SavedSamples(dir)) yield return r;
        foreach (var r in NotInRacks()) yield return r;
        foreach (var r in WrongKind(dir)) yield return r;
    }

    private static DspIntrinsics? _lib;
    private static DspIntrinsics Lib()
    {
        if (_lib is null)
        {
            using var e = new Nota.Engine.Engine();
            _lib = DspIntrinsics.FromJson(e.CustomDevices.IntrinsicsJson(2));
        }
        return _lib;
    }

    private static string Inst(string voice, string extra = "", string parms = "", int voices = 8) =>
        $$"""
        {{extra}}
        export default device({
          kind: "instrument",
          voices: {{voices}},
          params: { {{parms}} },
          voice: {
        {{voice}}
          },
        });
        """;

    // T118 / T119: voice entries, voice state, the note record and samples compile and load.
    private static IEnumerable<(bool, string)> Compiler()
    {
        var lib = Lib();
        using var e = new Nota.Engine.Engine();
        bool Accepts(string source, out string why)
        {
            var r = DspCompiler.Compile(source, lib);
            why = r.Ok ? e.CustomDevices.CheckProgram(r.Bytes)?.Message ?? "" : r.Errors[0].ToString();
            return r.Ok && why.Length == 0;
        }
        yield return (Accepts(CustomDeviceService.InstrumentStarterScript, out var w0)
                && DspCompiler.KindOf(CustomDeviceService.InstrumentStarterScript) == 2,
            $"the instrument starter script compiles and the engine accepts it {w0}");
        (string Source, string What)[] accepted =
        [
            (Inst("    process() { return note.gate * 0.1; },"), "a mono voice"),
            (Inst("    noteOn() { level = note.velocity; },\n    noteOff() { level = level * 0.5; },\n    process() { return [level, -level]; },"),
                "voice state set in noteOn and read in process"),
            (Inst("    process() { const [l, r] = s.play(note.hz / 261.63); return [l, r]; },", "const s = sample();"),
                "a sample played at the note's pitch, in stereo"),
            (Inst("    process() { return s.read(0, 0) + s.length + s.rate + note.pressure + note.slide; },", "const s = sample();"),
                "a sample read, its length and rate, pressure and slide"),
            (Inst("    process() { return adsr(note.gate, 5, 100, 0.5, 200) * sine(note.hz); },", voices: 64), "64 voices with an envelope"),
        ];
        foreach (var (source, what) in accepted)
            yield return (Accepts(source, out var why), $"{what} compiles and loads {why}");

        (string Source, string Message)[] refusals =
        [
            ("export default device({ kind: \"instrument\", process(l, r) { return l; } });",
                "An instrument plays its voices: write process() inside voice: { process() { … } }."),
            ("export default device({ kind: \"instrument\", voice: { noteOn() { } } });",
                "A voice needs process(): it returns the voice's sound, one number or [l, r]."),
            ("export default device({ kind: \"instrument\", voices: 65, voice: { process() { return 0; } } });",
                "voices is a whole number from 1 to 64."),
            ("export default device({ kind: \"instrument\", voice: { tick() { }, process() { return 0; } } });",
                "A voice has noteOn(), noteOff() and process(), not \"tick\"."),
            (Inst("    process() { note.pitch = 60; return 0; },"), "The voice's note is read only."),
            (Inst("    process() { return note.colour; },"), "A voice's note has pitch, hz, velocity, gate, pressure and slide, not \"colour\"."),
            (Inst("    process() { return 0; },", "const a = sample(); const b = sample(); const c = sample(); const d = sample(); const f = sample(); const g = sample(); const h = sample(); const i = sample(); const j = sample();"),
                "An instrument has at most 8 samples."),
            ("const s = sample();\nexport default device({ kind: \"audio\", process(l, r) { return l; } });",
                "Samples belong to instruments: kind: \"instrument\"."),
            ("export default device({ kind: \"audio\", voices: 4, process(l, r) { return l; } });",
                "voices belongs to instruments: kind: \"instrument\"."),
        ];
        foreach (var (source, message) in refusals)
        {
            var r = DspCompiler.Compile(source, lib);
            var first = r.Errors.FirstOrDefault();
            yield return (!r.Ok && first?.Message == message, $"refused with \"{message}\" (got {first})");
        }
    }

    private static (Nota.Engine.Engine E, Track T, CustomDeviceService S) Make(string dir, string? libDir = null)
    {
        var e = new Nota.Engine.Engine();
        e.Transport.SetBpm(120);
        var track = e.Tracks.AddInstrument(InstrumentKind.Custom);
        var service = new CustomDeviceService(e.CustomDevices, e.Tracks, new TrustStore(Path.Combine(dir, "trust-i")), libDir);
        e.RenderOffline(new float[256], 128, Sr);
        return (e, track, service);
    }

    private static float[] Render(Nota.Engine.Engine e, int frames, Action<int>? beforeBlock = null)
    {
        e.Transport.Seek(0);
        e.Transport.Play();
        var left = new float[frames];
        var buf = new float[512 * 2];
        for (int blk = 0; blk * 512 < frames; blk++)
        {
            beforeBlock?.Invoke(blk * 512);
            e.RenderOffline(buf, 512, Sr);
            for (int i = 0; i < 512 && blk * 512 + i < frames; i++) left[blk * 512 + i] = buf[2 * i];
        }
        e.Transport.Stop();
        return left;
    }

    private static double Mean(float[] x, int from, int count)
    {
        double s = 0;
        for (int i = from; i < from + count; i++) s += x[i];
        return s / count;
    }

    // T116: one note, then seven more (8 voices, 8 sounding), then a ninth that steals the
    // oldest (pitch 60). Each voice plays its pitch as a level, so the sum says which voices sound.
    private static IEnumerable<(bool, string)> Voices(string dir)
    {
        var (e, track, service) = Make(dir);
        using var _ = e;
        var applied = service.Apply(track.Id, Dev, Inst("    process() { return note.gate * note.pitch * 0.001; },"));
        yield return (applied.Ok, $"a voice script applies to the instrument {string.Join("; ", applied.Errors)}");
        int clip = track.Clips.AddMidi(0, 4);
        var notes = new List<MidiNote> { new(60, 0, 4, .8f) };
        for (int p = 61; p <= 67; p++) notes.Add(new MidiNote(p, 1, 3, .8f));
        notes.Add(new MidiNote(68, 2, 2, .8f));
        track.Clips.SetNotes(clip, notes.ToArray());
        var x = Render(e, 3 * Beat);
        double one = Mean(x, Beat / 2, 2000), eight = Mean(x, Beat + Beat / 2, 2000), nine = Mean(x, 2 * Beat + Beat / 2, 2000);
        yield return (one > 0.001, $"one note plays one voice ({one:F4})");
        yield return (Math.Abs(eight / one - 508.0 / 60) < 0.01, $"an eight-note chord plays eight voices ({eight / one:F3} × one, want {508.0 / 60:F3})");
        yield return (Math.Abs(nine / one - 516.0 / 60) < 0.01, $"a ninth note steals the oldest voice ({nine / one:F3} × one, want {516.0 / 60:F3})");
        yield return (e.CustomDevices.GetFault(track.Id, Dev).State == CustomFaultState.Running, "the instrument keeps running");

        // Apply is one undo step; undo gives the earlier program back.
        string before = e.CustomDevices.GetFingerprint(track.Id, Dev);
        service.Apply(track.Id, Dev, Inst("    process() { return note.gate * 0.5; },"));
        e.History.Undo();
        service.Sync();
        e.RenderOffline(new float[256], 128, Sr);
        yield return (e.CustomDevices.GetFingerprint(track.Id, Dev, running: true) == before, "undo gives the instrument its earlier program back");
    }

    // T116: MPE bend moves only the note it is sent to.
    private static IEnumerable<(bool, string)> Mpe(string dir)
    {
        var (e, track, service) = Make(dir);
        using var _ = e;
        service.Apply(track.Id, Dev, Inst("    process() { return note.gate * note.hz * 0.0001; },"));
        yield return (track.Devices.InstrumentSupportsMpe, "a Custom instrument takes MPE");
        double both = 0, bent = 0, alone = 0;
        e.Transport.Play();
        var buf = new float[512 * 2];
        double Level()
        {
            double s = 0;
            for (int k = 0; k < 4; k++) { e.RenderOffline(buf, 512, Sr); }
            for (int i = 0; i < 512; i++) s += buf[2 * i];
            return s / 512;
        }
        e.Midi.NoteOn(track, 60, 0.8f);
        e.Midi.NoteOn(track, 64, 0.8f);
        both = Level();
        e.Midi.SendExpression(track, 60, ExpressionDimension.Bend, 12f);
        bent = Level();
        e.Midi.NoteOff(track, 60);
        alone = Level();
        e.Midi.NoteOff(track, 64);
        // A held wheel (the whole instrument, pitch −1) reaches a note that starts while it is held.
        e.Midi.SendExpression(track, -1, ExpressionDimension.Bend, 1f);
        e.Midi.NoteOn(track, 64, 0.8f);
        double held = Level();
        e.Midi.NoteOff(track, 64);
        e.Midi.SendExpression(track, -1, ExpressionDimension.Bend, 0f);
        e.Transport.Stop();
        double c4 = 261.6256, e4 = 329.6276;
        yield return (alone > 0 && Math.Abs(both / alone - (c4 + e4) / e4) < 0.01, $"two notes sound at their pitches ({both / alone:F3}, want {(c4 + e4) / e4:F3})");
        yield return (Math.Abs(bent / alone - (2 * c4 + e4) / e4) < 0.01, $"bending one note an octave moves only that note ({bent / alone:F3}, want {(2 * c4 + e4) / e4:F3})");
        double semitone = Math.Pow(2, 1.0 / 12);
        yield return (Math.Abs(held / alone - semitone) < 0.01, $"a note played under a held wheel starts bent ({held / alone:F3}, want {semitone:F3})");
    }

    // T116 / T121: a sample loaded into a slot plays, is saved with the project and plays again
    // after the project opens, with no library to find it in.
    private static IEnumerable<(bool, string)> Samples(string dir)
    {
        string project = Path.Combine(dir, "instrument.nota");
        string wav = Path.Combine(dir, "ramp.wav");
        var ramp = new float[4800];
        for (int i = 0; i < ramp.Length; i++) ramp[i] = 0.25f + 0.5f * i / ramp.Length;
        File.WriteAllBytes(wav, SampleWav.Write(ramp, Sr));
        string script = Inst("    process() { return note.gate * s.play(1, 1); },", "const s = sample();");
        string fp, program;
        string presets = Path.Combine(dir, "presets-i");
        double played;
        {
            var (e, track, service) = Make(dir, Path.Combine(dir, "lib-i"));
            using var _ = e;
            service.Apply(track.Id, Dev, script);
            string? error = service.LoadSample(track.Id, 0, wav);
            yield return (error is null, $"a sample loads into slot 0 {error}");
            fp = e.CustomDevices.GetSampleFingerprint(track.Id, Dev, 0);
            yield return (fp == SampleWav.FingerprintOf(SampleWav.Write(ramp, Sr)) && service.SampleSeconds(track.Id, 0) is > 0.09 and < 0.11,
                "the instrument's state names the sample it holds");
            int clip = track.Clips.AddMidi(0, 4);
            track.Clips.SetNotes(clip, [new MidiNote(60, 0, 2, .8f)]);
            var x = Render(e, Beat);
            played = Mean(x, 0, 4800);
            yield return (played > 0.1, $"a note plays the sample ({played:F3})");
            var store = e.ProjectStore();
            store.CustomDevices = service;
            store.Save(new TransportState(120, 1, false, false), project);
            program = e.CustomDevices.GetFingerprint(track.Id, Dev);
            var presetStore = new PresetStore(e.Tracks, e.History, new Nota.Application.Samples.SampleProvenance(e.Tracks), e.Audio)
            {
                CustomDevices = service,
            };
            yield return (presetStore.Save(track, PresetSurfaceKind.Instrument, -1, "Ramp", presets), "a Custom instrument saves as a preset");

            // Length, not frames, is the limit: six minutes at 192 kHz loads, eleven and a half does not.
            var hi = new float[192000 * 360];
            bool longHi = e.CustomDevices.SetSample(track.Id, Dev, 1, hi, 1, 192000);
            bool tooLong = e.CustomDevices.SetSample(track.Id, Dev, 1, new float[48000 * 690], 1, 48000);
            e.CustomDevices.SetSample(track.Id, Dev, 1, [], 1, Sr);
            yield return (longHi && !tooLong, "a six-minute 192 kHz sample loads; one past the length limit does not");

            // Audio missing here: the slot goes silent instead of playing what it held, while its
            // state still names the sample, which loads again once it is found (the library).
            e.CustomDevices.SetSample(track.Id, Dev, 0, [], 1, Sr, fp);
            double silent = Math.Abs(Mean(Render(e, Beat), 0, 4800));
            bool named = e.CustomDevices.GetSampleFingerprint(track.Id, Dev, 0) == fp
                && e.CustomDevices.GetSampleFingerprint(track.Id, Dev, 0, loaded: true) != fp;
            yield return (silent < 1e-6 && named, $"a missing sample is silence, still named by the state ({silent:F4})");
            service.Sync();
            yield return (e.CustomDevices.GetSampleFingerprint(track.Id, Dev, 0, loaded: true) == fp, "and loads once it is found");
        }
        {
            // A preset brings its script and its sample: this engine has no library to find either in.
            using var e = new Nota.Engine.Engine();
            var service = new CustomDeviceService(e.CustomDevices, e.Tracks, new TrustStore(Path.Combine(dir, "trust-i")));
            var presetStore = new PresetStore(e.Tracks, e.History, new Nota.Application.Samples.SampleProvenance(e.Tracks), e.Audio)
            {
                CustomDevices = service,
            };
            var file = new PresetLibrary().List(presets).FirstOrDefault(x => x.DisplayName == "Ramp");
            string? error = file.Path is null ? "no preset file" : presetStore.ApplyFromFile(file.Path, 0);
            var (t, d, _) = service.Devices().Single();
            yield return (error == "" && e.CustomDevices.GetFingerprint(t, d, running: true) == program,
                $"the preset gives a new instrument its script {error}");
            yield return (e.CustomDevices.GetSampleFingerprint(t, d, 0, loaded: true) == fp, "and its sample");

            // Applied in place, the preset is one undo step back to the sound it replaced.
            service.Apply(t, d, Inst("    process() { return note.gate * 0.5; },"));
            e.RenderOffline(new float[256], 128, Sr);
            string other = e.CustomDevices.GetFingerprint(t, d, running: true);
            string? inPlace = presetStore.ApplyInstrumentInPlace(file.Path!, t, out _);
            service.Sync();
            e.RenderOffline(new float[256], 128, Sr);
            bool applied = inPlace == "" && e.CustomDevices.GetFingerprint(t, d, running: true) == program;
            e.History.Undo();
            service.Sync();
            e.RenderOffline(new float[256], 128, Sr);
            yield return (applied && e.CustomDevices.GetFingerprint(t, d, running: true) == other,
                $"a preset applied in place is undone in one step {inPlace}");
        }
        yield return (File.Exists(Path.Combine(project, "custom", "samples", fp + ".wav")), "the project keeps the sample as custom/samples/<fingerprint>.wav");
        {
            using var e = new Nota.Engine.Engine();
            var service = new CustomDeviceService(e.CustomDevices, e.Tracks, new TrustStore(Path.Combine(dir, "trust-i")));
            var store = e.ProjectStore();
            store.CustomDevices = service;
            store.Load(project);
            var (t, d, _) = service.Devices().Single();
            yield return (d == Dev && e.CustomDevices.GetSampleFingerprint(t, d, 0, loaded: true) == fp, "an opened project's instrument loads its sample again");
            var x = Render(e, Beat);
            double again = Mean(x, 0, 4800);
            yield return (Math.Abs(again - played) < 1e-4, $"and plays it as before ({again:F4} vs {played:F4})");
        }
    }

    // A Custom instrument's script and samples live with its track: a rack chain never makes one.
    // An instrument's program never runs on an audio effect: it would read voice state the
    // effect does not have. The engine refuses it, and the editor says why.
    // A saved instrument keeps its samples: Save names them by slot, Export carries their audio,
    // and another Nota that imports the file plays them (specs/127 T137).
    private static IEnumerable<(bool, string)> SavedSamples(string dir)
    {
        string wav = Path.Combine(dir, "saved-ramp.wav");
        var ramp = new float[4800];
        for (int i = 0; i < ramp.Length; i++) ramp[i] = 0.5f * i / ramp.Length;
        File.WriteAllBytes(wav, SampleWav.Write(ramp, Sr));
        string file = Path.Combine(dir, "sampled" + Nota.Scripting.Library.DeviceLibrary.Extension);
        string fp;
        {
            var (e, track, service) = Make(dir, Path.Combine(dir, "lib-saved"));
            using var _ = e;
            service.Apply(track.Id, Dev, Inst("    process() { return note.gate * s.play(1, 1); },", "const s = sample();").Replace("kind: \"instrument\",", "kind: \"instrument\", name: \"Sampled\","));
            service.LoadSample(track.Id, 1, wav);
            fp = e.CustomDevices.GetSampleFingerprint(track.Id, Dev, 1);
            var saved = service.Save(track.Id, Dev, 0);
            var kept = saved is null ? null : service.SavedLibrary!.Find(saved.Id);
            yield return (kept?.Samples is ["", var s1] && s1 == fp, $"Save names an instrument's samples by slot ({string.Join(",", kept?.Samples ?? [])})");
            yield return (service.Export(saved!.Id, file) is null && File.ReadAllText(file).Contains("\"sampleData\"", StringComparison.Ordinal),
                "Export carries the samples' audio");
        }
        {
            var (e, track, service) = Make(dir, Path.Combine(dir, "lib-saved-other"));
            using var _ = e;
            var (imported, error) = service.Import(file);
            bool loaded = imported is not null && service.Load(track.Id, Dev, 0, imported.Id);
            yield return (error is null && loaded && e.CustomDevices.GetSampleFingerprint(track.Id, Dev, 1) == fp && service.SampleSeconds(track.Id, 1) is > 0.09,
                $"an imported instrument comes with its samples in their slots {error}");
        }
    }

    private static IEnumerable<(bool, string)> WrongKind(string dir)
    {
        var (e, track, service) = Make(dir);
        using var _ = e;
        int fx = track.Devices.AddAudioEffectIndex(28);
        string script = Inst("    process() { return note.gate; },");
        var compiled = DspCompiler.Compile(script, service.InstrumentLibrary);
        string before = e.CustomDevices.GetFingerprint(track.Id, fx);
        yield return (compiled.Ok && e.CustomDevices.SetProgram(track.Id, fx, compiled.Bytes) is not null
                && e.CustomDevices.GetFingerprint(track.Id, fx) == before,
            "the engine refuses an instrument's program on an audio effect");
        var problems = ((Nota.Application.ICustomDeviceEditing)service).Apply(track.Id, fx, script, true, 0);
        yield return (problems.Count == 1 && problems[0].Text.Contains("audio effect"),
            $"and the editor is told why: {problems.FirstOrDefault()?.Text}");
    }

    private static IEnumerable<(bool, string)> NotInRacks()
    {
        using var e = new Nota.Engine.Engine();
        var rack = e.Tracks.AddInstrument(InstrumentKind.InstrumentRack).Rack;
        int c = rack.AddChain((int)InstrumentKind.Custom);
        yield return (c < 0 || rack.GetChainInstrumentKind(c) != (int)InstrumentKind.Custom,
            "an Instrument Rack chain never holds a Custom instrument");
        int other = rack.AddChain((int)InstrumentKind.Synth);
        yield return (other >= 0 && !rack.SetChainInstrument(other, (int)InstrumentKind.Custom),
            "and a chain's instrument cannot be swapped for one");
        var custom = e.Tracks.AddInstrument(InstrumentKind.Custom);
        yield return (custom.Devices.GroupDevices(-1, 0, true, -1, 0) == (int)GroupRefusal.InstrumentCantNest
                && custom.Devices.InstrumentKind == (int)InstrumentKind.Custom,
            "nor is one grouped into an Instrument Rack: the track keeps it");
    }
}
