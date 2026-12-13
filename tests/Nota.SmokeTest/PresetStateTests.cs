// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Preset state (specs/048, #157): a device knows which preset it was loaded from, and says so
// once a sound parameter moves away from it. Applying a preset is one undo step with its name;
// copies and duplicates keep the name; a saved project reopens with it; view settings and tiny
// float noise don't count as changes. Also runnable alone: `--preset-state`.

using System.Text.Json.Nodes;
using Nota.Application;
using Nota.Application.Editing;
using Nota.Application.Samples;
using Nota.Engine;
using Nota.Infrastructure;
using Nota.Presentation;

namespace Nota.SmokeTest;

internal static class PresetStateTests
{
    private const int Eq = 0, Delay = 3, Arp = 0;

    public static IEnumerable<(bool ok, string label)> Run()
    {
        using var eng = new Nota.Engine.Engine();
        var samples = new SampleProvenance(eng.Tracks);
        yield return (DeviceChain.RunPresetTagSelfTest(eng), "preset: the engine self-test (tag inside a gesture undoes and redoes)");

        var cat = new FactoryPresetCatalog();
        var delays = cat.All().Where(p => !p.IsInstrument && !p.IsMidiEffect && p.BuiltinKind == Delay).Take(2).ToList();
        var synths = cat.All().Where(p => p.IsInstrument && p.BuiltinKind == 0 && p.DisplayName != "Init").Take(1).ToList();
        var arps = cat.All().Where(p => p.IsMidiEffect && p.BuiltinKind == Arp).Take(1).ToList();
        yield return (delays.Count == 2 && synths.Count == 1 && arps.Count == 1, "preset: factory presets for Delay, Synth and Arpeggiator");
        if (delays.Count < 2 || synths.Count < 1 || arps.Count < 1) yield break;
        var (a, b) = (delays[0], delays[1]);

        var track = eng.Tracks.AddInstrument();
        int d = track.Devices.AddAudioEffectIndex(Delay);
        const PresetSurfaceKind Fx = PresetSurfaceKind.Effect;
        const PresetSurfaceKind FxKind = PresetSurfaceKind.Effect;
        yield return (track.Devices.GetPresetTag(FxKind, d) == 0 && track.Devices.IsPresetModified(FxKind, d) == -1 && PresetEdit.Name(track, Fx, d) == "",
            "preset: a new device has no preset (Init)");
        yield return (track.Devices.GetPresetTag(FxKind, 9) == -1 && eng.Tracks.Master.Devices.GetPresetTag(FxKind, 99) == -1, "preset: no such device reads -1");

        int color = track.Devices.AddAudioEffectIndex(27);
        track.Devices.SetPresetTag(FxKind, color, "smoke:color", "Color");
        track.Devices.SetAudioEffectParameter(color, 28, 0);
        bool fftUnchanged = track.Devices.IsPresetModified(FxKind, color) == 0;
        track.Devices.SetAudioEffectParameter(color, 22, 1);
        bool gateChanged = track.Devices.IsPresetModified(FxKind, color) == 1;
        track.Devices.SetAudioEffectParameter(color, 22, 0);
        track.Devices.SetAudioEffectParameter(color, 31, 1);
        bool preChanged = track.Devices.IsPresetModified(FxKind, color) == 1;
        yield return (fftUnchanged && gateChanged && preChanged,
            "preset: Color FFT is excluded while Gate and Pre enable mark the preset changed");
        track.Devices.RemoveAudioEffect(color);

        eng.History.Clear();
        string w = PresetEdit.Apply(track, eng.Mixer, eng.History, Fx, d, a.Id, a.DisplayName,
            () => cat.ApplyInPlace(track, eng.History, samples, a.Id, d));
        yield return (w == "" && PresetEdit.Name(track, Fx, d) == a.DisplayName && track.Devices.IsPresetModified(FxKind, d) == 0,
            $"preset: applying \"{a.DisplayName}\" names the device, unchanged");
        var tag = track.Devices.GetPresetTagInfo(track.Devices.GetPresetTag(FxKind, d));
        yield return (tag is { } tg && tg.Id == a.Id && tg.Loaded.Length == track.Devices.GetAudioEffectParameterCount(d), "preset: the tag keeps the id and the loaded values");

        // Turning a sound knob marks it; turning it back clears it.
        float v0 = track.Devices.GetAudioEffectParameter(d, 0), lo = track.Devices.GetAudioEffectParameterMin(d, 0), hi = track.Devices.GetAudioEffectParameterMax(d, 0);
        float moved = v0 + (v0 < (lo + hi) / 2 ? 0.3f : -0.3f) * (hi - lo);
        track.Devices.SetAudioEffectParameter(d, 0, moved);
        yield return (track.Devices.IsPresetModified(FxKind, d) == 1, "preset: moving a parameter marks it changed");
        track.Devices.SetAudioEffectParameter(d, 0, v0);
        yield return (track.Devices.IsPresetModified(FxKind, d) == 0, "preset: moving it back clears the mark");
        track.Devices.SetAudioEffectParameter(d, 0, v0 + 1e-6f * (hi - lo));
        yield return (track.Devices.IsPresetModified(FxKind, d) == 0, "preset: float noise below the tolerance isn't a change");
        track.Devices.SetAudioEffectParameter(d, 0, v0);

        // One undo step per preset, name included.
        PresetEdit.Apply(track, eng.Mixer, eng.History, Fx, d, b.Id, b.DisplayName,
            () => cat.ApplyInPlace(track, eng.History, samples, b.Id, d));
        var afterB = Enumerable.Range(0, track.Devices.GetAudioEffectParameterCount(d)).Select(i => track.Devices.GetAudioEffectParameter(d, i)).ToArray();
        yield return (PresetEdit.Name(track, Fx, d) == b.DisplayName && track.Devices.IsPresetModified(FxKind, d) == 0,
            $"preset: switching to \"{b.DisplayName}\"");
        bool u1 = eng.History.Undo();
        yield return (u1 && PresetEdit.Name(track, Fx, d) == a.DisplayName && track.Devices.IsPresetModified(FxKind, d) == 0,
            "preset: undo brings back the previous preset's sound and name");
        bool u2 = eng.History.Undo();
        yield return (u2 && track.Devices.GetPresetTag(FxKind, d) == 0, "preset: undo again goes back to no preset");
        bool r1 = eng.History.Redo() && eng.History.Redo();
        var redone = Enumerable.Range(0, track.Devices.GetAudioEffectParameterCount(d)).Select(i => track.Devices.GetAudioEffectParameter(d, i)).ToArray();
        yield return (r1 && PresetEdit.Name(track, Fx, d) == b.DisplayName && redone.SequenceEqual(afterB),
            "preset: redo applies both again");

        // Init clears the name, as one step.
        PresetEdit.Apply(track, eng.Mixer, eng.History, Fx, d, "", "",
            () => cat.ResetInPlace(track, eng.History, samples, d, false));
        yield return (track.Devices.GetPresetTag(FxKind, d) == 0 && PresetEdit.Name(track, Fx, d) == "", "preset: Init clears the name");
        yield return (eng.History.Undo() && PresetEdit.Name(track, Fx, d) == b.DisplayName, "preset: undoing Init brings the name back");

        // A preset that doesn't apply leaves the name alone.
        PresetEdit.Apply(track, eng.Mixer, eng.History, Fx, d, "no-such-id", "Nope",
            () => cat.ApplyInPlace(track, eng.History, samples, "no-such-id", d));
        yield return (PresetEdit.Name(track, Fx, d) == b.DisplayName, "preset: an unknown preset leaves the name as it was");

        // Copies keep the name and the loaded values.
        int dup = track.Devices.DuplicateAudioEffect(d);
        yield return (dup >= 0 && PresetEdit.Name(track, Fx, dup) == b.DisplayName && track.Devices.IsPresetModified(FxKind, dup) == 0,
            "preset: a duplicate keeps the preset name");
        track.Devices.SetAudioEffectParameter(dup, 0, moved);
        yield return (track.Devices.IsPresetModified(FxKind, dup) == 1 && track.Devices.IsPresetModified(FxKind, d) == 0,
            "preset: changing the duplicate marks only the duplicate");
        var track2 = eng.Tracks.AddAudio();
        bool pasted = track.Devices.CopyAudioEffect(d) && track2.Devices.PasteAudioEffect(-1) is var pi && pi >= 0
                      && PresetEdit.Name(track2, Fx, pi) == b.DisplayName;
        yield return (pasted, "preset: copy and paste to another track keeps the name");
        track.Devices.MoveAudioEffect(dup, 0);
        yield return (PresetEdit.Name(track, Fx, 0) == b.DisplayName && track.Devices.IsPresetModified(FxKind, 0) == 1,
            "preset: a moved device keeps its name and its change");

        // View settings aren't the sound: EQ's analyzer switch doesn't mark it.
        int eq = track.Devices.AddAudioEffectIndex(Eq);
        PresetEdit.Apply(track, eng.Mixer, eng.History, Fx, eq, "test:eq", "Test EQ", () => "");
        int an = Enumerable.Range(0, track.Devices.GetAudioEffectParameterCount(eq)).FirstOrDefault(i => track.Devices.GetAudioEffectParameterName(eq, i) == "Analyzer", -1);
        if (an >= 0) track.Devices.SetAudioEffectParameter(eq, an, track.Devices.GetAudioEffectParameter(eq, an) > 0.5f ? 0f : 1f);
        yield return (an >= 0 && track.Devices.IsPresetModified(FxKind, eq) == 0, "preset: the EQ analyzer switch is a view setting, not a change");

        // The instrument and MIDI effects carry names too.
        var s = synths[0];
        PresetEdit.Apply(track, eng.Mixer, eng.History, PresetSurfaceKind.Instrument, -1, s.Id, s.DisplayName,
            () => cat.ApplyInPlace(track, eng.History, samples, s.Id, -1));
        yield return (PresetEdit.Name(track, PresetSurfaceKind.Instrument, -1) == s.DisplayName
                      && track.Devices.IsPresetModified(PresetSurfaceKind.Instrument, -1) == 0, $"preset: the Synth takes \"{s.DisplayName}\"");
        int view = InstrumentView.Index(track.Devices);
        if (view >= 0) track.Devices.SetPluginParameter(-1, view, track.Devices.GetPluginParameter(-1, view) > 0.5f ? 0f : 1f);
        yield return (track.Devices.IsPresetModified(PresetSurfaceKind.Instrument, -1) == 0, "preset: the card size (view) isn't a change");
        int sp = Enumerable.Range(0, track.Devices.GetPluginParameterCount(-1)).First(i => i != view);
        float sv = track.Devices.GetPluginParameter(-1, sp);
        track.Devices.SetPluginParameter(-1, sp, sv > 0.5f ? sv - 0.3f : sv + 0.3f);
        yield return (track.Devices.IsPresetModified(PresetSurfaceKind.Instrument, -1) == 1, "preset: a Synth knob marks it changed");

        var ap = arps[0];
        int m = track.Devices.AddMidiEffect(Arp);
        PresetEdit.Apply(track, eng.Mixer, eng.History, PresetSurfaceKind.MidiEffect, m, ap.Id, ap.DisplayName,
            () => cat.ApplyInPlace(track, eng.History, samples, ap.Id, m));
        yield return (PresetEdit.Name(track, PresetSurfaceKind.MidiEffect, m) == ap.DisplayName
                      && track.Devices.IsPresetModified(PresetSurfaceKind.MidiEffect, m) == 0, $"preset: the Arpeggiator takes \"{ap.DisplayName}\"");

        // Save → reopen: names, ids and the changed state come back.
        string dir = Path.Combine(Path.GetTempPath(), "nota-preset-" + Guid.NewGuid().ToString("N"));
        try
        {
            var doc = ProjectService.Capture(eng.Project(samples), new TransportState(120, 1, false, false), new List<string>());
            ProjectService.Save(doc, dir, eng.Audio);
            using var e2 = new Nota.Engine.Engine();
            ProjectService.Apply(ProjectService.Load(dir), e2.Project(), dir);
            Track? rtrack = null;
            for (int i = 0; i < e2.Tracks.Count; i++)
                if (e2.Tracks.TryGetSnapshot(i, out var ti) && ti.Kind == TrackKind.Instrument) { rtrack = e2.Tracks.At(i); break; }
            yield return (rtrack is not null && PresetEdit.Name(rtrack, Fx, 0) == b.DisplayName && rtrack.Devices.IsPresetModified(FxKind, 0) == 1
                          && PresetEdit.Name(rtrack, Fx, 1) == b.DisplayName && rtrack.Devices.IsPresetModified(FxKind, 1) == 0,
                "preset: a reopened project keeps each effect's preset and its changed state");
            yield return (rtrack is not null && rtrack.Devices.GetPresetTagInfo(rtrack.Devices.GetPresetTag(FxKind, 1))?.Id == b.Id, "preset: the preset id round-trips");
            yield return (rtrack is not null && PresetEdit.Name(rtrack, PresetSurfaceKind.Instrument, -1) == s.DisplayName
                          && rtrack.Devices.IsPresetModified(PresetSurfaceKind.Instrument, -1) == 1,
                "preset: the instrument reopens with its preset, still changed");
            yield return (rtrack is not null && PresetEdit.Name(rtrack, PresetSurfaceKind.MidiEffect, 0) == ap.DisplayName
                          && rtrack.Devices.IsPresetModified(PresetSurfaceKind.MidiEffect, 0) == 0,
                "preset: the MIDI effect reopens with its preset");
        }
        finally
        {
            try { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); } catch (IOException) { }
        }

