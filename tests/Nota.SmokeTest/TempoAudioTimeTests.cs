// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// A BPM change keeps every clip with Warp off at its place in time (specs/147, #1450), so
// recordings aligned by hand stay aligned. A project of such clips renders the same samples at
// every BPM, which is what most checks here compare. RenderOffline stands in for the audio thread.

using Nota.Application;
using Nota.Engine;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class TempoAudioTimeTests
{
    private const int Sr = 48000, Block = 256;
    private const float Same = 2e-3f;   // a start between two samples is interpolated

    public static IEnumerable<(bool, string)> Run()
    {
        string song = Path.Combine(Path.GetTempPath(), $"nota-audio-time-{Guid.NewGuid():N}.wav");
        WriteSong(song, Sr * 8);
        try
        {
            foreach (var r in AlignedTakes(song)) yield return r;
            foreach (var r in SplitClip(song)) yield return r;
            foreach (var r in ThereAndBack(song)) yield return r;
            foreach (var r in UndoAtAnotherBpm(song)) yield return r;
            foreach (var r in Envelopes(song)) yield return r;
            foreach (var r in Looped(song)) yield return r;
            foreach (var r in GridStays(song)) yield return r;
            foreach (var r in TakenOver(song)) yield return r;
            foreach (var r in WhilePlaying(song)) yield return r;
            foreach (var r in Takes()) yield return r;
            foreach (var r in Frozen(song)) yield return r;
            foreach (var r in RetriedTake(song)) yield return r;
            foreach (var r in CopiedAtAnotherBpm(song)) yield return r;
            foreach (var r in SaveReopen(song)) yield return r;
        }
        finally { File.Delete(song); }
    }

    // The steps of #1450: the same song on two tracks, the second cut down to beats 8 to 12.
    private static Nota.Engine.Engine Rig(string song, out Track full, out Track section)
    {
        var e = New();
        full = e.Tracks.AddAudio();
        section = e.Tracks.AddAudio();
        full.Clips.AddAudio(song, 0);
        section.Clips.AddAudio(song, 0);
        full.SetPan(-1);
        section.SetPan(1);
        int tail = section.Clips.Split(0, 8);
        int rest = section.Clips.Split(tail, 12);
        section.Clips.Delete(rest);
        section.Clips.Delete(0);
        return e;
    }

    private static IEnumerable<(bool, string)> AlignedTakes(string song)
    {
        using var e = Rig(song, out _, out var section);
        var before = Play(e, 8);
        yield return (Apart(before, 4.05, 5.95) < Same && Loud(before, 4.05, 5.95),
            $"audio time: the section lines up with the full take at 120 BPM ({Apart(before, 4.05, 5.95):0.0000})");
        foreach (double bpm in new[] { 121, 125, 97.31 })
        {
            e.Transport.SetBpm(bpm);
            var after = Play(e, 8);
            yield return (Apart(after, 4.05, 5.95) < Same && Difference(before, after) < Same,
                $"audio time: at {bpm} BPM they still line up and sound the same (apart {Apart(after, 4.05, 5.95):0.0000}, change {Difference(before, after):0.0000}) (#1450)");
        }
        section.Clips.TryGetAudioClipInfo(0, out var info);
        yield return (Math.Abs(info.StartBeat - 8 * 97.31 / 120) < 1e-9 && info.LengthFrames == Sr * 2,
            $"audio time: the clip moves on the grid and keeps its frames ({info.StartBeat:0.0000})");
    }

    private static IEnumerable<(bool, string)> SplitClip(string song)
    {
        using var e = New();
        var t = e.Tracks.AddAudio();
        t.Clips.AddAudio(song, 1);
        t.Clips.Split(t.Clips.Split(0, 5.37), 9.11);
        var before = Play(e, 8);
        e.Transport.SetBpm(133.7);
        yield return (t.Clips.TryGetAudioClipInfo(2, out _) && Difference(before, Play(e, 8)) < Same, "audio time: adjoining pieces of a split clip still play as before");
    }

    private static IEnumerable<(bool, string)> ThereAndBack(string song)
    {
        using var e = Rig(song, out var full, out var section);
        full.Clips.Move(0, 0.123);
        double[] Starts() => [Start(full, 0), Start(section, 0)];
        var before = Starts();
        for (int i = 0; i < 100; i++) e.Transport.SetBpm(60 + i * 1.37);
        e.Transport.SetBpm(120);
        double off = before.Zip(Starts()).Max(p => Math.Abs(p.First - p.Second)) * 0.5 * Sr;
        yield return (off < 1, $"audio time: 100 BPM changes and back leave every clip in place ({off:0.0e+0} samples off)");
    }

    private static IEnumerable<(bool, string)> UndoAtAnotherBpm(string song)
    {
        using var e = Rig(song, out _, out var section);
        var before = Play(e, 8);
        section.Clips.Move(0, 10);
        var moved = Play(e, 8);
        e.Transport.SetBpm(125);
        yield return (Difference(moved, Play(e, 8)) < Same, "audio time: a moved clip keeps its new time");
        e.History.Undo();
        yield return (Difference(before, Play(e, 8)) < Same && Math.Abs(Start(section, 0) - 8 * 125 / 120.0) < 1e-9,
            $"audio time: undoing an edit made at another BPM puts the clip back in time ({Start(section, 0):0.0000})");
        e.History.Redo();
        yield return (Difference(moved, Play(e, 8)) < Same, "audio time: ...and so does redoing it");
        e.Transport.SetBpm(120);
        e.History.Undo();
        yield return (Difference(before, Play(e, 8)) < Same, "audio time: ...and undoing it at the first BPM again");
    }

    private static IEnumerable<(bool, string)> Envelopes(string song)
    {
        using var e = New();
        var t = e.Tracks.AddAudio();
        t.Clips.AddAudio(song, 2);
        t.Clips.SetVolumeEnvelope(0, [new(0, 1), new(3, 1), new(4, 0.1f), new(5, 1)]);
        t.Clips.SetPanEnvelope(0, [new(0, -1), new(8, 1)]);
        t.Clips.SetAdsr(0, new ClipAdsrSettings(1, 0, 2, 1f));
        var before = Play(e, 8);
        e.Transport.SetBpm(150);
        yield return (Difference(before, Play(e, 8)) < Same, $"audio time: the clip's envelopes stay on the sound ({Difference(before, Play(e, 8)):0.0000})");
    }

    // The loop of a clip is counted in beats too: it must keep repeating the same sound.
    private static IEnumerable<(bool, string)> Looped(string song)
    {
        using var e = New();
        var t = e.Tracks.AddAudio();
        t.Clips.AddAudio(song, 2);
        bool looped = t.Clips.SetArrangementLoop(0, 1, 3, 0.5, 9, true);
        var before = Play(e, 7);
        e.Transport.SetBpm(150);
        var after = Play(e, 7);
        yield return (looped && Loud(before, 4, 5) && Difference(before, after) < Same, $"audio time: a looped clip repeats the same sound at the same times ({Difference(before, after):0.0000})");
    }

    private static IEnumerable<(bool, string)> GridStays(string song)
    {
        using var e = New();
        var t = e.Tracks.AddAudio();
        t.Clips.AddAudio(song, 8);
        t.Clips.AddAudio(song, 40);
        t.Clips.SetWarp(0, true, WarpMode.Beats);
        var midi = e.Tracks.AddInstrument(InstrumentKind.VoltSynth);
        midi.Clips.AddMidi(8, 4);
        int lane = t.Automation.Add(AutomationTarget.Volume);
        t.Automation.SetPoints(lane, [new(0, 1), new(8, 0.5f)]);
        e.Transport.SetSections([new ArrangementSection(0, 8, "A")]);
        e.Transport.SetLoop(true, 4, 12);
        e.Transport.SetBpm(150);
        midi.Clips.TryGetSnapshot(0, out var note);
        yield return (Start(t, 0) == 8 && note.StartBeat == 8 && t.Automation.GetPoints(lane)[1].Beat == 8
            && e.Transport.GetSections()[0].LengthBeats == 8 && e.Transport.LoopStart == 4 && e.Transport.LoopEnd == 12,
            "audio time: warped clips, MIDI, automation, sections and the loop stay on their beats");
        yield return (Math.Abs(Start(t, 1) - 50) < 1e-9, $"audio time: only the clip with Warp off moves ({Start(t, 1):0.000})");
    }

    // specs/146: a tempo taken over by hand moves no clip, so the lane finds them where they were.
    private static IEnumerable<(bool, string)> TakenOver(string song)
    {
        using var e = New();
        var t = e.Tracks.AddAudio();
        t.Clips.AddAudio(song, 8);
        var master = e.MasterTrack.Automation;
        int lane = master.Add(AutomationTarget.Tempo);
        master.SetPoints(lane, [new(0, 120), new(16, 90)]);
        double at = Start(t, 0);
        e.Transport.SetBpmByHand(140);
        e.Transport.SetBpmByHand(100);
        double held = Start(t, 0);
        master.Reenable(lane);
        yield return (held == at && Start(t, 0) == at, "audio time: a BPM taken over from the Tempo lane leaves clips on their beats");
    }

    // Every block starts at a new BPM: the clip plays on as if the tempo had not changed.
    private static IEnumerable<(bool, string)> WhilePlaying(string song)
    {
        float[] Roll(bool drag)
        {
            using var e = New();
            var t = e.Tracks.AddAudio();
            t.Clips.AddAudio(song, 1);
            var warped = e.Tracks.AddAudio();
            warped.Clips.AddAudio(song, 0);
            warped.Clips.SetWarp(0, true, WarpMode.Beats);
            warped.SetMute(true);
            Render(e, Sr / 10);
            e.Transport.Seek(0);
            e.Transport.Play();
            var all = new List<float>();
            for (int i = 0; i < 400; i++)
            {
                if (drag)
                {
                    e.Tracks.SetDeferWarpBuild(true);
                    e.Transport.SetBpm(120 + 40 * Math.Sin(i * 0.1));
                    e.Tracks.SetDeferWarpBuild(false);
                    e.Tracks.WarpBuildPoll();
                }
                all.AddRange(Render(e, Block));
            }
            return [.. all];
        }
        var still = Roll(false);
        var dragged = Roll(true);
        yield return (still.Max() > 0.1f && Difference(still, dragged) < Same,
            $"audio time: dragging the BPM during playback does not disturb the clip ({Difference(still, dragged):0.0000})");
    }

    private static IEnumerable<(bool, string)> Takes()
    {
        using var e = New();
        e.Transport.SetLoop(true, 4, 8);
        var t = e.Tracks.AddAudio();
        const int frames = Sr * 5;
        var input = new float[frames * 2];
        for (int i = 0; i < frames; i++) input[i * 2] = input[i * 2 + 1] = 0.4f * (float)Math.Sin(i * 0.02 + i * (double)i * 1e-8);
        bool recorded = t.RunTakeRecordTest(input, frames, 4);
        e.Transport.SetLoop(false, 4, 8);
        t.TryGetTakeInfo(0, out var first);
        t.CompTake(first.Id, 5, 6);
        var before = Play(e, 6);
        e.Transport.SetBpm(90);
        t.TryGetTakeInfo(0, out var slow);
        yield return (recorded && t.TakeCount > 1 && Math.Abs(slow.OriginBeat - 3) < 1e-9 && Difference(before, Play(e, 6)) < Same,
            $"audio time: takes and the sections chosen from them keep their time ({slow.OriginBeat:0.000})");
        e.History.Undo();
        e.History.Redo();
        yield return (Difference(before, Play(e, 6)) < Same, "audio time: ...after undo and redo of the choice too");
    }

    private static IEnumerable<(bool, string)> Frozen(string song)
    {
        using var e = New();
        var t = e.Tracks.AddAudio();
        t.Clips.AddAudio(song, 2);
        int frames = (int)t.BeginFreeze(16);
        e.Transport.Seek(0);
        e.Transport.Play();
        Render(e, frames);
        t.EndFreeze();
        var before = Play(e, 6);
        e.Transport.SetBpm(100);
        var after = Play(e, 6);
        yield return (t.IsFrozen && Loud(before, 2, 4) && Difference(before, after) < Same, $"audio time: a frozen track of unwarped clips keeps its time and pitch ({Difference(before, after):0.0000})");
        t.SetFreezeState(t.GetFreezeState());
        e.Transport.SetBpm(130);
        yield return (Difference(before, Play(e, 6)) < Same, "audio time: ...also from its saved state, at a third BPM");
    }

    // A retry puts the track back as it was before the take, in the current graph and in the
    // checkpoints of edits made meanwhile, each at its own BPM.
    private static IEnumerable<(bool, string)> RetriedTake(string song)
    {
        using var e = New();
        e.Transport.SetCountIn(0);
        var source = e.Tracks.AddInstrument(InstrumentKind.BassSynth);
        var t = e.Tracks.AddAudio();
        t.Clips.AddAudio(song, 20);
        t.RecordInputSource = source.Id;
        t.SetArmed(true);
        e.Transport.Seek(0);
        Render(e, Block);
        e.Recorder.Start();
        Render(e, Sr / 2);
        t.Clips.Move(0, 24);   // an edit of the user's own, at 120 BPM
        e.Transport.SetBpm(150);
        Render(e, Sr / 2);
        var retried = e.Recorder.RetryTake();
        double after = Start(t, 0);
        yield return (retried == TakeRetryResult.Arrangement && Math.Abs(after - 25) < 1e-9,
            $"audio time: retrying a take after a BPM change puts the track's audio back in time ({retried}, {after:0.000})");
        Render(e, Sr / 2);
        e.Recorder.Stop();
        e.Poll();
        e.History.Undo();   // the new take
        e.History.Undo();   // the user's edit, made at 120 BPM
        double undone = Start(t, 0);
        e.Transport.SetBpm(120);
        yield return (Math.Abs(undone - 25) < 1e-9 && Math.Abs(Start(t, 0) - 20) < 1e-9,
            $"audio time: ...undoing the edit made during it does too, at both BPMs ({undone:0.000}, {Start(t, 0):0.000})");
    }

    private static IEnumerable<(bool, string)> CopiedAtAnotherBpm(string song)
    {
        using var e = Rig(song, out var full, out var section);
        section.Clips.SetVolumeEnvelope(0, [new(0, 1), new(2, 0.1f), new(4, 1)]);
        bool copied = e.Tracks.Copy(section) && e.Tracks.CopyClipBlock([new(full.Id, 0), new(section.Id, 0)]);
        e.Transport.SetBpm(150);
        var pasted = e.Tracks.Paste();
        section.Clips.TryGetAudioClipInfo(0, out var original);
        yield return (copied && pasted is not null && Math.Abs(Start(pasted, 0) - original.StartBeat) < 1e-9
            && pasted.Clips.GetVolumeEnvelope(0).SequenceEqual(section.Clips.GetVolumeEnvelope(0)),
            $"audio time: a track copied before a BPM change is pasted in line with the original ({(pasted is null ? 0 : Start(pasted, 0)):0.000})");
        int placed = e.Tracks.PasteClipBlock(40);
        yield return (placed == 2 && Math.Abs(Start(section, 1) - Start(full, 1) - original.StartBeat) < 1e-9
            && section.Clips.GetVolumeEnvelope(1).SequenceEqual(section.Clips.GetVolumeEnvelope(0)),
            $"audio time: clips copied together before a BPM change are pasted as far apart in time ({Start(section, 1) - Start(full, 1):0.000})");
    }

    private static IEnumerable<(bool, string)> SaveReopen(string song)
    {
        string dir = Path.Combine(Path.GetTempPath(), $"nota-audio-time-{Guid.NewGuid():N}.nota");
        try
        {
            using var e = Rig(song, out _, out _);
            e.Transport.SetBpm(125);
            var before = Play(e, 8);
            ProjectService.Save(ProjectService.Capture(e.Project(), new TransportState(125, 1.0, false, false), []), dir, e.Audio);
            using var d = New();
            ProjectService.Apply(ProjectService.Load(dir), d.Project(), dir);
            yield return (Difference(before, Play(d, 8)) < Same, "audio time: a project saved after a BPM change opens the same");
        }
        finally { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
    }

    /// <summary>Seconds of render time for a BPM drag over 200 audio clips (SC-004): the drag's
    /// own cost per step and the slowest block that follows a step.</summary>
    public static string Cost()
    {
        string song = Path.Combine(Path.GetTempPath(), $"nota-audio-time-{Guid.NewGuid():N}.wav");
        WriteSong(song, Sr * 2);
        using var e = New();
        for (int i = 0; i < 10; i++)
        {
            var t = e.Tracks.AddAudio();
            for (int c = 0; c < 20; c++) t.Clips.AddAudio(song, c * 4 + i * 0.1);
        }
        File.Delete(song);
        e.Transport.Play();
        Render(e, Sr / 2);
        var set = new List<double>();
        var block = new List<double>();
        var buffer = new float[Block * 2];
        for (int i = 0; i < 2000; i++)
        {
            long a = System.Diagnostics.Stopwatch.GetTimestamp();
            e.Transport.SetBpm(100 + i % 50);
            long b = System.Diagnostics.Stopwatch.GetTimestamp();
            e.RenderOffline(buffer, Block, Sr);
            set.Add(System.Diagnostics.Stopwatch.GetElapsedTime(a, b).TotalMilliseconds);
            block.Add(System.Diagnostics.Stopwatch.GetElapsedTime(b).TotalMilliseconds);
        }
        set.Sort();
        block.Sort();
        return $"BPM step: median {set[1000]:0.000} ms, 99 % {set[1980]:0.000} ms; block: median {block[1000]:0.000} ms, 99 % {block[1980]:0.000} ms (budget {Block * 1000.0 / Sr:0.0} ms)";
    }

    private static Nota.Engine.Engine New()
    {
        var e = new Nota.Engine.Engine();
        e.Transport.SetBpm(120);
        e.Transport.SetMetronome(false);
        Render(e, Block);
        return e;
    }

    private static double Start(Track t, int clip) { t.Clips.TryGetAudioClipInfo(clip, out var info); return info.StartBeat; }

    private static float[] Play(Nota.Engine.Engine e, int seconds)
    {
        e.Transport.Stop();
        e.Transport.Seek(0);
        Render(e, Sr / 10);   // past gain ramps and the end of the last play
        e.Transport.Play();
        var heard = Render(e, seconds * Sr);
        e.Transport.Stop();
        return heard;
    }

    private static float[] Render(Nota.Engine.Engine e, int frames)
    {
        var buffer = new float[frames * 2];
        e.RenderOffline(buffer, frames, Sr);
        return buffer;
    }

    private static float Difference(float[] a, float[] b)
    {
        float most = 0;
        for (int i = 0; i < a.Length; i++) most = Math.Max(most, Math.Abs(a[i] - b[i]));
        return most;
    }

    // How far left and right differ between two times, in seconds.
    private static float Apart(float[] x, double from, double to)
    {
        float most = 0;
        for (int i = (int)(from * Sr); i < (int)(to * Sr); i++) most = Math.Max(most, Math.Abs(x[i * 2] - x[i * 2 + 1]));
        return most;
    }

    private static bool Loud(float[] x, double from, double to) => x[(int)(from * Sr * 2)..(int)(to * Sr * 2)].Max() > 0.1f;

    // A slow sweep: no two moments of it sound alike, and it is smooth between samples.
    private static void WriteSong(string path, int frames)
    {
        using var w = new BinaryWriter(File.Create(path));
        w.Write("RIFF"u8); w.Write(36 + frames * 2); w.Write("WAVEfmt "u8);
        w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(Sr); w.Write(Sr * 2); w.Write((short)2); w.Write((short)16);
        w.Write("data"u8); w.Write(frames * 2);
        for (int i = 0; i < frames; i++) w.Write((short)(12000 * Math.Sin(i * 0.01 + i * (double)i * 2e-8)));
    }
}
