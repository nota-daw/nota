// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Issue #1325: recording from a track input (internal resampling) must capture every block,
// silent ones included — otherwise the take shortens and later notes land early.

using System;
using System.Collections.Generic;
using Nota.Engine;

namespace Nota.SmokeTest;

internal static class TrackInputRecordTests
{
    private const int Beat = 22050;   // frames per beat at 120 BPM, engine offline rate 44.1 kHz
    private const int Block = 480;    // device block: idle leaves are skipped whole blocks at a time

    public static IEnumerable<(bool Ok, string Label)> Run()
    {
        using var e = new Nota.Engine.Engine();
        e.Transport.SetBpm(120);
        e.Transport.SetTimeSignature(4, 4);
        e.Transport.SetMetronome(false);
        var inst = e.Tracks.AddInstrument(InstrumentKind.BassSynth);
        int mc = inst.Clips.AddMidi(0, 8);
        inst.Clips.SetNotes(mc, new[]
        {
            new MidiNote(36, 0.0, 0.5, 1.0f),
            new MidiNote(40, 1.0, 0.25, 1.0f),
            new MidiNote(43, 2.0, 0.5, 1.0f),
            new MidiNote(40, 4.0, 0.25, 1.0f),
            new MidiNote(48, 5.0, 3.0, 1.0f),
        });
        var rec = e.Tracks.AddAudio();
        rec.RecordInputSource = inst.Id;
        rec.SetArmed(true);

        // Record the whole clip in device-sized blocks, draining like the UI timer does.
        e.Transport.Seek(0);
        e.Recorder.Start();
        const int total = 8 * Beat;
        var cap = new float[Block * 2];
        for (int done = 0; done < total; done += Block)
        {
            e.RenderOffline(cap, Block, sampleRate: null);
            e.Poll();
        }
        e.Recorder.Stop();
        e.Poll();

        bool hasClip = e.Tracks.TryGetClipSnapshot(rec.Id, 0, out var rci);
        yield return (hasClip && Math.Abs(rci.LengthBeats - 8.0) < 0.02,
            $"#1325 take length equals the played time (clip {rci.LengthBeats:F3} beats ≈ 8)");

        // Play the take back alone (source muted) and find where each attack lands.
        inst.SetMute(true);
        e.Transport.Seek(0);
        e.Transport.Play();
        var pcm = new float[total * 2];
        const int chunk = 1024;
        var buf = new float[chunk * 2];
        for (int done = 0; done < total; done += chunk)
        {
            int n = Math.Min(chunk, total - done);
            var b = n == chunk ? buf : new float[n * 2];
            e.RenderOffline(b, n, sampleRate: null);
            Array.Copy(b, 0, pcm, done * 2, n * 2);
        }
        e.Transport.Stop();

        var onsets = Onsets(pcm, total);
        double[] expected = { 0, 1, 2, 4, 5 };
        bool aligned = onsets.Count == expected.Length;
        if (aligned)
            for (int i = 0; i < expected.Length; ++i)
                aligned &= Math.Abs(onsets[i] / (double)Beat - expected[i]) < 0.02;
        yield return (aligned,
            $"#1325 recorded notes land on their beats (onsets {string.Join(", ", onsets.ConvertAll(o => (o / (double)Beat).ToString("F2")))} beats vs 0,1,2,4,5)");
    }

    // First sample of each sounding region (quiet for 25 ms before it), thresholded at a fifth
    // of the take's peak.
    private static List<int> Onsets(float[] pcm, int frames)
    {
        double peak = 0.0;
        for (int i = 0; i < frames; ++i) peak = Math.Max(peak, Math.Abs(pcm[i * 2]));
        double thr = peak * 0.2;
        const int quiet = 1200;
        var onsets = new List<int>();
        int lastLoud = -quiet - 1;
        for (int i = 0; i < frames; ++i)
        {
            if (Math.Abs(pcm[i * 2]) > thr)
            {
                if (i - lastLoud > quiet) onsets.Add(i);
                lastLoud = i;
            }
        }
        return onsets;
    }
}
