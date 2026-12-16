// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// SoundFont timing checks (specs/134 SC-002, SC-005): render cost against Nota Sampler, and how
// long finding 100 files takes with and without the index.

using Nota.Application;
using Nota.Engine;
using Nota.Infrastructure;
using Nota.Infrastructure.SoundFonts;
using Nota.Tests.SoundFont;

namespace Nota.SmokeTest;

internal static partial class SoundFontTests
{
    private static double PerVoice(double ms, int voices) => ms / Math.Max(1, voices);

    // Render speed (SC-005): 32 held voices cost about what Nota Sampler's do.
    private static IEnumerable<(bool, string)> Speed(string single)
    {
        const int blocks = 600, frames = 128, voices = 32;
        double Time(Nota.Engine.Engine e, Track t, out int playing)
        {
            for (int k = 0; k < voices; k++) e.Midi.NoteOn(t, 40 + k, 0.8f);
            var blk = new float[frames * 2];
            for (int i = 0; i < 50; i++) e.RenderOffline(blk, frames, Sr);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < blocks; i++) e.RenderOffline(blk, frames, Sr);
            sw.Stop();
            playing = t.ActiveVoiceCount;
            return sw.Elapsed.TotalMilliseconds / blocks;
        }

        double sf, sampler;
        int sfVoices, samplerVoices;
        using (var e = new Nota.Engine.Engine())
        {
            var t = Loaded(e, single);
            sf = Time(e, t, out sfVoices);
            sfVoices = Math.Max(sfVoices, (int)Scope(t)[SoundFontModel.ScVoices]);
        }
        string wav = Path.Combine(Path.GetTempPath(), $"nota-sf-speed-{Guid.NewGuid():N}.wav");
        try
        {
            var x = new float[Sr * 4 * 2];
            for (int i = 0; i < x.Length / 2; i++) x[2 * i] = x[2 * i + 1] = 0.5f * (float)Math.Sin(2 * Math.PI * 1000 * i / Sr);
            using (var w = new Nota.Infrastructure.WavWriter(wav, Sr, 2, WavBitDepth.Float32)) w.WriteFrames(x, x.Length / 2);
            using var e = new Nota.Engine.Engine();
            var t = e.Tracks.AddInstrument(InstrumentKind.Sampler);
            t.SetSamplerSample(wav, 60);
            sampler = Time(e, t, out samplerVoices);
        }
        finally { try { File.Delete(wav); } catch (IOException) { } }

        double budget = frames * 1000.0 / Sr;
        var (ok, label) = TimingBudget.Check(sfVoices >= voices, sf < budget * 0.5 && PerVoice(sf, sfVoices) <= Math.Max(PerVoice(sampler, samplerVoices), 0.0005) * 2,
            $"{voices} SoundFont voices render in {sf:0.000} ms per {frames}-frame block ({PerVoice(sf, sfVoices) * 1000:0.0} µs a voice; Nota Sampler {PerVoice(sampler, samplerVoices) * 1000:0.0} µs over its {samplerVoices}; budget {budget:0.00} ms)");
        yield return (ok, label);
    }

    // Discovery (SC-002): 100 files list well within 5 s; the index makes the next scan quick.
    private static IEnumerable<(bool, string)> ScanSpeed(string dir)
    {
        string many = Path.Combine(dir, "many");
        byte[] bytes = Sf2TestFiles.ThreePresets();
        for (int i = 0; i < 100; i++) Sf2TestFiles.Write(Path.Combine(many, $"group {i / 10}"), $"Bank {i:000}.sf2", bytes);
        string index = Path.Combine(dir, "many-index.json");
        var first = System.Diagnostics.Stopwatch.StartNew();
        var lib = new SoundFontLibrary([many], index);
        lib.ScanAsync().GetAwaiter().GetResult();
        first.Stop();
        var second = System.Diagnostics.Stopwatch.StartNew();
        var again = new SoundFontLibrary([many], index);
        again.ScanAsync().GetAwaiter().GetResult();
        second.Stop();
        var (ok, label) = TimingBudget.Check(lib.Entries.Count == 100 && again.Entries.Count == 100,
            first.Elapsed.TotalSeconds < 5 && second.Elapsed.TotalMilliseconds <= Math.Max(250, first.Elapsed.TotalMilliseconds),
            $"100 SoundFonts are found in {first.Elapsed.TotalMilliseconds:0} ms, {second.Elapsed.TotalMilliseconds:0} ms with the index ({lib.Entries.Count} listed)");
        yield return (ok, label);
    }
}
