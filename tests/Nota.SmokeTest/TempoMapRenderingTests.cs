// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Engine;
using Nota.Application;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class TempoMapRenderingTests
{
    private const int Sr = 48000;
    private static float[] Render(Nota.Engine.Engine e, int frames)
    {
        var pcm = new float[frames * 2]; e.RenderOffline(pcm, frames, Sr); return pcm;
    }
    private static void Setup(Nota.Engine.Engine e)
    {
        e.Transport.SetBpm(120); Render(e, 1);
        e.SetTempoPoints(new[] { new TempoPoint(0, 120), new TempoPoint(4, 60) });
    }
    private static double Energy(float[] pcm, double from, double to)
    {
        double sum = 0;
        for (int i = (int)(from * Sr) * 2; i < Math.Min(pcm.Length, (int)(to * Sr) * 2); ++i)
            sum += pcm[i] * pcm[i];
        return sum;
    }
    private static void Build(Nota.Engine.Engine e, int method)
    {
        var timer = System.Diagnostics.Stopwatch.StartNew();
        while (e.Tracks.WarpBuildRemaining > 0 && timer.Elapsed.TotalSeconds < 30)
        {
            if (method == 1) e.Tracks.WarpBuildStep(16384);
            else { e.Tracks.WarpBuildPoll(); Thread.Sleep(1); }
        }
        // Progress can reach zero just before the worker publishes its finished flag.
        if (method == 2) for (int i = 0; i < 4; ++i) { Thread.Sleep(2); e.Tracks.WarpBuildPoll(); }
    }
    public static IEnumerable<(bool, string)> Run()
    {
        string dir = Path.Combine(Path.GetTempPath(), "nota-tempo-rendering-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string pulse = Path.Combine(dir, "pulse.wav"), tone = Path.Combine(dir, "tone.wav");
            WavWriter.WriteStereo(pulse, 4, Sr, i =>
            {
                double v = Math.Abs(i - Sr) < 500 ? .7 * Math.Sin(2 * Math.PI * 440 * i / Sr) : 0;
                return (v, v);
            });
            WavWriter.WriteStereo(tone, 6, Sr, i =>
            {
                double v = .25 * Math.Sin(2 * Math.PI * 440 * i / Sr); return (v, v);
            });
            foreach (int mode in new[] { 5, 3 }) // exact RePitch and pitch-preserving Complex
            foreach (int build in new[] { 0, 1, 2 })
            {
                using var e = new Nota.Engine.Engine(); Setup(e);
                e.Tracks.SetDeferWarpBuild(build != 0);
                int t = e.Tracks.AddAudio().Id; e.Tracks.FindById(t)!.Clips.AddAudio(pulse, 0);
                e.Tracks.FindById(t)!.Clips.SetWarp(0, true, (Nota.Engine.WarpMode)mode); e.Tracks.FindById(t)!.Clips.SetWarpLength(0, 8);
                if (build == 2) e.Tracks.WarpBuildPoll(); // start forward work, then invalidate its direction
                e.Tracks.FindById(t)!.Clips.SetReverse(0, true); Build(e, build);
                e.Transport.Seek(0); e.Transport.Play(); var pcm = Render(e, 6 * Sr);
                yield return (Energy(pcm, 3.85, 4.15) > .01 && Energy(pcm, 4.85, 5.15) < .001,
                    $"tempo rendering: reversed mode {mode}, build {build} sounds at beat 6 (second 4)");
                e.Tracks.FindById(t)!.Clips.SetReverse(0, false); Build(e, build);
                e.Transport.Seek(0); pcm = Render(e, 6 * Sr);
                yield return (Energy(pcm, .85, 1.15) > .01,
                    $"tempo rendering: direction toggles invalidate mapped cache, mode {mode}, build {build}");
                e.Tracks.FindById(t)!.Clips.ResizeAudio(0, 1, 6); e.Tracks.FindById(t)!.Clips.SetReverse(0, true); Build(e, build);
                e.Transport.Seek(0); pcm = Render(e, 6 * Sr);
                yield return (Energy(pcm, 3.85, 4.15) > .01,
                    $"tempo rendering: trimmed reversed window preserves beat 6, mode {mode}, build {build}");
            }
            foreach (bool reverse in new[] { false, true })
            foreach (double start in new[] { 0.0, 2.0 })
            {
                using var e = new Nota.Engine.Engine(); Setup(e);
                int t = e.Tracks.AddAudio().Id; e.Tracks.FindById(t)!.Clips.AddAudio(tone, start); e.Tracks.FindById(t)!.Clips.SetReverse(0, reverse);
                e.Tracks.FindById(t)!.Clips.SetAdsr(0, new Nota.Engine.ClipAdsrSettings(new ClipAdsrSettings { Sustain = 1, ReleaseBeats = 1 }.AttackBeats, new ClipAdsrSettings { Sustain = 1, ReleaseBeats = 1 }.DecayBeats, new ClipAdsrSettings { Sustain = 1, ReleaseBeats = 1 }.ReleaseBeats, new ClipAdsrSettings { Sustain = 1, ReleaseBeats = 1 }.Sustain, new ClipAdsrSettings { Sustain = 1, ReleaseBeats = 1 }.Reserved));
                double end = e.Transport.BeatToSeconds(start) + 6;
                e.Transport.Seek(0); e.Transport.Play(); var pcm = Render(e, 8 * Sr);
                yield return (Energy(pcm, end - 1.8, end - 1.2) > .01 &&
                    Energy(pcm, end - .9, end - .7) > Energy(pcm, end - .3, end - .1) * 3,
                    $"tempo rendering: natural-rate release follows the mapped end, reverse {reverse}, start {start}");
            }
            foreach (bool warped in new[] { false, true })
            foreach (bool deferred in new[] { false, true })
            foreach (double start in new[] { 0.0, 4.0 })
            {
                using var e = new Nota.Engine.Engine(); Setup(e);
                e.Tracks.SetDeferWarpBuild(deferred);
                int t = e.Tracks.AddAudio().Id; e.Tracks.FindById(t)!.Clips.AddAudio(tone, 0);
                if (warped) { e.Tracks.FindById(t)!.Clips.SetWarp(0, true, (Nota.Engine.WarpMode)5); e.Tracks.FindById(t)!.Clips.SetWarpLength(0, 8); }
                e.Transport.Seek(2); e.Transport.Play(); Render(e, 1);
                double position = e.Transport.PositionBeats; bool running = e.Transport.IsPlaying;
                bool consolidated = e.Tracks.ConsolidateRange(new[] { t }, start, 8);
                e.Tracks.FindById(t)!.Clips.TryGetAudioClipInfo(0, out var info);
                // A nonzero range leaves the original clip's earlier portion before the result.
                if (start != 0) e.Tracks.FindById(t)!.Clips.TryGetAudioClipInfo(1, out info);
                long expected = (long)((e.Transport.BeatToSeconds(8) - e.Transport.BeatToSeconds(start)) * Sr);
                yield return (consolidated && info.LengthFrames == expected &&
                    Math.Abs(e.Transport.PositionBeats - position) < 1e-8 && e.Transport.IsPlaying == running,
                    $"tempo rendering: consolidation retains mapped duration and transport, warped {warped}, deferred {deferred}, start {start}");
                Build(e, 1); e.Transport.Seek(0); var pcm = Render(e, 6 * Sr);
                yield return (Energy(pcm, 4.8, 5.7) > .01,
                    $"tempo rendering: consolidation keeps the ending audible, warped {warped}, deferred {deferred}, start {start}");
            }
        }
        finally { Directory.Delete(dir, recursive: true); }
    }
}
