// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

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
