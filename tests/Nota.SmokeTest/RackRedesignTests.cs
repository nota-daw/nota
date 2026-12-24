// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Racks redesign (specs/040-racks-redesign): what the reworked rack engine must keep and add.
// - v8 compatibility: rack blobs saved before the change (Fixtures/racks-v8) load into the
//   same settings, and the Audio Effect Rack renders the same samples (FR-029, SC-004).
//   The Instrument Rack is compared by its settings, not its audio: the built-in synths
//   free-run their oscillators, so two renders of the same notes never match sample for sample.
// - mapping rules, the selector as a macro target, the key-parameter table.
// Fixtures are written once, on the engine from before the change:
//   `dotnet run --project tests/Nota.SmokeTest -- --rack-fixtures`.
// Also runnable alone: `dotnet run --project tests/Nota.SmokeTest -- --racks`.

using System.Globalization;
using System.Text;
using Nota.Application;
using Nota.Engine;
using Nota.Infrastructure;
using Nota.Presentation;

namespace Nota.SmokeTest;

internal static class RackRedesignTests
{
    private const int Rate = 48000, Block = 512, EffectFrames = 24 * Block; // ~0.26 s of audio
    private const int Synth = 0, Physical = 2, Volt = 6, Pentad = 14;  // instrument kinds
    private const int Eq3 = 16, Reverb = 2, Utility = 4, EffectRackKind = 5; // device kinds
    private const int RackControl = -3, Selector = 0;                    // NOTA_RACK_CONTROL target

    /// <summary>The smoke-test sections, in run order.</summary>
    public static IEnumerable<(string title, Func<IEnumerable<(bool ok, string label)>> run)> Sections()
    {
        yield return ("racks: v8 compatibility", V8Compatibility);
        yield return ("racks: instrument mono/glide", MonoGlide);
        yield return ("racks: duplicate chain", DuplicateChain);
        yield return ("racks: edits keep playing state", EditsKeepState);
        yield return ("racks: mapping rules", MappingRules);
        yield return ("racks: macro curves and ranges", CurvesAndRanges);
        yield return ("racks: audio rack select", AudioSelect);
        yield return ("racks: key params table", KeyParamsTable);
    }

    // ---- fixtures -------------------------------------------------------------------

