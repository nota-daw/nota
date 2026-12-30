// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The LV2 probe (an instrument and a gain effect in one bundle) through the whole app path:
// scan, host, render, save, then reopen after the bundle moved.
//   dotnet Nota.SmokeTest.dll --hosted-lv2-plugin <folder holding "nota-probe.lv2"> <nota-scanworker>

using Nota.Application;
using Nota.Engine;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class Lv2PluginTests
{
    private const string InstrumentId = "LV2:urn:nota:probe:synth";
    private const string EffectId = "LV2:urn:nota:probe:gain";

    public static IEnumerable<(bool ok, string label)> Run(string directory, string scanWorker)
    {
        var work = Directory.CreateTempSubdirectory("nota-lv2-project-");
        try
        {
            const string bundle = "nota-probe.lv2";
            var plugins = work.CreateSubdirectory("Original");
            ArchiveUnpacker.CopyBundle(Path.Combine(directory, bundle), Path.Combine(plugins.FullName, bundle));
            foreach (var check in Session(work, plugins, scanWorker)) yield return check;
        }
        finally { work.Delete(recursive: true); }
    }

    private static IEnumerable<(bool ok, string label)> Session(
        DirectoryInfo work, DirectoryInfo plugins, string scanWorker)
    {
        PluginHost.AddScanPath("LV2", plugins.FullName);
        PluginHost.Scan(scanWorker, plugins.FullName, true);
        int instrument = PluginHost.FindIndex(InstrumentId);
        int effect = PluginHost.FindIndex(EffectId);
        yield return (PluginHost.GetEntry(instrument) is { Format: "LV2", IsInstrument: true }
            && PluginHost.GetEntry(effect) is { Format: "LV2", IsInstrument: false },
            "LV2 identifies two plug-ins in one bundle");
        if (instrument < 0 || effect < 0) yield break;

        string project = Path.Combine(work.FullName, "lv2.nota");
        int slot;
        using (var engine = new Nota.Engine.Engine())
        {
            var track = engine.Tracks.AddPluginInstrument(instrument);
            slot = track.Devices.AddAudioPluginIndex(effect);
            engine.WaitForPluginLoads(30000);
            yield return (slot >= 0 && track.Devices.GetAudioEffectState(slot).Length > 0,
                "LV2 instrument and effect load and report state");
            if (slot < 0) yield break;

            track.Devices.SetPluginParameter(slot, 0, 0.25f);
            track.Clips.AddMidi(0, 2);
            track.Clips.SetNotes(0, [new MidiNote(60, 0, 1, 0.9f)]);
            yield return (Audible(engine), "LV2 passes notes and audio through the effect");

            var snapshot = ProjectService.Capture(engine.Project(), new TransportState(120, 1, false, false), []);
            ProjectService.Save(snapshot, project, engine.Audio);
        }

        plugins.MoveTo(Path.Combine(work.FullName, "Relocated"));
        PluginHost.AddScanPath("LV2", plugins.FullName);
        PluginHost.Scan(scanWorker, plugins.FullName, true);
        using var restored = new Nota.Engine.Engine();
        var warnings = ProjectService.Apply(ProjectService.Load(project), restored.Project(), project);
        restored.WaitForPluginLoads(30000);
        var tracks = Enumerable.Range(0, restored.Tracks.Count).Select(i => restored.Tracks.At(i))
            .Where(t => t?.Devices.InstrumentPluginId == InstrumentId).Select(t => t!).ToArray();
        yield return (warnings.Count == 0 && tracks.Length == 1
            && tracks[0].Devices.GetAudioEffectPluginId(slot) == EffectId
            && Math.Abs(tracks[0].Devices.GetPluginParameter(slot, 0) - 0.25f) < 1e-5
            && Audible(restored),
            "LV2 restores settings and sound after moving the bundle and reopening the project");
    }

    private static bool Audible(Nota.Engine.Engine engine)
    {
        var audio = new float[4096];
        engine.Transport.Play();
        engine.RenderOffline(audio, audio.Length / 2, null);
        engine.Transport.Stop();
        return audio.All(float.IsFinite) && audio.Max(Math.Abs) > 0.001f;
    }
}
