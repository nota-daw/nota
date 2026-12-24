// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// BPM set by hand while the master Tempo lane is automated (specs/146, #1430): with automation
// record off it takes the tempo over until re-enabled, with record on it is written to the lane.
// The playhead keeps its beat, clips and points stay. Also #1428: a tempo change leaves the
// warped clips' stretch to the background. RenderOffline stands in for the audio thread.

using Nota.Engine;
using Nota.Presentation;

namespace Nota.SmokeTest;

internal static class TempoHandOverrideTests
{
    private const int Sr = 48000, Chunk = 256;

    public static IEnumerable<(bool, string)> Run()
    {
        using var e = new Nota.Engine.Engine();
        var vm = new TransportViewModel(e.Transport, e.Recorder, e.Mixer, e.Tracks) { Bpm = 120 };
        int polls = 0;
        vm.WarpBuildNeeded += () => polls++;

        string wav = Path.Combine(Path.GetTempPath(), $"nota-tempo-hand-{Guid.NewGuid():N}.wav");
        WriteTone(wav, Sr * 4);
        var track = e.Tracks.AddAudio();
        int warped = track.Clips.AddAudio(wav, 0.0);
        track.Clips.SetWarp(warped, true, WarpMode.Beats);
        track.Clips.AddAudio(wav, 24.0);
        File.Delete(wav);
        Render(e, Chunk); vm.Tick();

        // #1428: a fixed tempo changed by hand returns at once, with the stretch left to polling.
        vm.Bpm = 125;
        yield return (e.Tracks.WarpBuildRemaining > 0 && polls == 1, "tempo by hand: a BPM change leaves the warped clips' stretch to the background (#1428)");
        Drain(e);
        yield return (e.Tracks.WarpBuildRemaining == 0, "tempo by hand: polling builds the stretch for the new tempo");
        vm.Bpm = 120; Drain(e); Render(e, Chunk); vm.Tick();

        var master = e.MasterTrack.Automation;
        int lane = master.Add(AutomationTarget.Tempo);
        master.SetPoints(lane, [new(0, 60), new(4, 60), new(8, 180), new(32, 180)]);
        Drain(e);
        double[] ClipBeats() => [Start(track, 0), Start(track, 1)];
        var clips = ClipBeats();
        var points = master.GetPoints(lane);

        e.Transport.Seek(2); e.Transport.Play(); Render(e, Sr / 4); vm.Tick();
        yield return (vm.TempoAutomated && vm.Bpm == 60m, "tempo by hand: the lane leads first");

        // A press that changes nothing leaves the automation alone; the first change takes over.
        vm.BeginTempoDrag(); vm.EndTempoDrag();
        yield return (e.Transport.IsTempoAutomated, "tempo by hand: a press without a change does not take the tempo over");
        double at = e.Transport.PositionBeats;
        vm.BeginTempoDrag(); vm.Bpm = 90; vm.Bpm = 100; vm.EndTempoDrag();
        var heard = Render(e, Chunk);
        double moved = e.Transport.PositionBeats - at;
        yield return (!e.Transport.IsTempoAutomated && master.IsOverridden(lane) && e.Transport.Bpm == 100
            && Math.Abs(moved - Chunk * 100.0 / 60 / Sr) < 0.01, $"tempo by hand: BPM takes the tempo over and the playhead keeps its beat (moved {moved:0.0000})");
        yield return (heard.Max(Math.Abs) > 0.01f, "tempo by hand: warped audio sounds before its new stretch is ready");
        Drain(e);
        at = e.Transport.PositionBeats;
        Render(e, Sr * 4); vm.Tick();
        moved = e.Transport.PositionBeats - at;
        yield return (vm.Bpm == 100m && Math.Abs(moved - 4 * 100.0 / 60) < 0.02, $"tempo by hand: the tempo stays past later points of the lane ({moved:0.000} beats in 4 s)");
        yield return (master.GetPoints(lane).SequenceEqual(points) && ClipBeats().SequenceEqual(clips), "tempo by hand: points and clips stay where they were");

        at = e.Transport.PositionBeats;
        yield return (master.Reenable(lane), "tempo by hand: the lane can be re-enabled");
        Render(e, Chunk); vm.Tick();
        moved = e.Transport.PositionBeats - at;
        yield return (vm.TempoAutomated && moved is > 0 and < 0.05 && Math.Abs(e.Transport.Bpm - e.Transport.TempoAt(at)) < 2,
            $"tempo by hand: the lane leads again from the same beat (moved {moved:0.0000})");
        yield return (ClipBeats().SequenceEqual(clips), "tempo by hand: giving the tempo back moves no clip");

        // Automation record on, playing: the move goes into the lane, one undo step.
        e.Transport.Seek(12); Render(e, Chunk);
        e.Automation.IsRecording = true;
        vm.BeginTempoDrag();
        foreach (var bpm in new[] { 150m, 140m, 130m }) { vm.Bpm = bpm; Render(e, Sr / 10); e.Poll(); }
        double end = e.Transport.PositionBeats;
        vm.EndTempoDrag();
        e.Automation.IsRecording = false;
        Render(e, Chunk);
        yield return (e.Transport.IsTempoAutomated && !e.Automation.IsOverridden && Math.Abs(e.Transport.TempoAt(end) - 130) < 0.5
            && master.GetPoints(lane).Length > points.Length, $"tempo by hand: with automation record on the move is written to the lane ({e.Transport.TempoAt(end):0.0} at {end:0.00})");
        e.History.Undo();
        yield return (master.GetPoints(lane).SequenceEqual(points) && e.Transport.IsTempoAutomated, "tempo by hand: one undo takes the recorded move back");

        // Stopped, record on: there is nowhere to record to, so the change takes over.
        e.Transport.Stop(); Render(e, Chunk);
        e.Automation.IsRecording = true;
        vm.Bpm = 77; Render(e, Chunk); vm.Tick();
        yield return (master.IsOverridden(lane) && vm.Bpm == 77m && e.Transport.Bpm == 77, "tempo by hand: while stopped the change takes over even with record on");
        e.Automation.IsRecording = false;
    }

