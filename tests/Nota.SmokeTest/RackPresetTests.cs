// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// User presets for structural devices (#1044): racks retain their complete state and Grain
// retains the referenced source sample. The in-place rack path must remain one undo step.

using Nota.Application;
using Nota.Application.Samples;
using Nota.Engine;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class RackPresetTests
{
    public static IEnumerable<(bool ok, string label)> Run()
    {
        using var engine = new Nota.Engine.Engine();
        var samples = new SampleProvenance(engine.Tracks);
        var rack = engine.Tracks.AddInstrument(InstrumentKind.InstrumentRack);
        int chain = rack.Rack.AddChain(6);
        rack.Rack.AddChainDevice(chain, 3);
        var rackPreset = PresetService.Capture(rack, engine.Audio, samples, -1, "Rack test");

        using var recalled = new Nota.Engine.Engine();
        var recalledSamples = new SampleProvenance(recalled.Tracks);
        string rackWarn = rackPreset is null ? "missing" : PresetService.Apply(rackPreset, recalled.Tracks, recalled.History, recalledSamples);
        var recalledTrack = recalled.Tracks.FindById(1)!;
        yield return (rackPreset is { BuiltinKind: 3, StateBase64.Length: > 0 } && rackWarn == "" && recalledTrack.Rack.ChainCount == 1
                      && recalledTrack.Rack.GetChainInstrumentKind(0) == 6 && recalledTrack.Rack.GetChainDeviceCount(0) == 1,
            "preset: an Instrument Rack recalls its chains and devices");

        using var inPlace = new Nota.Engine.Engine();
        var inPlaceSamples = new SampleProvenance(inPlace.Tracks);
        var target = inPlace.Tracks.AddInstrument(InstrumentKind.InstrumentRack);
        target.Rack.AddChain(0);
        target.Rack.AddChain(2);
        inPlace.History.Clear();
        string inPlaceWarn = rackPreset is null ? "missing" : PresetService.ApplyInPlace(rackPreset, target, inPlace.History, inPlaceSamples, -1);
        bool restored = target.Rack.ChainCount == 1 && target.Rack.GetChainInstrumentKind(0) == 6;
        bool undo = inPlace.History.Undo() && target.Rack.ChainCount == 2;
        yield return (inPlaceWarn == "" && restored && undo, "preset: applying an Instrument Rack in place undoes as one step");

        var audio = engine.Tracks.AddAudio();
        int effectRack = audio.Devices.AddAudioEffectIndex(5);
        var audioRack = audio.Devices.EffectRackAt(effectRack);
        int effectChain = audioRack.AddChain(-1);
        audioRack.AddAudioEffect(effectChain, 1);
        var effectPreset = PresetService.Capture(audio, engine.Audio, samples, effectRack, "Effect rack test");
        using var effectRecalled = new Nota.Engine.Engine();
        var effectRecalledSamples = new SampleProvenance(effectRecalled.Tracks);
        var effectTarget = effectRecalled.Tracks.AddAudio();
        string effectWarn = effectPreset is null ? "missing" : PresetService.Apply(effectPreset, effectRecalled.Tracks, effectRecalled.History, effectRecalledSamples, effectTarget);
        var effectTargetRack = effectTarget.Devices.EffectRackAt(0);
        int effectChains = effectTargetRack.ChainCount;
        int effectDevices = effectChains > 1 ? effectTargetRack.GetChainDeviceCount(1) : -1;
        yield return (effectPreset is { BuiltinKind: 5, StateBase64.Length: > 0 } && effectWarn == "" && effectChains == 2 && effectDevices == 1,
            "preset: an Audio Effect Rack recalls its chains and devices");

        var legacyPreset = new PresetDocument
        {
            Type = "builtin-effect",
            BuiltinKind = 5,
            NamedParams = new() { ["Macro 1"] = 0.75f },
        };
        string legacyWarning = PresetService.ApplyInPlace(legacyPreset, effectTarget, effectRecalled.History, effectRecalledSamples, 0);
        yield return (legacyWarning == "" && effectTargetRack.ChainCount == 2,
            "preset: a parameter-only Audio Effect Rack preset reaches the legacy parameter path without clearing chains");

        var rackTrack = rack;
        var factory = new FactoryPresetCatalog();
        string chordPreset = factory.All().Single(p => p.IsMidiEffect && p.BuiltinKind == 1 && p.DisplayName == "Sub Octave").Id;
        int midiRackSlot = rackTrack.Devices.AddMidiEffect(6);
        var midiRack = rackTrack.Devices.MidiRackAt(midiRackSlot);
        int midiRackChain = midiRack.AddChain();
        engine.History.Clear();
        engine.History.BeginGroup();
        int slot = midiRack.AddChainDevice(midiRackChain, 1);
        var chordTarget = midiRack.GetChainDeviceTarget(midiRackChain, slot)!;
        string factoryWarning;
        try { factoryWarning = factory.ApplyRackMidiInPlace(chordTarget, chordPreset); }
        finally { engine.History.EndGroup(); }
        yield return (factoryWarning == "" && midiRack.GetChainDeviceParameter(midiRackChain, slot, 0) == -12f
            && midiRack.GetChainDeviceParameter(midiRackChain, slot, 16) == 1f
            && rackTrack.Rack.GetChainMidiCount(chain) == 0,
            "preset: a factory MIDI preset edits the child of a MIDI Effect Rack");
        yield return (engine.History.Undo() && midiRack.GetChainDeviceCount(midiRackChain) == 0
            && factory.ApplyRackMidiInPlace(chordTarget, chordPreset).Length > 0,
            "preset: undo removes the added MIDI child and expires its preset target");

        var midiPresetDirectory = Directory.CreateTempSubdirectory("nota-rack-midi-preset-");
        try
        {
            string path = PresetService.Save(new PresetDocument
            {
                Type = "builtin-midi-effect", DisplayName = "Legacy chord", BuiltinKind = 1,
                NamedParams = new() { ["Voice 1"] = 7f, ["Voice 2"] = 0f },
            }, midiPresetDirectory.FullName);
            int chord = rackTrack.Rack.AddChainMidi(chain, 1);
            var targetMidi = rackTrack.Rack.GetChainMidiTarget(chain, chord)!;
            string fileWarning = PresetService.ApplyRackMidiInPlace(PresetService.Load(path), targetMidi);
            yield return (fileWarning == "" && rackTrack.Rack.GetChainMidiParameter(chain, chord, 0) == 7f
                && rackTrack.Rack.GetChainMidiParameter(chain, chord, 16) == 1f
                && rackTrack.Rack.GetChainMidiParameter(chain, chord, 17) == 0f,
                "preset: a legacy Chord file enables the saved voices in an Instrument Rack MIDI chain");
        }
        finally { midiPresetDirectory.Delete(recursive: true); }

        int eqSlot = rackTrack.Rack.AddChainDevice(chain, 16);
        var eqTarget = rackTrack.Rack.GetChainDeviceTarget(chain, eqSlot)!;
        string factoryEq = factory.All().Single(p => p.BuiltinKind == 16 && !p.IsMidiEffect && !p.IsInstrument && p.DisplayName == "DJ Kill Bass").Id;
        eqTarget.TrySetParameter(11, 1f); // card size
        eqTarget.TrySetParameter(4, 1f);  // Mid Kill, unnamed in the factory preset
        string eqWarning = factory.ApplyRackEffectInPlace(eqTarget, factoryEq);
        yield return (eqWarning == "" && eqTarget.TryGetParameter(3, out float lowKill) && lowKill == 1f
            && eqTarget.TryGetParameter(4, out float midKill) && midKill == 0f
            && eqTarget.TryGetParameter(11, out float view) && view == 1f,
            "preset: an effect rack target resets unnamed sound params and keeps the editor size");

        var effectPresetDirectory = Directory.CreateTempSubdirectory("nota-rack-effect-preset-");
        try
        {
            string path = PresetService.Save(new PresetDocument
            {
                Type = "builtin-effect", DisplayName = "Legacy EQ-3", BuiltinKind = 16,
                Params = [0.75f],
            }, effectPresetDirectory.FullName);
            eqTarget.TrySetParameter(10, 1f);
            var document = PresetService.Load(path);
            string legacyEqWarning = PresetService.ApplyRackEffectInPlace(document, eqTarget);
            yield return (legacyEqWarning == "" && eqTarget.TryGetParameter(0, out float low) && low == 0.75f
                && eqTarget.TryGetParameter(10, out float range) && range == 0f,
                "preset: a positional EQ-3 file restores the Classic range in a rack");

            rackTrack.Rack.RemoveChainDevice(chain, eqSlot);
            rackTrack.Rack.AddChainDevice(chain, 16);
            yield return (PresetService.ApplyRackEffectInPlace(document, eqTarget).Length > 0
                && rackTrack.Rack.GetChainDeviceParameter(chain, eqSlot, 0) != 0.75f,
                "preset: an old rack effect target rejects a file after a same-kind replacement");
        }
        finally { effectPresetDirectory.Delete(recursive: true); }

        // Sources under the OS temp directory are deliberately not remembered as user samples.
        string wav = Path.Combine(Environment.CurrentDirectory, $"nota-rack-preset-{Guid.NewGuid():N}.wav");
        string scratch = Path.Combine(Path.GetTempPath(), $"nota-grain-review-{Guid.NewGuid():N}");
        try
        {
            WavWriter.WriteSine(wav, seconds: 0.05, freq: 220, sampleRate: 44100);
            var rackWithGrain = engine.Tracks.AddInstrument(InstrumentKind.DrumRack);
            int grainChain = rackWithGrain.Rack.AddChain(10);
            LoadChainGrain(rackWithGrain.Devices.EffectRackAt(-1), samples, grainChain, 49, wav);
            var rackGrainPreset = PresetService.Capture(rackWithGrain, engine.Audio, samples, -1, "Rack Grain test");
            using var rackGrainRecalled = new Nota.Engine.Engine();
            var rgrSamples = new SampleProvenance(rackGrainRecalled.Tracks);
            string rackGrainWarn = rackGrainPreset is null ? "missing" : PresetService.Apply(rackGrainPreset, rackGrainRecalled.Tracks, rackGrainRecalled.History, rgrSamples);
            var rgrTrack = rackGrainRecalled.Tracks.FindById(1)!;
            bool rackGrain = rgrTrack.Devices.EffectRackAt(-1).TryGetChainGrainInfo(0, out var rackGrainInfo)
                             && rackGrainInfo.RootNote == 49 && rackGrainInfo.SampleId != 0
                             && rgrSamples.GetSource(rackGrainInfo.SampleId) == Path.GetFullPath(wav);
            yield return (rackGrainPreset is { RackGrainSamples: [{ RootNote: 49 }] } && rackGrainWarn == "" && rackGrain,
                "preset: a Rack recalls a chained Nota Grain sample");

            using var nested = new Nota.Engine.Engine();
            var nestedSamples = new SampleProvenance(nested.Tracks);
            var outerTrack = nested.Tracks.AddInstrument(InstrumentKind.InstrumentRack);
            int outerGrain = outerTrack.Rack.AddChain(10);
            int drumChain = outerTrack.Rack.AddChain(4);
            LoadChainGrain(outerTrack.Devices.EffectRackAt(-1), nestedSamples, outerGrain, 72, wav);
            nested.History.Clear();
            var instrument = outerTrack.Rack.GetChainInstrumentTarget(drumChain)!.Instrument!;
            string nestedWarning = rackGrainPreset is null ? "missing" : PresetService.ApplyRackInstrumentInPlace(rackGrainPreset, instrument, nested.History, nestedSamples);
            var nestedRack = outerTrack.Rack.NestedRack(drumChain);
            bool nestedSample = HasChainSample(nestedRack, nestedSamples, 0, 49, wav);
            bool outerUntouched = HasChainSample(outerTrack.Devices.EffectRackAt(-1), nestedSamples, outerGrain, 72, wav);
            bool nestedUndo = nested.History.Undo() && nestedRack.ChainCount == 0;
            yield return (nestedWarning == "" && nestedSample && outerUntouched && nestedUndo,
                $"preset: nested Drum Rack restores its own Grain sample in one undo step (sample {nestedSample}, outer {outerUntouched}, undo {nestedUndo}, warning '{nestedWarning}')");

            int secondChain = rackWithGrain.Rack.AddChain(10);
            LoadChainGrain(rackWithGrain.Devices.EffectRackAt(-1), samples, secondChain, 51, wav);
            var partialPreset = PresetService.Capture(rackWithGrain, engine.Audio, samples, -1, "Partial Rack")!;
            partialPreset.RackGrainSamples![0].Sample = Path.Combine(scratch, "missing.wav");
            using var partialRecall = new Nota.Engine.Engine();
            var partialSamples = new SampleProvenance(partialRecall.Tracks);
            string partialWarning = PresetService.Apply(partialPreset, partialRecall.Tracks, partialRecall.History, partialSamples);
            yield return (partialWarning.Length > 0 && HasChainSample(partialRecall.Tracks.FindById(1)!.Devices.EffectRackAt(-1), partialSamples, secondChain, 51, wav),
                "preset: a missing Grain file does not prevent the next Rack chain from restoring");

            var grain = engine.Tracks.AddInstrument(InstrumentKind.GrainSynth);
            if (grain.SetGrainSample(wav, 54) && grain.TryGetGrainInfo(out var sourceGrain))
                samples.RememberSample(sourceGrain.SampleId, wav, keepBundleCopy: true);
            var grainPreset = PresetService.Capture(grain, engine.Audio, samples, -1, "Grain test");
            using var grainRecalled = new Nota.Engine.Engine();
            var grainSamples = new SampleProvenance(grainRecalled.Tracks);
            string grainWarn = grainPreset is null ? "missing" : PresetService.Apply(grainPreset, grainRecalled.Tracks, grainRecalled.History, grainSamples);
            var grainTrack = Enumerable.Range(0, grainRecalled.Tracks.Count).Select(i => grainRecalled.Tracks.At(i))
                .FirstOrDefault(t => t is not null && t.Devices.InstrumentKind == 10);
            SamplerInfo info = default;
            bool sample = grainTrack is not null && grainTrack.TryGetGrainInfo(out info) && info.SampleId != 0 && info.RootNote == 54
                          && grainSamples.GetSource(info.SampleId) == Path.GetFullPath(wav);
            yield return (grainPreset is { BuiltinKind: 10, GrainSample: not null, GrainRootNote: 54 } && grainWarn == "" && sample,
                "preset: Nota Grain recalls its referenced sample and root note");

            string bundle = Path.Combine(scratch, "grain.nota");
            ProjectService.Save(ProjectService.Capture(grainRecalled.Project(grainSamples), default, new List<string>()), bundle, grainRecalled.Audio);
            using var reopened = new Nota.Engine.Engine();
            var reopenedSamples = new SampleProvenance(reopened.Tracks);
            ProjectService.Apply(ProjectService.Load(bundle), reopened.Project(reopenedSamples), bundle);
            var reopenedPreset = PresetService.Capture(reopened.Tracks.FindById(1)!, reopened.Audio, reopenedSamples, -1, "Reopened Grain");
            using var fromReopenedPreset = new Nota.Engine.Engine();
            var fromSamples = new SampleProvenance(fromReopenedPreset.Tracks);
            string reopenedWarning = reopenedPreset is null ? "missing" : PresetService.Apply(reopenedPreset, fromReopenedPreset.Tracks, fromReopenedPreset.History, fromSamples);
            yield return (reopenedWarning == "" && reopenedPreset is { GrainRootNote: 54, GrainSample: { } reopenedSample }
                && Path.GetDirectoryName(reopenedSample) == Path.Combine(bundle, "samples")
                && fromReopenedPreset.Tracks.FindById(1)!.TryGetGrainInfo(out var restoredGrain)
                && restoredGrain.RootNote == 54 && fromSamples.GetSource(restoredGrain.SampleId).Length > 0,
                "preset: Grain saved after project reopen recalls the bundled sample");

            var audition = new PresetAudition(new FactoryPresetCatalog());
            string previewPath = PresetService.Save(grainPreset!, scratch);
            var subject = new AuditionSubject(AuditionSubjectKind.Preset, 10, previewPath, grainPreset!.DisplayName);
            var plan = audition.Plan(subject, AuditionTrackIds.Auto, null, out _);
            using var rig = engine.Preview.CreateAuditionRig();
            bool plays = plan is not null && plan.Build(rig)
                && rig.Render(plan.Notes.Span, plan.Bpm, plan.PhraseBeats, plan.TailSeconds, plan.Rolling) > 0;
            File.Delete(wav);
            using var missingRig = engine.Preview.CreateAuditionRig();
            yield return (plays && plan is not null && !plan.Build(missingRig),
                "preset: Grain audition renders its referenced sample and reports a missing file");
        }
        finally
        {
            File.Delete(wav);
            if (Directory.Exists(scratch)) Directory.Delete(scratch, recursive: true);
        }
    }

    private static void LoadChainGrain(EffectRack rack, SampleProvenance samples, int chain, int root, string path)
    {
        if (rack.SetChainGrainSample(chain, path, root) && rack.TryGetChainGrainInfo(chain, out var info))
            samples.RememberSample(info.SampleId, path, keepBundleCopy: true);
    }

    private static bool HasChainSample(EffectRack rack, SampleProvenance samples, int chain, int root, string path)
        => rack.TryGetChainGrainInfo(chain, out var info) && info.RootNote == root
           && info.SampleId != 0 && samples.GetSource(info.SampleId) == Path.GetFullPath(path);
}
