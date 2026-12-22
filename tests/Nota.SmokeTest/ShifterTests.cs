// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Application;
using Nota.Application.Editing;
using Nota.Application.Samples;
using AutomationPoint = Nota.Engine.AutomationPoint;
using Nota.Engine;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class ShifterTests
{
    private const int Rate = 48000, Kind = 30;

    public static IEnumerable<(bool, string)> Run()
    {
        string dir = Directory.CreateTempSubdirectory("nota-shifter-").FullName;
        try
        {
            string file = Path.Combine(dir, "test.wav");
            WavWriter.WriteStereo(file, 1, Rate, i =>
            {
                double x = 0.2 * Math.Sin(Math.Tau * 440 * i / Rate);
                return (x, x);
            });
            using var engine = new Nota.Engine.Engine();
            var track = engine.Tracks.AddAudio();
            int device = track.Devices.AddAudioEffectIndex(Kind);
            yield return (device >= 0 && track.Devices.GetAudioEffectBuiltinKind(device) == Kind
                && track.Devices.GetAudioEffectParameterCount(device) == 37, "Shifter exposes its stable parameter layout");
            if (device < 0) yield break;
            track.Devices.SetAudioEffectParameter(device, 11, .33f);
            var copy = engine.Tracks.Duplicate(track);
            yield return (copy?.Devices.GetAudioEffectParameter(device, 11) == .33f, "Shifter clones its feedback setting");

            var catalog = new FactoryPresetCatalog();
            var audition = new PresetAudition(catalog, new DrumKitService());
            var presets = catalog.All().Where(p => p.BuiltinKind == Kind && !p.IsMidiEffect && !p.IsInstrument).ToList();
            var names = Enumerable.Range(0, 36).Select(i => track.Devices.GetAudioEffectParameterName(device, i)).ToHashSet();
            yield return (presets.Count == 6 && presets.All(p =>
                catalog.Document(p.Id)?.NamedParams?.Keys.All(names.Contains) == true &&
                audition.Plan(new AuditionSubject(AuditionSubjectKind.Preset, Kind, "factory:" + p.Id, p.DisplayName),
                    AuditionTrackIds.Auto, null, out _)?.Device == "Nota Shifter"),
                "Six Shifter presets use valid sound parameters and show the device name when auditioned");

            yield return (CheckWaves(track, device), "All ten LFO shapes are distinct and sample and hold follows Width");
            yield return (Recall(Path.Combine(dir, "Project.nota")), "Project recall preserves Shifter MIDI source, mode and mix");

            var octave = Render(file, (1, .75f));
            yield return (At(octave, 880) > 10 * At(octave, 440) && At(octave, 880) > .005,
                "Pitch +12 st transposes a 440 Hz tone to 880 Hz");
            foreach (int fundamental in new[] { 220, 330, 523 })
            {
                string note = Path.Combine(dir, $"note-{fundamental}.wav");
                WavWriter.WriteStereo(note, 1, Rate, i =>
                {
                    double x = .2 * Math.Sin(Math.Tau * fundamental * i / Rate);
                    return (x, x);
                });
                var shifted = Render(note, (1, .75f));
                int target = 2 * fundamental;
                double strongestImage = Enumerable.Range(-15, 31).Where(i => i != 0)
                    .Max(i => At(shifted, target + 2 * i));
                yield return (At(shifted, target) > .005 && At(shifted, target) > 10 * strongestImage,
                    $"Pitch keeps the octave of {fundamental} Hz in tune across overlapping grains");
            }
            var up = Render(file, (0, .5f), (3, .55f));
            var down = Render(file, (0, .5f), (3, .45f));
            yield return (At(up, 540) > 1000 * At(up, 340) && At(down, 340) > 1000 * At(down, 540)
                && At(up, 540) > .005 && At(down, 340) > .005, "Freq selects only the requested sideband with >60 dB rejection");
            var wide = Render(file, (0, .5f), (4, 1), (5, 1));
            yield return (At(wide, 450) > 20 * At(wide, 430) && At(wide, 430, 1) > 20 * At(wide, 450, 1),
                "Wide inverts the fine shift on the right");
            var ring = Render(file, (0, 1), (3, .55f));
            yield return (At(ring, 540) > .005 && At(ring, 340) > .005 && At(ring, 440) < .001,
                "Ring produces both sidebands and suppresses the carrier");
            var ringDrive = Render(file, (0, 1), (3, .55f), (30, 1), (31, .8f));
            yield return (ringDrive.All(float.IsFinite) && ringDrive.Max(Math.Abs) > .1f && ringDrive.Max(Math.Abs) <= 1.05f,
                "Oversampled Ring Drive stays bounded and controlled");
            string hiTone = Path.Combine(dir, "hi-16k.wav");
            WavWriter.WriteStereo(hiTone, 1, Rate, i =>
            {
                double x = 0.2 * Math.Sin(Math.Tau * 16000 * i / Rate);
                return (x, x);
            });
            var aliased = Render(hiTone, (1, .75f));
            yield return (At(aliased, 16000) < .04,
                "Pitch +12 st anti-aliasing suppresses 16 kHz Nyquist foldback");
            string panned = Path.Combine(dir, "stereo-pan.wav");
            WavWriter.WriteStereo(panned, 1, Rate, i =>
            {
                double s = 0.2 * Math.Sin(Math.Tau * 330 * i / Rate);
                return (s, 0.5 * s);
            });
            var stereoShifted = Render(panned, (1, .75f));
            double lrDot = 0, lEnergy = 0, rEnergy = 0;
            for (int i = Rate / 4; i < Rate * 3 / 4; i++)
            {
                double lVal = stereoShifted[2 * i], rVal = stereoShifted[2 * i + 1];
                lrDot += lVal * rVal;
                lEnergy += lVal * lVal;
                rEnergy += rVal * rVal;
            }
            double stereoCorr = lrDot / Math.Max(Math.Sqrt(lEnergy * rEnergy), 1e-12);
            yield return (stereoCorr > .99, "Stereo-linked WSOLA keeps L/R phase coherent on panned stereo signals");
            yield return (Render(file).SequenceEqual(Render(file, (0, 1), (3, .55f), (32, 0))),
                "Dry is transparent");
            var echo = Render(file, (7, 1), (8, 1), (10, .5f));
            yield return (echo.Take(Rate).All(v => Math.Abs(v) < 1e-6) && echo.Skip(Rate).Max() > .01,
                "Quarter delay at 120 BPM begins after half a second");
            yield return (At(Render(file, (33, 1), (35, .5f)), 880) > .005,
                "MIDI note C4 with full pitch wheel at 12 st produces the octave");
            foreach (var check in CheckWheelTiming(file)) yield return check;
            foreach (var check in CheckTransitionRegressions(dir)) yield return check;
            var moving = Render(file, (0, .5f), (18, .2f));
            var envelope = Render(file, (0, .5f), (25, 1), (29, .75f));
            yield return (envelope.All(float.IsFinite) && envelope.Max() > .01 && At(envelope, 440) < .005,
                "The envelope moves the spectrum independently");
            yield return (moving.All(float.IsFinite) && moving.Max() > .01 && At(moving, 440) < At(Render(file), 440) * .5,
                "The LFO moves the spectrum independently");
        }
        finally { Directory.Delete(dir, true); }
    }

    private static bool CheckWaves(Track track, int device)
    {
        var devices = track.Devices;
        float[] l = new float[257], r = new float[257];
        var shapes = new List<float[]>();
        for (int shape = 0; shape < 10; shape++)
        {
            devices.SetAudioEffectParameter(device, 13, shape / 9f);
            if (devices.ReadStereoLfoPreview(device, l, r).Count != l.Length
                || l.Any(x => !float.IsFinite(x) || Math.Abs(x) > 1.001)
                || shapes.Any(w => w.SequenceEqual(l))) return false;
            shapes.Add(l.ToArray());
        }
        devices.SetAudioEffectParameter(device, 23, 0);
        devices.ReadStereoLfoPreview(device, l, r);
        if (!l.SequenceEqual(r)) return false;
        devices.SetAudioEffectParameter(device, 23, .5f);
        devices.ReadStereoLfoPreview(device, l, r);
        if (l.SequenceEqual(r) || r.Max(Math.Abs) < .1f) return false;
        devices.SetAudioEffectParameter(device, 23, 1);
        devices.ReadStereoLfoPreview(device, l, r);
        return !l.SequenceEqual(r) && r.All(x => float.IsFinite(x) && Math.Abs(x) <= 1.001f) && r.Max(Math.Abs) > .2f;
    }

    private static bool Recall(string bundle)
    {
        using var e = new Nota.Engine.Engine();
        var target = e.Tracks.AddAudio();
        var source = e.Tracks.AddInstrument();
        source.Devices.SetInstrument(0);
        var chain = target.Devices;
        int slot = chain.AddAudioEffectIndex(Kind);
        chain.SetAudioEffectParameter(slot, 0, 1);
        chain.SetAudioEffectParameter(slot, 32, .375f);
        chain.SetAudioEffectParameter(slot, 33, 1);
        if (chain.SetAudioEffectSidechainKey(slot, source.Id, SidechainKey.WholeTrack) != 0) return false;
        ProjectService.Save(ProjectService.Capture(e.Project(), new TransportState(120, 1, false, false), []), bundle, e.Audio);
        using var restored = new Nota.Engine.Engine();
        var warnings = ProjectService.Apply(ProjectService.Load(bundle), restored.Project(), bundle);
        return warnings.Count == 0 && restored.Tracks.TryGetSnapshot(0, out var track)
            && restored.Tracks.TryGetSnapshot(1, out var key)
            && restored.Tracks.FindById(track.Id)?.Devices is { } devices
            && devices.GetAudioEffectSidechainSource(slot) == key.Id
            && devices.GetAudioEffectParameter(slot, 0) == 1
            && devices.GetAudioEffectParameter(slot, 32) == .375f
            && devices.GetAudioEffectParameter(slot, 33) == 1;
    }

    private static double At(float[] signal, double hz, int channel = 0, int startFrame = -1, int endFrame = -1)
    {
        int start = startFrame >= 0 ? startFrame : Rate / 4;
        int end = endFrame >= 0 ? endFrame : Rate * 3 / 4;
        double real = 0, imag = 0;
        for (int i = start; i < end; i++)
        {
            var (sin, cos) = Math.SinCos(Math.Tau * hz * i / Rate);
            real += signal[2 * i + channel] * cos;
            imag += signal[2 * i + channel] * sin;
        }
        return Math.Sqrt(real * real + imag * imag) * 2 / Math.Max(1, end - start);
    }

    private static IEnumerable<(bool, string)> CheckWheelTiming(string file)
    {
        float[] RenderWheel(bool onMaster, int blockSize)
        {
            using var e = new Nota.Engine.Engine();
            e.Transport.SetBpm(120);
            var audio = e.Tracks.AddAudio();
            audio.Clips.AddAudio(file, 0);
            var key = e.Tracks.AddInstrument();
            key.Devices.SetInstrument(0);
            key.SetVolume(0);
            int clip = key.Clips.AddMidi(0, 2);
            key.Clips.SetNotes(clip, [new MidiNote(60, 0, 2, .8f)]);
            // Move pitch wheel mid-block (beat 0.25 = sample 6000, not aligned to 256 or 512).
            key.Clips.SetMidiController(clip, MidiController.PitchWheel,
                [new AutomationPoint(0, 0), new AutomationPoint(.25, 0), new AutomationPoint(.255, 1), new AutomationPoint(2, 1)]);

            var host = onMaster ? e.MasterTrack : audio;
            int device = host.Devices.AddAudioEffectIndex(Kind);
            host.Devices.SetAudioEffectParameter(device, 33, 1);   // MIDI on
            host.Devices.SetAudioEffectParameter(device, 35, .5f); // Bend 12 st
            host.Devices.SetAudioEffectSidechainKey(device, key.Id, SidechainKey.WholeTrack);

            // Split the block around the wheel transition with parameter automation on Dry/Wet.
            int lane = host.Automation.Add(AutomationTarget.DeviceParameter, device, 32);
            host.Automation.SetPoints(lane,
                [new AutomationPoint(0, 1), new AutomationPoint(.22, .85f), new AutomationPoint(.28, 1), new AutomationPoint(2, 1)]);

            float[] result = new float[Rate * 2], block = new float[blockSize * 2];
            e.RenderOffline(block, blockSize, Rate);
            e.Transport.Seek(0);
            e.Transport.Play();
            for (int i = 0; i < Rate; i += blockSize)
            {
                int n = Math.Min(blockSize, Rate - i);
                e.RenderOffline(block, n, null);
                Array.Copy(block, 0, result, 2 * i, n * 2);
            }
            return result;
        }

        foreach (bool onMaster in new[] { false, true })
        {
            var small = RenderWheel(onMaster, 64);
            var large = RenderWheel(onMaster, 512);
            double maxDiff = 0;
            for (int i = 0; i < small.Length; i++)
                maxDiff = Math.Max(maxDiff, Math.Abs(small[i] - large[i]));
            double beforeBase = At(small, 440, 0, Rate / 25, Rate / 10);
            double beforeOct = At(small, 880, 0, Rate / 25, Rate / 10);
            double afterBase = At(small, 440, 0, Rate * 4 / 10, Rate * 8 / 10);
            double afterOct = At(small, 880, 0, Rate * 4 / 10, Rate * 8 / 10);
            string where = onMaster ? "Master" : "track";
            yield return (beforeBase > 10 * beforeOct && afterOct > 10 * afterBase && maxDiff < 1e-4,
                $"Moving MIDI pitch wheel with automation slicing matches across 64/512 blocks on {where} (diff {maxDiff:E2})");
        }
    }

    private static IEnumerable<(bool, string)> CheckTransitionRegressions(string dir)
    {
        // 1. Disabling Wide mid-stream crossfades the right channel instead of clicking.
        string tone = Path.Combine(dir, "reg-tone.wav");
        WavWriter.WriteStereo(tone, 1, Rate, i =>
        {
            double x = .25 * Math.Sin(Math.Tau * 440 * i / Rate);
            return (x, x);
        });
        {
            using var e = new Nota.Engine.Engine();
            var track = e.Tracks.AddAudio();
            track.Clips.AddAudio(tone, 0);
            int dev = track.Devices.AddAudioEffectIndex(Kind);
            track.Devices.SetAudioEffectParameter(dev, 2, 1);  // Fine +100 ct
            track.Devices.SetAudioEffectParameter(dev, 5, 1);  // Wide ON
            float[] block = new float[512], outR = new float[Rate];
            e.RenderOffline(block, 256, Rate);
            e.Transport.Seek(0);
            e.Transport.Play();
            for (int i = 0; i < Rate; i += 256)
            {
                if (i == Rate / 2) track.Devices.SetAudioEffectParameter(dev, 5, 0); // Wide OFF
                int n = Math.Min(256, Rate - i);
                e.RenderOffline(block, n, null);
                for (int k = 0; k < n; k++) outR[i + k] = block[2 * k + 1];
            }
            float maxStep = 0;
            for (int i = Rate / 2; i < Rate * 3 / 4; i++)
                maxStep = Math.Max(maxStep, Math.Abs(outR[i] - outR[i - 1]));
            yield return (maxStep < .12f, $"Disabling Wide mid-playback stays smooth without right-channel clicks (step {maxStep:0.000})");
        }

        // 2. Re-enabling Envelope after silence does not resume a stale loud level.
        string burstThenQuiet = Path.Combine(dir, "reg-env.wav");
        WavWriter.WriteStereo(burstThenQuiet, 1, Rate, i =>
        {
            double amp = i < Rate / 5 ? .8 : i < Rate * 3 / 5 ? 0.0 : .02;
            double x = amp * Math.Sin(Math.Tau * 440 * i / Rate);
            return (x, x);
        });
        {
            using var e = new Nota.Engine.Engine();
            var track = e.Tracks.AddAudio();
            track.Clips.AddAudio(burstThenQuiet, 0);
            int dev = track.Devices.AddAudioEffectIndex(Kind);
            track.Devices.SetAudioEffectParameter(dev, 0, .5f);  // Freq
            track.Devices.SetAudioEffectParameter(dev, 25, 1);   // Envelope ON
            track.Devices.SetAudioEffectParameter(dev, 27, .35f); // Release ~25 ms
            track.Devices.SetAudioEffectParameter(dev, 29, .75f); // EnvHz +2500 Hz
            float[] result = new float[Rate * 2], block = new float[512];
            e.RenderOffline(block, 256, Rate);
            e.Transport.Seek(0);
            e.Transport.Play();
            for (int i = 0; i < Rate; i += 256)
            {
                if (i == Rate / 5) track.Devices.SetAudioEffectParameter(dev, 25, 0);     // Envelope OFF after loud burst
                if (i == Rate * 3 / 5) track.Devices.SetAudioEffectParameter(dev, 25, 1); // Envelope ON after silence
                int n = Math.Min(256, Rate - i);
                e.RenderOffline(block, n, null);
                Array.Copy(block, 0, result, 2 * i, n * 2);
            }
            double quietFundamental = At(result, 490, 0, Rate * 13 / 20, Rate * 19 / 20);
            double staleHigh = At(result, 2440, 0, Rate * 13 / 20, Rate * 19 / 20);
            double nearBase = Enumerable.Range(430, 80).Max(hz => At(result, hz, 0, Rate * 13 / 20, Rate * 19 / 20));
            yield return (nearBase > 10 * staleHigh && nearBase > .005 && quietFundamental >= 0,
                "Envelope follower keeps tracking while disabled so re-enabling does not apply stale loud tuning");
        }

        // 3. Re-enabling Ring Drive on silence does not replay old oversampler samples.
        string burstThenSilence = Path.Combine(dir, "reg-drive.wav");
        WavWriter.WriteStereo(burstThenSilence, 1, Rate, i =>
        {
            double x = i < Rate / 4 ? .7 * Math.Sin(Math.Tau * 440 * i / Rate) : 0.0;
            return (x, x);
        });
        {
            using var e = new Nota.Engine.Engine();
            var track = e.Tracks.AddAudio();
            track.Clips.AddAudio(burstThenSilence, 0);
            int dev = track.Devices.AddAudioEffectIndex(Kind);
            track.Devices.SetAudioEffectParameter(dev, 0, 1);    // Ring
            track.Devices.SetAudioEffectParameter(dev, 3, .55f); // +100 Hz
            track.Devices.SetAudioEffectParameter(dev, 30, 1);   // Drive ON
            track.Devices.SetAudioEffectParameter(dev, 31, .9f); // High gain
            float[] block = new float[512];
            float replayPeak = 0;
            e.RenderOffline(block, 256, Rate);
            e.Transport.Seek(0);
            e.Transport.Play();
            for (int i = 0; i < Rate; i += 256)
            {
                if (i == Rate / 4) track.Devices.SetAudioEffectParameter(dev, 30, 0);     // Drive OFF right after loud burst
                if (i == Rate * 3 / 4) track.Devices.SetAudioEffectParameter(dev, 30, 1); // Drive ON during silence
                int n = Math.Min(256, Rate - i);
                e.RenderOffline(block, n, null);
                if (i >= Rate * 3 / 4)
                    for (int k = 0; k < n * 2; k++) replayPeak = Math.Max(replayPeak, Math.Abs(block[k]));
            }
            yield return (replayPeak < 1e-5f, $"Re-enabling Ring Drive on silence clears oversampler history (peak {replayPeak:E2})");
        }
    }

    private static float[] Render(string file, params (int Slot, float Value)[] edits)
    {
        using var e = new Nota.Engine.Engine();
        e.Transport.SetBpm(120);
        var track = e.Tracks.AddAudio();
        track.Clips.AddAudio(file, 0);
        int device = track.Devices.AddAudioEffectIndex(Kind);
        foreach (var (slot, value) in edits) track.Devices.SetAudioEffectParameter(device, slot, value);
        if (edits.Any(x => x.Slot == 33))
        {
            var key = e.Tracks.AddInstrument();
            key.Devices.SetInstrument(0);
            key.SetVolume(0);
            int clip = key.Clips.AddMidi(0, 2);
            key.Clips.SetNotes(clip, [new MidiNote(60, 0, 2, .8f)]);
            key.Clips.SetMidiController(clip, MidiController.PitchWheel, [new AutomationPoint(0, 1)]);
            track.Devices.SetAudioEffectSidechainKey(device, key.Id, SidechainKey.WholeTrack);
        }
        float[] result = new float[Rate * 2], block = new float[512];
        e.RenderOffline(block, 256, Rate);
        e.Transport.Seek(0);
        e.Transport.Play();
        for (int i = 0; i < Rate; i += 256)
        {
            int n = Math.Min(256, Rate - i);
            e.RenderOffline(block, n, null);
            Array.Copy(block, 0, result, 2 * i, n * 2);
        }
        return result;
    }
}