    // #1450: warped clips stay in sync with each other all the way through a tempo change. Three
    // tracks play the same tone, so heard one by one they must match at every point of the build.
    public static IEnumerable<(bool, string)> RunSwapTogether()
    {
        foreach (bool background in new[] { false, true })
        {
            string how = background ? "background" : "stepped";
            using var e = new Nota.Engine.Engine();
            e.Transport.SetBpm(120);
            var tracks = new List<Track>();
            for (int i = 0; i < 3; i++)
            {
                // Its own file each, so no track can borrow another's stretch.
                string wav = Path.Combine(Path.GetTempPath(), $"nota-tempo-swap-{Guid.NewGuid():N}.wav");
                WriteTone(wav, Sr * 4);
                var t = e.Tracks.AddAudio();
                t.Clips.SetWarp(t.Clips.AddAudio(wav, 0.0), true, WarpMode.Beats);
                File.Delete(wav);
                tracks.Add(t);
            }
            Render(e, Chunk);
            Drain(e);

            void Tempo(double bpm)
            {
                e.Tracks.SetDeferWarpBuild(true);
                e.Transport.SetBpm(bpm);
                e.Tracks.SetDeferWarpBuild(false);
            }
            // What each track plays alone from beat 1: equal tracks play the same tempo's stretch.
            bool InSync(out float[] first)
            {
                var heard = new List<float[]>();
                foreach (var solo in tracks)
                {
                    foreach (var t in tracks) t.SetMute(t != solo);
                    e.Transport.Stop(); e.Transport.Seek(1); e.Transport.Play();
                    Render(e, Sr / 10);   // past the mute ramps
                    heard.Add(Render(e, Chunk * 8));
                }
                e.Transport.Stop();
                first = heard[0];
                double apart = heard.Max(h => Difference(h, heard[0]));
                return apart < 1e-4;   // stepped builds round differently at chunk seams, about 3e-5
            }

            // Two changes in a row, the second while one clip's stretch for the first is held
            // (under two thirds left) and the others are still being built.
            Tempo(126);
            bool started = InSync(out var old);
            long first = e.Tracks.WarpBuildRemaining, rest = first;
            for (int i = 0; i < 100000 && rest > first * 2 / 3; i++) rest = Advance();
            bool held = rest > 0 && rest <= first * 2 / 3 && InSync(out var still) && Difference(still, old) < 1e-5;
            Tempo(131);
            bool together = true;
            int partial = 0, steps = 0;
            long total = e.Tracks.WarpBuildRemaining;
            while (steps++ < 100000)
            {
                long left = Advance();
                if (left == 0) break;
                if (left < total * 2 / 3) partial++;   // at least one clip is stretched already
                if (steps % 4 == 0 || left < total * 2 / 3) together &= InSync(out _);
            }
            bool finished = InSync(out var now) && e.Tracks.WarpBuildRemaining == 0;
            yield return (started && held && together && partial > 0,
                $"tempo change: warped clips keep one stretch until all have the new one ({how}, {partial} checks part-way) (#1450)");

            // The result is what building on the spot gives.
            e.Transport.SetBpm(120); e.Transport.SetBpm(131);
            InSync(out var direct);
            yield return (finished && Difference(now, direct) < 1e-4 && Difference(now, old) > 1e-3,
                $"tempo change: all warped clips end on the new tempo's stretch ({how}) (#1450)");

            long Advance()
            {
                if (!background) return e.Tracks.WarpBuildStep(16384);
                Thread.Sleep(1);
                return e.Tracks.WarpBuildPoll();
            }
        }
    }

    private static double Difference(float[] a, float[] b)
    {
        double most = 0;
        for (int i = 0; i < a.Length; i++) most = Math.Max(most, Math.Abs(a[i] - b[i]));
        return most;
    }

    private static void WriteTone(string path, int frames)
    {
        using var w = new BinaryWriter(File.Create(path));
        w.Write("RIFF"u8); w.Write(36 + frames * 2); w.Write("WAVEfmt "u8);
        w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(Sr); w.Write(Sr * 2); w.Write((short)2); w.Write((short)16);
        w.Write("data"u8); w.Write(frames * 2);
        for (int i = 0; i < frames; i++) w.Write((short)(12000 * Math.Sin(i * 0.05)));
    }

    private static double Start(Track t, int clip) { t.Clips.TryGetAudioClipInfo(clip, out var info); return info.StartBeat; }

    private static void Drain(Nota.Engine.Engine e)
    {
        for (int i = 0; i < 100000 && e.Tracks.WarpBuildPoll() > 0; i++) Thread.Sleep(1);
    }

    private static float[] Render(Nota.Engine.Engine e, int frames)
    {
        var buffer = new float[frames * 2];
        e.RenderOffline(buffer, frames, Sr);
        return buffer;
    }
}
