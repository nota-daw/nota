// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Custom MIDI effects (specs/127, delivery step 5, T107–T109): event records in the compiler
// (reading a note, a copy with changes, noteOn / noteOff, beats(), and what is refused), then
// scripts running on a synth track — a note delayed by an eighth lands on its sample, a held
// note is released when another script is applied, parameters carry over by id, and Apply is
// one undo step. Runs as part of `--custom-devices`.

using Nota.Engine;
using Nota.Scripting.Devices;
using Nota.Scripting.Dsp;
using Nota.Scripting.Trust;

namespace Nota.SmokeTest;

internal static class CustomMidiDeviceTests
{
    private const int Sr = 48000;
    private const int Chain = CustomDeviceService.MidiChain;

    public static IEnumerable<(bool, string)> Run(string dir)
    {
        foreach (var r in Compiler()) yield return r;
        foreach (var r in Running(dir)) yield return r;
        foreach (var r in Swap(dir)) yield return r;
        foreach (var r in Preset(dir)) yield return r;
    }

    // A MIDI preset carries its script: another Nota with no script library gets the effect,
    // not a pass-through.
    private static IEnumerable<(bool, string)> Preset(string dir)
    {
        string folder = Path.Combine(dir, "presets-midi");
        string program;
        {
            var (e, t, m) = Make();
            using var _ = e;
            var svc = new CustomDeviceService(e.CustomDevices, e.Tracks, new TrustStore(Path.Combine(dir, "trust-midi-preset")), Path.Combine(dir, "lib-midi-preset"));
            svc.Apply(t, m, Midi("  onNote(n) { send({ ...n, pitch: n.pitch + 7 }); },"), checkpoint: false, chain: Chain);
            program = e.CustomDevices.GetFingerprint(t, m, chain: Chain);
            var store = new Nota.Infrastructure.PresetStore(e.Tracks, e.History, new Nota.Application.Samples.SampleProvenance(e.Tracks), e.Audio)
            {
                CustomDevices = svc,
            };
            yield return (store.Save(e.Tracks.FindById(t)!, PresetSurfaceKind.MidiEffect, m, "Fifth up", folder),
                "a Custom MIDI effect saves as a preset");
        }
        {
            using var e = new Nota.Engine.Engine();
            var track = e.Tracks.AddInstrument(InstrumentKind.VoltSynth);
            var svc = new CustomDeviceService(e.CustomDevices, e.Tracks, new TrustStore(Path.Combine(dir, "trust-midi-preset")));
            var store = new Nota.Infrastructure.PresetStore(e.Tracks, e.History, new Nota.Application.Samples.SampleProvenance(e.Tracks), e.Audio)
            {
                CustomDevices = svc,
            };
            var file = Directory.EnumerateFiles(folder, "*" + Nota.Infrastructure.PresetService.Extension, SearchOption.AllDirectories).FirstOrDefault();
            string error = file is null ? "no preset file" : store.ApplyFromFile(file, track.Id);
            e.RenderOffline(new float[256], 128, Sr);
            int m = track.Devices.MidiEffectCount - 1;
            yield return (error == "" && m >= 0 && e.CustomDevices.GetFingerprint(track.Id, m, running: true, chain: Chain) == program,
                $"and the preset gives another Nota its script, not a pass-through {error}");
        }
    }

    private static DspIntrinsics? _lib;
    private static DspIntrinsics Lib()
    {
        if (_lib is null)
        {
            using var e = new Nota.Engine.Engine();
            _lib = DspIntrinsics.FromJson(e.CustomDevices.IntrinsicsJson(1));
        }
        return _lib;
    }

    private static string Midi(string parts, string extra = "", string parms = "") =>
        $$"""
        {{extra}}
        export default device({
          kind: "midi",
          params: { {{parms}} },
        {{parts}}
        });
        """;

