// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Application.Samples;
using Nota.Engine;
using AudioEngine = Nota.Engine.Engine;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class FusionTests
{
    private const int Kind = 29, Rate = 48000, Frames = 16384;
    private const int Morph = 2, Direction = 3, Algorithm = 4,
        InputAGain = 25, AuxGain = 30, Limiter = 35, Output = 36, View = 38;

    public static IEnumerable<(bool, string)> Run()
    {
        string dir = Directory.CreateTempSubdirectory("nota-fusion-").FullName;
        try
        {
            string a = Path.Combine(dir, "input-a.wav");
            string b = Path.Combine(dir, "input-aux.wav");
            WavWriter.WriteStereo(a, 1, Rate, i => Tone(i, 157, 571));
            WavWriter.WriteStereo(b, 1, Rate, i => Tone(i, 263, 1021));
            foreach (var check in CheckIdentity(a, b)) yield return check;
            foreach (var check in CheckRender(a, b)) yield return check;
            foreach (var check in CheckSynthesis(dir)) yield return check;
            foreach (var check in CheckMixer(a, b)) yield return check;
            yield return CheckFreeze(a, b);
            foreach (var check in CheckPresets(a, b)) yield return check;
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    private static (double, double) Tone(int sample, double fundamental, double partial)
    {
        double seconds = sample / (double)Rate;
        double envelope = 0.6 + 0.4 * Math.Sin(2 * Math.PI * 7 * seconds);
        double x = envelope * (0.32 * Math.Sin(2 * Math.PI * fundamental * seconds)
            + 0.14 * Math.Sin(2 * Math.PI * partial * seconds));
        return (x, x * 0.8);
    }

    private static (AudioEngine Engine, Track Track, int Index) Rig(string a, string? b = null, int algorithm = 0)
    {
        var engine = new AudioEngine();
        engine.Transport.SetBpm(120);
        var track = engine.Tracks.AddAudio();
        track.Clips.AddAudio(a, 0);
        int index = track.Devices.AddAudioEffectIndex(Kind);
        track.Devices.SetAudioEffectParameter(index, Algorithm, algorithm / 10f);
        if (b is not null)
        {
            var key = engine.Tracks.AddAudio();
            key.Clips.AddAudio(b, 0);
            key.SetVolume(0);
            track.Devices.SetAudioEffectSidechainSource(index, key.Id);
        }
        return (engine, track, index);
    }

    private static float[] Play(AudioEngine engine, int block = 256, bool live = false)
    {
        var output = new float[Frames * 2];
        var buffer = new float[block * 2];
        engine.RenderOffline(buffer, block, Rate);
        engine.Transport.Seek(0);
        engine.Transport.Play();
        for (int offset = 0; offset < Frames; offset += block)
        {
            int n = Math.Min(block, Frames - offset);
            if (live) engine.Diagnostics.RenderDeviceBlock(buffer, n);
            else engine.RenderOffline(buffer, n, null);
            Array.Copy(buffer, 0, output, offset * 2, n * 2);
        }
        engine.Transport.Stop();
        return output;
    }

    private static float Difference(float[] a, float[] b, int from = 8192) =>
        a.Skip(from).Zip(b.Skip(from), (x, y) => Math.Abs(x - y)).Max();

    private static bool Audible(float[] signal) => signal.All(float.IsFinite) && signal.Skip(8192).Max(Math.Abs) > 0.002f;

    private static IEnumerable<(bool, string)> CheckIdentity(string a, string b)
    {
        var (engine, track, index) = Rig(a, b);
        using var lifetime = engine;
        var devices = track.Devices;
        yield return (index >= 0 && devices.GetAudioEffectName(index) == "Nota Fusion"
            && devices.GetAudioEffectBuiltinKind(index) == Kind, "Fusion is registered as kind 29");
        var names = Enumerable.Range(0, devices.GetAudioEffectParameterCount(index))
            .Select(i => devices.GetAudioEffectParameterName(index, i)).ToArray();
        yield return (names.Length == 39 && names.Distinct().Count() == 39 && names[^1] == "View",
            "Fusion exposes 39 stable AUX-only parameter slots");
        bool roundTrip = true;
        for (int p = 0; p < View; p++)
        {
            float value = (p % 9) / 8f;
            devices.SetAudioEffectParameter(index, p, value);
            roundTrip &= devices.GetAudioEffectParameter(index, p) == value;
        }
        yield return (roundTrip && devices.DoesAudioEffectAcceptSidechain(index)
            && devices.GetAudioEffectSidechainTapPre(index), "parameters round-trip and AUX sidechain defaults pre-FX");
        var duplicate = engine.Tracks.Duplicate(track);
        yield return (duplicate is not null && Enumerable.Range(0, 39).All(p =>
                duplicate.Devices.GetAudioEffectParameter(index, p) == devices.GetAudioEffectParameter(index, p)),
            "track duplication preserves Fusion parameters");
    }

    private static IEnumerable<(bool, string)> CheckRender(string a, string b)
    {
        int[] latencies = [2048, 2048, 2048, 512, 0, 0, 2048, 1024, 2048, 1024, 2048];
        for (int algorithm = 0; algorithm < latencies.Length; algorithm++)
        {
            var (engine, track, _) = Rig(a, b, algorithm);
            using var lifetime = engine;
            var signal = Play(engine);
            yield return (Audible(signal) && track.Devices.LatencySamples == latencies[algorithm],
                $"algorithm {algorithm} renders finite audio with latency {latencies[algorithm]} (actual {track.Devices.LatencySamples})");
        }
        for (int algorithm = 0; algorithm < latencies.Length; algorithm++)
        {
            var reference = Render(a, b, algorithm, 32);
            var larger = Render(a, b, algorithm, 1024);
            var live = Render(a, b, algorithm, 256, live: true);
            var export = Render(a, b, algorithm, 8192);
            yield return (Audible(reference) && reference.SequenceEqual(larger)
                && Difference(reference, live, 0) <= 1e-6f && Difference(reference, export, 0) <= 1e-6f,
                $"algorithm {algorithm} agrees across 32/1024-frame, live and export buffers");
        }

        foreach (int algorithm in new[] { 0, 4, 7, 9, 10 })
        {
            var dryA = Render(a, null, algorithm, 256);
            var dryB = Render(b, null, algorithm, 256);
            foreach (var (x, y, target) in new[] { (0f, 0f, dryA), (1f, 0f, dryB), (0f, 1f, dryB), (1f, 1f, dryA) })
            {
                var corner = Render(a, b, algorithm, 256, x: x, y: y);
                yield return (Audible(corner) && Difference(corner, target) < 0.0001f,
                    $"algorithm {algorithm}: pad corner ({x}, {y}) reconstructs its source (max error {Difference(corner, target):G4})");
            }
        }
        var (hotEngine, hotTrack, hotIndex) = Rig(a, b, 5);
        using var hot = hotEngine;
        hotTrack.Devices.SetAudioEffectParameter(hotIndex, Limiter, 1);
        hotTrack.Devices.SetAudioEffectParameter(hotIndex, Output, 1);
        var limited = Play(hotEngine);
        yield return (Audible(limited) && limited.Max(Math.Abs) <= 0.989f, "limiter holds driven output at −0.1 dBFS");
    }

    private static float[] Render(string a, string? b, int algorithm, int block, bool live = false, float x = 0, float y = 0.5f)
    {
        var (engine, track, index) = Rig(a, b, algorithm);
        using var lifetime = engine;
        track.Devices.SetAudioEffectParameter(index, Morph, y);
        track.Devices.SetAudioEffectParameter(index, Direction, x);
        return Play(engine, block, live);
    }

    private static double Component(float[] audio, double hz)
    {
        double real = 0, imaginary = 0;
        const int length = Rate / 5;
        for (int i = 0; i < length; i++)
        {
            double value = audio[2 * (Frames - length + i)];
            var (sin, cos) = Math.SinCos(2 * Math.PI * hz * i / Rate);
            real += value * cos;
            imaginary += value * sin;
        }
        return 2 * Math.Sqrt(real * real + imaginary * imaginary) / length;
    }

    private static float MaxStep(float[] signal, int start)
    {
        float max = 0;
        for (int i = start * 2; i < signal.Length; i++)
            max = Math.Max(max, Math.Abs(signal[i] - signal[i - 2]));
        return max;
    }

    private static IEnumerable<(bool, string)> CheckPadSweeps(string a, string b)
    {
        const int block = 32, start = 8192, duration = Rate / 10;
        float limit = Math.Max(MaxStep(Render(a, null, 0, block), start), MaxStep(Render(b, null, 0, block), start));
        for (int algo = 0; algo < 11; algo++)
        {
            float worst = 0;
            foreach (int axis in new[] { Morph, Direction })
            {
                var (engine, track, index) = Rig(a, b, algo);
                using var lifetime = engine;
                var buffer = new float[block * 2];
                var signal = new float[Frames * 2];
                track.Devices.SetAudioEffectParameter(index, axis, 0);
                engine.RenderOffline(buffer, block, Rate);
                engine.Transport.Seek(0);
                engine.Transport.Play();
                for (int offset = 0; offset < Frames; offset += block)
                {
                    float position = Math.Clamp((offset - start) / (float)duration, 0, 1);
                    track.Devices.SetAudioEffectParameter(index, axis, position);
                    engine.RenderOffline(buffer, block, null);
                    Array.Copy(buffer, 0, signal, offset * 2, buffer.Length);
                }
                worst = Math.Max(worst, MaxStep(signal, start));
            }
            yield return (limit > 0 && worst <= limit + 1e-6f,
                $"algorithm {algo} 100 ms Morph and X-fade sweeps stay within input step ({worst:G5} vs {limit:G5})");
        }
    }

    private static IEnumerable<(bool, string)> CheckSynthesis(string dir)
    {
        string a = Path.Combine(dir, "guide.wav"), b = Path.Combine(dir, "carrier.wav");
        static (double, double) Sine(int i, double hz)
        {
            double sample = 0.24 * Math.Sin(2 * Math.PI * hz * i / Rate);
            return (sample, sample);
        }
        WavWriter.WriteStereo(a, 1, Rate, i => Sine(i, 220));
        WavWriter.WriteStereo(b, 1, Rate, i => Sine(i, 440));
        foreach (var check in CheckPadSweeps(a, b)) yield return check;
        foreach (float direction in new[] { 0f, 1f })
        foreach (float morph in new[] { 0.25f, 0.5f, 0.75f })
        {
            var audio = Render(a, b, 0, 256, x: direction, y: morph);
            double pitch = 220 + 220 * (direction == 0 ? morph : 1 - morph);
            double middle = Component(audio, pitch);
            double original = Math.Max(Component(audio, 220), Component(audio, 440));
            yield return (middle > 0.05 && original < 0.05 * middle,
                $"Spectral X-fade {direction} moves 220 and 440 Hz to {pitch} Hz ({middle:G3}, source leakage {original:G3})");
        }
        var braid = Render(a, b, 2, 256);
        yield return (Component(braid, 660) > 0.04, "Braid creates a 660 Hz sum partial");
        static (double, double) HarmonicSeries(int i, double pitch)
        {
            double sample = Sine(i, pitch).Item1 + 0.7 * Sine(i, 2 * pitch).Item1 + 0.5 * Sine(i, 3 * pitch).Item1;
            return (sample, sample);
        }
        WavWriter.WriteStereo(a, 1, Rate, i => HarmonicSeries(i, 180));
        WavWriter.WriteStereo(b, 1, Rate, i => HarmonicSeries(i, 300));
        var harmonics = Render(a, b, 0, 256);
        yield return (new[] { 240, 480, 720 }.All(hz => Component(harmonics, hz) > 0.02),
            "Spectral moves a harmonic series together, including its second and third partials");

        WavWriter.WriteStereo(a, 1, Rate, i => Sine(i, 240 + 400 * (i / 2400 % 2)));
        WavWriter.WriteStereo(b, 1, Rate, i =>
        {
            double sample = Sine(i, 200).Item1 + Sine(i, 600).Item1;
            return (sample, sample);
        });
        var weave = Render(a, b, 1, 256);
        yield return (Component(weave, 210) > 0.008 && Component(weave, 590) > 0.008,
            "Weave transfers the guide's alternating articulation to both carrier partials");

        WavWriter.WriteStereo(a, 1, Rate, i => i == 6000 ? (0.25, 0.25) : (0, 0));
        for (int algo = 0; algo < 11; algo++)
        {
            var (engine, track, index) = Rig(a, b, algo);
            using var lifetime = engine;
            track.Devices.SetAudioEffectParameter(index, Morph, 0);
            var signal = Play(engine);
            int measured = Array.IndexOf(signal, signal.Max()) / 2 - 6000;
            yield return (measured == track.Devices.LatencySamples,
                $"algorithm {algo} impulse delay {measured} matches latency {track.Devices.LatencySamples}");
        }
    }

    private static IEnumerable<(bool, string)> CheckMixer(string a, string b)
    {
        float[] Solo(int gain, bool mute = false, float lowCut = 0)
        {
            var (engine, track, index) = Rig(a, b);
            using var lifetime = engine;
            track.Devices.SetAudioEffectParameter(index, gain, 5f / 6f);
            track.Devices.SetAudioEffectParameter(index, gain + 1, mute ? 1 : 0);
            track.Devices.SetAudioEffectParameter(index, gain + 2, 1);
            track.Devices.SetAudioEffectParameter(index, gain + 3, lowCut);
            return Play(engine);
        }
        var direct = Solo(InputAGain);
        yield return (Difference(direct, Render(a, null, 0, 256)) < 0.0001f
            && Difference(Solo(AuxGain), Render(b, null, 0, 256)) < 0.0001f,
            "soloed Input A and AUX align with the compensated signal");
        yield return (!Audible(Solo(InputAGain, mute: true)), "mute silences a soloed mixer channel");
        var filtered = Solo(InputAGain, lowCut: 0.75f);
        yield return (Audible(filtered) && Difference(filtered, direct) > 0.05f, "channel low cut shapes the soloed signal");
    }

    private static (bool, string) CheckFreeze(string a, string b)
    {
        float[] reference = Render(a, b, 5, 256, live: true);
        var (engine, track, _) = Rig(a, b, 5);
        using var lifetime = engine;
        var block = new float[1024];
        engine.RenderOffline(block, 512, Rate);
        long frames = track.BeginFreeze(2);
        engine.Transport.Seek(0);
        engine.Transport.Play();
        for (long left = frames; left > 0;)
        {
            int length = (int)Math.Min(left, block.Length / 2);
            engine.RenderOffline(block, length, null);
            left -= length;
        }
        engine.Transport.Stop();
        track.EndFreeze();
        var frozen = Play(engine);
        float difference = Difference(reference, frozen, 0);
        return (track.IsFrozen && Audible(frozen) && difference < 2e-5f,
            $"Fusion freeze agrees with live AUX sidechain render (max error {difference:G4})");
    }

    private static IEnumerable<(bool, string)> CheckPresets(string a, string b)
    {
        var catalog = new FactoryPresetCatalog();
        var presets = catalog.All().Where(p => p.BuiltinKind == Kind && !p.IsMidiEffect && !p.IsInstrument).ToArray();
        yield return (presets.Length == 14, $"Fusion has 14 factory presets ({presets.Length})");
        foreach (var preset in presets)
        {
            var (engine, track, index) = Rig(a, b);
            using var lifetime = engine;
            var names = Enumerable.Range(0, 39).Select(i => track.Devices.GetAudioEffectParameterName(index, i)).ToHashSet();
            bool valid = catalog.Document(preset.Id)!.NamedParams!.Keys.All(names.Contains);
            string warning = catalog.ApplyInPlace(track, engine.History, new SampleProvenance(engine.Tracks), preset.Id, index);
            yield return (valid && warning.Length == 0 && Audible(Play(engine)),
                $"factory preset {preset.DisplayName} applies and renders with AUX");
        }
    }
}
