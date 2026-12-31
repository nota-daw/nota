// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Content-addressed `.nota` bundles: samples and plugin states are named by a hash of
// their content, identical content shares a file, a re-save skips what's on disk, names
// survive a reload, legacy `sample-N.wav` bundles migrate, and stale files are pruned.
// Also runnable alone: `dotnet run --project tests/Nota.SmokeTest -- --bundle`.

using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Nota.Engine;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class BundleContentTests
{
    private static readonly Regex HashWav = new(@"^[0-9a-f]{32}\.wav$");
    private static readonly Regex HashBin = new(@"^[0-9a-f]{32}\.bin$");
    private const InstrumentKind RhythmKind = InstrumentKind.RhythmMachine;

    public static IEnumerable<(bool Ok, string Label)> Run()
    {
        string tmp = Path.GetTempPath();
        string wav = Path.Combine(tmp, $"nota_smoke_bundle_{Guid.NewGuid():N}.wav");
        WavWriter.WriteSine(wav, seconds: 0.5, freq: 330, sampleRate: 44100);
        string dir = Path.Combine(tmp, "nota-smoke-bundle-" + Guid.NewGuid().ToString("N") + ".nota");
        string legacy = Path.Combine(tmp, "nota-smoke-bundle-legacy-" + Guid.NewGuid().ToString("N") + ".nota");
        string lib = string.Empty, rhythmDir = string.Empty, stateless = string.Empty;
        var transport = new TransportState(120.0, 1.0, false, false);
        try
        {
            using var src = new Nota.Engine.Engine();
            var audio = src.Tracks.AddAudio().Clips;
            audio.AddAudio(wav, startBeat: 0, sourceOffsetFrames: 0, lengthFrames: 0, gain: 1f);
            audio.AddAudio(wav, startBeat: 4, sourceOffsetFrames: 0, lengthFrames: 0, gain: 1f);
            src.Tracks.AddSampler(wav);
            src.Tracks.AddInstrument();
            src.Tracks.AddInstrument();   // two default Synths: identical state blobs
            var source = src.Project();

            var w = new List<string>();
            var doc = ProjectService.Capture(source, transport, w);
            yield return (w.Count == 0, $"capture without warnings ({w.Count})");
            ProjectService.Save(doc, dir, src.Audio);

            string samples = Path.Combine(dir, "samples"), states = Path.Combine(dir, "plugin-states");
            var wavs = Directory.GetFiles(samples).Select(Path.GetFileName).ToArray();
            yield return (wavs.Length == 1 && HashWav.IsMatch(wavs[0]!),
                $"one decode of one file → one content-named sample ({string.Join(", ", wavs)})");
            var bins = Directory.Exists(states) ? Directory.GetFiles(states).Select(Path.GetFileName).ToArray() : [];
            yield return (bins.Length >= 1 && bins.All(b => HashBin.IsMatch(b!)), $"plugin states are content-named ({bins.Length})");
            int synthRefs = Regex.Matches(File.ReadAllText(Path.Combine(dir, ProjectService.ManifestName)), "plugin-states/").Count;
            yield return (synthRefs > bins.Length, $"identical states share a file ({synthRefs} refs → {bins.Length} files)");

            // Re-save with nothing changed: the binaries are not rewritten.
            string wavPath = Path.Combine(samples, wavs[0]!);
            var stamp = DateTime.UtcNow.AddHours(-1);
            File.SetLastWriteTimeUtc(wavPath, stamp);
            ProjectService.Save(ProjectService.Capture(source, transport, new List<string>()), dir, src.Audio);
            yield return (File.GetLastWriteTimeUtc(wavPath) == stamp, "re-save skips a sample already on disk");

            // Stray files: an old-style sample and a temp are pruned, a foreign file is kept.
            File.WriteAllText(Path.Combine(samples, "sample-99.wav"), "x");
            File.WriteAllText(Path.Combine(samples, wavs[0] + ".tmp"), "x");
            File.WriteAllText(Path.Combine(samples, "notes.txt"), "x");
            ProjectService.Save(ProjectService.Capture(source, transport, new List<string>()), dir, src.Audio);
            yield return (!File.Exists(Path.Combine(samples, "sample-99.wav")) && !File.Exists(Path.Combine(samples, wavs[0] + ".tmp")),
                "unreferenced samples and temp files are pruned");
            yield return (File.Exists(Path.Combine(samples, "notes.txt")), "files a save didn't write are left alone");

            // Reload, re-save: names are reused (seeded from the file names), nothing new appears.
            string manifestBefore = File.ReadAllText(Path.Combine(dir, ProjectService.ManifestName));
            using (var dst = new Nota.Engine.Engine())
            {
                var target = dst.Project();
                var aw = ProjectService.Apply(ProjectService.Load(dir), target, dir);
                yield return (aw.Count == 0 && dst.Tracks.Count == 4, $"content-named bundle reloads ({aw.Count} warnings, {dst.Tracks.Count} tracks)");
                ProjectService.Save(ProjectService.Capture(target, transport, new List<string>()), dir, dst.Audio);
            }
            string manifestAfter = File.ReadAllText(Path.Combine(dir, ProjectService.ManifestName));
            yield return (Regex.Matches(manifestAfter, "samples/[0-9a-f]{32}\\.wav").Cast<Match>().Select(m => m.Value).Distinct()
                    .SequenceEqual(Regex.Matches(manifestBefore, "samples/[0-9a-f]{32}\\.wav").Cast<Match>().Select(m => m.Value).Distinct()),
                "sample names survive a reload + re-save");
            yield return (Directory.GetFiles(samples, "*.wav").Length == 1, "reload + re-save adds no sample files");

            // Legacy bundle (sample-N.wav, no seeding possible): the audio hashes back to the same name.
            CopyDir(dir, legacy);
            string lSamples = Path.Combine(legacy, "samples");
            File.Move(Path.Combine(lSamples, wavs[0]!), Path.Combine(lSamples, "sample-7.wav"));
            string lManifest = Path.Combine(legacy, ProjectService.ManifestName);
            File.WriteAllText(lManifest, File.ReadAllText(lManifest).Replace("samples/" + wavs[0], "samples/sample-7.wav"));
            using (var le = new Nota.Engine.Engine())
            {
                var target = le.Project();
                var lw = ProjectService.Apply(ProjectService.Load(legacy), target, legacy);
                yield return (lw.Count == 0, $"legacy-named bundle loads ({lw.Count} warnings)");
                ProjectService.Save(ProjectService.Capture(target, transport, new List<string>()), legacy, le.Audio);
            }
            var lWavs = Directory.GetFiles(lSamples, "*.wav").Select(Path.GetFileName).ToArray();
            yield return (lWavs.Length == 1 && lWavs[0] == wavs[0],
                $"legacy sample migrates to the same content name ({string.Join(", ", lWavs)})");

            // A change-detection capture is never saved.
            var cheap = ProjectService.Capture(source, transport, new List<string>(), contentNames: false);
            bool threw = false;
            try { ProjectService.Save(cheap, Path.Combine(tmp, "nota-smoke-never-" + Guid.NewGuid().ToString("N")), src.Audio); }
            catch (InvalidOperationException) { threw = true; }
            yield return (threw, "saving a session-named (change-detection) capture is refused");

            var orphaned = ProjectService.Load(legacy);
            orphaned.Tracks[0].GroupId = 1; // points at a Sampler rather than a group
            using var restored = new Nota.Engine.Engine();
            ProjectService.Apply(orphaned, restored.Project(), legacy);
            var first = restored.Tracks.At(0)!;
            yield return (first.TryGetSnapshot(out var info) && info.GroupId < 0 && info.ClipCount == 2,
                "legacy bundle still loads its clips when a saved group reference is invalid");

            // A state file that isn't there (#1574), for example not downloaded yet from a cloud
            // folder: the device opens with its defaults and a warning names it.
            stateless = Path.Combine(tmp, "nota-smoke-stateless-" + Guid.NewGuid().ToString("N") + ".nota");
            using (var se = new Nota.Engine.Engine())
            {
                var devices = se.Tracks.AddInstrument().Devices;
                string rack = devices.GetAudioEffectName(devices.AddAudioEffectIndex(5));   // Audio Effect Rack
                ProjectService.Save(ProjectService.Capture(se.Project(), transport, new List<string>()), stateless, se.Audio);
                Directory.Delete(Path.Combine(stateless, "plugin-states"), true);
                using var so = new Nota.Engine.Engine();
                var sw = ProjectService.Apply(ProjectService.Load(stateless), so.Project(), stateless);
                yield return (sw.Count == 2 && sw[0].StartsWith("Track 1: the instrument ") && sw[1].StartsWith($"Track 1: \"{rack}\" "),
                    $"missing plugin states are reported by device ({string.Join(" | ", sw)})");
            }

            // Rhythm (#608): a voice's one-shot is stored under a content hash, so its name
            // travels beside the path; reopening gives the name back, not the hash.
            lib = Path.Combine(AppContext.BaseDirectory, "nota608-" + Guid.NewGuid().ToString("N")[..8]);
            Directory.CreateDirectory(lib);
            string kickWav = Path.Combine(lib, "Kick 01.wav");
            WavWriter.WriteSine(kickWav, seconds: 0.25, freq: 220, sampleRate: 44100);
            string snareWav = Path.Combine(lib, "Snare 02.wav");
            WavWriter.WriteSine(snareWav, seconds: 0.25, freq: 440, sampleRate: 44100);
            rhythmDir = Path.Combine(tmp, "nota-smoke-rhythm-" + Guid.NewGuid().ToString("N") + ".nota");
            using (var re = new Nota.Engine.Engine())
            {
                var prov = new Nota.Application.Samples.SampleProvenance(re.Tracks);
                var rt = re.Tracks.AddInstrument(RhythmKind);
                yield return (rt.Rhythm.SetVoiceSample(0, kickWav) && rt.Rhythm.SetVoiceSample(1, snareWav),
                    "rhythm: both one-shots load");
                if (rt.Rhythm.TryGetVoiceInfo(0, out var rk)) prov.RememberSample(rk.SampleId, kickWav);
                if (rt.Rhythm.TryGetVoiceInfo(1, out var rs)) prov.RememberSample(rs.SampleId, snareWav);
                var rw = new List<string>();
                ProjectService.Save(ProjectService.Capture(re.Project(prov), transport, rw), rhythmDir, re.Audio);
                yield return (rw.Count == 0, $"rhythm: capture without warnings ({rw.Count})");
            }
            string rhythmManifestPath = Path.Combine(rhythmDir, ProjectService.ManifestName);
            JsonArray ReadVoices(JsonNode doc) => doc["tracks"]![0]!["instrument"]!["voiceSamples"]!.AsArray();
            bool HasOriginals(JsonNode doc)
            {
                var voices = ReadVoices(doc);
                return (string?)voices[0]!["name"] == "Kick 01" && (string?)voices[0]!["source"] == kickWav
                    && (string?)voices[1]!["name"] == "Snare 02" && (string?)voices[1]!["source"] == snareWav;
            }

            var rhythmManifest = JsonNode.Parse(File.ReadAllText(rhythmManifestPath))!;
            yield return (HasOriginals(rhythmManifest), "rhythm: save keeps both voice names and original paths");
            using (var rd = new Nota.Engine.Engine())
            {
                var prov = new Nota.Application.Samples.SampleProvenance(rd.Tracks);
                var aw = ProjectService.Apply(ProjectService.Load(rhythmDir), rd.Project(prov), rhythmDir);
                Track? rt2 = null;
                for (int i = 0; i < rd.Tracks.Count; i++)
                    if (rd.Tracks.At(i) is { } ti && rd.Tracks.TryGetSnapshot(i, out var snap) && snap.Kind == TrackKind.Instrument)
                    { rt2 = ti; break; }
                bool named = rt2 is not null
                    && rt2.Rhythm.TryGetVoiceInfo(0, out var k2) && prov.GetName(k2.SampleId) == "Kick 01"
                    && rt2.Rhythm.TryGetVoiceInfo(1, out var s2) && prov.GetName(s2.SampleId) == "Snare 02";
                yield return (aw.Count == 0 && named, $"rhythm: reopening keeps the sample names, not the hashes ({aw.Count} warnings)");
                var warnings = new List<string>();
                ProjectService.Save(ProjectService.Capture(rd.Project(prov), transport, warnings), rhythmDir, rd.Audio);
                yield return (warnings.Count == 0 && HasOriginals(JsonNode.Parse(File.ReadAllText(rhythmManifestPath))!),
                    "rhythm: reopening and saving again keeps both voice names and original paths");
            }

            // A project saved before the fix has no name in the document: a voice whose
            // Source survived still gets its name back from the original file (specs/092).
            foreach (var voice in ReadVoices(rhythmManifest))
                voice!.AsObject().Remove("name");
            File.WriteAllText(rhythmManifestPath, rhythmManifest.ToJsonString());
            using (var ro = new Nota.Engine.Engine())
            {
                var prov = new Nota.Application.Samples.SampleProvenance(ro.Tracks);
                var ow = ProjectService.Apply(ProjectService.Load(rhythmDir), ro.Project(prov), rhythmDir);
                Track? rt3 = null;
                for (int i = 0; i < ro.Tracks.Count; i++)
                    if (ro.Tracks.At(i) is { } ti && ro.Tracks.TryGetSnapshot(i, out var snap) && snap.Kind == TrackKind.Instrument)
                    { rt3 = ti; break; }
                bool legacyNamed = rt3 is not null
                    && rt3.Rhythm.TryGetVoiceInfo(0, out var lk) && prov.GetName(lk.SampleId) == "Kick 01";
                yield return (ow.Count == 0 && legacyNamed,
                    $"rhythm: a pre-fix voice falls back to its source's name ({ow.Count} warnings)");
            }
        }
        finally
        {
            try { Directory.Delete(lib, true); } catch { }
            try { Directory.Delete(rhythmDir, true); } catch { }
            try { Directory.Delete(stateless, true); } catch { }
            try { Directory.Delete(dir, true); } catch { }
            try { Directory.Delete(legacy, true); } catch { }
            try { File.Delete(wav); } catch { }
        }
    }

    private static void CopyDir(string from, string to)
    {
        foreach (var d in Directory.GetDirectories(from, "*", SearchOption.AllDirectories))
            Directory.CreateDirectory(d.Replace(from, to));
        Directory.CreateDirectory(to);
        foreach (var f in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
            File.Copy(f, f.Replace(from, to));
    }
}
