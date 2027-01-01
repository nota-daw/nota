// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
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

    public static IEnumerable<(bool ok, string label)> RunClapProbe(string directory, string scanWorker)
    {
        var work = Directory.CreateTempSubdirectory("nota-clap-project-");
        try
        {
            const string binary = "nota-clap-probe.clap";
            var plugins = work.CreateSubdirectory("Original");
            ArchiveUnpacker.CopyBundle(Path.Combine(directory, binary), Path.Combine(plugins.FullName, binary));
            foreach (var check in ClapSession(work, plugins, scanWorker)) yield return check;
        }
        finally { work.Delete(recursive: true); }
    }

    private static IEnumerable<(bool ok, string label)> ClapSession(
        DirectoryInfo work, DirectoryInfo plugins, string scanWorker)
    {
        const string instrumentId = "CLAP:org.nota.probe.synth";
        const string effectId = "CLAP:org.nota.probe.gain";
        PluginHost.AddScanPath("CLAP", plugins.FullName);
        PluginHost.Scan(scanWorker, plugins.FullName, true);
        int instrument = PluginHost.FindIndex(instrumentId);
        int effect = PluginHost.FindIndex(effectId);
        yield return (PluginHost.GetEntry(instrument) is { Format: "CLAP", IsInstrument: true }
            && PluginHost.GetEntry(effect) is { Format: "CLAP", IsInstrument: false },
            "CLAP identifies two products in one library");
        if (instrument < 0 || effect < 0) yield break;

        foreach (var check in ClapDelayCompensation(effect)) yield return check;
        foreach (var check in ClapTrackCopy(effect)) yield return check;

        string bundle = Path.Combine(work.FullName, "clap.nota");
        string gain;
        int slot, lane;
        using (var engine = new Nota.Engine.Engine())
        {
            var track = engine.Tracks.AddPluginInstrument(instrument);
            slot = track.Devices.AddAudioPluginIndex(effect);
            engine.WaitForPluginLoads(30000);
            gain = track.Devices.GetPluginParameterId(slot, 0);
            yield return (slot >= 0 && gain == "123456" && track.Devices.LatencySamples == 64 + 64 + 17,
                $"CLAP reports parameter ID and chain latency ({gain}, {track.Devices.LatencySamples} samples)");
            if (slot < 0 || gain.Length == 0) yield break;

            // The probe refuses to save at zero gain. A partial project must never reach Save.
            track.Devices.SetPluginParameter(slot, 0, 0.0f);
            bool refused = false;
            try
            {
                ProjectService.Capture(engine.Project(), new TransportState(120, 1, false, false), []);
            }
            catch (InvalidOperationException) { refused = true; }
            track.Devices.SetPluginParameter(slot, 0, 0.5f);
            yield return (refused && track.Devices.GetAudioEffectState(slot).Length > 0,
                "CLAP save refusal aborts project capture and the next state capture succeeds");

            // The probe switches delay lines on restart. With transport stopped, the
            // first service tick flushes the edit and the second applies the restart.
            track.Devices.SetPluginParameter(slot, 0, 1.0f);
            engine.ServicePluginLoads();
            engine.ServicePluginLoads();
            yield return (track.Devices.LatencySamples == 64 + 64 + 113,
                "CLAP refreshes delay compensation after a restart while stopped");
            track.Devices.SetPluginParameter(slot, 0, 0.5f);
            engine.ServicePluginLoads();
            engine.ServicePluginLoads();

            track.Devices.SetPluginParameter(-1, 0, 0.25f);
            lane = track.Automation.AddPluginLane(slot, gain);
            track.Automation.SetPoints(lane, [new AutomationPoint(0, 0.5f)]);
            track.Clips.AddMidi(0, 2);
            track.Clips.SetNotes(0, [new MidiNote(60, 0, 1, 0.9f)]);
            var audio = new float[4096];
            engine.Transport.Play();
            engine.RenderOffline(audio, audio.Length / 2, null);
            engine.Transport.Stop();
            yield return (audio.All(float.IsFinite) && audio.Max(Math.Abs) > 0.001f,
                "CLAP passes notes and audio through an automated effect");

            // Export services CLAP restarts and runs offline lifecycle on the owning thread.
            int mainThreadId = Environment.CurrentManagedThreadId;
            int mainDispatches = 0;
            bool wrongThread = false;
            track.Automation.SetPoints(lane, [new AutomationPoint(0, 0.5f), new AutomationPoint(0.25, 1.0f)]);
            string wavPath = Path.Combine(work.FullName, "clap-export.wav");
            var exporter = new AudioExporter(engine, action =>
            {
                mainDispatches++;
                if (Environment.CurrentManagedThreadId != mainThreadId) wrongThread = true;
                action();
            });
            exporter.ExportMaster(new ExportRequest(wavPath, 1.0, 120.0, 48000, WavBitDepth.Float32, false, false));
            yield return (File.Exists(wavPath) && mainDispatches >= 3 && !wrongThread
                && track.Devices.LatencySamples == 64 + 64 + 113,
                $"CLAP export dispatches lifecycle/service on main thread and applies mid-export restart PDC ({track.Devices.LatencySamples} samples)");
            track.Automation.SetPoints(lane, [new AutomationPoint(0, 0.5f)]);
            track.Devices.SetPluginParameter(slot, 0, 0.5f);
            engine.ServicePluginLoads();
            engine.ServicePluginLoads();

            engine.Tracks.SetActive([track.Id], false);
            engine.ServicePluginLoads();
            bool unloaded = track.Devices.GetPluginLoadStatus(slot).State == PluginLoadState.Unloaded;
            engine.Tracks.SetActive([track.Id], true);
            engine.ServicePluginLoads();
            engine.WaitForPluginLoads(30000);
            yield return (unloaded && track.Devices.GetPluginLoadStatus(slot).State == PluginLoadState.Loaded
                && Math.Abs(track.Devices.GetPluginParameter(-1, 0) - 0.25f) < 1e-5,
                "CLAP releases both devices when the track goes off and restores the patch");

            var copies = engine.Tracks.Duplicate([track.Id]);
            engine.WaitForPluginLoads(30000);
            yield return (copies.Count == 1 && Math.Abs(copies[0].Devices.GetPluginParameter(-1, 0) - 0.25f) < 1e-5,
                "CLAP duplicates the current patch");
            if (copies.Count == 1) copies[0].Devices.SetPluginParameter(-1, 0, 0.75f);

            var snapshot = ProjectService.Capture(engine.Project(), new TransportState(120, 1, false, false), []);
            ProjectService.Save(snapshot, bundle, engine.Audio);
        }

        plugins.MoveTo(Path.Combine(work.FullName, "Relocated"));
        PluginHost.AddScanPath("CLAP", plugins.FullName);
        PluginHost.Scan(scanWorker, plugins.FullName, true);
        using (var restored = new Nota.Engine.Engine())
        {
            ProjectService.Apply(ProjectService.Load(bundle), restored.Project(), bundle);
            restored.WaitForPluginLoads(30000);
            var tracks = Enumerable.Range(0, restored.Tracks.Count).Select(i => restored.Tracks.At(i))
                .Where(t => t?.Devices.InstrumentPluginId == instrumentId).Select(t => t!).ToArray();
            yield return (tracks.Length == 2 && tracks.All(t => t.Devices.GetAudioEffectPluginId(slot) == effectId)
                && tracks[0].Automation.GetParameterId(lane) == gain
                && Math.Abs(tracks[0].Devices.GetPluginParameter(-1, 0) - 0.25f) < 1e-5
                && Math.Abs(tracks[1].Devices.GetPluginParameter(-1, 0) - 0.75f) < 1e-5,
                "CLAP restores independent patches, effect identities and automation after moving the library and reopening the project");
        }

        // Remove the CLAP binary and rescan: reopening warns / skips missing products cleanly,
        // and reinstalling + rescanning restores full playback from the original saved project.
        string relocatedPath = plugins.FullName;
        string stashed = Path.Combine(work.FullName, "Stashed");
        Directory.Move(relocatedPath, stashed);
        PluginHost.Scan(scanWorker, null, false);
        yield return (PluginHost.FindIndex(instrumentId) < 0 && PluginHost.FindIndex(effectId) < 0,
            "CLAP removes missing products from the catalog on rescan");

        using (var missing = new Nota.Engine.Engine())
        {
            var warnings = ProjectService.Apply(ProjectService.Load(bundle), missing.Project(), bundle);
            missing.WaitForPluginLoads(5000);
            yield return (warnings.Count >= 2,
                $"CLAP reports missing products when reopening an uninstalled project ({warnings.Count} warnings)");
        }

        Directory.Move(stashed, relocatedPath);
        PluginHost.Scan(scanWorker, relocatedPath, true);
        using var recovered = new Nota.Engine.Engine();
        var recoveredWarnings = ProjectService.Apply(ProjectService.Load(bundle), recovered.Project(), bundle);
        recovered.WaitForPluginLoads(30000);
        var recoveredTracks = Enumerable.Range(0, recovered.Tracks.Count).Select(i => recovered.Tracks.At(i))
            .Where(t => t?.Devices.InstrumentPluginId == instrumentId).Select(t => t!).ToArray();
        var recoveredAudio = new float[4096];
        recovered.Transport.Play();
        recovered.RenderOffline(recoveredAudio, recoveredAudio.Length / 2, null);
        recovered.Transport.Stop();
        yield return (recoveredWarnings.Count == 0 && recoveredTracks.Length == 2
            && Math.Abs(recoveredTracks[0].Devices.GetPluginParameter(-1, 0) - 0.25f) < 1e-5
            && Math.Abs(recoveredTracks[1].Devices.GetPluginParameter(-1, 0) - 0.75f) < 1e-5
            && recoveredAudio.All(float.IsFinite) && recoveredAudio.Max(Math.Abs) > 0.001f,
            "CLAP recovers full playback and settings when reinstalling and reopening the original project");
    }

    private static IEnumerable<(bool ok, string label)> ClapTrackCopy(int effect)
    {
        using var engine = new Nota.Engine.Engine();
        var tracks = engine.Tracks;
        var first = tracks.AddAudio();
        first.Name = "Previous clipboard";
        var second = tracks.AddAudio();
        int slot = second.Devices.AddAudioPluginIndex(effect);
        engine.WaitForPluginLoads(30000);
        int count = tracks.Count;
        bool copied = tracks.Copy(first);
        second.Devices.SetPluginParameter(slot, 0, 0.0f);
        yield return (tracks.Duplicate(second) is null && tracks.AddLike(second) is null
            && tracks.Duplicate([first.Id, second.Id]).Count == 0 && tracks.Count == count,
            "CLAP save refusal leaves single and multi-track duplication unchanged");
        bool rejected = !tracks.Copy(second) && !tracks.Copy([first.Id, second.Id]);
        var pasted = tracks.Paste();
        yield return (copied && rejected && pasted?.Name == first.Name && tracks.Count == count + 1,
            "CLAP save refusal preserves the previous track clipboard");
        second.Devices.SetPluginParameter(slot, 0, 0.5f);
        yield return (tracks.Duplicate([first.Id, second.Id]).Count == 2,
            "CLAP track duplication succeeds once the plug-in can save again");
    }

    private static IEnumerable<(bool ok, string label)> ClapDelayCompensation(int effect)
    {
        using var engine = new Nota.Engine.Engine();
        var dry = engine.Tracks.AddAudio();
        var wet = engine.Tracks.AddAudio();
        dry.SetPan(-1);
        wet.SetPan(1);
        const int frames = 4096;
        var impulse = new float[2 * frames];
        impulse[2048] = impulse[2049] = 0.1f;
        dry.PasteAudioFrames(impulse, frames, 0, "Dry");
        wet.PasteAudioFrames(impulse, frames, 0, "CLAP");
        int slot = wet.Devices.AddAudioPluginIndex(effect);
        engine.WaitForPluginLoads(30000);

        foreach (int delay in new[] { 17, 113 })
        {
            if (delay == 113)
            {
                wet.Devices.SetPluginParameter(slot, 0, 1.0f);
                // Allow one tick to observe the last render, one to flush and one to restart.
                for (int i = 0; i < 3; ++i) engine.ServicePluginLoads();
            }
            engine.Transport.Seek(0);
            engine.Transport.Play();
            var audio = new float[2 * frames];
            engine.RenderOffline(audio, frames, null);
            engine.Transport.Stop();
            int Peak(int channel) => Enumerable.Range(0, frames).MaxBy(i => Math.Abs(audio[2 * i + channel]));
            int left = Peak(0), right = Peak(1);
            yield return (left == right && Math.Abs(audio[2 * left]) > 0.01f
                && Math.Abs(audio[2 * right + 1]) > 0.01f && wet.Devices.LatencySamples == 64 + delay,
                $"CLAP aligns dry and wet impulses at {delay} samples of plug-in delay (L {left}, R {right})");
        }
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

            plugins.SetFormatEnabled("VST2", false);   // its whole format too (#306)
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