    private static string FixtureDir()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "Nota.sln"))) d = d.Parent;
        if (d is null) throw new InvalidOperationException("repo root not found");
        return Path.Combine(d.FullName, "tests", "Nota.SmokeTest", "Fixtures", "racks-v8");
    }

    /// <summary>Writes the v8 fixtures. Run on the engine from before the racks redesign only.</summary>
    public static void WriteFixtures()
    {
        string dir = FixtureDir();
        Directory.CreateDirectory(dir);

        using (var e = new Nota.Engine.Engine())
        {
            var t = BuildInstrumentRack(e);
            File.WriteAllBytes(Path.Combine(dir, "instrument.bin"), t.Devices.GetPluginState(-1));
            File.WriteAllText(Path.Combine(dir, "instrument.txt"), DumpInstrumentRack(t));
        }

        string wav = ToneFile();
        using (var e = new Nota.Engine.Engine())
        {
            var (t, d) = BuildEffectRack(e, wav);
            File.WriteAllBytes(Path.Combine(dir, "effect.bin"), t.Devices.GetPluginState(d));
            File.WriteAllText(Path.Combine(dir, "effect.txt"), DumpEffectRack(t, d));
            File.WriteAllBytes(Path.Combine(dir, "effect.f32"), FloatsToBytes(RenderEffect(e)));
        }
        Console.WriteLine($"rack fixtures written to {dir}");
    }

    // Three chains with zones, devices, names and mix; four macros, one of them with two
    // targets on different curves (the "Mixed" case), one inverted range; glide set.
    private static Track BuildInstrumentRack(Nota.Engine.Engine e)
    {
        var t = e.Tracks.AddInstrument(InstrumentKind.InstrumentRack);
        var ir = t.Rack;
        while (ir.ChainCount > 0) ir.RemoveChain(0);
        int a = ir.AddChain(Synth), b = ir.AddChain(Physical), c = ir.AddChain(Volt);
        ir.SetChainZone(a, 0, 70, 0, 127);
        ir.SetChainZone(b, 58, 127, 0, 127);
        ir.SetChainZone(c, 36, 84, 96, 127);
        ir.SetChainName(a, "Low");
        ir.SetChainName(c, "Hard hits");
        ir.SetChainGain(a, 0.8f);
        ir.SetChainPan(b, 0.2f);
        ir.SetChainPan(c, -0.15f);
        ir.SetChainMute(b, true);
        ir.SetChainSolo(c, true);
        ir.SetChainInstrumentParameter(a, 0, 0.62f);
        int eq = ir.AddChainDevice(a, Eq3);
        ir.SetChainDeviceParameter(a, eq, 0, 3.5f);
        ir.AddChainDevice(c, Reverb);

        ir.SetMacroName(0, "Bright");
        ir.SetMacroName(1, "Space");
        ir.SetMacro(0, 0.6f);
        ir.SetMacro(1, 0.35f);
        ir.SetMacro(3, 0.25f);
        int m0 = ir.AddMacroMapping(0, a, -1, 0, 0.3f, 0.9f);
        int m1 = ir.AddMacroMapping(0, b, -1, 1, 0.2f, 0.8f);
        ir.SetMappingCurve(m0, 0);   // Lin
        ir.SetMappingCurve(m1, 2);   // Log: macro 1 is "Mixed"
        int m2 = ir.AddMacroMapping(1, c, 0, 0, 0.6f, 0.0f); // inverted
        ir.SetMappingCurve(m2, 1);   // Exp
        int m3 = ir.AddMacroMapping(3, a, 0, 0, -6f, 6f);
        ir.SetMappingCurve(m3, 3);   // S
        ir.Volume = 0.8f;
        ir.Glide = 0.3f;
        return t;
    }

    // Select mode, two deterministic chains (Utility gain, EQ-3), select ranges that overlap
    // around the selector, dry/wet, latency compensation, one macro target.
    private static (Track t, int d) BuildEffectRack(Nota.Engine.Engine e, string wav)
    {
        var t = e.Tracks.AddAudio();
        t.Clips.AddAudio(wav, 0);
        int d = t.Devices.AddAudioEffectIndex(EffectRackKind);
        var er = t.Devices.EffectRackAt(d);
        while (er.ChainCount > 0) er.RemoveChain(0);
        int a = er.AddChain(-1), b = er.AddChain(-1);
        int u = er.AddAudioEffect(a, Utility);
        er.SetChainDeviceParameter(a, u, 0, -6f);
        int q = er.AddAudioEffect(b, Eq3);
        er.SetChainDeviceParameter(b, q, 0, 6f);
        er.SetChainZone(a, 0, 63);
        er.SetChainZone(b, 30, 127);
        er.SetChainGain(b, 0.7f);
        er.SetChainPan(a, -0.3f);
        er.Mode = 2;
        er.ChainSelect = 0.3f;
        er.DryWet = 0.7f;
        er.PdcEnabled = true;
        er.Volume = 0.9f;
        er.SetMacroName(0, "Tone");
        er.SetMacro(0, 0.4f);
        int m = er.AddMacroMapping(0, b, q, 2, -12f, 12f);
        er.SetMappingCurve(m, 3);
        return (t, d);
    }

    private static string ToneFile()
    {
        string path = Path.Combine(Path.GetTempPath(), "nota-rack-fixture-tones.wav");
        WavWriter.WriteTones(path, 2.0, new[] { 110.0, 880.0, 5000.0 }, 0.2, Rate);
        return path;
    }

    private static float[] RenderEffect(Nota.Engine.Engine e)
    {
        var all = new float[EffectFrames * 2];
        var buf = new float[Block * 2];
        e.Transport.Seek(0);
        e.Transport.Play();
        for (int done = 0; done < EffectFrames; done += Block)
        {
            int n = Math.Min(Block, EffectFrames - done);
            e.RenderOffline(buf, n, Rate);
            Array.Copy(buf, 0, all, done * 2, n * 2);
        }
        e.Transport.Stop();
        return all;
    }

    // ---- settings dumps (the comparison key for v8 loads) ----------------------------

    private static string F(float v) => v.ToString("0.#####", CultureInfo.InvariantCulture);

    public static string DumpInstrumentRack(Track t)
    {
        var ir = t.Rack;
        var s = new StringBuilder();
        int n = ir.ChainCount;
        s.Append($"chains {n}").Append('\n');
        for (int c = 0; c < n; c++)
        {
            ir.GetChainZone(c, out int kl, out int kh, out int vl, out int vh);
            s.Append($"chain {c} name='{ir.GetChainName(c)}' inst={ir.GetChainInstrumentKind(c)} " +
                         $"gain={F(ir.GetChainGain(c))} pan={F(ir.GetChainPan(c))} mute={ir.IsChainMuted(c)} " +
                         $"solo={ir.IsChainSoloed(c)} keys={kl}-{kh} vel={vl}-{vh}").Append('\n');
            int ip = Math.Min(8, ir.GetChainInstrumentParameterCount(c));
            for (int p = 0; p < ip; p++) s.Append($"  inst p{p}={F(ir.GetChainInstrumentParameter(c, p))}").Append('\n');
            for (int d = 0; d < ir.GetChainDeviceCount(c); d++)
            {
                s.Append($"  dev {d} kind={ir.GetChainDeviceBuiltinKind(c, d)}");
                for (int p = 0; p < ir.GetChainDeviceParameterCount(c, d); p++)
                    if (ir.GetChainDeviceParameterName(c, d, p) != "View")   // the card size (#531) is editor state, not a setting
                        s.Append(' ').Append(F(ir.GetChainDeviceParameter(c, d, p)));
                s.Append('\n');
            }
        }
        for (int m = 0; m < 8; m++) s.Append($"macro {m} '{ir.GetMacroName(m)}' {F(ir.GetMacro(m))}").Append('\n');
        for (int i = 0; i < ir.MappingCount; i++)
            if (ir.TryGetMapping(i, out var mm))
                s.Append($"map {i} m{mm.Macro} c{mm.Chain} d{mm.Device} p{mm.Parameter} {F(mm.RangeMin)}..{F(mm.RangeMax)} curve={ir.GetMappingCurve(i)}").Append('\n');
        s.Append($"volume {F(ir.Volume)} glide {F(ir.Glide)}").Append('\n');
        return s.ToString();
    }

    public static string DumpEffectRack(Track t, int d)
    {
        var er = t.Devices.EffectRackAt(d);
        var s = new StringBuilder();
        int n = er.ChainCount;
        s.Append($"chains {n}").Append('\n');
        for (int c = 0; c < n; c++)
        {
            er.GetChainZone(c, out int lo, out int hi);
            s.Append($"chain {c} gain={F(er.GetChainGain(c))} pan={F(er.GetChainPan(c))} " +
                         $"mute={er.IsChainMuted(c)} solo={er.IsChainSoloed(c)} select={lo}-{hi}").Append('\n');
            for (int k = 0; k < er.GetChainDeviceCount(c); k++)
            {
                s.Append($"  dev {k} kind={er.GetChainDeviceBuiltinKind(c, k)}");
                for (int p = 0; p < er.GetChainDeviceParameterCount(c, k); p++)
                    if (er.GetChainDeviceParameterName(c, k, p) != "View")   // the card size (#531) is editor state, not a setting
                        s.Append(' ').Append(F(er.GetChainDeviceParameter(c, k, p)));
                s.Append('\n');
            }
        }
        for (int m = 0; m < 8; m++) s.Append($"macro {m} '{er.GetMacroName(m)}' {F(er.GetMacro(m))}").Append('\n');
        for (int i = 0; i < er.MappingCount; i++)
            if (er.TryGetMapping(i, out var mm))
                s.Append($"map {i} m{mm.Macro} c{mm.Chain} d{mm.Device} p{mm.Parameter} {F(mm.RangeMin)}..{F(mm.RangeMax)} curve={er.GetMappingCurve(i)}").Append('\n');
        s.Append($"mode {er.Mode} select {F(er.ChainSelect)} drywet {F(er.DryWet)} " +
                     $"pdc {er.PdcEnabled} volume {F(er.Volume)}").Append('\n');
        return s.ToString();
    }

    private static byte[] FloatsToBytes(float[] f)
    {
        var b = new byte[f.Length * 4];
        Buffer.BlockCopy(f, 0, b, 0, b.Length);
        return b;
    }

    private static float[] BytesToFloats(byte[] b)
    {
        var f = new float[b.Length / 4];
        Buffer.BlockCopy(b, 0, f, 0, f.Length * 4);
        return f;
    }

    // ---- sections -------------------------------------------------------------------

    private static IEnumerable<(bool, string)> V8Compatibility()
    {
        string dir = FixtureDir();
        if (!File.Exists(Path.Combine(dir, "instrument.bin")))
        {
            yield return (false, $"v8 fixtures missing in {dir}");
            yield break;
        }

        using (var e = new Nota.Engine.Engine())
        {
            var t = e.Tracks.AddInstrument(InstrumentKind.InstrumentRack);
            t.Devices.SetPluginState(-1, File.ReadAllBytes(Path.Combine(dir, "instrument.bin")));
            string want = File.ReadAllText(Path.Combine(dir, "instrument.txt")).ReplaceLineEndings("\n"), got = DumpInstrumentRack(t);
            yield return (got == want, "v8 Instrument Rack blob loads with every setting (zones, mix, macros, per-target curves, glide)"
                                       + (got == want ? "" : $"\n--- want\n{want}--- got\n{got}"));
        }

        using (var e = new Nota.Engine.Engine())
        {
            var t = e.Tracks.AddAudio();
            t.Clips.AddAudio(ToneFile(), 0);
            int d = t.Devices.AddAudioEffectIndex(EffectRackKind);
            t.Devices.SetPluginState(d, File.ReadAllBytes(Path.Combine(dir, "effect.bin")));
            string want = File.ReadAllText(Path.Combine(dir, "effect.txt")).ReplaceLineEndings("\n"), got = DumpEffectRack(t, d);
            yield return (got == want, "v8 Audio Effect Rack blob loads with every setting (Select mode, select ranges, dry/wet, PDC)"
                                       + (got == want ? "" : $"\n--- want\n{want}--- got\n{got}"));
            var refAudio = BytesToFloats(File.ReadAllBytes(Path.Combine(dir, "effect.f32")));
            var audio = RenderEffect(e);
            double maxDiff = 0, peak = 0;
            for (int i = 0; i < Math.Min(audio.Length, refAudio.Length); i++)
            {
                maxDiff = Math.Max(maxDiff, Math.Abs(audio[i] - refAudio[i]));
                peak = Math.Max(peak, Math.Abs(refAudio[i]));
            }
            yield return (audio.Length == refAudio.Length && peak > 0.01 && maxDiff < 1e-5,
                string.Create(CultureInfo.InvariantCulture, $"v8 Audio Effect Rack renders the same samples as before (max diff {maxDiff:E1}, peak {peak:F3})"));
        }
    }

    private static bool Near(float a, float b) => Math.Abs(a - b) < 1e-4f;

    private static IEnumerable<(bool, string)> MappingRules()
    {
        using var e = new Nota.Engine.Engine();

        // One macro per target: mapping a mapped parameter again moves it, range kept.
        var t = e.Tracks.AddInstrument(InstrumentKind.InstrumentRack);
        var ir = t.Rack;
        while (ir.ChainCount > 0) ir.RemoveChain(0);
        int a = ir.AddChain(Synth), b = ir.AddChain(Physical);
        int m = ir.AddMacroMapping(0, a, -1, 5, 0.2f, 0.7f);
        int again = ir.AddMacroMapping(3, a, -1, 5, 0f, 1f);
        ir.TryGetMapping(again, out var moved);
        yield return (again == m && ir.MappingCount == 1 && moved.Macro == 3 && Near(moved.RangeMin, 0.2f) && Near(moved.RangeMax, 0.7f),
            $"mapping a mapped parameter moves it to the new macro and keeps its range ({ir.MappingCount} mapping, macro {moved.Macro})");
        yield return (e.History.Undo() && ir.TryGetMapping(0, out var back) && back.Macro == 0, "moving a mapping to another macro is one undo step");

        // Deleting a chain drops its mappings and re-indexes the rest.
        ir.AddMacroMapping(1, b, -1, 0, 0f, 1f);
        ir.RemoveChain(a);
        ir.TryGetMapping(0, out var left);
        yield return (ir.MappingCount == 1 && left.Chain == 0 && left.Macro == 1,
            $"deleting a chain drops its mappings and shifts the others ({ir.MappingCount} left, on chain {left.Chain})");

        // The selector as a macro target (Audio Effect Rack): the chain argument is ignored.
        var at = e.Tracks.AddAudio();
        int d = at.Devices.AddAudioEffectIndex(EffectRackKind);
        var er = at.Devices.EffectRackAt(d);
        while (er.ChainCount < 2) er.AddChain(-1);
        int sm = er.AddMacroMapping(1, 99, RackControl, Selector, 0.2f, 0.8f);
        er.SetMacro(1, 1f);
        float hi = er.ChainSelect;
        er.SetMacro(1, 0f);
        float lo = er.ChainSelect;
        yield return (sm >= 0 && Near(hi, 0.8f) && Near(lo, 0.2f),
            string.Create(CultureInfo.InvariantCulture, $"a macro mapped to the selector drives it over its range ({lo:0.##}–{hi:0.##})"));
        er.RemoveChain(0);
        yield return (er.MappingCount == 1, "the selector mapping survives deleting a chain");

        // Mappings, the selector target and curves survive the blob (v9 round trip).
        er.SetMappingCurve(sm, 2);
        string before = DumpEffectRack(at, d);
        var at2 = e.Tracks.AddAudio();
        int d2 = at2.Devices.AddAudioEffectIndex(EffectRackKind);
        at2.Devices.SetPluginState(d2, at.Devices.GetPluginState(d));
        string after = DumpEffectRack(at2, d2);
        yield return (before == after, "a rack blob round-trips its selector mapping and curves" + (before == after ? "" : $"\n{before}\n{after}"));

        // A MIDI effect without a state blob reports none and refuses an empty one.
        var it = e.Tracks.AddInstrument();
        int arp = it.Devices.AddMidiEffect(0);
        yield return (it.Devices.GetMidiEffectState(arp).Length == 0 && !it.Devices.SetMidiEffectState(arp, Array.Empty<byte>(), true),
            "a params-only MIDI effect has no state blob");
    }

    private static IEnumerable<(bool, string)> KeyParamsTable()
    {
        using var e = new Nota.Engine.Engine();
        var t = e.Tracks.AddInstrument(InstrumentKind.InstrumentRack);
        var ir = t.Rack;
        while (ir.ChainCount > 0) ir.RemoveChain(0);

        foreach (int k in RackKeyParams.Kinds(RackDeviceFamily.Instrument))
        {
            int c = ir.AddChain(k);
            if (c < 0 || ir.GetChainInstrumentKind(c) != k) { yield return (false, $"instrument kind {k} can be a rack chain"); continue; }
            int n = ir.GetChainInstrumentParameterCount(c);
            yield return Check(RackDeviceFamily.Instrument, k, ir.GetChainInstrumentName(c), n, p => ir.GetChainInstrumentParameterName(c, p));
        }
        int host = ir.AddChain(Synth);
        foreach (int k in RackKeyParams.Kinds(RackDeviceFamily.AudioEffect))
        {
            int d = ir.AddChainDevice(host, k);
            if (d < 0) { yield return (false, $"audio effect kind {k} can be a chain device"); continue; }
            int n = ir.GetChainDeviceParameterCount(host, d);
            yield return Check(RackDeviceFamily.AudioEffect, k, ir.GetChainDeviceName(host, d), n, p => ir.GetChainDeviceParameterName(host, d, p));
        }
        var it = e.Tracks.AddInstrument();
        foreach (int k in RackKeyParams.Kinds(RackDeviceFamily.MidiEffect))
        {
            int m = it.Devices.AddMidiEffect(k);
            if (m < 0) { yield return (false, $"MIDI effect kind {k} exists"); continue; }
            int n = it.Devices.GetMidiEffectParameterCount(m);
            yield return Check(RackDeviceFamily.MidiEffect, k, it.Devices.GetMidiEffectName(m), n, p => it.Devices.GetMidiEffectParameterName(m, p));
        }

        // A kind without an entry (the Sampler) falls back to its first parameters.
        var fb = RackKeyParams.Resolve(RackDeviceFamily.Instrument, 1, 5, p => $"P{p}");
        yield return (fb.SequenceEqual(new[] { 0, 1, 2 }), "a kind without key params shows its first three");
    }

    // Every curated name is found on the device, and the picks are distinct and in range.
    private static (bool, string) Check(RackDeviceFamily f, int kind, string name, int count, Func<int, string> paramName)
    {
        var want = RackKeyParams.Names(f, kind);
        var got = RackKeyParams.Resolve(f, kind, count, paramName);
        var missing = want.Where(w => !Enumerable.Range(0, count).Any(p => string.Equals(paramName(p), w, StringComparison.OrdinalIgnoreCase))).ToList();
        bool ok = want.Count is > 0 and <= RackKeyParams.Max && missing.Count == 0 && got.Length == Math.Min(RackKeyParams.Max, count)
                  && got.Distinct().Count() == got.Length && got.All(p => p >= 0 && p < count);
        return (ok, $"{name}: key params {string.Join(", ", got.Select(paramName))}" + (missing.Count > 0 ? $" (missing: {string.Join(", ", missing)})" : ""));
    }

    // ---- mono / glide (US1) -----------------------------------------------------------

    private static float[] RenderFrames(Nota.Engine.Engine e, int frames)
    {
        var all = new float[frames * 2];
        var buf = new float[Block * 2];
        for (int done = 0; done < frames; done += Block)
        {
            int n = Math.Min(Block, frames - done);
            e.RenderOffline(buf, n, Rate);
            Array.Copy(buf, 0, all, done * 2, n * 2);
        }
        return all;
    }

    // Fundamental of the left channel by autocorrelation: the shortest lag within 90 % of the
    // best one (so a lag of two periods never wins), 60–600 Hz.
    private static double Pitch(float[] st, int from, int len)
    {
        int lo = Rate / 600, hi = Rate / 60;
        var x = new double[len];
        for (int i = 0; i < len; i++) x[i] = st[(from + i) * 2];
        var r = new double[hi + 1];
        double best = 0;
        for (int lag = lo; lag <= hi; lag++)
        {
            double sum = 0, e0 = 0, e1 = 0;
            for (int i = 0; i + lag < len; i++) { sum += x[i] * x[i + lag]; e0 += x[i] * x[i]; e1 += x[i + lag] * x[i + lag]; }
            r[lag] = e0 > 0 && e1 > 0 ? sum / Math.Sqrt(e0 * e1) : 0;
            best = Math.Max(best, r[lag]);
        }
        for (int lag = lo; lag <= hi; lag++)
            if (r[lag] >= 0.9 * best && (lag == lo || r[lag] >= r[lag - 1]) && (lag == hi || r[lag] >= r[lag + 1])) return (double)Rate / lag;
        return 0;
    }

    private static double Hz(int note) => 440.0 * Math.Pow(2, (note - 69) / 12.0);

    private static int Held(Track t, int c, out string list)
    {
        var buf = new int[16];
        int n = t.Rack.ReadChainInstrumentHeldNotes(c, buf);
        list = string.Join(",", buf.Take(Math.Max(0, n)));
        return n;
    }

    private static Track PentadRack(Nota.Engine.Engine e)
    {
        var t = e.Tracks.AddInstrument(InstrumentKind.InstrumentRack);
        var ir = t.Rack;
        while (ir.ChainCount > 0) ir.RemoveChain(0);
        int c = ir.AddChain(Pentad);
        for (int p = 0; p < ir.GetChainInstrumentParameterCount(c); p++)
        {
            string n = ir.GetChainInstrumentParameterName(c, p);
            if (n == "Amp-Env Release" || n == "Amp-Env Attack") ir.SetChainInstrumentParameter(c, p, 0f);
            if (n == "Glide Time") ir.SetChainInstrumentParameter(c, p, 0f); // the rack glides, not Pentad
        }
        return t;
    }

    private static IEnumerable<(bool, string)> MonoGlide()
    {
        string F2(double v) => v.ToString("0.#", CultureInfo.InvariantCulture);
        using (var e = new Nota.Engine.Engine())
        {
            var t = PentadRack(e);
            e.Midi.NoteOn(t, 48, 0.8f);
            e.Midi.NoteOn(t, 60, 0.8f);
            RenderFrames(e, Block * 4);
            int poly = Held(t, 0, out var pl);
            e.Midi.NoteOff(t, 48); e.Midi.NoteOff(t, 60);
            RenderFrames(e, Block * 8);
            yield return (poly == 2 && !t.Rack.Mono, $"poly by default: both keys sound ({pl})");

            t.Rack.Mono = true;
            e.Midi.NoteOn(t, 48, 0.8f);
            RenderFrames(e, Block * 4);
            e.Midi.NoteOn(t, 60, 0.8f);
            RenderFrames(e, Block * 4);
            int mono = Held(t, 0, out var ml);
            yield return (t.Rack.Mono && mono == 1 && ml == "60", $"mono: the last key takes over ({ml})");
            e.Midi.NoteOff(t, 60);
            RenderFrames(e, Block * 4);
            int back = Held(t, 0, out var bl);
            yield return (back == 1 && bl == "48", $"mono: releasing it returns to the key still held ({bl})");
            e.Midi.NoteOff(t, 48);
            RenderFrames(e, Block * 8);
            yield return (Held(t, 0, out _) == 0, "mono: no note left hanging");
        }

        using (var e = new Nota.Engine.Engine())
        {
            var t = PentadRack(e);
            t.Rack.Mono = true;
            t.Rack.Glide = 0.6f; // 300 ms
            e.Midi.NoteOn(t, 48, 0.8f);
            RenderFrames(e, Rate / 4);
            e.Midi.NoteOn(t, 60, 0.8f);
            var a = RenderFrames(e, Rate / 2);
            double start = Pitch(a, 0, 2048), end = Pitch(a, Rate * 2 / 5, 2048);
            yield return (start > 0 && start < Hz(60) * 0.8 && Math.Abs(end - Hz(60)) < Hz(60) * 0.04,
                $"glide: the new note starts near the old pitch and arrives in time ({F2(start)} → {F2(end)} Hz, target {F2(Hz(60))})");
            e.Midi.NoteOff(t, 60); e.Midi.NoteOff(t, 48);
            RenderFrames(e, Block * 8);

            t.Rack.Glide = 0f;
            e.Midi.NoteOn(t, 48, 0.8f);
            RenderFrames(e, Rate / 4);
            e.Midi.NoteOn(t, 60, 0.8f);
            var b = RenderFrames(e, Rate / 10);
            double now = Pitch(b, 0, 2048);
            yield return (Math.Abs(now - Hz(60)) < Hz(60) * 0.04, $"no glide at 0 ms: the new note is in tune at once ({F2(now)} Hz)");
        }
    }

    private static IEnumerable<(bool, string)> DuplicateChain()
    {
        using var e = new Nota.Engine.Engine();
        var t = e.Tracks.AddInstrument(InstrumentKind.InstrumentRack);
        var ir = t.Rack;
        while (ir.ChainCount > 0) ir.RemoveChain(0);
        int a = ir.AddChain(Synth), b = ir.AddChain(Volt);
        ir.SetChainZone(a, 10, 70, 5, 120);
        ir.SetChainGain(a, 0.6f);
        ir.SetChainName(a, "Low");
        ir.SetChainInstrumentParameter(a, 5, 0.3f);
        int eq = ir.AddChainDevice(a, Eq3);
        ir.SetChainDeviceParameter(a, eq, 1, 0.37f);
        ir.AddMacroMapping(0, a, -1, 5, 0.1f, 0.9f);
        ir.AddMacroMapping(1, b, -1, 0, 0f, 1f);
        int d = ir.DuplicateChain(a);
        ir.GetChainZone(d, out int kl, out int kh, out int vl, out int vh);
        bool same = d == 1 && ir.ChainCount == 3 && ir.GetChainInstrumentKind(d) == Synth && ir.GetChainName(d) == "Low"
                    && kl == 10 && kh == 70 && vl == 5 && vh == 120 && Near(ir.GetChainGain(d), 0.6f)
                    && ir.GetChainDeviceCount(d) == 1 && Near(ir.GetChainDeviceParameter(d, 0, 1), ir.GetChainDeviceParameter(a, eq, 1))
                    && ir.GetChainInstrumentKind(2) == Volt;
        yield return (same, "duplicate chain: the copy sits after the original with its instrument, devices, zone and mix"
            + (same ? "" : $" [d={d} n={ir.ChainCount} kind={ir.GetChainInstrumentKind(d)} name='{ir.GetChainName(d)}' zone={kl}-{kh}/{vl}-{vh} gain={ir.GetChainGain(d)} devs={ir.GetChainDeviceCount(d)} eq={(ir.GetChainDeviceCount(d) > 0 ? ir.GetChainDeviceParameter(d, 0, 1) : -1)} k2={ir.GetChainInstrumentKind(2)}]"));
        int onCopy = 0, onVolt = 0;
        for (int i = 0; i < ir.MappingCount; i++)
            if (ir.TryGetMapping(i, out var m)) { if (m.Chain == d && m.Macro == 0) onCopy++; if (m.Chain == 2 && m.Macro == 1) onVolt++; }
        yield return (ir.MappingCount == 3 && onCopy == 1 && onVolt == 1, "duplicate chain: the copy gets the chain's mappings, later chains keep theirs");
        yield return (e.History.Undo() && ir.ChainCount == 2 && ir.MappingCount == 2, "duplicate chain is one undo step");
    }

    // ---- curves, inverted ranges (US2) -------------------------------------------------

    private static IEnumerable<(bool, string)> CurvesAndRanges()
    {
        using var e = new Nota.Engine.Engine();
        var t = e.Tracks.AddInstrument(InstrumentKind.InstrumentRack);
        var ir = t.Rack;
        while (ir.ChainCount > 0) ir.RemoveChain(0);
        int c = ir.AddChain(Synth);
        int a = ir.AddMacroMapping(0, c, -1, 5, 0f, 1f);
        int b = ir.AddMacroMapping(0, c, -1, 6, 0f, 1f);
        ir.SetMappingCurve(a, 1);
        ir.SetMappingCurve(b, 2);
        yield return (ir.GetMappingCurve(a) != ir.GetMappingCurve(b), "one macro can hold different curves per target (the Mixed case)");

        e.History.BeginGroup();
        ir.SetMappingCurve(a, 3);
        ir.SetMappingCurve(b, 3);
        e.History.EndGroup();
        yield return (ir.GetMappingCurve(a) == 3 && ir.GetMappingCurve(b) == 3, "picking a curve for the macro sets every target");
        yield return (e.History.Undo() && ir.GetMappingCurve(a) == 1 && ir.GetMappingCurve(b) == 2, "picking a curve is one undo step");

        // min above max inverts: the macro at its top drives the parameter to the range's min end.
        int inv = ir.AddMacroMapping(1, c, -1, 7, 0.8f, 0.2f);
        ir.SetMacro(1, 1f);
        float top = ir.GetChainInstrumentParameter(c, 7);
        ir.SetMacro(1, 0f);
        float bottom = ir.GetChainInstrumentParameter(c, 7);
        yield return (inv >= 0 && Near(top, 0.2f) && Near(bottom, 0.8f),
            string.Create(CultureInfo.InvariantCulture, $"a range with min above max inverts the response ({bottom:0.##} → {top:0.##})"));
    }

    // ---- Audio Effect Rack select (US3) -----------------------------------------------

    private static IEnumerable<(bool, string)> AudioSelect()
    {
        using var e = new Nota.Engine.Engine();
        var t = e.Tracks.AddAudio();
        t.Clips.AddAudio(ToneFile(), 0);
        int d = t.Devices.AddAudioEffectIndex(EffectRackKind);
        var er = t.Devices.EffectRackAt(d);
        while (er.ChainCount > 0) er.RemoveChain(0);
        int quiet = er.AddChain(-1), loud = er.AddChain(-1);
        int u = er.AddAudioEffect(quiet, Utility);
        for (int p = 0; p < er.GetChainDeviceParameterCount(quiet, u); p++)
            if (er.GetChainDeviceParameterName(quiet, u, p) == "Mute") er.SetChainDeviceParameter(quiet, u, p, 1f);
        er.SetChainZone(quiet, 0, 63);
        er.SetChainZone(loud, 64, 127);
        er.Mode = 2;
        er.DryWet = 1f;
        er.AddMacroMapping(0, 0, RackControl, Selector, 0f, 1f);

        float Level(float macro)
        {
            er.SetMacro(0, macro);
            e.Transport.Seek(0); e.Transport.Play();
            var buf = RenderFrames(e, Rate / 4);
            e.Transport.Stop();
            double sum = 0;
            for (int i = Rate / 8 * 2; i < buf.Length; i++) sum += buf[i] * buf[i];
            return (float)Math.Sqrt(sum / (buf.Length - Rate / 8 * 2));
        }
        float low = Level(0f), high = Level(1f);
        yield return (low < 1e-4f && high > 0.02f,
            string.Create(CultureInfo.InvariantCulture, $"a macro on the selector switches which chain plays (rms {low:0.####} → {high:0.###})"));

        int dup = er.DuplicateChain(loud);
        er.GetChainZone(dup, out int lo, out int hi);
        yield return (dup == 2 && er.ChainCount == 3 && lo == 64 && hi == 127, "duplicate chain on an Audio Effect Rack keeps its select range");
    }

    // ---- review follow-ups: undo restores driven values, mono survives edits and switches ----

    private static IEnumerable<(bool, string)> EditsKeepState()
    {
        using (var e = new Nota.Engine.Engine())
        {
            var t = e.Tracks.AddInstrument(InstrumentKind.InstrumentRack);
            var ir = t.Rack;
            while (ir.ChainCount > 0) ir.RemoveChain(0);
            int c = ir.AddChain(Synth);
            ir.SetMacro(0, 0f);
            ir.SetMacro(3, 1f);
            ir.AddMacroMapping(0, c, -1, 5, 0.2f, 0.7f);
            float before = ir.GetChainInstrumentParameter(c, 5);
            ir.AddMacroMapping(3, c, -1, 5, 0.2f, 0.7f); // moves it to macro 3, at its top
            float moved = ir.GetChainInstrumentParameter(c, 5);
            e.History.Undo();
            float undone = ir.GetChainInstrumentParameter(c, 5);
            e.History.Redo();
            float redone = ir.GetChainInstrumentParameter(c, 5);
            yield return (Near(before, 0.2f) && Near(moved, 0.7f) && Near(undone, 0.2f) && Near(redone, 0.7f),
                string.Create(CultureInfo.InvariantCulture, $"undo and redo restore what a macro drives ({before:0.##} → {moved:0.##}, undo {undone:0.##}, redo {redone:0.##})"));
        }

        using (var e = new Nota.Engine.Engine())
        {
            var t = PentadRack(e);
            t.Rack.Mono = true;
            e.Midi.NoteOn(t, 48, 0.8f);
            RenderFrames(e, Block * 4);
            t.Rack.SetMacroName(0, "Edited");   // an undoable edit swaps the rack object
            e.Midi.NoteOn(t, 60, 0.8f);
            RenderFrames(e, Block * 4);
            Held(t, 0, out var afterEdit);
            e.Midi.NoteOff(t, 60);
            RenderFrames(e, Block * 4);
            Held(t, 0, out var back);
            e.Midi.NoteOff(t, 48);
            RenderFrames(e, Block * 8);
            yield return (afterEdit == "60" && back == "48" && Held(t, 0, out _) == 0,
                $"mono plays on through a rack edit (new key {afterEdit}, back to {back})");
        }

        using (var e = new Nota.Engine.Engine())
        {
            var t = PentadRack(e);
            foreach (int p in new[] { 48, 52, 55 }) e.Midi.NoteOn(t, p, 0.8f);
            RenderFrames(e, Block * 4);
            t.Rack.Mono = true;
            RenderFrames(e, Block * 4);
            Held(t, 0, out var onSwitch);
            e.Midi.NoteOn(t, 60, 0.8f);
            RenderFrames(e, Block * 4);
            Held(t, 0, out var next);
            foreach (int p in new[] { 48, 52, 55, 60 }) e.Midi.NoteOff(t, p);
            RenderFrames(e, Block * 8);
            yield return (onSwitch == "55" && next == "60" && Held(t, 0, out _) == 0,
                $"switching mono on with a chord held keeps only the last key ({onSwitch}, then {next})");
        }
    }
}
