// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Application;
using Nota.Application.Editing;
using Nota.Engine;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class FossilTests
{
    public static IEnumerable<(bool, string)> Run()
    {
        static float[] Tone(double hz) => Enumerable.Range(0, 24000)
            .Select(i => (float)Math.Sin(Math.Tau * hz * i / 48000)).ToArray();
        var low = FossilModel.Capture(Tone(100), 48000, 1, "Bass")!;
        var high = FossilModel.Capture(Tone(4500), 48000, 1, "Bell")!;
        yield return (low[0] > high[0] && high[6] > low[6], "Fossil separates low and high captures");
        yield return (FossilModel.Capture(new float[2048], 48000, 0, "") is null, "Fossil rejects silent captures");
        using var engine = new Nota.Engine.Engine();
        var track = engine.Tracks.AddInstrument(InstrumentKind.Fossil);
        var edit = track.Devices.EditInstrument();
        yield return (track.Devices.InstrumentKind == 21 && edit.Count == 75 && edit.Id(74) == "view",
            "Fossil is available through the track ABI with S/L view");
        var catalog = new FactoryPresetCatalog();
        var presets = catalog.All().Where(x => x.IsInstrument && x.BuiltinKind == 21).ToList();
        var ids = Enumerable.Range(0, edit.Count).Select(edit.Id).ToHashSet();
        yield return (presets.Count == 24 && presets.Select(x => x.Category).Distinct().Count() == 6 &&
             presets.All(x => catalog.Document(x.Id)!.NamedParams!.Keys.All(ids.Contains)),
            "Fossil presets use registered parameter IDs");
        yield return (track.Devices.InstrumentSupportsMpe, "Fossil advertises per-note expression");
        var provenance = new Nota.Application.Samples.SampleProvenance(engine.Tracks);
        var previews = new List<float[]>();
        foreach (var preset in presets)
        {
            string error = catalog.ApplyInPlace(track, engine.History, provenance, preset.Id, -1);
            var preview = new float[8192];
            engine.RenderOffline(preview, 4096, 48000);
            engine.Midi.NoteOn(track, 60, .85f);
            engine.RenderOffline(preview, 4096, 48000);
            engine.Midi.NoteOff(track, 60);
            yield return (error == "" && preview.All(float.IsFinite) && preview.Any(x => Math.Abs(x) > .0001f)
                && !previews.Any(other => preview.SequenceEqual(other)), $"Fossil renders {preset.DisplayName}");
            previews.Add(preview);
        }
        var source = engine.Tracks.AddAudio();
        var audio = Tone(4500);
        int clip = source.PasteAudioFrames(audio.SelectMany(v => new[] { v, v }).ToArray(), audio.Length, 0, "Bell");
        var mono = new float[audio.Length];
        int read = source.Clips.ReadAudioMono(clip, mono, out var sampleRate);
        var profile = FossilModel.Capture(mono.AsSpan(0, read), sampleRate, 1, "Bell")!;
        yield return (read == audio.Length && profile[6] > profile[0], "Fossil reads an Arrangement recording");
        var change = profile.Select((value, i) => (FossilModel.Layer(1) + 2 + i, value)).ToArray();
        edit.WriteParameters(change);
        engine.Tracks.Remove(source);
        var patch = PresetService.Capture(track, engine.Audio, provenance, -1, "Test Fossil")!;
        string warning = catalog.ApplyInPlace(track, engine.History, provenance, "fossil/Glass strings", -1);
        yield return (warning == "" && Math.Abs(edit.Get(0) - .9f) < .001f, "Fossil applies Glass strings");
        warning = PresetService.ApplyInPlace(patch, track, engine.History, provenance, -1);
        yield return (warning == "" && change.All(pair => Math.Abs(edit.Get(pair.Item1) - pair.value) < .00001f),
            "Fossil restores a captured user preset after removing the recording");
        edit.Set(74, 1);
        var buffer = new float[1024];
        engine.RenderOffline(buffer, 512, 48000);
        engine.Midi.NoteOn(track, 60, .9f);
        engine.RenderOffline(buffer, 512, 48000);
        yield return (buffer.All(float.IsFinite) && buffer.Any(x => Math.Abs(x) > .0001), "Fossil MIDI produces audio");
        var dir = Path.Combine(Path.GetTempPath(), "nota-fossil-" + Guid.NewGuid().ToString("N"));
        try
        {
            ProjectService.Save(ProjectService.Capture(engine.Project(), new TransportState(120, 1, false, false), []), dir, engine.Audio);
            using var other = new Nota.Engine.Engine();
            var warnings = ProjectService.Apply(ProjectService.Load(dir), other.Project(), dir);
            var restored = other.Tracks.At(0)!.Devices.EditInstrument();
            yield return (warnings.Count == 0 && restored.Count == 75 && restored.Get(74) == 1 &&
                change.All(pair => Math.Abs(restored.Get(pair.Item1) - pair.value) < .00001f),
                "Fossil capture and S view survive project save and reopen without the source");
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }
}
