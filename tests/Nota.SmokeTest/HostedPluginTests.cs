// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Hosted plug-ins, with a real VST3 (the Nota Pentad build, -DNOTA_BUILD_PENTAD_VST3=ON):
// - Duplicate track and device copy make a second instance with the source's state (#454: the
//   copy came back empty, the instance's own description naming a binary no format loads).
// - A host block longer than the plug-in was prepared for plays in pieces (#447: plug-ins were
//   prepared for 16384 frames, which sfizz refuses), each piece with its own notes, so one
//   16384-frame block renders the same as the same span in 512-frame blocks.
// Opt-in, since it needs the plug-in built and scanned:
//   dotnet Nota.SmokeTest.dll --hosted-plugin <folder holding "Nota Pentad.vst3"> <nota-scanworker>

using Nota.Engine;
using Nota.Application;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class HostedPluginTests
{
    public static IEnumerable<(bool ok, string label)> Run(string vst3Dir, string scanWorker)
    {
        PluginHost.AddScanPath(vst3Dir);
        int n = PluginHost.Scan(scanWorker, vst3Dir, true);
        int idx = -1;
        for (int i = 0; i < n; i++)
            if (PluginHost.GetDescription(i)?.StartsWith("Nota Pentad", StringComparison.Ordinal) == true) idx = i;
        yield return (idx >= 0, $"the Nota Pentad VST3 is in the catalog ({n} plug-ins)");
        if (idx < 0) yield break;

        foreach (var r in Copies(idx)) yield return r;
        foreach (var r in LongBlocks(idx)) yield return r;
    }

    private static IEnumerable<(bool ok, string label)> Copies(int idx)
    {
        using var e = new Nota.Engine.Engine();
        var t = e.Tracks.AddInstrument();
        t.Devices.SetInstrumentPlugin(idx);
        int fx = t.Devices.AddAudioPluginIndex(idx);
        e.WaitForPluginLoads(60000); // plug-ins load after they are inserted (specs/113)
        t.Devices.SetPluginParameter(-1, 3, 0.123f);
        t.Devices.SetPluginParameter(fx, 5, 0.321f);
        string id = t.Devices.InstrumentPluginId;

        var dup = e.Tracks.Duplicate(new[] { t.Id });
        e.WaitForPluginLoads(60000);
        var d = dup.Count == 1 ? dup[0] : null;
        yield return (d is not null && d.Devices.InstrumentPluginId == id,
            $"duplicate track copies the plug-in instrument (got '{d?.Devices.InstrumentPluginId ?? ""}')");
        yield return (d is not null && Math.Abs(d.Devices.GetPluginParameter(-1, 3) - 0.123f) < 1e-4,
            "…with its state");
        yield return (d is not null && d.Devices.GetAudioEffectPluginId(0) == id && Math.Abs(d.Devices.GetPluginParameter(0, 5) - 0.321f) < 1e-4,
            "…and its plug-in effect, with its state");

        bool copied = t.Devices.CopyAudioEffect(fx);
        int at = copied ? t.Devices.PasteAudioEffect(1) : -1;
        e.WaitForPluginLoads(60000);
        yield return (at >= 0 && t.Devices.GetAudioEffectPluginId(at) == id && Math.Abs(t.Devices.GetPluginParameter(at, 5) - 0.321f) < 1e-4,
            "copy + paste of a plug-in effect makes a second instance with its state");
    }

    private static IEnumerable<(bool ok, string label)> LongBlocks(int idx)
    {
        float[] Render(int block)
        {
            using var e = new Nota.Engine.Engine();
            e.Transport.SetBpm(120);
            var t = e.Tracks.AddInstrument();
            t.Devices.SetInstrumentPlugin(idx);
            e.WaitForPluginLoads(60000);
            t.Clips.AddMidi(0.0, 4.0);
            // Notes starting inside the long block's later pieces (beat 0.5 = 11025 frames).
            t.Clips.SetNotes(0, new[] { new MidiNote(60, 0.0, 1.0, 0.8f), new MidiNote(67, 0.2, 0.6, 0.7f), new MidiNote(72, 0.5, 0.5, 0.9f) });
            const int N = 32768;
            var outv = new float[N * 2];
            var tmp = new float[block * 2];
            e.Transport.Seek(0.0);
            e.Transport.Play();
            for (int done = 0; done < N;)
            {
                int m = Math.Min(block, N - done);
                e.RenderOffline(tmp, m, null);
                Array.Copy(tmp, 0, outv, done * 2, m * 2);
                done += m;
            }
            e.Transport.Stop();
            return outv;
        }

        var big = Render(16384);
        var small = Render(512);
        double diff = 0, sq = 0;
        for (int i = 0; i < big.Length; i++)
        {
            diff = Math.Max(diff, Math.Abs(big[i] - small[i]));
            sq += small[i] * (double)small[i];
        }
        double rms = Math.Sqrt(sq / big.Length);
        // The later notes must sound in the second half of the first 16384 frames.
        double late = 0;
        for (int i = 11025 * 2; i < 16384 * 2; i++) late = Math.Max(late, Math.Abs(big[i]));
        yield return (rms > 1e-3 && late > 1e-3 && diff < 1e-5,
            $"a 16384-frame block plays in pieces like 512-frame blocks, notes in place (maxdiff {diff:G3}, rms {rms:F4})");
    }

    public static IEnumerable<(bool ok, string label)> RunVst2Probe(string vst2Dir, string scanWorker)
    {
        PluginHost.AddScanPath("VST2", vst2Dir);
        int n = PluginHost.Scan(scanWorker, vst2Dir, true);
        int idx = -1;
        for (int i = 0; i < n; i++)
            if (PluginHost.GetDescription(i)?.StartsWith("Nota VST2 Probe", StringComparison.Ordinal) == true) idx = i;
        yield return (idx >= 0, $"Nota VST2 Probe discovered via VST2 scan path ({n} plug-ins)");
        if (idx < 0) yield break;

        using var e = new Nota.Engine.Engine();
        e.Transport.SetBpm(128);
        var t = e.Tracks.AddInstrument();
        t.Devices.SetInstrumentPlugin(idx);
        e.WaitForPluginLoads(30000);
        t.Devices.SetPluginParameter(-1, 1, 0.8f);
        t.Clips.AddMidi(0.0, 2.0);
        t.Clips.SetNotes(0, [new MidiNote(69, 0.0, 1.0, 0.9f)]);
        var audio = new float[2048 * 2];
        e.Transport.Seek(0.0);
        e.Transport.Play();
        e.RenderOffline(audio, 2048, null);
        e.Transport.Stop();
        double peak = audio.Max(s => Math.Abs(s));
        var dup = e.Tracks.Duplicate([t.Id]);
        e.WaitForPluginLoads(30000);
        var d = dup.Count == 1 ? dup[0] : null;
        yield return (peak > 1e-3 && d is not null && Math.Abs(d.Devices.GetPluginParameter(-1, 1) - 0.8f) < 1e-4,
            $"VST2 instrument renders MIDI note (peak {peak:F4}) and duplicates with chunk state");

        var catalog = new PluginCatalog();
        string id = t.Devices.InstrumentPluginId;
        var entry = catalog.Entry(idx);
        yield return (entry is { Format: "VST2", IsInstrument: true, Name: "Nota VST2 Probe" }
            && entry.Id == id && catalog.Entry(-1) is null,
            "typed catalog reads the stable VST2 identity, format and instrument kind");

        var work = Directory.CreateTempSubdirectory("nota-disabled-plugin-project-");
        try
        {
            string bundle = Path.Combine(work.FullName, "probe.nota");
            ProjectService.Save(ProjectService.Capture(e.Project(), new TransportState(128, 1, false, false), []), bundle, e.Audio);
            var settings = new SettingsService(Path.Combine(work.FullName, "settings.json"));
            var plugins = new PluginAvailability(catalog, settings);
            plugins.SetEnabled(id, false);
            string uid = id[(id.LastIndexOf('-') + 1)..];
            string oldId = $"VST2-Nota VST2 Probe-legacy-{uid}";
            yield return (catalog.IndexOfId(oldId) == idx && plugins.EnabledIndex(oldId) < 0,
                "a relocated plug-in cannot bypass availability through an old ID");

            using var restored = new Nota.Engine.Engine();
            ProjectService.Apply(ProjectService.Load(bundle), restored.Project(), bundle);
            restored.WaitForPluginLoads(30000);
            var restoredTrack = Enumerable.Range(0, restored.Tracks.Count)
                .Select(i => restored.Tracks.At(i))
                .FirstOrDefault(track => track is not null && track.Devices.InstrumentPluginId == id);
            yield return (!plugins.Entries().Any(p => p.Id == id) && restoredTrack is not null
                && Math.Abs(restoredTrack.Devices.GetPluginParameter(-1, 1) - 0.8f) < 1e-4,
                "disabled VST2 is hidden from new choices and restored with its state in an existing project");
        }
        finally { work.Delete(recursive: true); }
    }
}