    // T109: event records compile to ldev / send and the engine accepts them; misuse is refused.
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
        yield return (Accepts(CustomDeviceService.MidiStarterScript, out var w0) && DspCompiler.IsMidi(CustomDeviceService.MidiStarterScript),
            $"the MIDI starter script compiles and the engine accepts it {w0}");
        (string Source, string What)[] accepted =
        [
            (Midi("  onNote(n) { send(n); },\n  onNoteOff(n) { send(n); },"), "a pass-through with both entries"),
            (Midi("  onNote(n) {\n    const up = { ...n, pitch: quantize(n.pitch + 4, 0, 0) };\n    send(up);\n    send({ ...up, at: up.at + beats(1) });\n  },"),
                "a copy kept in a local, and a copy of that copy"),
            (Midi("  onTick(t) { if (counter(4) == 0) send(noteOn(36, 0.8, 0)); },\n  onNote(n) { if (random() < 0.5) send(n); },"),
                "onTick with noteOn, onNote with random()"),
            (Midi("  onNoteOff(n) { send(noteOff(n.pitch, ms(10))); },"), "noteOff with a delay in samples"),
            (Midi("  onTick(t) { play(60); play(64); },", "function play(p) { const m = noteOn(p, 0.8, 0); send(m); }"),
                "a helper with its own note record, called twice"),
            (Midi("  onNote(n) { play(n.pitch); },", "function play(p) { const n = noteOn(p, 0.8, 0); send(n); }"),
                "a helper whose own record has its caller's name"),
        ];
        foreach (var (source, what) in accepted)
            yield return (Accepts(source, out var why), $"{what} compiles and loads {why}");

