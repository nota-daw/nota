// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Where a clip's audio came from (spec 092, #581): the engine wrapper remembers the file a
// clip or Session take was loaded from, a split keeps it, a project saves it next to its own
// copy and gives it back on reload, and neither a project's copy nor a render in the temp
// folder counts as a source. Part of `--browser-files`.

using Nota.Application.Samples;
using System.Text.Json;
using Nota.Engine;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class ClipSourceTests
{
    public static IEnumerable<(bool Ok, string Label)> Run()
    {
        // Outside the temp folder: renders there are deliberately not sources.
        string lib = Path.Combine(AppContext.BaseDirectory, "nota092-src-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(lib);
        string wav = Path.Combine(lib, "Kick 01.wav");
        WavWriter.WriteSine(wav, 0.5, 110, 44100);
        string scratch = Path.Combine(Path.GetTempPath(), "nota092-render-" + Guid.NewGuid().ToString("N")[..8] + ".wav");
        WavWriter.WriteSine(scratch, 0.5, 220, 44100);
        string bundle = Path.Combine(Path.GetTempPath(), "nota092-" + Guid.NewGuid().ToString("N")[..8] + ".nota");
        var transport = new TransportState(120.0, 1.0, false, false);
        try
        {
            using var src = new Nota.Engine.Engine();
            var srcSamples = new SampleProvenance(src.Tracks);
            var trk = src.Tracks.AddAudio();
            int c0 = trk.Clips.AddAudio(wav, 0);
            trk.Clips.TryGetAudioClipInfo(c0, out var a0);
            srcSamples.RememberSource(a0.SampleId, wav);
            yield return (srcSamples.GetSource(a0.SampleId) == Path.GetFullPath(wav), "source: an audio clip remembers the file it was made from");

            trk.Clips.Split(c0, 0.25);
            bool both = trk.Clips.TryGetAudioClipInfo(0, out var s0) && trk.Clips.TryGetAudioClipInfo(1, out var s1)
                        && srcSamples.GetSource(s0.SampleId) == wav && srcSamples.GetSource(s1.SampleId) == wav;
            yield return (both, "source: both halves of a split still lead to it");

            int r = trk.Clips.AddAudio(scratch, 8);
            trk.Clips.TryGetAudioClipInfo(r, out var ri);
            srcSamples.RememberSource(ri.SampleId, scratch);
            yield return (srcSamples.GetSource(ri.SampleId) == "", "source: a render in the temp folder isn't one");

            SessionAudioSlotInfo sa = default;
            bool sessionOk = src.Session.AddAudioFile(trk, 0, wav) >= 0 && src.Session.TryGetAudioSlot(trk, 0, out sa);
            if (sessionOk) srcSamples.RememberSource(sa.SampleId, wav);
            yield return (sessionOk && srcSamples.GetSource(sa.SampleId) == wav,
                "source: a Session take remembers its file too");

            // Double-click, drop and File → Import decode in the background, then place the clip.
            using (var engine = new Nota.Engine.Engine())
            {
                var samples = new SampleProvenance(engine.Tracks);
                var track = engine.Tracks.AddAudio();
                using var job = Nota.Engine.AudioImport.Open(wav);
                while (job is not null && job.Step(1 << 16) > 0) { }
                int clip = job is null ? -1 : samples.PlaceImport(track, job, 0);
                yield return (clip >= 0 && track.Clips.TryGetAudioClipInfo(clip, out var info)
                    && samples.GetSource(info.SampleId) == Path.GetFullPath(wav),
                    "source: a clip imported in the background remembers its file");
            }

            var w = new List<string>();
            ProjectService.Save(ProjectService.Capture(src.Project(srcSamples), transport, w), bundle, src.Audio);
            var json = JsonDocument.Parse(File.ReadAllText(Path.Combine(bundle, ProjectService.ManifestName))).RootElement;
            var clips = json.GetProperty("tracks").EnumerateArray().SelectMany(t => t.TryGetProperty("audioClips", out var a) ? a.EnumerateArray() : Enumerable.Empty<JsonElement>()).ToList();
            int withSource = clips.Count(c => c.TryGetProperty("source", out var s) && s.GetString() == wav);
            int without = clips.Count(c => !c.TryGetProperty("source", out _));
            yield return (withSource == 2 && without == 1, $"save: project.json keeps the source of the two halves, none for the render ({withSource}/{without})");

            using var dst = new Nota.Engine.Engine();
            var dstSamples = new SampleProvenance(dst.Tracks);
            var lw = ProjectService.Apply(ProjectService.Load(bundle), dst.Project(dstSamples), bundle);
            Track? dTrk = null;
            for (int i = 0; i < dst.Tracks.Count; i++) if (dst.Tracks.At(i) is { } ti && dst.Tracks.TryGetSnapshot(i, out var snap) && snap.Kind == TrackKind.Audio) { dTrk = ti; break; }
            bool reloaded = dTrk is not null && dTrk.Clips.TryGetAudioClipInfo(0, out var d0) && dstSamples.GetSource(d0.SampleId) == wav;
            yield return (lw.Count == 0 && reloaded, "load: a reopened project's clip still knows its file (not the bundle copy)");
            yield return (dTrk is not null && dst.Session.TryGetAudioSlot(dTrk, 0, out var dsa) && dstSamples.GetSource(dsa.SampleId) == wav,
                "load: …and so does its Session take");
            yield return (dTrk is not null && dTrk.Clips.TryGetAudioClipInfo(2, out var dr) && dstSamples.GetSource(dr.SampleId) == ""
                          && ClipFiles.BundleCopy(dst.Audio, dr.SampleId, bundle) is { } copy && File.Exists(copy) && copy.StartsWith(bundle, StringComparison.Ordinal),
                "locate: a clip with no source reveals the project's own copy");

            File.Delete(wav);
            yield return (dTrk is not null && dTrk.Clips.TryGetAudioClipInfo(0, out var g0) && ClipFiles.Source(dstSamples, g0.SampleId) is null,
                "locate: a source that was deleted is not offered");

            // A project from before spec 092: no "source" at all.
            var manifest = Path.Combine(bundle, ProjectService.ManifestName);
            File.WriteAllText(manifest, System.Text.RegularExpressions.Regex.Replace(File.ReadAllText(manifest), ",\\s*\"source\": \"[^\"]*\"", ""));
            using var old = new Nota.Engine.Engine();
            var oldSamples = new SampleProvenance(old.Tracks);
            var ow = ProjectService.Apply(ProjectService.Load(bundle), old.Project(oldSamples), bundle);
            Track? oTrk = null;
            for (int i = 0; i < old.Tracks.Count; i++) if (old.Tracks.At(i) is { } ti && old.Tracks.TryGetSnapshot(i, out var snap) && snap.Kind == TrackKind.Audio) { oTrk = ti; break; }
            yield return (oTrk is not null && oTrk.Clips.TryGetAudioClipInfo(0, out var o0) && oldSamples.GetSource(o0.SampleId) == "",
                $"load: an older project without sources loads, with none ({ow.Count} warnings)");
        }
        finally
        {
            try { Directory.Delete(lib, true); } catch { }
            try { File.Delete(scratch); } catch { }
            try { Directory.Delete(bundle, true); } catch { }
        }
    }
}
