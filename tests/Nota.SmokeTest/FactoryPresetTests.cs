// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The factory catalog (specs/160-factory-presets): every preset names only parameters its device
// has, keeps them in range and applies without a warning, and every instrument ships at least a
// hundred. Each device gets an engine of its own and every preset's track or effect is removed
// again, so the test never holds more than one of them (#1194).

using Nota.Application.Samples;
using Nota.Engine;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class FactoryPresetTests
{
    // Not in the hundred: the two retired synths (specs/026), whose presets Nota Volt carries on.
    private static readonly int[] Retired = [0, 7];
    private const int PerInstrument = 100;

    public static IEnumerable<(bool, string)> Run()
    {
        var catalog = new FactoryPresetCatalog();
        var all = catalog.All();
        yield return (all.Select(p => p.Id).Distinct().Count() == all.Count, $"every factory preset has a name of its own ({all.Count})");

        int instruments = 0, effects = 0;
        var refused = new List<string>();
        var unknown = new List<string>();
        var outside = new List<string>();
        var block = new float[128];
        foreach (var device in all.GroupBy(p => (p.IsInstrument, p.IsMidiEffect, p.BuiltinKind)))
        {
            using var engine = new Nota.Engine.Engine();
            var samples = new SampleProvenance(engine.Tracks);
            var ranges = Ranges(engine, device.Key.IsInstrument, device.Key.IsMidiEffect, device.Key.BuiltinKind);
            var host = engine.Tracks.AddInstrument();
            foreach (var preset in device)
            {
                foreach (var (name, value) in catalog.Document(preset.Id)!.NamedParams!)
                    if (!ranges.TryGetValue(name, out var range)) unknown.Add($"{preset.Id}: {name}");
                    else if (value < range.Min - 1e-4f || value > range.Max + 1e-4f) outside.Add($"{preset.Id}: {name} = {value}");

                int tracks = engine.Tracks.Count;
                string warning = catalog.Apply(engine.Tracks, engine.History, samples, preset.Id, host);
                if (warning.Length > 0) refused.Add($"{preset.Id}: {warning}");
                else if (preset.IsInstrument) instruments++;
                else effects++;

                while (engine.Tracks.Count > tracks && engine.Tracks.TryGetSnapshot(engine.Tracks.Count - 1, out var added))
                    if (engine.Tracks.FindById(added.Id) is not { } track || !engine.Tracks.Remove(track)) break;
                while (host.Devices.AudioEffectCount > 0 && host.Devices.RemoveAudioEffect(0)) { }
                while (host.Devices.MidiEffectCount > 0 && host.Devices.RemoveMidiEffect(0)) { }
                engine.History.Clear();   // the undo steps keep what was removed
                engine.RenderOffline(block, 64, sampleRate: null);   // the engine lets go of replaced graphs only
                engine.RenderOffline(block, 64, sampleRate: null);   // after renders have moved past them
            }
        }
        yield return (refused.Count == 0, $"every factory preset applies cleanly ({instruments} instrument, {effects} effect{List(refused)})");
        yield return (unknown.Count == 0, $"factory presets name only parameters their device has{List(unknown)}");
        yield return (outside.Count == 0, $"factory presets keep every parameter in its range{List(outside)}");

        var thin = all.Where(p => p.IsInstrument && !Retired.Contains(p.BuiltinKind)).GroupBy(p => p.Id.Split('/')[0])
            .Where(g => g.Count() < PerInstrument).Select(g => $"{g.Key} {g.Count()}").ToList();
        yield return (thin.Count == 0, $"every instrument ships at least {PerInstrument} factory presets{List(thin)}");
    }

    private static string List(List<string> items)
        => items.Count == 0 ? "" : $" — {items.Count}: {string.Join("; ", items.Take(5))}";

    private static Dictionary<string, (float Min, float Max)> Ranges(Nota.Engine.Engine engine, bool instrument, bool midi, int kind)
    {
        var map = new Dictionary<string, (float, float)>();
        var track = engine.Tracks.AddInstrument(instrument ? (InstrumentKind)kind : InstrumentKind.Synth);
        var devices = track.Devices;
        if (instrument)
            for (int i = 0; i < devices.GetPluginParameterCount(-1); i++) map[devices.GetPluginParameterId(-1, i)] = (0, 1);
        else if (midi)
        {
            int d = devices.AddMidiEffect(kind);
            for (int i = 0; i < devices.GetMidiEffectParameterCount(d); i++)
                map[devices.GetMidiEffectParameterName(d, i)] = (devices.GetMidiEffectParameterMin(d, i), devices.GetMidiEffectParameterMax(d, i));
        }
        else
        {
            int d = devices.AddAudioEffectIndex(kind);
            for (int i = 0; i < devices.GetAudioEffectParameterCount(d); i++)
                map[devices.GetAudioEffectParameterName(d, i)] = (devices.GetAudioEffectParameterMin(d, i), devices.GetAudioEffectParameterMax(d, i));
        }
        engine.Tracks.Remove(track);
        return map;
    }
}
