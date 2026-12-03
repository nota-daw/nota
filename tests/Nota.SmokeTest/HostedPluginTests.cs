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

using Nota.Application;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class HostedPluginTests
{
    public static IEnumerable<(bool ok, string label)> Run(string vst3Dir, string scanWorker)
    {
        NotaEngine.AddScanPath(vst3Dir);
        int n = NotaEngine.ScanPlugins(scanWorker, vst3Dir, true);
        int idx = -1;
        for (int i = 0; i < n; i++)
            if (NotaEngine.PluginDescription(i)?.StartsWith("Nota Pentad", StringComparison.Ordinal) == true) idx = i;
        yield return (idx >= 0, $"the Nota Pentad VST3 is in the catalog ({n} plug-ins)");
        if (idx < 0) yield break;

        foreach (var r in Copies(idx)) yield return r;
        foreach (var r in LongBlocks(idx)) yield return r;
    }

    private static IEnumerable<(bool ok, string label)> Copies(int idx)
    {
        using var e = new NotaEngine();
        int t = e.AddPluginInstrumentTrack(idx);
        int fx = e.AddTrackEffectPlugin(t, idx);
        e.WaitPluginLoads(60000); // plug-ins load after they are inserted (specs/113)
        e.PluginParamSet(t, -1, 3, 0.123f);
        e.PluginParamSet(t, fx, 5, 0.321f);
        string id = e.TrackInstrumentPluginId(t);

        int[] dup = e.DuplicateTracks(new[] { t });
        e.WaitPluginLoads(60000);
        int d = dup.Length == 1 ? dup[0] : -1;
        yield return (d > 0 && e.TrackInstrumentPluginId(d) == id,
            $"duplicate track copies the plug-in instrument (got '{(d > 0 ? e.TrackInstrumentPluginId(d) : "")}')");
        yield return (d > 0 && Math.Abs(e.PluginParamGet(d, -1, 3) - 0.123f) < 1e-4,
            "…with its state");
        yield return (d > 0 && e.TrackDevicePluginId(d, 0) == id && Math.Abs(e.PluginParamGet(d, 0, 5) - 0.321f) < 1e-4,
            "…and its plug-in effect, with its state");

        bool copied = e.CopyDevice(t, fx);
        int at = copied ? e.PasteDevice(t, 1) : -1;
        e.WaitPluginLoads(60000);
        yield return (at >= 0 && e.TrackDevicePluginId(t, at) == id && Math.Abs(e.PluginParamGet(t, at, 5) - 0.321f) < 1e-4,
            "copy + paste of a plug-in effect makes a second instance with its state");
    }

    private static IEnumerable<(bool ok, string label)> LongBlocks(int idx)
    {
        float[] Render(int block)
        {
            using var e = new NotaEngine();
            e.SetBpm(120);
            int t = e.AddPluginInstrumentTrack(idx);
            e.WaitPluginLoads(60000);
            e.AddMidiClip(t, 0.0, 4.0);
            // Notes starting inside the long block's later pieces (beat 0.5 = 11025 frames).
            e.SetClipNotes(t, 0, new[] { new NotaNote(60, 0.0, 1.0, 0.8f), new NotaNote(67, 0.2, 0.6, 0.7f), new NotaNote(72, 0.5, 0.5, 0.9f) });
            const int N = 32768;
            var outv = new float[N * 2];
            var tmp = new float[block * 2];
            e.Seek(0.0);
            e.Play();
            for (int done = 0; done < N;)
            {
                int m = Math.Min(block, N - done);
                e.RenderOffline(tmp, m);
                Array.Copy(tmp, 0, outv, done * 2, m * 2);
                done += m;
            }
            e.StopTransport();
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
        NotaEngine.AddScanPathFor("VST2", vst2Dir);
        int n = NotaEngine.ScanPlugins(scanWorker, vst2Dir, true);
        int idx = -1;
        for (int i = 0; i < n; i++)
            if (NotaEngine.PluginDescription(i)?.StartsWith("Nota VST2 Probe", StringComparison.Ordinal) == true) idx = i;
        yield return (idx >= 0, $"Nota VST2 Probe discovered via VST2 scan path ({n} plug-ins)");
        if (idx < 0) yield break;

        using var e = new NotaEngine();
        e.SetBpm(128);
        int t = e.AddPluginInstrumentTrack(idx);
        e.WaitPluginLoads(30000);
        e.PluginParamSet(t, -1, 1, 0.8f);
        e.AddMidiClip(t, 0.0, 2.0);
        e.SetClipNotes(t, 0, [new NotaNote(69, 0.0, 1.0, 0.9f)]);
        var audio = new float[2048 * 2];
        e.Seek(0.0);
        e.Play();
        e.RenderOffline(audio, 2048);
        e.StopTransport();
        double peak = audio.Max(s => Math.Abs(s));
        int[] dup = e.DuplicateTracks([t]);
        e.WaitPluginLoads(30000);
        int d = dup.Length == 1 ? dup[0] : -1;
        yield return (peak > 1e-3 && d > 0 && Math.Abs(e.PluginParamGet(d, -1, 1) - 0.8f) < 1e-4,
            $"VST2 instrument renders MIDI note (peak {peak:F4}) and duplicates with chunk state");

        var catalog = new PluginCatalog();
        string id = e.TrackInstrumentPluginId(t);
        var entry = catalog.Entry(idx);
        yield return (entry is { Format: "VST2", IsInstrument: true, Name: "Nota VST2 Probe" }
            && entry.Id == id && catalog.Entry(-1) is null,
            "typed catalog reads the stable VST2 identity, format and instrument kind");

        var work = Directory.CreateTempSubdirectory("nota-disabled-plugin-project-");
        try
        {
            string bundle = Path.Combine(work.FullName, "probe.nota");
            ProjectService.Save(ProjectService.Capture(e, new TransportState(128, 1, false, false), []), bundle, e);
            var settings = new SettingsService(Path.Combine(work.FullName, "settings.json"));
            var plugins = new PluginAvailability(catalog, settings);
            plugins.SetEnabled(id, false);
            string uid = id[(id.LastIndexOf('-') + 1)..];
            string oldId = $"VST2-Nota VST2 Probe-legacy-{uid}";
            yield return (catalog.IndexOfId(oldId) == idx && plugins.EnabledIndex(oldId) < 0,
                "a relocated plug-in cannot bypass availability through an old ID");

            using var restored = new NotaEngine();
            ProjectService.Apply(ProjectService.Load(bundle), restored, bundle);
            restored.WaitPluginLoads(30000);
            int restoredTrack = Enumerable.Range(0, restored.TrackCount)
                .Select(i => restored.TryGetTrackInfo(i, out var track) ? track.Id : -1)
                .FirstOrDefault(track => track > 0 && restored.TrackInstrumentPluginId(track) == id);
            yield return (!plugins.Entries().Any(p => p.Id == id) && restoredTrack > 0
                && Math.Abs(restored.PluginParamGet(restoredTrack, -1, 1) - 0.8f) < 1e-4,
                "disabled VST2 is hidden from new choices and restored with its state in an existing project");
        }
        finally { work.Delete(recursive: true); }
    }
}
