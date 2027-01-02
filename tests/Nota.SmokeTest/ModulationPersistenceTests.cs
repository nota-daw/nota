// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Application;
using Nota.Engine;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class ModulationPersistenceTests
{
    private const int SampleRate = 48000;

    public static IEnumerable<(bool, string)> Run()
    {
        string directory = Directory.CreateTempSubdirectory("nota-modulation-").FullName;
        try
        {
            foreach (var result in CheckLegacyBundle(directory)) yield return result;
            foreach (var result in CheckCycleRoundTrip(directory)) yield return result;
            foreach (var result in CheckMissingWavetable(directory)) yield return result;
            foreach (var result in CheckSharedTargetMigration(directory)) yield return result;
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    private static IEnumerable<(bool, string)> CheckLegacyBundle(string directory)
    {
        // The reference graph uses the field and route APIs used before the persistence migration.
        string wave = Path.Combine(directory, "source.wav");
        WavWriter.WriteStereo(wave, 1, SampleRate, i => (0.03 * Math.Sin(2 * Math.PI * 337 * i / SampleRate), 0.0));
        using var original = new Nota.Engine.Engine();
        var owner = original.Tracks.AddAudio().Modulation;
        var audible = original.Tracks.AddAudio();
        audible.Clips.AddAudio(wave, 0);
        int gain = audible.Devices.AddAudioEffectIndex(4);
        var master = original.Tracks.Master;
        int masterRack = master.Devices.AddAudioEffectIndex(5);
        var rack = master.Devices.EffectRackAt(masterRack);
        while (rack.ChainCount > 0) rack.RemoveChain(0);
        int chain = rack.AddChain(-1);
        int child = rack.AddAudioEffect(chain, 4);
        rack.DryWet = 1;

        int hole = owner.AddId(ModulatorKind.Macro);
        int free = owner.AddId(ModulatorKind.Lfo);
        int synced = owner.AddId(ModulatorKind.Lfo);
        int math = owner.AddId(ModulatorKind.Math);
        int scope = owner.AddId(ModulatorKind.Scope);
        owner.RemoveById(hole);
        owner.SetFieldById(free, 0, 4);   // Sample & Hold
        owner.SetFieldById(free, 1, 0);
        owner.SetFieldById(free, 2, 13);
        owner.SetFieldById(synced, 3, 0.25f);
        owner.SetFieldById(math, 10, free);
        owner.SetFieldById(math, 11, synced);
        owner.SetFieldById(math, 12, -0.125f);
        owner.SetFieldById(scope, 10, math);
        owner.SetFieldById(scope, 14, 1);
        owner.SetFieldById(scope, 15, 2);
        owner.SetFieldById(scope, 16, 4);
        owner.SetFieldById(scope, 17, 1);
        owner.SetFieldById(scope, 18, 188);

        int send = owner.AddCvLinkTo(math, audible.Id, gain, 0);
        int nested = owner.AddNestedCvLink(0, free, -1, -1, -1, -1, 0, master.Id, masterRack, chain, child, 0);
        owner.SetCvLinkBase(send, -6.5f);
        owner.SetCvLinkDepth(send, 0.25f);
        owner.SetCvLinkBase(nested, -3f);
        owner.SetCvLinkMode(nested, 1);
        owner.SetCvLinkDepth(nested, -0.5f);

        var captureWarnings = new List<string>();
        var document = ProjectService.Capture(original.Project(), new TransportState(120, 0, false, false), captureWarnings);
        document.FormatVersion = 37; // The first format supporting explicit targets on Master.
        string bundle = Path.Combine(directory, "legacy.nota");
        ProjectService.Save(document, bundle, original.Audio);
        var legacy = ProjectService.Load(bundle);
        using var reopened = new Nota.Engine.Engine();
        var warnings = ProjectService.Apply(legacy, reopened.Project(), bundle);
        var mods = reopened.Tracks.At(0)!.Modulation;
        int savedFree = mods.GetIdAt(0), savedSync = mods.GetIdAt(1), savedMath = mods.GetIdAt(2), savedScope = mods.GetIdAt(3);
        var recaptured = ProjectService.Capture(reopened.Project(), new TransportState(120, 0, false, false), captureWarnings);
        var state = recaptured.Tracks[0];
        yield return (captureWarnings.Count == 0 && warnings.Count == 0 && savedFree != free
            && state.Modulators[2].InputA == savedFree && state.Modulators[2].InputB == savedSync
            && state.Modulators[2].MathOffset == -0.125f
            && state.Modulators[3] is { InputA: var input, ScopeSync: true, ScopeWindowBeats: 2, ScopeZoom: 4, ScopeTrigger: 1, ScopeHeight: 188 }
            && input == savedMath && savedScope == state.Modulators[3].Id
            && state.CvLinks[0] is { TargetTrack: 1, Base: -6.5f, Depth: 0.25f, Mode: 0 }
            && state.CvLinks[1] is { TargetTrack: -2, TargetChain: 0, TargetSlot: 0, Base: -3f, Depth: -0.5f, Mode: 1 },
            "legacy bundle remaps Math/Scope IDs and round-trips cross-track and nested Master CV settings");

        var reference = Render(original, false, 4096);
        var bounce = Render(reopened, false, 4096);
        var variableReference = Render(original, true, 127, 1024, 4096);
        var live = Render(reopened, true, 127, 1024, 4096);
        float delta = reference.Zip(bounce, (a, b) => Math.Abs(a - b)).Max();
        float liveDelta = variableReference.Zip(live, (a, b) => Math.Abs(a - b)).Max();
        yield return (reference.Max(Math.Abs) > 0.001f && delta < 1e-6f && liveDelta < 1e-6f,
            $"legacy modulation produces equivalent PCM after reopen at multiple buffer sizes (bounce {delta:G3}, variable {liveDelta:G3})");
    }

    // specs/170: the new kinds, shapes, curves, and cables into modulators and other cables.
    private static IEnumerable<(bool, string)> CheckCycleRoundTrip(string directory)
    {
        string wave = Path.Combine(directory, "cycle.wav");
        WavWriter.WriteStereo(wave, 1, SampleRate, i => (0.2 * Math.Sin(2 * Math.PI * 441 * i / SampleRate), 0.0));
        using var original = new Nota.Engine.Engine();
        var track = original.Tracks.AddAudio();
        track.Clips.AddAudio(wave, 0);
        int gain = track.Devices.AddAudioEffectIndex(4);
        var mod = track.Modulation;
        int lfo = mod.AddId(ModulatorKind.Lfo), random = mod.AddId(ModulatorKind.Random), steps = mod.AddId(ModulatorKind.Steps),
            macro = mod.AddId(ModulatorKind.Macro);
        foreach (var (field, value) in new (int, float)[]
                 {
                     (ModulatorFields.Choice, 5), (ModulatorFields.RateUnit, 2), (ModulatorFields.RateHz, 7),
                     (ModulatorFields.PhaseUnit, 2), (ModulatorFields.PhaseMs, 20), (ModulatorFields.Retrigger, 1),
                     (ModulatorFields.Min, -0.5f), (ModulatorFields.Max, 0.75f),
                 }) mod.SetFieldById(lfo, field, value);
        mod.SetShape(lfo, new([new(0, 0), new(0.3f, 1), new(1, 0.25f)],
            [new(ModulatorWarpKind.Fold, 0.4f), new(ModulatorWarpKind.Bend, -0.3f)], mod.ReadShape(lfo)!.Steps));
        mod.SetFieldById(random, ModulatorFields.SlideAfter, 0.4f);
        mod.SetFieldById(steps, ModulatorFields.StepCount, 5);
        mod.SetFieldById(steps, ModulatorFields.StepMode, 1);
        mod.SetFieldById(steps, ModulatorFields.GateLength, 0.3f);
        var pattern = mod.ReadShape(steps)!;
        mod.SetShape(steps, pattern with { Steps = [1, 0.5f, 0.25f, 0.75f, 0.1f, .. pattern.Steps.Skip(5)] });

        CvRoute From(int source, int kind, int device, int parameter, float depth) =>
            new(0, source, -1, -1, -1, -1, kind, -1, device, -1, -1, parameter, depth);
        bool made = mod.RestoreCvRoute(From(lfo, 0, gain, 0, 0.5f), -6, 0);
        ulong shaped = mod.GetRoutingCvId(0);
        int number = mod.GetCvRoute(0)!.Value.Number;
        made &= mod.RestoreCvRoute(From(steps, 0, gain, 0, 0.2f), -6, 0)
            && mod.RestoreCvRoute(From(random, 3, lfo, ModulatorFields.RateHz, 0.3f), mod.ReadFieldById(lfo, ModulatorFields.RateHz), 0)
            && mod.RestoreCvRoute(From(macro, 4, number, 0, 0.25f), 0.5f, 0)
            && mod.RestoreCvRoute(From(lfo, 3, lfo, ModulatorFields.WarpAmount + 1, 0.2f), -0.3f, 0)
            && mod.SetCvCurve(shaped, new(CvCurveKind.Drawn, [new(0, 0), new(0.5f, 0.9f), new(1, 1)]));

        var document = Capture(original);
        string bundle = Path.Combine(directory, "cycle.nota");
        ProjectService.Save(document, bundle, original.Audio);
        using var reopened = new Nota.Engine.Engine();
        var warnings = ProjectService.Apply(ProjectService.Load(bundle), reopened.Project(), bundle);
        var back = Capture(reopened).Tracks[0];
        var was = document.Tracks[0];
        var lfoBack = back.Modulators[0];
        yield return (made && warnings.Count == 0 && back.Modulators.Count == 4 && back.CvLinks.Count == 5
            && lfoBack is { Waveform: 5, RateUnit: 2, PhaseUnit: 2, PhaseMs: 20, Retrigger: 1, Min: -0.5f, Max: 0.75f }
            && lfoBack.Shape!.Points.SequenceEqual(was.Modulators[0].Shape!.Points)
            && lfoBack.Shape.Warps.SequenceEqual(new[] { 3, 0 }) && lfoBack.Shape.Amounts.SequenceEqual(new[] { 0.4f, -0.3f })
            && back.Modulators[1].SlideAfter == 0.4f && back.Modulators[1].Seed == was.Modulators[1].Seed
            && back.Modulators[2] is { StepCount: 5, StepMode: 1, GateLength: 0.3f }
            && back.Modulators[2].Shape!.Steps.SequenceEqual(was.Modulators[2].Shape!.Steps),
            $"a save keeps the cycle fields, shape, warps and steps ({string.Join("; ", warnings)})");
        int lfoId = reopened.Tracks.At(0)!.Modulation.GetIdAt(0);
        var depthCable = back.CvLinks.FirstOrDefault(l => l.TargetKind == 4);
        var drawn = back.CvLinks.FirstOrDefault(l => l.Curve == (int)CvCurveKind.Drawn);
        yield return (depthCable is not null && drawn is not null && depthCable.Device == drawn.Number
            && drawn.CurvePoints!.SequenceEqual(new[] { 0f, 0, 0.5f, 0.9f, 1, 1 })
            && back.CvLinks.Count(l => l.TargetKind == 3 && l.Device == lfoId) == 2,
            "a save keeps the curve, and the cables into a modulator and into another cable's depth");

        var reference = Render(original, false, 4096);
        float delta = reference.Zip(Render(reopened, false, 4096), (a, b) => Math.Abs(a - b)).Max();
        // The gain glides from where the last export left it for some 65 ms; its modulation is what repeats.
        const int settled = SampleRate / 4 * 2;
        float again = reference.Zip(Render(original, false, 4096), (a, b) => Math.Abs(a - b)).Skip(settled).Max();
        yield return (reference.Max(Math.Abs) > 0.01f && delta < 1e-6f && again == 0,
            $"a reopened project and a second export sound the same (reopened {delta:G3}, again {again:G3})");
    }

    private static IEnumerable<(bool, string)> CheckMissingWavetable(string directory)
    {
        string wave = Path.Combine(directory, "table-source.wav");
        WavWriter.WriteStereo(wave, 1, SampleRate, i => (0.2 * Math.Sin(2 * Math.PI * 441 * i / SampleRate), 0.0));
        using var original = new Nota.Engine.Engine();
        var track = original.Tracks.AddAudio();
        track.Clips.AddAudio(wave, 0);
        int gain = track.Devices.AddAudioEffectIndex(4);
        var mod = track.Modulation;
        int lfo = mod.AddId(ModulatorKind.Lfo);
        var frames = new float[3 * 2048];
        for (int i = 0; i < 2048; i++)
        {
            double turn = 2 * Math.PI * i / 2048;
            frames[i] = (float)Math.Sin(turn);
            frames[2048 + i] = (float)Math.Sin(3 * turn);
            frames[4096 + i] = (float)(0.6 * Math.Sin(5 * turn));
        }
        AuroraWavetable.FromFrames(frames, 3, "Mine", 0, out var table);
        using (table) mod.SetWavetable(lfo, table!);
        mod.SetFieldById(lfo, ModulatorFields.Choice, 6);
        mod.SetFieldById(lfo, ModulatorFields.WavePosition, 0.7f);
        mod.RestoreCvRoute(new(0, lfo, -1, -1, -1, -1, 0, -1, gain, -1, -1, 0, 0.3f), -6, 0);

        string bundle = Path.Combine(directory, "table.nota");
        var document = Capture(original);
        ProjectService.Save(document, bundle, original.Audio);
        File.Delete(Path.Combine(bundle, document.Tracks[0].Modulators[0].Wavetable!.Sample));
        var reference = Render(original, false, 4096);
        // Saved and opened again without the file, it still has the frame.
        for (int pass = 1; pass <= 2; pass++)
        {
            using var reopened = new Nota.Engine.Engine();
            var warnings = ProjectService.Apply(ProjectService.Load(bundle), reopened.Project(), bundle);
            var back = reopened.Tracks.At(0)!.Modulation;
            var (bank, info) = back.ReadWavetable(back.GetIdAt(0));
            float delta = reference.Zip(Render(reopened, false, 4096), (a, b) => Math.Abs(a - b)).Max();
            yield return (bank == -1 && info is { Missing: true, Name: "Mine" } && warnings.Count(w => w.Contains("\"Mine\"")) == 1 && delta < 1e-5f,
                $"without its wavetable file an LFO plays the saved frame and names the file, pass {pass} ({delta:G3}; {string.Join("; ", warnings)})");
            bundle = Path.Combine(directory, "table-again.nota");
            ProjectService.Save(Capture(reopened), bundle, reopened.Audio);
        }
    }

    // Before v45 only the last cable into a parameter was heard.
    private static IEnumerable<(bool, string)> CheckSharedTargetMigration(string directory)
    {
        string wave = Path.Combine(directory, "shared.wav");
        WavWriter.WriteStereo(wave, 1, SampleRate, i => (0.2 * Math.Sin(2 * Math.PI * 441 * i / SampleRate), 0.0));
        using var original = new Nota.Engine.Engine();
        var track = original.Tracks.AddAudio();
        track.Clips.AddAudio(wave, 0);
        int gain = track.Devices.AddAudioEffectIndex(4);
        var mod = track.Modulation;
        int first = mod.AddId(ModulatorKind.Lfo), second = mod.AddId(ModulatorKind.Lfo);
        mod.SetFieldById(second, ModulatorFields.RateSyncBeats, 0.25f);
        CvRoute Into(int source, int parameter, float depth) => new(0, source, -1, -1, -1, -1, 0, -1, gain, -1, -1, parameter, depth);
        mod.RestoreCvRoute(Into(first, 0, 0.5f), -3, 0);
        mod.RestoreCvRoute(Into(second, 0, 0.25f), -9, 0);
        string bundle = Path.Combine(directory, "shared.nota");
        var document = Capture(original);
        document.FormatVersion = 42;
        ProjectService.Save(document, bundle, original.Audio);
        var links = ProjectService.Load(bundle).Tracks[0].CvLinks;
        yield return (links.Count == 2 && links[0].Depth == 0 && links[1].Depth == 0.25f && links.All(l => l.Base == -9),
            "a v42 project keeps the cable that was heard and sets the silent one to 0 %");

        using var reopened = new Nota.Engine.Engine();
        ProjectService.Apply(ProjectService.Load(bundle), reopened.Project(), bundle);
        mod.RemoveRoutingCv(mod.GetRoutingCvId(0));
        float delta = Render(original, false, 4096).Zip(Render(reopened, false, 4096), (a, b) => Math.Abs(a - b)).Max();
        yield return (delta < 1e-6f, $"and it sounds as that cable alone did ({delta:G3})");

        // The last cable held the parameter at its base while its own track was off.
        var off = original.Tracks.AddAudio();
        int lfo = off.Modulation.AddId(ModulatorKind.Lfo);
        off.Modulation.RestoreCvRoute(new(0, lfo, -1, -1, -1, -1, 0, track.Id, gain, -1, -1, 0, 0.4f), -6, 0);
        var mixed = Capture(original);
        mixed.Tracks[1].Active = false;
        mixed.FormatVersion = 42;
        string offBundle = Path.Combine(directory, "shared-off.nota");
        ProjectService.Save(mixed, offBundle, original.Audio);
        var loaded = ProjectService.Load(offBundle);
        var all = loaded.Tracks.SelectMany(t => t.CvLinks).ToList();
        yield return (all.Count >= 2 && all[..^1].All(l => l.Depth == 0) && all[^1].Depth == 0.4f && all.All(l => l.Base == -6),
            $"a last cable from a switched-off track keeps the others silent ({string.Join(", ", all.Select(l => l.Depth))})");

        document.FormatVersion = ProjectService.CurrentFormatVersion;
        ProjectService.Save(document, bundle, original.Audio);
        yield return (ProjectService.Load(bundle).Tracks[0].CvLinks.Select(l => l.Depth).SequenceEqual(new[] { 0.5f, 0.25f }),
            "a v45 project keeps both depths");
    }

    private static ProjectDocument Capture(Nota.Engine.Engine engine) =>
        ProjectService.Capture(engine.Project(), new TransportState(120, 0, false, false), new List<string>());

    private static float[] Render(Nota.Engine.Engine engine, bool realtime, params int[] blocks)
    {
        engine.Diagnostics.Lookahead = LookaheadMode.Off;
        engine.Transport.SetMetronome(false);
        engine.RenderOffline(new float[512], 256, SampleRate);
        engine.Transport.Seek(0);
        engine.Transport.Play();
        var pcm = new float[24576 * 2];
        var buffer = new float[blocks.Max() * 2];
        for (int offset = 0, block = 0; offset < pcm.Length / 2; block++)
        {
            int frames = Math.Min(blocks[block % blocks.Length], pcm.Length / 2 - offset);
            if (realtime) engine.Diagnostics.RenderDeviceBlock(buffer, frames);
            else engine.RenderOffline(buffer, frames, sampleRate: null);
            Array.Copy(buffer, 0, pcm, offset * 2, frames * 2);
            offset += frames;
        }
        engine.Transport.Stop();
        return pcm;
    }
}
