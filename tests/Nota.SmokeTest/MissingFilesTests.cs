// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// A project opened where part of it isn't there: audio a cloud drive hasn't downloaded (#1573)
// and a plug-in instrument that isn't installed (#1572). Saving it must not lose either.
// Runnable alone: `dotnet run --project tests/Nota.SmokeTest -- --missing-files`.

using System.Text.Json.Nodes;
using Nota.Engine;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class MissingFilesTests
{
    private static readonly TransportState Transport = new(120.0, 1.0, false, false);

    public static IEnumerable<(bool Ok, string Label)> Run()
    {
        string root = Path.Combine(Path.GetTempPath(), "nota-smoke-missing-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            foreach (var r in Audio(root)) yield return r;
            foreach (var r in Outside(root)) yield return r;
            foreach (var r in Streamed(root)) yield return r;
            foreach (var r in Instrument(root)) yield return r;
            foreach (var r in Rack(root)) yield return r;
        }
        finally
        {
            try { Directory.Delete(root, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    private static IEnumerable<(bool Ok, string Label)> Audio(string root)
    {
        string dir = Path.Combine(root, "song.nota"), samples = Path.Combine(dir, "samples");
        string away = Path.Combine(root, "away"), elsewhere = Path.Combine(root, "copy.nota");
        string[] wavs = new string[6];
        for (int i = 0; i < wavs.Length; i++)
            WavWriter.WriteSine(wavs[i] = Path.Combine(root, $"s{i}.wav"), seconds: 0.5 + i * 0.1, freq: 200 + 50 * i, sampleRate: 44100);

        // One of everything that plays a sample: clips, a take, a Session take, Sampler, Grain, Rhythm.
        using (var e = new Nota.Engine.Engine())
        {
            var track = e.Tracks.AddAudio();
            track.Clips.AddAudio(wavs[0], 0, 0, 0, 1f);           // to the end of the file
            track.Clips.AddAudio(wavs[0], 4, 1000, 12000, 0.5f);  // a region
            int warped = track.Clips.AddAudio(wavs[1], 8, 0, 0, 1f);
            track.Clips.SetWarpMarkers(warped, [0, 9000, 26000], [0, 1, 2]);
            track.Clips.SetWarp(warped, true, WarpMode.Complex);
            track.RestoreTake(wavs[2], 1, 1, 12, 500, 20000);
            e.Session.AddAudioClip(track, 0, wavs[3], 4, 100, 15000, 1f);
            e.Tracks.AddSampler(wavs[4], 64, true);
            e.Tracks.AddInstrument(InstrumentKind.GrainSynth).SetGrainSample(wavs[5], 57);
            e.Tracks.AddInstrument(InstrumentKind.RhythmMachine).Rhythm.SetVoiceSample(2, wavs[5]);
            ProjectService.Save(ProjectService.Capture(e.Project(), Transport, []), dir, e.Audio);
        }
        // What a reopen and save makes of it with every file there: the picture to compare with.
        Resave(dir, dir);
        string intact = Content(dir);
        var files = Directory.GetFiles(samples).ToDictionary(f => Path.GetFileName(f)!, File.ReadAllBytes);
        yield return (files.Count == 6, $"missing audio: the project has 6 samples ({files.Count})");

        Directory.Move(samples, away);
        var tempBefore = StandInFiles();
        var (opened, saved) = Resave(dir, dir);
        yield return (opened.Count == 6 && files.Keys.All(f => opened.Any(w => w.Contains(f))),
            $"missing audio: opening names each missing file once ({opened.Count})");
        yield return (saved.Count == 0, $"missing audio: saving in place doesn't warn again ({string.Join(" | ", saved)})");
        yield return (Content(dir) == intact, "missing audio: the saved project is the same as with the files there" + Difference(intact, Content(dir)));
        yield return (!Directory.Exists(samples) || Directory.GetFiles(samples).Length == 0,
            "missing audio: silence is never saved under a recording's name");
        yield return (StandInFiles().Except(tempBefore).Count() == 0, "missing audio: no silent file is left in the temp folder");

        // To another folder while the files are still away: the references go along, with a warning.
        var (_, copied) = Resave(dir, elsewhere);
        yield return (copied.Count == 6 && Content(elsewhere) == intact && Directory.GetFiles(Path.Combine(elsewhere, "samples")).Length == 0,
            $"missing audio: Save As keeps the references and says what it couldn't copy ({copied.Count})");

        // The files arrive while the project is open: both a save in place and a save elsewhere have them.
        using (var e = new Nota.Engine.Engine())
        {
            var project = e.Project();
            ProjectService.Apply(ProjectService.Load(dir), project, dir);
            if (Directory.Exists(samples)) Directory.Delete(samples);
            Directory.Move(away, samples);
            var w = new List<string>();
            ProjectService.Save(ProjectService.Capture(project, Transport, w), elsewhere, e.Audio, w);
            ProjectService.Save(ProjectService.Capture(project, Transport, w), dir, e.Audio, w);
            yield return (w.Count == 0 && Same(samples, files) && Same(Path.Combine(elsewhere, "samples"), files),
                $"missing audio: files that arrive are kept in place and copied by Save As ({string.Join(" | ", w)})");

            // The same recording imported again beside the silent clip: its audio is what gets saved.
            string back = files.Keys.First();
            File.Delete(Path.Combine(samples, back));
            string import = Path.Combine(root, "import.wav");
            File.WriteAllBytes(import, files[back]);
            e.Tracks.AddAudio().Clips.AddAudio(import, 0);
            ProjectService.Save(ProjectService.Capture(project, Transport, w), dir, e.Audio, w);
            yield return (File.Exists(Path.Combine(samples, back)) && File.ReadAllBytes(Path.Combine(samples, back)).SequenceEqual(files[back]),
                "missing audio: audio imported again is saved under the missing file's name");
        }
        File.Copy(Path.Combine(elsewhere, ProjectService.ManifestName), Path.Combine(dir, ProjectService.ManifestName), true);
        var (again, _) = Resave(dir, dir);
        yield return (again.Count == 0 && Content(dir) == intact && Same(samples, files), $"missing audio: with the files back it opens whole ({again.Count} warnings)");

        // A file that is there but can't be read, as after an interrupted download, is left alone.
        string damaged = files.Keys.Last();
        File.WriteAllBytes(Path.Combine(samples, damaged), [1, 2, 3]);
        var (hurt, _) = Resave(dir, dir);
        yield return (hurt.Count == 1 && Content(dir) == intact && new FileInfo(Path.Combine(samples, damaged)).Length == 3,
            $"missing audio: an unreadable file keeps its clips and isn't overwritten ({hurt.Count} warnings)");
    }

    // A name that points out of the project's samples folder is never kept: a save would copy to it.
    private static IEnumerable<(bool Ok, string Label)> Outside(string root)
    {
        string dir = Path.Combine(root, "odd.nota"), manifest = Path.Combine(dir, ProjectService.ManifestName);
        string wav = Path.Combine(root, "odd.wav");
        WavWriter.WriteSine(wav, seconds: 0.2, freq: 200, sampleRate: 44100);
        using (var e = new Nota.Engine.Engine())
        {
            e.Tracks.AddAudio().Clips.AddAudio(wav, 0);
            ProjectService.Save(ProjectService.Capture(e.Project(), Transport, []), dir, e.Audio);
        }
        string saved = File.ReadAllText(manifest);
        string name = "samples/" + Path.GetFileName(Directory.GetFiles(Path.Combine(dir, "samples"))[0]);
        foreach (string odd in new[] { "", "samples/", "samples/../../gone.wav", "../gone.wav", "samples/.." })
        {
            File.WriteAllText(manifest, saved.Replace(name, odd));
            using var e = new Nota.Engine.Engine();
            var warnings = ProjectService.Apply(ProjectService.Load(dir), e.Project(), dir);
            yield return (e.Tracks.Count == 1 && !e.Tracks.At(0)!.Clips.TryGetAudioClipInfo(0, out _) && warnings.Count == 1,
                $"missing audio: a sample named \"{odd}\" is skipped ({warnings.Count} warnings)");
        }
    }

    // A stand-in long enough to be streamed from disk: its file lives until the engine is done with it.
    private static IEnumerable<(bool Ok, string Label)> Streamed(string root)
    {
        string dir = Path.Combine(root, "long.nota"), wav = Path.Combine(root, "long.wav");
        WavWriter.WriteSine(wav, seconds: 1, freq: 200, sampleRate: 44100);
        using (var e = new Nota.Engine.Engine())
        {
            e.Tracks.AddAudio().Clips.AddAudio(wav, 0, 0, 20_000_000, 1f);
            e.Tracks.AddSampler(wav, 60, false);   // reads the same file into memory, after the clip that streams it
            e.Tracks.AddInstrument(InstrumentKind.GrainSynth).SetGrainSample(wav, 57);
            ProjectService.Save(ProjectService.Capture(e.Project(), Transport, []), dir, e.Audio);
        }
        Resave(dir, dir);   // as above: what a save makes of it with the file there
        Directory.Delete(Path.Combine(dir, "samples"), true);
        string before = Content(dir);
        var temp = StandInFiles();
        using (var e = new Nota.Engine.Engine())
        {
            var project = e.Project();
            ProjectService.Apply(ProjectService.Load(dir), project, dir);
            e.Tracks.At(0)!.Clips.TryGetAudioClipInfo(0, out var clip);
            yield return (e.Samples.IsStreaming(clip.SampleId) && StandInFiles().Except(temp).Count() == 1, "missing audio: a long stand-in is streamed");
            // A rack saves the audio itself, so the silence would take the recording's place for good.
            foreach (int i in new[] { 1, 2 })
            {
                var devices = e.Tracks.At(i)!.Devices;
                int kind = devices.InstrumentKind, refused = devices.GroupDevices(0, 0, true, 0, 0);
                yield return (refused == (int)GroupRefusal.MissingSample && devices.InstrumentKind == kind,
                    $"missing audio: {(InstrumentKind)kind} without its file doesn't go into a rack ({refused})");
            }
            ProjectService.Save(ProjectService.Capture(project, Transport, []), dir, e.Audio);
        }
        yield return (Content(dir) == before, "missing audio: a long clip keeps its place" + Difference(before, Content(dir)));
        yield return (!StandInFiles().Except(temp).Any(), "missing audio: a streamed stand-in's file goes with the engine");
    }

    private static IEnumerable<(bool Ok, string Label)> Instrument(string root)
    {
        const string id = "VST3-Gone-Synth-1a2b-3c4d";
        string dir = Path.Combine(root, "plugin.nota"), manifest = Path.Combine(dir, ProjectService.ManifestName);
        using (var e = new Nota.Engine.Engine())
        {
            e.Tracks.AddInstrument();
            ProjectService.Save(ProjectService.Capture(e.Project(), Transport, []), dir, e.Audio);
        }
        // The project as a computer with the plug-in would have saved it.
        byte[] state = [9, 8, 7, 6, 5];
        string rel = BundleContent.StateRel(BundleContent.BlobHash(state));
        Directory.CreateDirectory(Path.Combine(dir, "plugin-states"));
        File.WriteAllBytes(Path.Combine(dir, rel), state);
        var json = JsonNode.Parse(File.ReadAllText(manifest))!;
        var inst = json["tracks"]![0]!["instrument"]!;
        inst["kind"] = -1;
        inst["pluginId"] = id;
        inst["state"] = rel;
        File.WriteAllText(manifest, json.ToJsonString());

        for (int pass = 1; pass <= 2; pass++)
        {
            using var e = new Nota.Engine.Engine();
            var project = e.Project();
            var warnings = ProjectService.Apply(ProjectService.Load(dir), project, dir);
            var devices = e.Tracks.At(0)!.Devices;
            yield return (warnings.Count == 1 && warnings[0].Contains("\"Gone-Synth\"") && devices.InstrumentPluginId == id
                          && devices.GetPluginLoadStatus(-1).State == PluginLoadState.Failed,
                $"missing instrument: it keeps its place and says so, open {pass} ({string.Join(" | ", warnings)})");
            var block = new float[2 * 512];
            e.RenderOffline(block, 48000);
            yield return (block.All(s => s == 0f), $"missing instrument: the track is silent, open {pass}");
            ProjectService.Save(ProjectService.Capture(project, Transport, []), dir, e.Audio);
            var now = JsonNode.Parse(File.ReadAllText(manifest))!["tracks"]![0]!["instrument"]!;
            yield return ((int)now["kind"]! < 0 && (string?)now["pluginId"] == id && (string?)now["state"] == rel
                          && File.ReadAllBytes(Path.Combine(dir, rel)).SequenceEqual(state),
                $"missing instrument: saving keeps its id and state, save {pass}");
        }
    }

    // The same inside a rack: a chain's instrument and effect.
    private static IEnumerable<(bool Ok, string Label)> Rack(string root)
    {
        const string synth = "VST3-Gone-Synth-1a2b-3c4d", effect = "VST3-Gone-Delay-5e6f-7a8b";
        string dir = Path.Combine(root, "rack.nota");
        byte[] state = [9, 8, 7, 6, 5];
        using (var e = new Nota.Engine.Engine())
        {
            var devices = e.Tracks.AddMissingPluginInstrument(synth).Devices;
            devices.SetPluginState(-1, state);
            devices.SetPluginState(devices.AddMissingAudioPluginIndex(effect), [1, 2, 3]);
            int grouped = devices.GroupDevices(0, 0, true, 0, 1);
            yield return (devices.InstrumentKind == (int)InstrumentKind.InstrumentRack, $"missing plug-ins: they group into a rack ({grouped})");
            ProjectService.Save(ProjectService.Capture(e.Project(), Transport, []), dir, e.Audio);
        }
        string before = Content(dir);
        using (var e = new Nota.Engine.Engine())
        {
            var project = e.Project();
            ProjectService.Apply(ProjectService.Load(dir), project, dir);
            var track = e.Tracks.At(0)!;
            byte[] blob = track.Devices.GetPluginState(-1);
            yield return (track.Rack.GetChainInstrumentPluginId(0) == synth && track.Rack.GetChainInstrumentState(0).SequenceEqual(state)
                          && blob.AsSpan().IndexOf(System.Text.Encoding.UTF8.GetBytes(effect)) >= 0,
                "missing plug-ins: a rack keeps its instrument, its effect and their settings");
            ProjectService.Save(ProjectService.Capture(project, Transport, []), dir, e.Audio);
        }
        yield return (Content(dir) == before, "missing plug-ins: saving the rack again changes nothing" + Difference(before, Content(dir)));
    }

    // Opens one bundle and saves it to another (or itself), as a user would.
    private static (IReadOnlyList<string> Opened, List<string> Saved) Resave(string from, string to)
    {
        using var e = new Nota.Engine.Engine();
        var project = e.Project();
        var opened = ProjectService.Apply(ProjectService.Load(from), project, from);
        var saved = new List<string>();
        ProjectService.Save(ProjectService.Capture(project, Transport, saved), to, e.Audio, saved);
        return (opened, saved);
    }

    // The tracks as saved.
    private static string Content(string dir) =>
        JsonNode.Parse(File.ReadAllText(Path.Combine(dir, ProjectService.ManifestName)))!["tracks"]!.ToJsonString(new() { WriteIndented = true });

    private static string Difference(string a, string b)
    {
        var (x, y) = (a.Split('\n'), b.Split('\n'));
        for (int i = 0; i < Math.Min(x.Length, y.Length); i++)
            if (x[i] != y[i]) return $" (line {i}: {x[i].Trim()} → {y[i].Trim()})";
        return "";
    }

    private static bool Same(string folder, Dictionary<string, byte[]> files) =>
        Directory.GetFiles(folder).Length == files.Count
        && files.All(f => File.Exists(Path.Combine(folder, f.Key)) && File.ReadAllBytes(Path.Combine(folder, f.Key)).SequenceEqual(f.Value));

    private static string[] StandInFiles() => Directory.GetFiles(Path.GetTempPath(), "nota-missing-*.wav");
}