        // A v25 project has no preset names: it migrates on and every device opens at Init.
        var old = ProjectMigrations.Migrate(new JsonObject { ["formatVersion"] = 25 });
        yield return (old["formatVersion"]?.GetValue<int>() == ProjectService.CurrentFormatVersion
                      && new DeviceDto().Preset is null && new InstrumentDto().Preset is null && new MidiDeviceDto().Preset is null,
            "preset: a v25 project migrates and opens with no preset names");

        foreach (var r in InPlaceDrops()) yield return r;
        foreach (var r in ReplacedInstruments()) yield return r;
    }

    // A preset dropped (or picked in the palette) onto the same kind of instrument changes the
    // sound in place: undo brings back the old sound together with the old name.
    private static IEnumerable<(bool, string)> InPlaceDrops()
    {
        using var eng = new Nota.Engine.Engine();
        var samples = new SampleProvenance(eng.Tracks);
        var cat = new FactoryPresetCatalog();
        var svc = new DeviceInsertService(eng.Tracks, eng.Mixer, eng.History, cat, null, null);
        var two = cat.All().Where(p => p.IsInstrument && p.BuiltinKind == 0 && p.DisplayName != "Init").Take(2).ToList();
        if (two.Count < 2) { yield return (false, "preset: two Synth presets for the in-place drop"); yield break; }
        var track = eng.Tracks.AddInstrument();
        track.Devices.SetInstrument(0);
        BrowserItem Row(FactoryPresetInfo p) => new() { Name = p.DisplayName, Kind = BrowserItemKind.Preset, Path = "factory:" + p.Id };
        float[] Sound() => Enumerable.Range(0, track.Devices.GetPluginParameterCount(-1)).Select(i => track.Devices.GetPluginParameter(-1, i)).ToArray();
        const PresetSurfaceKind Ins = PresetSurfaceKind.Instrument;

        var r1 = svc.ApplyPreset(Row(two[0]), new InsertTarget(track.Id, InPlace: true));
        var first = Sound();
        var r2 = svc.ApplyPreset(Row(two[1]), new InsertTarget(track.Id, InPlace: true));
        var second = Sound();
        yield return (r1.Ok && r2.Ok && !r2.InstrumentReplaced && PresetEdit.Name(track, Ins, -1) == two[1].DisplayName
                      && track.Devices.IsPresetModified(PresetSurfaceKind.Instrument, -1) == 0 && !first.SequenceEqual(second),
            $"preset: \"{two[1].DisplayName}\" dropped on the same instrument loads in place and names it");
        yield return (eng.History.Undo() && PresetEdit.Name(track, Ins, -1) == two[0].DisplayName && Sound().SequenceEqual(first),
            "preset: undoing an in-place drop brings back the old sound and the old name together");
        // Another kind of instrument replaces the tagged one: undo brings the old one back named.
        var others = cat.All().Where(p => p.IsInstrument && p.BuiltinKind > 0 && p.DisplayName != "Init").Take(1).ToList();
        if (others.Count == 0) { yield return (false, "preset: a preset for another instrument kind"); yield break; }
        var other = others[0];
        var r3 = svc.ApplyPreset(Row(other), new InsertTarget(track.Id, InPlace: true));
        bool swapped = r3.Ok && track.Devices.InstrumentKind == other.BuiltinKind && PresetEdit.Name(track, Ins, -1) == other.DisplayName;
        yield return (swapped && eng.History.Undo() && track.Devices.InstrumentKind == 0 && PresetEdit.Name(track, Ins, -1) == two[0].DisplayName,
            $"preset: undoing a swap to \"{other.DisplayName}\" brings back the old instrument with its name ({PresetEdit.Name(track, Ins, -1)})");
        yield return (eng.History.Redo() && track.Devices.InstrumentKind == other.BuiltinKind && PresetEdit.Name(track, Ins, -1) == other.DisplayName,
            $"preset: redo brings the swap back with its name ({PresetEdit.Name(track, Ins, -1)})");
    }

    // An edit that publishes a fresh instrument (a Mosaic program, a drum or Grain sample) is
    // still the preset the old one was loaded from: the name stays, undo and redo keep it.
    private static IEnumerable<(bool, string)> ReplacedInstruments()
    {
        using var eng = new Nota.Engine.Engine();
        string wav = Path.Combine(Path.GetTempPath(), $"nota-smoke-preset-{Guid.NewGuid():N}.wav");
        WavWriter.WriteSine(wav, seconds: 0.2, freq: 330, sampleRate: 44100);
        const PresetSurfaceKind Ins = PresetSurfaceKind.Instrument;
        var cases = new (string Kind, Func<Track> Add, Func<Track, bool> Edit)[]
        {
            ("Mosaic", () => eng.Tracks.AddInstrument(InstrumentKind.Mosaic), t => t.SetMosaicProgram(t.GetMosaicProgram() + "\n")),
            ("Rhythm", () => eng.Tracks.AddInstrument(InstrumentKind.RhythmMachine), t => t.Rhythm.SetVoiceSample(0, wav)),
            ("Grain", () => eng.Tracks.AddInstrument(InstrumentKind.GrainSynth), t => t.SetGrainSample(wav)),
            ("Sampler", () => eng.Tracks.AddInstrument(InstrumentKind.Sampler), t => t.SetSamplerSample(wav)),
        };
        try
        {
            foreach (var (kind, add, edit) in cases)
            {
                var track = add();
                track.Devices.SetPresetTag(PresetSurfaceKind.Instrument, -1, "smoke:" + kind, kind + " Preset");
                eng.History.Clear();
                bool edited = edit(track);
                yield return (edited && PresetEdit.Name(track, Ins, -1) == kind + " Preset",
                    $"preset: a {kind} edit that swaps in a fresh instrument keeps its name ({PresetEdit.Name(track, Ins, -1)})");
                yield return (eng.History.Undo() && PresetEdit.Name(track, Ins, -1) == kind + " Preset"
                              && eng.History.Redo() && PresetEdit.Name(track, Ins, -1) == kind + " Preset",
                    $"preset: undo and redo of the {kind} edit keep the name");
            }
        }
        finally { try { File.Delete(wav); } catch (IOException) { } }
    }
}
