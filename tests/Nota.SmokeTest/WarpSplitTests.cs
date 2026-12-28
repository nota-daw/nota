// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Splitting a warped clip (#299, #259). The halves of a split, and what a range cut leaves,
// play the very stretch the clip played before — a slice of it, not a fresh stretch — so the
// cut is seamless and the edit costs nothing however long the clip is (it used to re-stretch
// both halves: ~13 s for a 20-minute clip).
// Also runnable alone: `dotnet run --project tests/Nota.SmokeTest -- --warp-split`.

using System.Diagnostics;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class WarpSplitTests
{
    private const int Sr = 44100, Block = 512;

    public static IEnumerable<(bool ok, string label)> Run()
    {
        string wav = Path.Combine(Path.GetTempPath(), "nota_smoke_warp_split.wav");
        WavWriter.WriteSine(wav, seconds: 30.0, freq: 330, sampleRate: Sr);

        using var e = new Nota.Engine.Engine();
        e.Tracks.SplitFades = false; // this test's sample-exact guarantee is the split with no fade
        e.Transport.SetBpm(120);
        var track = e.Tracks.AddAudio();
        int c = track.Clips.AddAudio(wav, 0.0);
        track.Clips.SetWarp(c, true, Nota.Engine.WarpMode.Complex);
        track.Clips.SetWarpLength(c, 64);   // 30 s stretched over 64 beats (32 s): a real stretch
        var whole = Render(e, 16);

        var sw = Stopwatch.StartNew();
        int right = track.Clips.Split(c, 7.3);
        long ms = sw.ElapsedMilliseconds;
        var split = Render(e, 16);
        double diff = MaxDiff(whole, split);
        yield return (right == c + 1 && diff < 1e-6, $"warp split: the halves play exactly what the clip played (max diff {diff:E1})");
        yield return TimingBudget.Check(right == c + 1, ms < 100, $"warp split of a 30 s clip doesn't re-stretch it ({ms} ms)");

        sw.Restart();
        bool cut = e.Tracks.CutRange([track.Id], 9.0, 10.0);
        ms = sw.ElapsedMilliseconds;
        var afterCut = Render(e, 16);
        // Up to the cut and from its end on, the audio is the clip's own, untouched.
        int cutA = (int)(9.0 * Sr / 2) * 2, cutB = (int)(10.0 * Sr / 2) * 2;
        double before = MaxDiff(whole[..cutA], afterCut[..cutA]), after = MaxDiff(whole[(cutB + 2)..], afterCut[(cutB + 2)..]);
        yield return (cut && before < 1e-6 && after < 1e-6, $"warp range cut: what's left plays as before ({before:E1}, {after:E1})");
        yield return TimingBudget.Check(cut, ms < 100, $"warp range cut doesn't re-stretch ({ms} ms)");

        // The halves share their markers until one is written: a change stays in the clip it is made in.
        var kept = track.Clips.GetWarpMarkers(c);
        var other = track.Clips.GetWarpMarkers(right);
        track.Clips.SetWarpLength(right, 80);
        bool alone = Same(track.Clips.GetWarpMarkers(c), kept) && !Same(track.Clips.GetWarpMarkers(right), other);
        track.Clips.SetWarpMarkers(c, [0, Sr, Sr * 30.0], [0, 3, 64]);
        alone &= track.Clips.GetWarpMarkers(c).Beats.Length == 3 && track.Clips.GetWarpMarkers(right).Beats[^1] == 80;
        e.History.Undo();
        e.History.Undo();
        yield return (alone && Same(track.Clips.GetWarpMarkers(c), kept) && Same(track.Clips.GetWarpMarkers(right), other),
            "after a split each half's warp markers are its own, and undo brings them back");

        // A beat that isn't a whole number of frames (123 BPM): split after split, each slice
        // still lines up with the original stretch instead of drifting a frame per split.
        using var f = new Nota.Engine.Engine();
        f.Tracks.SplitFades = false;
        f.Transport.SetBpm(123);
        Render(f, 1, 123);               // the tempo lands before the clip is stretched
        var fClips = f.Tracks.AddAudio().Clips;
        int fc = fClips.AddAudio(wav, 0.0);
        fClips.SetWarp(fc, true, Nota.Engine.WarpMode.Complex);
        fClips.SetWarpLength(fc, 64);
        var fWhole = Render(f, 16, 123);
        int last = fc;
        for (int b = 1; b <= 6 && last >= 0; b++) last = fClips.Split(last, b);
        var fr = Render(f, 16, 123);
        double drift = MaxDiff(fWhole, fr);
        for (int i = 0; i < fr.Length; i += 2) if (Math.Abs(fr[i] - fWhole[i]) > 1e-6) Console.WriteLine($"DBGD frame {i/2} beat {(i/2)/(Sr*60.0/123):F4} whole {fWhole[i]:F4} split {fr[i]:F4}");
        yield return (last >= 0 && drift < 1e-6, $"six warp splits at 123 BPM still play the clip's own audio (max diff {drift:E1})");
    }

    private static bool Same((double[] Frames, double[] Beats) a, (double[] Frames, double[] Beats) b) =>
        a.Frames.SequenceEqual(b.Frames) && a.Beats.SequenceEqual(b.Beats);

    // The first `beats` beats from the top, interleaved stereo.
    private static float[] Render(Nota.Engine.Engine e, double beats, double bpm = 120)
    {
        int frames = (int)(beats * Sr * 60 / bpm);
        var all = new float[frames * 2];
        var buf = new float[Block * 2];
        e.Transport.Seek(0); e.Transport.Play();
        for (int off = 0; off < frames; off += Block)
        {
            int n = Math.Min(Block, frames - off);
            e.RenderOffline(buf, n, Sr);
            Array.Copy(buf, 0, all, off * 2, n * 2);
        }
        e.Transport.Stop();
        return all;
    }

    private static double MaxDiff(float[] a, float[] b)
    {
        double m = 0;
        for (int i = 0; i < Math.Min(a.Length, b.Length); i++) m = Math.Max(m, Math.Abs(a[i] - b[i]));
        return m;
    }
}