        (string Source, string Message)[] refusals =
        [
            (Midi("  onCC(c) { },"), "Controllers do not reach MIDI effects yet: onCC is not available in this version."),
            (Midi("  process(l, r) { return l; },"), "process belongs to audio effects; a MIDI effect has onNote(n), onNoteOff(n) and onTick(t)."),
            (Midi("  onNote(n) { send({ ...n, channel: 2 }); },"), "A note's channel is read only."),
            (Midi("  onNote(n) { n.pitch = 60; send(n); },"), "A note's parts are read only; send a copy: send({ ...n, pitch: … })."),
            (Midi("  onNote(n) { send({ pitch: 60 }); },"), "Objects cannot be created in a device."),
            (Midi("  onNote(n) { send(n.colour); },"), "A note has pitch, velocity, channel, at and id, not \"colour\"."),
            (Midi("  onTick(t) { send(t); },"), "A tick is not a note: send noteOn(pitch, velocity, at)."),
            ("export default device({ kind: \"audio\", process(l, r) { send(l); return l; } });", "send() is only available in a MIDI effect."),
            ("export default device({ kind: \"instrument\" });", "An instrument plays a voice: voice: { process() { … } }."),
        ];
        foreach (var (source, message) in refusals)
        {
            var r = DspCompiler.Compile(source, lib);
            var first = r.Errors.FirstOrDefault();
            yield return (!r.Ok && first?.Message == message, $"refused with \"{message}\" (got {first})");
        }
    }

    private static (Nota.Engine.Engine E, int T, int M) Make(int noteBeats = 1)
    {
        var e = new Nota.Engine.Engine();
        e.Transport.SetBpm(120);
        var track = e.Tracks.AddInstrument(InstrumentKind.VoltSynth);
        int m = track.Devices.AddMidiEffect(CustomDeviceService.MidiKind);
        int clip = track.Clips.AddMidi(0, 8);
        track.Clips.SetNotes(clip, [new MidiNote(60, 0, noteBeats, .8f)]);
        e.RenderOffline(new float[256], 128, Sr);
        return (e, track.Id, m);
    }

    private static float[] Render(Nota.Engine.Engine e, int frames, Action<int>? beforeBlock = null)
    {
        e.Transport.Seek(0);
        e.Transport.Play();
        var left = new float[frames];
        var buf = new float[512 * 2];
        for (int blk = 0; blk * 512 < frames; blk++)
        {
            beforeBlock?.Invoke(blk);
            e.RenderOffline(buf, 512, Sr);
            for (int i = 0; i < 512 && blk * 512 + i < frames; i++) left[blk * 512 + i] = buf[2 * i];
        }
        e.Transport.Stop();
        return left;
    }

    private static int Onset(float[] x)
    {
        for (int i = 0; i < x.Length; i++) if (Math.Abs(x[i]) > 1e-4f) return i;
        return -1;
    }

    private static double Rms(float[] x, int from, int count)
    {
        double s = 0;
        for (int i = from; i < from + count; i++) s += x[i] * x[i];
        return Math.Sqrt(s / count);
    }

    // T107: an eighth note at 120 BPM is 0.25 s… here a quarter of a beat, 0.125 s = 6000
    // samples: the delayed note starts on that sample; the fifth echo plays at half velocity.
    private static IEnumerable<(bool, string)> Running(string dir)
    {
        var (e, t, m) = Make();
        using var _ = e;
        var svc = new CustomDeviceService(e.CustomDevices, e.Tracks, new TrustStore(Path.Combine(dir, "trust-midi")));
        int dry = Onset(Render(e, Sr));
        yield return (e.CustomDevices.EnumerateDevices().Contains((t, m, Chain)) && dry >= 0 && dry < 64,
            $"a Custom MIDI effect is found on the MIDI chain and with no script the note plays at once (onset {dry})");

        var late = svc.Apply(t, m, Midi("  onNote(n) { send({ ...n, at: n.at + beats(0.25) }); },"), checkpoint: false, chain: Chain);
        var x = Render(e, Sr);
        int onset = Onset(x);
        yield return (late.Ok && onset >= 6000 && onset < 6000 + 64 && Rms(x, 0, 5990) == 0,
            $"a note sent a quarter beat late starts 0.125 s × 48 kHz = 6000 samples in (onset {onset}{(late.Ok ? "" : ", " + late.Errors[0])})");

        var fifth = svc.Apply(t, m, CustomDeviceService.MidiStarterScript, checkpoint: false, chain: Chain);
        var both = Render(e, Sr);
        var only = svc.Apply(t, m, Midi("  onNote(n) { send(n); },"), checkpoint: false, chain: Chain);
        var one = Render(e, Sr);
        // Until the echo starts the two renders are the same; after it the starter's is louder.
        double before = 0;
        for (int i = 0; i < 11900; i++) before = Math.Max(before, Math.Abs(both[i] - one[i]));
        double gain = Rms(both, 13000, 8000) / Math.Max(1e-9, Rms(one, 13000, 8000));
        yield return (fifth.Ok && only.Ok && before < 1e-6 && gain > 1.05,
            $"the starter plays each note, then a fifth above an eighth later (same until then: {before:E1}; louder after: ×{gain:F2})");

        e.Tracks.FindById(t)!.Devices.SetMidiEffectBypassed(m, true);
        int bypassed = Onset(Render(e, Sr));
        e.Tracks.FindById(t)!.Devices.SetMidiEffectBypassed(m, false);
        yield return (bypassed >= 0 && bypassed < 64, $"a bypassed Custom MIDI effect passes notes through (onset {bypassed})");

        bool wrong = !svc.Apply(t, m, CustomDeviceService.StarterScript, checkpoint: false, chain: Chain).Ok;
        yield return (wrong, "an audio script is refused on a MIDI effect");
    }

    // T108: a script applied while a note is held releases that note; parameters carry over by
    // id; Apply on the MIDI chain is one undo step.
    private static IEnumerable<(bool, string)> Swap(string dir)
    {
        var (e, t, m) = Make(noteBeats: 6);
        using var _ = e;
        var svc = new CustomDeviceService(e.CustomDevices, e.Tracks, new TrustStore(Path.Combine(dir, "trust-midi-swap")));
        string pass = Midi("  onNote(n) { send({ ...n, pitch: n.pitch + shift }); },", parms: "shift: int(0, -12, 12)");
        string drop = Midi("  onNote(n) { if (shift > 100) send(n); },", parms: "shift: int(0, -12, 12)");
        svc.Apply(t, m, pass, checkpoint: false, chain: Chain);
        var held = Render(e, 2 * Sr);
        const int SwapBlock = 20; // ~0.21 s in, while the note is held
        var swapped = Render(e, 2 * Sr, blk => { if (blk == SwapBlock) svc.Apply(t, m, drop, checkpoint: false, chain: Chain); });
        double tailHeld = Rms(held, 3 * Sr / 2, Sr / 2), tailSwapped = Rms(swapped, 3 * Sr / 2, Sr / 2);
        yield return (tailHeld > 0.01 && tailSwapped < 0.02 * tailHeld,
            $"a note held across Apply is released by the new script (tail {tailSwapped:E1} against {tailHeld:E1} held)");

        svc.Apply(t, m, pass, checkpoint: false, chain: Chain);
        e.Tracks.FindById(t)!.Devices.SetMidiEffectParameter(m, 0, 0.75f);
        double set = e.CustomDevices.GetParamDisplay(t, m, 0, Chain);
        var next = svc.Apply(t, m, drop, checkpoint: false, chain: Chain);
        double kept = e.CustomDevices.GetParamDisplay(t, m, 0, Chain);
        yield return (next.Ok && Math.Abs(set - 6) < 0.5 && Math.Abs(kept - set) < 1e-6,
            $"a parameter keeps its value when the script changes ({set:F1} → {kept:F1})");

        var a = svc.Apply(t, m, pass, chain: Chain);
        var b = svc.Apply(t, m, drop, chain: Chain);
        bool undone = e.History.Undo();
        bool asks = e.CustomDevices.GetFingerprint(t, m, chain: Chain) == a.Fingerprint;
        svc.Sync();
        yield return (a.Ok && b.Ok && undone && asks && svc.SourceOf(t, m, Chain) == pass,
            $"undo brings back the earlier MIDI script (undone {undone}, asks {asks})");
    }
}
