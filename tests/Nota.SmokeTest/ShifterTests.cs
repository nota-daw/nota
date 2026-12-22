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

    private static double At(float[] signal, double hz, int channel = 0)
    {
        double real = 0, imag = 0;
        for (int i = Rate / 4; i < Rate * 3 / 4; i++)
        {
            var (sin, cos) = Math.SinCos(Math.Tau * hz * i / Rate);
            real += signal[2 * i + channel] * cos;
            imag += signal[2 * i + channel] * sin;
        }
        return Math.Sqrt(real * real + imag * imag) * 2 / Rate;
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
