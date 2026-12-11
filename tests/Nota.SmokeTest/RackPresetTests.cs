// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// User presets for structural devices (#1044): racks retain their complete state and Grain
// retains the referenced source sample. The in-place rack path must remain one undo step.

using System.Reflection;
using Nota.Application;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class RackPresetTests
{
    public static IEnumerable<(bool ok, string label)> Run()
    {
        using var engine = new Nota.Engine.Engine();
        using var source = new NotaEngine(engine);
        int rack = source.AddInstrumentRackTrack();
        int chain = source.RackAddChain(rack, 6);
        source.RackAddChainDevice(rack, chain, 3);
        var rackPreset = PresetService.Capture(source, rack, -1, "Rack test");

        using var recalled = new NotaEngine();
        var rackRecallSpy = DispatchProxy.Create<IAudioEngine, PresetRecallSpy>();
        var rackCalls = (PresetRecallSpy)(object)rackRecallSpy;
        rackCalls.Engine = recalled;
        string rackWarn = rackPreset is null ? "missing" : PresetService.Apply(rackPreset, rackRecallSpy, -1);
        yield return (rackPreset is { BuiltinKind: 3, StateBase64.Length: > 0 } && rackWarn == "" && recalled.RackChainCount(1) == 1
                      && recalled.RackChainInstrumentKind(1, 0) == 6 && recalled.RackChainDeviceCount(1, 0) == 1,
            "preset: an Instrument Rack recalls its chains and devices");
        yield return (rackCalls.StateWrites == 1, "preset: a new Instrument Rack restores the state blob once");

        using var inPlace = new NotaEngine();
        int target = inPlace.AddInstrumentRackTrack();
        inPlace.RackAddChain(target, 0);
        inPlace.RackAddChain(target, 2);
        inPlace.ClearUndoHistory();
        string inPlaceWarn = rackPreset is null ? "missing" : PresetService.ApplyInPlace(rackPreset, inPlace, target, -1);
        bool restored = inPlace.RackChainCount(target) == 1 && inPlace.RackChainInstrumentKind(target, 0) == 6;
        bool undo = inPlace.Undo() && inPlace.RackChainCount(target) == 2;
        yield return (inPlaceWarn == "" && restored && undo, "preset: applying an Instrument Rack in place undoes as one step");

        int audio = source.AddAudioTrack();
        int effectRack = source.AddBuiltinDevice(audio, 5);
        int effectChain = source.RackDevAddChain(audio, effectRack, -1);
        source.RackDevAddChainDevice(audio, effectRack, effectChain, 1);
        var effectPreset = PresetService.Capture(source, audio, effectRack, "Effect rack test");
        using var effectRecalled = new NotaEngine();
        int effectTarget = effectRecalled.AddAudioTrack();
        string effectWarn = effectPreset is null ? "missing" : PresetService.Apply(effectPreset, effectRecalled, effectTarget);
        int effectChains = effectRecalled.RackDevChainCount(effectTarget, 0);
        int effectDevices = effectChains > 1 ? effectRecalled.RackDevChainDeviceCount(effectTarget, 0, 1) : -1;
        yield return (effectPreset is { BuiltinKind: 5, StateBase64.Length: > 0 } && effectWarn == "" && effectChains == 2 && effectDevices == 1,
            "preset: an Audio Effect Rack recalls its chains and devices");

        var legacyRack = DispatchProxy.Create<IAudioEngine, PresetRecallSpy>();
        var legacyCalls = (PresetRecallSpy)(object)legacyRack;
        var legacyPreset = new PresetDocument
        {
            Type = "builtin-effect",
            BuiltinKind = 5,
            NamedParams = new() { ["Macro 1"] = 0.75f },
        };
        string legacyWarning = PresetService.ApplyInPlace(legacyPreset, legacyRack, 1, 0);
        yield return (legacyWarning == "" && legacyCalls.LegacyParameter == 0.75f,
            "preset: a parameter-only Audio Effect Rack preset reaches the legacy parameter path");

        // Sources under the OS temp directory are deliberately not remembered as user samples.
        string wav = Path.Combine(Environment.CurrentDirectory, $"nota-rack-preset-{Guid.NewGuid():N}.wav");
        string scratch = Path.Combine(Path.GetTempPath(), $"nota-grain-review-{Guid.NewGuid():N}");
        try
        {
            WavWriter.WriteSine(wav, seconds: 0.05, freq: 220, sampleRate: 44100);
            int rackWithGrain = source.AddDrumRackTrack();
            int grainChain = source.RackAddChain(rackWithGrain, 10);
            source.RackDevChainGrainSetSample(rackWithGrain, -1, grainChain, wav, 49);
            var rackGrainPreset = PresetService.Capture(source, rackWithGrain, -1, "Rack Grain test");
            using var rackGrainRecalled = new NotaEngine();
            string rackGrainWarn = rackGrainPreset is null ? "missing" : PresetService.Apply(rackGrainPreset, rackGrainRecalled, -1);
            bool rackGrain = rackGrainRecalled.RackDevChainGrainInfo(1, -1, 0, out var rackGrainInfo)
                             && rackGrainInfo.RootNote == 49 && rackGrainInfo.SampleId != 0
                             && rackGrainRecalled.SampleSource(rackGrainInfo.SampleId) == Path.GetFullPath(wav);
            yield return (rackGrainPreset is { RackGrainSamples: [{ RootNote: 49 }] } && rackGrainWarn == "" && rackGrain,
                "preset: a Rack recalls a chained Nota Grain sample");

            using var nested = new NotaEngine();
            int outerTrack = nested.AddInstrumentRackTrack();
            int outerGrain = nested.RackAddChain(outerTrack, 10);
            int drumChain = nested.RackAddChain(outerTrack, 4);
            nested.RackDevChainGrainSetSample(outerTrack, -1, outerGrain, wav, 72);
            nested.ClearUndoHistory();
            var chainView = RackChainEngineProxy.Create(nested, drumChain);
            string nestedWarning = rackGrainPreset is null ? "missing" : PresetService.ApplyInPlace(rackGrainPreset, chainView, outerTrack, -1);
            int nestedAddress = RackMacroMapping.NestedRackBase - drumChain;
            bool nestedSample = HasChainSample(nested, outerTrack, nestedAddress, 0, 49, wav);
            bool outerUntouched = HasChainSample(nested, outerTrack, -1, outerGrain, 72, wav);
            bool nestedUndo = nested.Undo() && nested.RackDevChainCount(outerTrack, nestedAddress) == 0;
            yield return (nestedWarning == "" && nestedSample && outerUntouched && nestedUndo,
                "preset: nested Drum Rack restores its own Grain sample in one undo step");

            int secondChain = source.RackAddChain(rackWithGrain, 10);
            source.RackDevChainGrainSetSample(rackWithGrain, -1, secondChain, wav, 51);
            var partialPreset = PresetService.Capture(source, rackWithGrain, -1, "Partial Rack")!;
            partialPreset.RackGrainSamples![0].Sample = Path.Combine(scratch, "missing.wav");
            using var partialRecall = new NotaEngine();
            string partialWarning = PresetService.Apply(partialPreset, partialRecall, -1);
            yield return (partialWarning.Length > 0 && HasChainSample(partialRecall, 1, -1, secondChain, 51, wav),
                "preset: a missing Grain file does not prevent the next Rack chain from restoring");

            int grain = source.AddGrainSynthTrack();
            source.SetTrackGrainSample(grain, wav, 54);
            var grainPreset = PresetService.Capture(source, grain, -1, "Grain test");
            using var grainRecalled = new NotaEngine();
            string grainWarn = grainPreset is null ? "missing" : PresetService.Apply(grainPreset, grainRecalled, -1);
            int grainTrack = Enumerable.Range(0, grainRecalled.TrackCount).Select(i => grainRecalled.TryGetTrackInfo(i, out var t) ? t.Id : -1)
                .FirstOrDefault(id => id > 0 && grainRecalled.TrackInstrumentKind(id) == 10);
            NotaSamplerInfo info = default;
            bool sample = grainTrack > 0 && grainRecalled.TryGetGrainInfo(grainTrack, out info) && info.SampleId != 0 && info.RootNote == 54
                          && grainRecalled.SampleSource(info.SampleId) == Path.GetFullPath(wav);
            yield return (grainPreset is { BuiltinKind: 10, GrainSample: not null, GrainRootNote: 54 } && grainWarn == "" && sample,
                "preset: Nota Grain recalls its referenced sample and root note");

            string bundle = Path.Combine(scratch, "grain.nota");
            ProjectService.Save(ProjectService.Capture(grainRecalled, default, new List<string>()), bundle, grainRecalled);
            using var reopened = new NotaEngine();
            ProjectService.Apply(ProjectService.Load(bundle), reopened, bundle);
            var reopenedPreset = PresetService.Capture(reopened, 1, -1, "Reopened Grain");
            using var fromReopenedPreset = new NotaEngine();
            string reopenedWarning = reopenedPreset is null ? "missing" : PresetService.Apply(reopenedPreset, fromReopenedPreset, -1);
            yield return (reopenedWarning == "" && reopenedPreset is { GrainRootNote: 54, GrainSample: { } reopenedSample }
                && Path.GetDirectoryName(reopenedSample) == Path.Combine(bundle, "samples")
                && fromReopenedPreset.TryGetGrainInfo(1, out var restoredGrain)
                && restoredGrain.RootNote == 54 && fromReopenedPreset.SampleSource(restoredGrain.SampleId).Length > 0,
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

    private static bool HasChainSample(NotaEngine engine, int track, int rack, int chain, int root, string path)
        => engine.RackDevChainGrainInfo(track, rack, chain, out var info) && info.RootNote == root
           && info.SampleId != 0 && engine.SampleSource(info.SampleId) == Path.GetFullPath(path);
}

public class PresetRecallSpy : DispatchProxy
{
    public IAudioEngine? Engine { get; set; }
    public int StateWrites { get; private set; }
    public float LegacyParameter { get; private set; }

    protected override object? Invoke(MethodInfo? method, object?[]? args)
    {
        if (Engine is { } engine)
        {
            if (method!.Name == nameof(IAudioEngine.SetPluginState)) StateWrites++;
            return method.Invoke(engine, args);
        }

        switch (method!.Name)
        {
            case nameof(IAudioEngine.TrackDeviceBuiltinKind): return 5;
            case nameof(IAudioEngine.DeviceParamCount): return 1;
            case nameof(IAudioEngine.DeviceParamName): return "Macro 1";
            case nameof(IAudioEngine.DeviceParamFlags): return DeviceParamFlags.Sound;
            case nameof(IAudioEngine.DeviceSetParam): LegacyParameter = (float)args![3]!; return null;
            default: throw new NotSupportedException(method.Name);
        }
    }
}
