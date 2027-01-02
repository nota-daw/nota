// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.SmokeTest;

internal static class TrackInsertionTests
{
    private static float[] RenderGuide(string path, bool insert, bool commit)
    {
        using var engine = new Nota.Engine.Engine();
        engine.Tracks.AddAudio().Clips.AddAudio(path, 0);
        engine.RenderOffline(new float[2], 1, 44100);
        engine.Transport.Play();
        engine.RenderOffline(new float[2048]);
        var during = new float[2048];
        var after = new float[2048];
        using (var edit = insert ? engine.Tracks.BeginInsertion() : null)
        {
            if (insert)
            {
                var chain = engine.Tracks.AddAudio().Devices;
                int compressor = chain.AddAudioEffectIndex(1);
                chain.SetAudioEffectParameter(compressor, 7, 5f); // 5 ms lookahead
                if (chain.LatencySamples <= 0) throw new InvalidOperationException("Expected compressor latency");
                engine.Tracks.AddAudio(); // Trigger another graph edit after restoring the parameters.
            }
            engine.RenderOffline(during);
            if (commit) edit!.Commit();
        }
        engine.RenderOffline(after);
        return [.. during, .. after];
    }

    public static IEnumerable<(bool, string)> Run()
    {
        using var engine = new Nota.Engine.Engine();
        var tracks = engine.Tracks;
        var guide = tracks.AddAudio();
        bool copied = tracks.Copy(guide);
        engine.History.Clear();
        tracks.AddAudio();
        bool prepared = engine.History.Undo();
        int before = tracks.Count;
        ulong revision = tracks.GraphRevision;
        using (tracks.BeginInsertion())
        {
            tracks.AddAudio();
            // Simulate abandoning restore after a device fails.
        }
        yield return (prepared && tracks.GraphRevision == revision && tracks.Count == before && tracks.Contains(guide) &&
            !engine.History.CanUndo && engine.History.CanRedo && copied && tracks.HasClipboard,
            "track insertion: abort preserves the guide, clipboard and redo stack");
        using (var edit = tracks.BeginInsertion())
        {
            tracks.AddAudio();
            tracks.AddInstrument();
            edit.Commit();
        }
        yield return (tracks.GraphRevision == revision + 1 && tracks.Count == before + 2 && !engine.History.CanRedo &&
            engine.History.Undo() && tracks.Count == before && !engine.History.CanUndo &&
            engine.History.Redo() && tracks.Count == before + 2,
            "track insertion: two tracks share a single undo and redo");

        string path = Path.Combine(Path.GetTempPath(), $"template-{Guid.NewGuid():N}.wav");
        try
        {
            WavWriter.WriteSine(path, 1, 220, 44100);
            var reference = RenderGuide(path, false, false);
            var aborted = RenderGuide(path, true, false);
            var committed = RenderGuide(path, true, true);
            yield return (reference.Any(s => Math.Abs(s) > 0.001f) && aborted.SequenceEqual(reference),
                "track insertion: staged lookahead leaves guide audio unchanged during restore and after abort");
            yield return (committed.Take(2048).SequenceEqual(reference.Take(2048)) &&
                !committed.Skip(2048).SequenceEqual(reference.Skip(2048)),
                "track insertion: lookahead compensation starts only at commit");
            engine.RenderOffline(new float[2], 1, 44100);
            Nota.Engine.Track staged;
            long sampleId;
            using (tracks.BeginInsertion())
            {
                staged = tracks.AddSampler(path);
                if (!staged.TryGetSamplerInfo(out var sample)) throw new InvalidOperationException("Staged sampler");
                sampleId = sample.SampleId;
            }
            yield return (!staged.IsAvailable && !engine.Audio.TryGetSampleInfo(sampleId, out _),
                "track insertion: abort removes the staged sampler and its sample");
            engine.Transport.Play();
            var pending = new float[1024];
            var audible = new float[1024];
            using (var edit = tracks.BeginInsertion())
            {
                tracks.AddAudio().Clips.AddAudio(path, 0);
                engine.RenderOffline(pending);
                edit.Commit();
            }
            engine.RenderOffline(audible);
            yield return (pending.All(s => Math.Abs(s) < 0.00001f) && audible.Any(s => Math.Abs(s) > 0.001f),
                "track insertion: render hears the new clip only after commit");
        }
        finally { File.Delete(path); }
    }
}
