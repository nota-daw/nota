// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Application.Samples;
using Nota.Engine;
using AudioEngine = Nota.Engine.Engine;
using Nota.Infrastructure;
using Nota.Mcp;

namespace Nota.SmokeTest;

internal static class FusionTests
{
    private const int Kind = 29, Rate = 48000, Frames = 16384, AlgoCount = 15;
    private const int Morph = 2, Direction = 3, Algorithm = 4, Resolution = 5, Detail = 6,
        Ring = 11, FormantOn = 17, FormantShift = 18,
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
            foreach (var check in CheckLiveSwitching(dir)) yield return check;
            foreach (var check in CheckSynthesis(dir)) yield return check;
            foreach (var check in CheckMixer(a, b)) yield return check;
            yield return CheckFreeze(a, b);
            foreach (var check in CheckPresets(a, b)) yield return check;
            foreach (var check in CheckNestedFileState(dir)) yield return check;
            yield return CheckDeviceGuide();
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
        track.Devices.SetAudioEffectParameter(index, Algorithm, algorithm / (float)(AlgoCount - 1));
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
        int[] latencies = [2048, 2048, 2048, 512, 0, 0, 2048, 1024, 2048, 1024, 2048, 2048, 1024, 512, 2048];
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

        foreach (int algorithm in new[] { 0, 4, 7, 9, 10, 11, 12, 13, 14 })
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
        const int block = 32, start = 19200, duration = Rate / 10, total = 33600; // 400 ms start, 100 ms sweep, 200 ms tail
        float[] RenderDry(string path)
        {
            var (engine, _, _) = Rig(path, null, 0);
            using var lifetime = engine;
            var buf = new float[block * 2];
            var sig = new float[total * 2];
            engine.RenderOffline(buf, block, Rate);
            engine.Transport.Seek(0);
            engine.Transport.Play();
            for (int off = 0; off < total; off += block)
            {
                engine.RenderOffline(buf, block, null);
                Array.Copy(buf, 0, sig, off * 2, buf.Length);
            }
            return sig;
        }
        float limit = Math.Max(MaxStep(RenderDry(a), start), MaxStep(RenderDry(b), start));
        for (int algo = 0; algo < AlgoCount; algo++)
        {
            float worst = 0;
            foreach (int axis in new[] { Morph, Direction })
            {
                var (engine, track, index) = Rig(a, b, algo);
                using var lifetime = engine;
                var buffer = new float[block * 2];
                var signal = new float[total * 2];
                track.Devices.SetAudioEffectParameter(index, axis, 0);
                engine.RenderOffline(buffer, block, Rate);
                engine.Transport.Seek(0);
                engine.Transport.Play();
                for (int offset = 0; offset < total; offset += block)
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

    private static IEnumerable<(bool, string)> CheckLiveSwitching(string dir)
    {
        string left = Path.Combine(dir, "switch-pos.wav"), right = Path.Combine(dir, "switch-neg.wav");
        string aux = Path.Combine(dir, "switch-aux.wav");
        WavWriter.WriteStereo(left, 4, Rate, i =>
        {
            double s = 0.24 * Math.Sin(Math.Tau * 220.0 * i / Rate);
            return (s, s);
        });
        WavWriter.WriteStereo(right, 4, Rate, i =>
        {
            double s = -0.24 * Math.Sin(Math.Tau * 220.0 * i / Rate);
            return (s, s);
        });
        WavWriter.WriteStereo(aux, 4, Rate, i =>
        {
            double s = 0.24 * Math.Sin(Math.Tau * 440.0 * i / Rate);
            return (s, s);
        });

        foreach (bool inRack in new[] { false, true })
        {
            using var engine = new AudioEngine();
            var track = engine.Tracks.AddAudio();
            var reference = engine.Tracks.AddAudio();
            var key = engine.Tracks.AddAudio();
            track.Clips.AddAudio(left, 0);
            reference.Clips.AddAudio(right, 0);
            key.Clips.AddAudio(aux, 0);
            key.SetVolume(0);

            int device = track.Devices.AddAudioEffectIndex(inRack ? 5 : Kind);
            int child = inRack ? track.Devices.EffectRackAt(device).AddAudioEffect(0, Kind) : -1;
            if (inRack) track.Devices.EffectRackAt(device).PdcEnabled = true;
            string host = inRack ? "inside PDC rack" : "on track";

            void Set(int p, float v)
            {
                if (inRack) track.Devices.EffectRackAt(device).SetChainDeviceParameter(0, child, p, v);
                else track.Devices.SetAudioEffectParameter(device, p, v);
            }
            if (!inRack) track.Devices.SetAudioEffectSidechainSource(device, key.Id);
            Set(Morph, 0f);
            Set(Limiter, 0f);

            if (!inRack)
            {
                int lfo = track.Modulation.AddId(ModulatorKind.Lfo);
                yield return (lfo >= 0
                    && track.Modulation.AddCvLink(lfo, device, Algorithm) < 0
                    && track.Modulation.AddCvLink(lfo, device, Resolution) < 0
                    && track.Automation.Add(AutomationTarget.DeviceParameter, device, Algorithm) < 0
                    && track.Automation.Add(AutomationTarget.DeviceParameter, device, Resolution) < 0
                    && track.Automation.Add(AutomationTarget.DeviceParameter, device, Morph) >= 0
                    && track.Automation.Add(AutomationTarget.DeviceParameter, device, Direction) >= 0,
                    "Fusion Algorithm and Resolution are config-only while Morph and X-fade support automation");
            }
            else
            {
                yield return (track.Devices.EffectRackAt(device).AddMacroMapping(0, 0, child, Algorithm, 0, 1) < 0
                    && track.Devices.EffectRackAt(device).AddMacroMapping(0, 0, child, Resolution, 0, 1) < 0,
                    "Fusion Algorithm and Resolution stay outside rack macro mappings");
            }

            var block = new float[256 * 2];
            engine.RenderOffline(block, 256, Rate);
            engine.Transport.Seek(0);
            engine.Transport.Play();
            for (int i = 0; i < 20; i++) engine.RenderOffline(block, 256, null);

            foreach (var (algo, res, expectedLat) in new[] { (1, 1, 2048), (4, 1, 0), (0, 0, 512), (0, 2, 4096), (0, 1, 2048) })
            {
                Set(Algorithm, algo / (float)(AlgoCount - 1));
                Set(Resolution, res * 0.5f);
                // Allow warm-up, fade, delay settle and host PDC refill (~16384 samples = 64 blocks)
                for (int i = 0; i < 64; i++) engine.RenderOffline(block, 256, null);
                float peak = 0f;
                for (int i = 0; i < 16; i++)
                {
                    engine.RenderOffline(block, 256, null);
                    peak = Math.Max(peak, block.Max(Math.Abs));
                }
                yield return (track.Devices.LatencySamples == expectedLat && peak < 1e-4f,
                    $"Fusion live switch to algo {algo} res {res} ({expectedLat} samples) nulls after refill {host} (residual {peak:G3})");
            }
            engine.Transport.Stop();
        }

        // SC-004: live algorithm edit at identical sample offset agrees identically across 32- and 1024-frame blocks.
        float[] RenderSwitchAt(int blk)
        {
            var (engine, track, index) = Rig(left, aux, 0);
            using var lifetime = engine;
            track.Devices.SetAudioEffectParameter(index, Limiter, 0f);
            const int total = 32768, editAt = 16384;
            var output = new float[total * 2];
            var buf = new float[blk * 2];
            engine.RenderOffline(buf, blk, Rate);
            engine.Transport.Seek(0);
            engine.Transport.Play();
            bool switched = false;
            for (int off = 0; off < total; off += blk)
            {
                if (!switched && off >= editAt)
                {
                    track.Devices.SetAudioEffectParameter(index, Algorithm, 1f / (AlgoCount - 1));
                    switched = true;
                }
                int n = Math.Min(blk, total - off);
                engine.RenderOffline(buf, n, null);
                Array.Copy(buf, 0, output, off * 2, n * 2);
            }
            engine.Transport.Stop();
            return output;
        }
        var sw32 = RenderSwitchAt(32);
        var sw1024 = RenderSwitchAt(1024);
        float swDiff = Difference(sw32, sw1024, 0);
        yield return (Audible(sw32) && swDiff <= 1e-6f,
            $"live Spectral->Weave edit at identical sample offset agrees across 32/1024-frame blocks (max err {swDiff:G4})");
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
            double t = direction == 0 ? morph : 1 - morph;
            double pitch = 220 * Math.Pow(2.0, t);
            double middle = Component(audio, pitch);
            double original = Math.Max(Component(audio, 220), Component(audio, 440));
            yield return (middle > 0.04 && original < 0.08 * middle,
                $"Spectral X-fade {direction} moves 220 and 440 Hz to log midpoint {pitch:F1} Hz ({middle:G3}, source leakage {original:G3})");
        }
        // SC-012: Voice at Pitch 100% (midpoint + <= -20 dB both source leakages) and saved default Pitch 65% in both directions.
        foreach (float direction in new[] { 0f, 1f })
        {
            {
                var (engine, track, index) = Rig(a, b, 11);
                using var lifetime = engine;
                track.Devices.SetAudioEffectParameter(index, Direction, direction);
                track.Devices.SetAudioEffectParameter(index, Morph, 0.5f);
                track.Devices.SetAudioEffectParameter(index, Detail, 1f);
                track.Devices.SetAudioEffectParameter(index, Limiter, 0f);
                var voiceAudio = Play(engine);
                double midTone = Component(voiceAudio, 311.127);
                double leakA = Component(voiceAudio, 220.0);
                double leakB = Component(voiceAudio, 440.0);
                double worstLeak = Math.Max(leakA, leakB);
                yield return (midTone > 0.008 && worstLeak < 0.10 * midTone,
                    $"Voice Pitch 100% dir={direction} hits 311.1 Hz ({midTone:G3}) with <=-20 dB source leakage ({worstLeak:G3})");
            }
            {
                var (engine, track, index) = Rig(a, b, 11);
                using var lifetime = engine;
                track.Devices.SetAudioEffectParameter(index, Direction, direction);
                track.Devices.SetAudioEffectParameter(index, Morph, 0.5f);
                track.Devices.SetAudioEffectParameter(index, Detail, 0.65f);
                track.Devices.SetAudioEffectParameter(index, Limiter, 0f);
                var voiceAudio = Play(engine);
                double expectedHz = direction == 0f ? 351.2 : 275.6;
                double target = Component(voiceAudio, expectedHz);
                yield return (target > 0.008,
                    $"Voice Pitch 65% dir={direction} holds {expectedHz:F1} Hz ({target:G3})");
            }
        }
        var braid = Render(a, b, 2, 256);
        yield return (Component(braid, 660) > 0.03, "Braid creates a 660 Hz sum partial");
        static (double, double) HarmonicSeries(int i, double pitch)
        {
            double sample = Sine(i, pitch).Item1 + 0.7 * Sine(i, 2 * pitch).Item1 + 0.5 * Sine(i, 3 * pitch).Item1;
            return (sample, sample);
        }
        WavWriter.WriteStereo(a, 1, Rate, i => HarmonicSeries(i, 180));
        WavWriter.WriteStereo(b, 1, Rate, i => HarmonicSeries(i, 300));
        var harmonics = Render(a, b, 0, 256);
        double midF0 = Math.Sqrt(180.0 * 300.0);
        yield return (new[] { midF0, 2 * midF0, 3 * midF0 }.All(hz => Component(harmonics, hz) > 0.015),
            $"Spectral moves a harmonic series in semitones ({midF0:F1}, {2 * midF0:F1}, {3 * midF0:F1} Hz)");

        // SC-012: Voice algorithm glides harmonic series F0 smoothly to geometric midpoint when Pitch Follow (Detail) = 1.
        {
            var (engine, track, index) = Rig(a, b, 11);
            using var lifetime = engine;
            track.Devices.SetAudioEffectParameter(index, Detail, 1f);
            track.Devices.SetAudioEffectParameter(index, Morph, 0.5f);
            var voiceAudio = Play(engine);
            yield return (Component(voiceAudio, midF0) > 0.015,
                $"Voice glides harmonic fundamental to log midpoint {midF0:F1} Hz ({Component(voiceAudio, midF0):G3})");
        }

        // SC-011: Formant glide on synthetic two-formant vowel pair (F2 at 900 Hz vs 2200 Hz -> dominant moving F2 in 1170..1690 Hz).
        {
            string vA = Path.Combine(dir, "vowelA.wav"), vB = Path.Combine(dir, "vowelB.wav");
            static (double, double) Vowel(int i, double f1, double f2)
            {
                double s = 0;
                for (int h = 1; h <= 24; h++)
                {
                    double hz = 130.0 * h;
                    double g1 = 1.0 / (1.0 + Math.Pow((hz - f1) / 140.0, 2));
                    double g2 = 1.0 / (1.0 + Math.Pow((hz - f2) / 180.0, 2));
                    s += 0.06 * (g1 + g2) * Math.Sin(2 * Math.PI * hz * i / Rate);
                }
                return (s, s);
            }
            static (double PeakHz, double PLo, double PMid, double PHi) DominantF2(float[] sig)
            {
                double[] pow = new double[25];
                for (int h = 1; h <= 24; h++)
                {
                    double amp = Component(sig, 130.0 * h);
                    pow[h] = amp * amp;
                }
                double Group3(int c) => pow[c - 1] + pow[c] + pow[c + 1];
                double pLo = Group3(7), pHi = Group3(17), pMid = 0;
                for (int c = 9; c <= 13; c++) pMid = Math.Max(pMid, Group3(c));
                int bestC = 6;
                double bestP = -1;
                for (int c = 6; c <= 18; c++)
                {
                    double g = Group3(c);
                    if (g > bestP) { bestP = g; bestC = c; }
                }
                return (130.0 * bestC, pLo, pMid, pHi);
            }
            WavWriter.WriteStereo(vA, 1, Rate, i => Vowel(i, 400, 900));
            WavWriter.WriteStereo(vB, 1, Rate, i => Vowel(i, 350, 2200));
            foreach (int algo in new[] { 1, 9 })
            foreach (float direction in new[] { 0f, 1f })
            {
                var robotic = Render(vA, vB, algo, 256, x: direction, y: 0.5f);
                var imp = DominantF2(robotic);
                double targetImp = direction == 0f ? 910.0 : 2210.0;
                yield return (Audible(robotic) && Math.Abs(imp.PeakHz - targetImp) <= 135.0,
                    $"algorithm {algo} dir={direction} at m=0.5 imprints guide F2 {imp.PeakHz:F0} Hz (target {targetImp:F0} Hz)");

                var glided = Render(vA, vB, algo, 256, x: direction, y: 0.75f);
                var gl = DominantF2(glided);
                yield return (Audible(glided) && gl.PeakHz >= 1165.0 && gl.PeakHz <= 1695.0 && gl.PMid > gl.PLo && gl.PMid > gl.PHi,
                    $"algorithm {algo} dir={direction} at m=0.75 moves dominant F2 to {gl.PeakHz:F0} Hz (mid={gl.PMid:G3}, lo={gl.PLo:G3}, hi={gl.PHi:G3})");
            }
            foreach (float direction in new[] { 0f, 1f })
            {
                var voiceMorphed = Render(vA, vB, 11, 256, x: direction, y: 0.5f);
                var gl = DominantF2(voiceMorphed);
                yield return (Audible(voiceMorphed) && gl.PeakHz >= 1165.0 && gl.PeakHz <= 1695.0 && gl.PMid > gl.PLo && gl.PMid > gl.PHi,
                    $"algorithm 11 dir={direction} at m=0.5 moves dominant F2 to {gl.PeakHz:F0} Hz (mid={gl.PMid:G3}, lo={gl.PLo:G3}, hi={gl.PHi:G3})");
            }
        }

        // SC-019: Mosaic (13) and Resonate (7) pitch-preserving Formant shift (0 st identity, +/-12 st envelope motion).
        {
            string stackPath = Path.Combine(dir, "stack100.wav");
            static (double, double) FormantStack(int i)
            {
                double s = 0;
                for (int h = 1; h <= 36; h++)
                {
                    double hz = 100.0 * h;
                    double env = 0.15 + 1.0 / (1.0 + Math.Pow((hz - 800.0) / 160.0, 2));
                    s += 0.045 * env * Math.Sin(2 * Math.PI * hz * i / Rate);
                }
                return (s, s);
            }
            WavWriter.WriteStereo(stackPath, 2, Rate, FormantStack);
            static double PeakHarmonicHz(float[] sig)
            {
                double bestA = -1, bestHz = 800;
                int totalFrames = sig.Length / 2;
                const int len = Rate / 2;
                int startFrame = totalFrames - len;
                for (int h = 2; h <= 30; h++)
                {
                    double hz = 100.0 * h;
                    double re = 0, im = 0;
                    for (int i = 0; i < len; i++)
                    {
                        double v = sig[2 * (startFrame + i)];
                        var (sn, cs) = Math.SinCos(2 * Math.PI * hz * i / Rate);
                        re += v * cs;
                        im += v * sn;
                    }
                    double amp = 2 * Math.Sqrt(re * re + im * im) / len;
                    if (amp > bestA) { bestA = amp; bestHz = hz; }
                }
                return bestHz;
            }
            foreach (int algo in new[] { 7, 13 })
            {
                float[] RunFormant(bool on, float st)
                {
                    var (engine, track, index) = Rig(stackPath, stackPath, algo);
                    using var lifetime = engine;
                    track.Devices.SetAudioEffectParameter(index, Morph, 0.5f);
                    track.Devices.SetAudioEffectParameter(index, Detail, 0.5f);
                    track.Devices.SetAudioEffectParameter(index, Ring, 0.55f);
                    track.Devices.SetAudioEffectParameter(index, FormantOn, on ? 1f : 0f);
                    track.Devices.SetAudioEffectParameter(index, FormantShift, 0.5f + st / 48f);
                    track.Devices.SetAudioEffectParameter(index, Limiter, 0f);
                    const int total = Rate; // 1.0 s for full Mosaic grain warm-up
                    var output = new float[total * 2];
                    var buffer = new float[256 * 2];
                    engine.RenderOffline(buffer, 256, Rate);
                    engine.Transport.Seek(0);
                    engine.Transport.Play();
                    for (int off = 0; off < total; off += 256)
                    {
                        int n = Math.Min(256, total - off);
                        engine.RenderOffline(buffer, n, null);
                        Array.Copy(buffer, 0, output, off * 2, n * 2);
                    }
                    engine.Transport.Stop();
                    return output;
                }
                var offSig = RunFormant(false, 0f);
                var zeroSig = RunFormant(true, 0f);
                var upSig = RunFormant(true, 12f);
                var dnSig = RunFormant(true, -12f);
                float zeroErr = 0f;
                int start = offSig.Length / 2;
                for (int i = start; i < offSig.Length; i++)
                    zeroErr = Math.Max(zeroErr, Math.Abs(offSig[i] - zeroSig[i]));
                double hzOff = PeakHarmonicHz(offSig), hzUp = PeakHarmonicHz(upSig), hzDn = PeakHarmonicHz(dnSig);
                yield return (zeroErr < 0.0001f && hzUp >= hzOff * 1.4 && hzDn <= hzOff / 1.4,
                    $"algorithm {algo} Formant shift: 0st err={zeroErr:G3}, peak off={hzOff:F0} Hz up={hzUp:F0} Hz dn={hzDn:F0} Hz");
            }
        }

        // Shape Resolution (Fast 16 / Balanced 32 / Fine 48 bands) stays strictly 0-latency.
        foreach (float res in new[] { 0f, 0.5f, 1f })
        {
            var (engine, track, index) = Rig(a, b, 4);
            using var lifetime = engine;
            track.Devices.SetAudioEffectParameter(index, Resolution, res);
            var sig = Play(engine);
            yield return (Audible(sig) && track.Devices.LatencySamples == 0,
                $"Shape Smooth at resolution {res} renders cleanly with 0 latency");
        }

        WavWriter.WriteStereo(a, 1, Rate, i => Sine(i, 240 + 400 * (i / 2400 % 2)));
        WavWriter.WriteStereo(b, 1, Rate, i =>
        {
            double sample = Sine(i, 200).Item1 + Sine(i, 600).Item1;
            return (sample, sample);
        });
        var weave = Render(a, b, 1, 256);
        double w210 = Component(weave, 210), w590 = Component(weave, 590);
        yield return (w210 > 0.006 && w590 > 0.006,
            $"Weave transfers the guide's alternating articulation to both carrier partials (210={w210:G3}, 590={w590:G3})");

        WavWriter.WriteStereo(a, 1, Rate, i => i == 6000 ? (0.25, 0.25) : (0, 0));
        for (int algo = 0; algo < AlgoCount; algo++)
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
        yield return (presets.Length >= 18, $"Fusion has ≥ 18 factory presets ({presets.Length})");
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

    private static IEnumerable<(bool, string)> CheckNestedFileState(string dir)
    {
        string irPath = Path.Combine(dir, "ir-test.wav");
        string missingPath = Path.Combine(dir, "does-not-exist.wav");
        WavWriter.WriteStereo(irPath, 0.05, Rate, i =>
        {
            double env = Math.Exp(-i / (Rate * 0.01));
            double v = 0.5 * env * Math.Sin(2 * Math.PI * 1000 * i / Rate);
            return (v, v * 0.9);
        });

        using var engine = new AudioEngine();
        // Effect Rack chain: Chamber (kind 20) real file load + state round-trip + invalid addresses.
        var audioTrack = engine.Tracks.AddAudio();
        int rackSlot = audioTrack.Devices.AddAudioEffectIndex(5);
        var rack = audioTrack.Devices.EffectRackAt(rackSlot);
        int rackChamber = rack.AddAudioEffect(0, 20);
        var rackTarget = rack.GetChainDeviceTarget(0, rackChamber);
        var rackChainFx = rackTarget?.AudioEffect;
        bool rackInvalid = !rack.LoadChainDeviceFile(99, 0, irPath)
            && !rack.LoadChainDeviceFile(0, 99, irPath)
            && !rack.LoadChainDeviceFile(0, rackChamber, missingPath);
        bool rackLoaded = rackChainFx is not null && rackChainFx.LoadFile(irPath);
        string rackIrName = rack.GetChainDeviceText(0, rackChamber, 2);
        byte[] rackState = rackChainFx?.CaptureState() ?? Array.Empty<byte>();
        int rackChamber2 = rack.AddAudioEffect(0, 20);
        string rackBeforeRestore = rack.GetChainDeviceText(0, rackChamber2, 2);
        var rackChainFx2 = rack.GetChainDeviceTarget(0, rackChamber2)?.AudioEffect;
        bool rackRestored = rackChainFx2 is not null && rackState.Length > 0 && rackChainFx2.TrySetState(rackState);
        string rackAfterRestore = rack.GetChainDeviceText(0, rackChamber2, 2);
        yield return (rackInvalid && rackLoaded && rackIrName == "ir-test"
            && rackBeforeRestore.Length == 0 && rackRestored && rackAfterRestore == "ir-test",
            $"rack chain device load_file/set_state round-trip with Chamber ({rackIrName} -> {rackAfterRestore})");

        // Rhythm voice: Chamber (kind 20) real file load + state round-trip + invalid addresses.
        var rhythmTrack = engine.Tracks.AddInstrument(InstrumentKind.RhythmMachine);
        var rhythm = rhythmTrack.Rhythm;
        int voiceChamber = rhythm.AddVoiceDevice(0, 20);
        var voiceTarget = rhythm.GetVoiceDeviceTarget(0, voiceChamber);
        var voiceChainFx = voiceTarget?.AudioEffect;
        bool voiceInvalid = !rhythm.LoadVoiceDeviceFile(99, 0, irPath)
            && !rhythm.LoadVoiceDeviceFile(0, 99, irPath)
            && !rhythm.LoadVoiceDeviceFile(0, voiceChamber, missingPath);
        bool voiceLoaded = voiceChainFx is not null && voiceChainFx.LoadFile(irPath);
        string voiceIrName = rhythm.GetVoiceDeviceText(0, voiceChamber, 2);
        byte[] voiceState = voiceChainFx?.CaptureState() ?? Array.Empty<byte>();
        int voiceChamber2 = rhythm.AddVoiceDevice(0, 20);
        string voiceBeforeRestore = rhythm.GetVoiceDeviceText(0, voiceChamber2, 2);
        var voiceChainFx2 = rhythm.GetVoiceDeviceTarget(0, voiceChamber2)?.AudioEffect;
        bool voiceRestored = voiceChainFx2 is not null && voiceState.Length > 0 && voiceChainFx2.TrySetState(voiceState);
        string voiceAfterRestore = rhythm.GetVoiceDeviceText(0, voiceChamber2, 2);
        yield return (voiceInvalid && voiceLoaded && voiceIrName == "ir-test"
            && voiceBeforeRestore.Length == 0 && voiceRestored && voiceAfterRestore == "ir-test",
            $"rhythm voice device load_file/set_state round-trip with Chamber ({voiceIrName} -> {voiceAfterRestore})");
    }

    private static (bool, string) CheckDeviceGuide()
    {
        string guide = Nota.Mcp.Skills.SkillLibrary.BuiltIn.ForDevice("audio", Kind)?.Body ?? "";
        string[] algos =
        [
            "Spectral", "Weave", "Braid", "Pulse", "Shape", "Harmonic", "Resonate",
            "Clear", "Lattice", "Fracture", "Voice", "Convolve", "Mosaic", "Transplant",
        ];
        bool ok = guide.Contains("15 algorithms") && algos.All(a => guide.Contains(a, StringComparison.Ordinal));
        return (ok, "MCP device skill for Nota Fusion lists all 15 algorithms");
    }
}
