// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// #981: Play from past the loop end plays on instead of jumping to the loop start. The loop
// wraps only a playhead that rolls into its end; a seek back before the end hands it back.

using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class PlayPastLoopTests
{
    private const int Chunk = 256;
    private const double Sr = 48000.0;          // 120 BPM: 24 000 frames a beat

    public static IEnumerable<(bool, string)> Run()
    {
        using var e = new Nota.Engine.Engine();
        e.Transport.SetBpm(120);
        e.Transport.SetLoop(true, 0.0, 4.0);
        Apply(e);

        // Launched past the loop: plays on from there.
        e.Transport.Seek(8.0); Apply(e);
        e.Transport.Play();
        Render(e, 24000);                       // about one beat
        yield return (e.Transport.IsPlaying && e.Transport.PositionBeats > 8.5 && e.Transport.PositionBeats < 9.5,
            $"#981: Play past the loop end plays on ({e.Transport.PositionBeats:F2})");
        e.Transport.Stop(); Apply(e);

        // Launched before the loop end: still wraps.
        e.Transport.Seek(3.0); Apply(e);
        e.Transport.Play();
        Render(e, 48000);                       // about two beats: 3 → 4 → wrap → ~1
        yield return (e.Transport.PositionBeats < 2.0, $"#981: Play inside the loop still wraps ({e.Transport.PositionBeats:F2})");

        // While playing on past it, a seek back into the loop makes it wrap again.
        e.Transport.Stop(); e.Transport.Seek(8.0); Apply(e);
        e.Transport.Play(); Render(e, 12000);
        e.Transport.Seek(3.5); Render(e, 24000);          // 3.5 → 4 → wrap → ~0.5
        yield return (e.Transport.PositionBeats < 2.0, $"#981: a seek back into the loop wraps again ({e.Transport.PositionBeats:F2})");

        // The loop moved behind a rolling playhead lets it play on too.
        e.Transport.Stop(); e.Transport.Seek(2.0); Apply(e);
        e.Transport.Play(); Render(e, 24000);             // ~3
        e.Transport.SetLoop(true, 0.0, 1.0); Render(e, 24000);
        yield return (e.Transport.PositionBeats > 3.5, $"#981: a loop moved behind the playhead lets it play on ({e.Transport.PositionBeats:F2})");
        e.Transport.Stop(); Apply(e);

        // A slower tempo keeps the sample position, so beat 6 at 120 BPM is beat ~3 at 60: back
        // before the loop end, the loop takes the playhead again.
        e.Transport.SetLoop(true, 0.0, 4.0); e.Transport.Seek(6.0); Apply(e);
        e.Transport.Play(); Apply(e);
        e.Transport.SetBpm(60); Apply(e);                  // ~3.0
        Render(e, 72000);                        // 1.5 beats at 60: 3 → 4 → wrap → ~0.5
        yield return (e.Transport.PositionBeats < 2.0, $"#981: a tempo change that brings the playhead back into the loop wraps again ({e.Transport.PositionBeats:F2})");
        e.Transport.Stop(); e.Transport.SetBpm(120); e.Transport.SetLoop(false, 0, 0); Apply(e);

        // A higher sample rate keeps the sample position too: beat 6 at 48 kHz is beat 3 at 96.
        using (var sr = new Nota.Engine.Engine())
        {
            sr.Transport.SetBpm(120);
            sr.Transport.SetLoop(true, 0.0, 4.0);
            Apply(sr);
            sr.Transport.Seek(6.0); Apply(sr);
            sr.Transport.Play(); Apply(sr);
            var big = new float[Chunk * 2];
            for (int done = 0; done < 72000; done += Chunk) sr.RenderOffline(big, Chunk, 96000.0); // 1.5 beats at 96 kHz
            yield return (sr.Transport.PositionBeats < 2.0, $"#981: a sample-rate change that brings the playhead back into the loop wraps again ({sr.Transport.PositionBeats:F2})");
        }

        // Recording from past the loop end records straight through, where it is heard — not
        // folded into the loop as passes.
        using var r = new Nota.Engine.Engine();
        r.Diagnostics.SetTestInputDevice(2);
        r.RenderOffline(new float[512 * 2], 512, Sr);
        int t = r.Tracks.AddAudio().Id;
        r.Tracks.FindById(t)?.SetArmed(true);
        r.Transport.SetLoop(true, 0.0, 1.0);
        int frames = 24000 * 3;                   // three beats at 120 BPM
        var dev = new float[frames * 2];
        for (int i = 0; i < dev.Length; i++) dev[i] = 0.25f;
        int lanes = r.Recorder.RunTakeRecordTestArmed(dev, 2, frames, 4.0);
        bool one = r.Tracks.FindById(t)!.Clips.TryGetAudioClipInfo(0, out var clip) && !r.Tracks.FindById(t)!.Clips.TryGetAudioClipInfo(1, out _);
        yield return (lanes == 1 && one && Math.Abs(clip.StartBeat - 4.0) < 1e-6 && (r.Tracks.FindById(t)?.TakeCount ?? 0) <= 1,
            $"#981: a take from past the loop end records straight through (start {clip.StartBeat:F2}, takes {r.Tracks.FindById(t)?.TakeCount ?? 0})");

        // A loop take seeked past the loop end goes on straight from the seek — even when a beat
        // renders before the queue drains, its audio starts at the seek, not a beat later.
        using var s = new Nota.Engine.Engine();
        s.Transport.SetBpm(120);                            // 44.1 kHz offline: 22 050 frames a beat
        int src = s.Tracks.AddInstrument(Nota.Engine.InstrumentKind.BassSynth).Id;
        int mc = s.Tracks.FindById(src)!.Clips.AddMidi(0, 16);
        s.Tracks.FindById(src)!.Clips.SetNotes(mc, new[] { new Nota.Engine.MidiNote(36, 0.0, 16.0, 1.0f) });
        int rec = s.Tracks.AddAudio().Id;
        s.Tracks.FindById(rec)?.RecordInputSource = src;
        s.Tracks.FindById(rec)?.SetArmed(true);
        s.Transport.SetLoop(true, 0.0, 4.0);
        s.Transport.Seek(1.0);
        s.Recorder.Start();
        var blk = new float[1050 * 2];            // 21 blocks = one beat
        for (int b = 0; b < 42; b++) { s.RenderOffline(blk, 1050, null); s.Poll(); }   // ~beat 3, inside the loop
        s.Transport.Seek(8.0);
        for (int b = 0; b < 21; b++) s.RenderOffline(blk, 1050, null);                  // a beat played on, not drained
        s.Poll();
        for (int b = 0; b < 21; b++) { s.RenderOffline(blk, 1050, null); s.Poll(); }
        s.Recorder.Stop(); s.Poll();
        double straight = double.NaN;
        for (int i = 0; s.Tracks.FindById(rec)!.Clips.TryGetAudioClipInfo(i, out var ci); i++)
            if (ci.StartBeat >= 4.0) straight = ci.StartBeat;
        yield return (Math.Abs(straight - 8.0) < 0.05,
            $"#981: a loop take seeked past the loop end records on from the seek (straight clip at {straight:F3}, want 8)");
    }

    private static void Render(Nota.Engine.Engine e, int frames)
    {
        for (int done = 0; done < frames; done += Chunk) Apply(e);
    }

    private static void Apply(Nota.Engine.Engine e) => e.RenderOffline(new float[Chunk * 2], Chunk, Sr);
}
