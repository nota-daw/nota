// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Drum Rack pads and warp on/off.
// - A Sampler pad plays its sample through as a one-shot: a short note doesn't cut it (#312).
//   A looped pad still stops on note-off, so it can't ring forever.
// - A pad audition (Midi.NoteOn) plays only the rack's own track, never the armed ones (#307).
// - Warp off → on restores the markers as they were, through undo and a save / load; a split
//   made with warp off seeds fresh markers for the half instead, after a save / load too (#310).
// - A one-shot pad whose loop turns on after its note-off releases instead of looping on.
// Also runnable alone: `dotnet run --project tests/Nota.SmokeTest -- --pad-warp`.

using Nota.Application;
using Nota.Engine;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class PadAndWarpTests
{
    private const int Sr = 44100, Block = 512;

    public static IEnumerable<(bool ok, string label)> Run()
    {
        string wav = Path.Combine(Path.GetTempPath(), "nota_smoke_pad_warp.wav");
        WavWriter.WriteSine(wav, seconds: 2.0, freq: 220, sampleRate: Sr);
        foreach (var r in OneShotPads(wav)) yield return r;
        foreach (var r in PadAudition(wav)) yield return r;
        foreach (var r in WarpToggle(wav)) yield return r;
    }

    private static double Rms(Nota.Engine.Engine e, int blocks)
    {
        var buf = new float[Block * 2];
        double sum = 0;
        for (int b = 0; b < blocks; b++)
        {
            e.RenderOffline(buf, Block, Sr);
            foreach (var v in buf) sum += v * v;
        }
        return Math.Sqrt(sum / (blocks * Block * 2));
    }

    // A 2 s sample on a pad, struck with a ~20 ms note: still sounding half a second later.
    private static IEnumerable<(bool, string)> OneShotPads(string wav)
    {
        foreach (bool loop in new[] { false, true })
        {
            using var e = new Nota.Engine.Engine();
            var t = e.Tracks.AddInstrument(InstrumentKind.DrumRack);
            int p = t.Rack.AddSamplerChain(wav, 60, loop);
            t.Rack.SetChainTriggerNote(p, 60);
            e.Midi.NoteOn(t, 60, 1f);
            Rms(e, 2);
            e.Midi.NoteOff(t, 60);
            Rms(e, 40);                    // ~0.46 s on: well inside the sample, past any release
            double later = Rms(e, 4);
            if (!loop)
                yield return (later > 0.05, $"one-shot pad: a short note plays the sample through (rms {later:F3} after note-off)");
            else
                yield return (later < 1e-3, $"looped pad: note-off still stops it (rms {later:F5})");
        }

        // The loop switched on while a released one-shot still sounds: it releases rather
        // than looping on with nothing left to stop it.
        {
            using var e = new Nota.Engine.Engine();
            var t = e.Tracks.AddInstrument(InstrumentKind.DrumRack);
            int p = t.Rack.AddSamplerChain(wav, 60, false);
            t.Rack.SetChainTriggerNote(p, 60);
            int loopParam = -1;
            for (int i = 0; i < t.Rack.GetChainInstrumentParameterCount(p); i++)
                if (t.Rack.GetChainInstrumentParameterId(p, i) == "loopmode") loopParam = i;
            e.Midi.NoteOn(t, 60, 1f);
            Rms(e, 2);
            e.Midi.NoteOff(t, 60);
            Rms(e, 4);
            if (loopParam >= 0) t.Rack.SetChainInstrumentParameter(p, loopParam, 0.5f);
            Rms(e, 350);                   // ~4 s: past the 2 s sample, so only a loop still sounds
            double later = Rms(e, 4);
            yield return (loopParam >= 0 && later < 1e-3, $"a released one-shot whose loop turns on fades out (rms {later:F5})");
        }

        // Switched to Mono with Glide while a released one-shot still sounds, the next note
        // glides on that voice and is held: it doesn't inherit the old note's key-up.
        {
            using var e = new Nota.Engine.Engine();
            var t = e.Tracks.AddInstrument(InstrumentKind.DrumRack);
            int p = t.Rack.AddSamplerChain(wav, 60, true);   // looped, so only a release ends it
            t.Rack.SetChainTriggerNote(p, 60);
            int ParamOf(string id)
            {
                for (int i = 0; i < t.Rack.GetChainInstrumentParameterCount(p); i++)
                    if (t.Rack.GetChainInstrumentParameterId(p, i) == id) return i;
                return -1;
            }
            int loopP = ParamOf("loopmode"), voiceP = ParamOf("voicemode"), glideP = ParamOf("glide");
            t.Rack.SetChainInstrumentParameter(p, loopP, 0f);    // a one-shot for this first note
            e.Midi.NoteOn(t, 60, 1f);
            Rms(e, 2);
            e.Midi.NoteOff(t, 60);                              // held back: it plays through
            Rms(e, 1);
            t.Rack.SetChainInstrumentParameter(p, voiceP, 0.5f);  // Mono …
            t.Rack.SetChainInstrumentParameter(p, glideP, 0.3f);  // … with Glide
            t.Rack.SetChainInstrumentParameter(p, loopP, 0.5f);   // looped again
            e.Midi.NoteOn(t, 60, 1f);                           // legato onto the sounding voice
            Rms(e, 350);                                        // ~4 s, past the sample: only a held loop sounds
            double held = Rms(e, 4);
            yield return (loopP >= 0 && voiceP >= 0 && glideP >= 0 && held > 0.05,
                $"a note gliding onto a released one-shot's voice stays held (rms {held:F3})");
        }
    }

    private static IEnumerable<(bool, string)> PadAudition(string wav)
    {
        using var e = new Nota.Engine.Engine();
        var synth = e.Tracks.AddInstrument();
        synth.SetArmed(true);
        var t = e.Tracks.AddInstrument(InstrumentKind.DrumRack);
        int p = t.Rack.AddSamplerChain(wav, 60, false);
        t.Rack.SetChainTriggerNote(p, 72);   // the armed synth would sound on this note too
        t.SetMute(true);               // hear only what reaches the armed track
        e.Midi.NoteOn(t, 72, 1f);
        double armed = Rms(e, 8);
        e.Midi.NoteOff(t, 72);
        yield return (armed < 1e-4, $"pad audition reaches only the rack's track, not an armed one (armed track rms {armed:F5})");
    }

    private static (double[] src, double[] beat) Markers(Track t, int c)
    {
        var s = new double[16]; var b = new double[16];
        int n = t.Clips.GetWarpMarkers(c, s, b);
        return (s[..Math.Max(0, n)], b[..Math.Max(0, n)]);
    }

    private static bool Same((double[] src, double[] beat) a, (double[] src, double[] beat) b)
        => a.src.Length == b.src.Length && a.src.Zip(b.src).All(z => Math.Abs(z.First - z.Second) < 1e-6)
           && a.beat.Zip(b.beat).All(z => Math.Abs(z.First - z.Second) < 1e-6);

    private static IEnumerable<(bool, string)> WarpToggle(string wav)
    {
        using var e = new Nota.Engine.Engine();
        e.Transport.SetBpm(120);
        var t = e.Tracks.AddAudio();
        int c = t.Clips.AddAudio(wav, 0.0);
        t.Clips.SetWarp(c, true, (WarpMode)3);
        // A hand-placed middle marker, the kind of work a re-seed would throw away.
        t.Clips.SetWarpMarkers(c, new[] { 0.0, Sr * 0.5, Sr * 2.0 }, new[] { 0.0, 1.5, 4.0 });
        var placed = Markers(t, c);

        t.Clips.SetWarp(c, false, (WarpMode)3);
        t.Clips.SetWarp(c, true, (WarpMode)3);
        yield return (placed.src.Length == 3 && Same(Markers(t, c), placed),
            $"warp off → on restores the markers ({Markers(t, c).src.Length} markers)");
        e.History.Undo();   // back to off …
        bool offAgain = t.Clips.TryGetAudioClipInfo(c, out var ui) && !ui.WarpEnabled;
        e.History.Redo();   // … and on again
        yield return (offAgain && t.Clips.TryGetAudioClipInfo(c, out var ai) && ai.WarpEnabled && Same(Markers(t, c), placed),
            "warp toggle undo / redo keeps the markers");

        // Save with warp off, reload, switch it back on: the markers come back too.
        t.Clips.SetWarp(c, false, (WarpMode)3);
        string dir = Path.Combine(Path.GetTempPath(), "nota-smoke-warp-off-" + Guid.NewGuid().ToString("N") + ".nota");
        var transport = new TransportState(120.0, 1.0, false, false);
        try
        {
            ProjectService.Save(ProjectService.Capture(e.Project(), transport, new List<string>()), dir, e.Audio);
            using var d = new Nota.Engine.Engine();
            ProjectService.Apply(ProjectService.Load(dir), d.Project(), dir);
            Track? dt = null;
            for (int i = 0; i < d.Tracks.Count; i++)
                if (d.Tracks.TryGetSnapshot(i, out var ti) && ti.Kind == TrackKind.Audio && ti.ClipCount == 1) dt = d.Tracks.At(i);
            bool offAfterLoad = dt!.Clips.TryGetAudioClipInfo(0, out var li) && !li.WarpEnabled;
            dt.Clips.SetWarp(0, true, (WarpMode)3);
            yield return (offAfterLoad && Same(Markers(dt, 0), placed), "warp-off markers survive a save / load and come back on re-enable");
        }
        finally { try { Directory.Delete(dir, true); } catch { } }

        // Split with warp off: the right half's region moved, so re-enabling seeds markers for it.
        int right = t.Clips.Split(c, 2.0);
        t.Clips.SetWarp(right, true, (WarpMode)3);
        var rm = Markers(t, right);
        bool inside = t.Clips.TryGetAudioClipInfo(right, out var ri) && rm.src.Length >= 2
                      && rm.src[0] >= ri.SourceOffsetFrames - 1 && rm.src[^1] <= ri.SourceOffsetFrames + ri.LengthFrames + 1;
        yield return (inside, $"a half split off with warp off gets markers for its own audio ({string.Join(", ", rm.src.Select(s => s.ToString("F0")))})");

        // The left half is still off with the whole clip's markers: saved and reloaded, they
        // mustn't come back on re-enable and play audio the split cut away.
        string dir2 = Path.Combine(Path.GetTempPath(), "nota-smoke-warp-split-" + Guid.NewGuid().ToString("N") + ".nota");
        try
        {
            ProjectService.Save(ProjectService.Capture(e.Project(), transport, new List<string>()), dir2, e.Audio);
            using var d = new Nota.Engine.Engine();
            ProjectService.Apply(ProjectService.Load(dir2), d.Project(), dir2);
            Track? dt = null;
            for (int i = 0; i < d.Tracks.Count; i++)
                if (d.Tracks.TryGetSnapshot(i, out var ti) && ti.Kind == TrackKind.Audio && ti.ClipCount == 2) dt = d.Tracks.At(i);
            int left = -1;
            for (int k = 0; k < 2; k++)
                if (dt!.Clips.TryGetAudioClipInfo(k, out var ki) && !ki.WarpEnabled) left = k;
            dt!.Clips.SetWarp(left, true, (WarpMode)3);
            var lm = Markers(dt, left);
            bool within = dt.Clips.TryGetAudioClipInfo(left, out var lj) && lm.src.Length >= 2
                          && lm.src[^1] <= lj.SourceOffsetFrames + lj.LengthFrames + 1;
            yield return (left >= 0 && within,
                $"a half split with warp off, saved and reloaded, re-seeds on re-enable ({string.Join(", ", lm.src.Select(s => s.ToString("F0")))})");
        }
        finally { try { Directory.Delete(dir2, true); } catch { } }
    }
}
