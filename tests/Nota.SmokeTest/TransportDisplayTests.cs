// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Engine;
using Nota.Presentation;

namespace Nota.SmokeTest;

internal static class TransportDisplayTests
{
    private static bool Near(double a, double b) => Math.Abs(a - b) < 1e-8;

    public static IEnumerable<(bool, string)> Run()
    {
        var s = new TransportSnapshot
        {
            StartBeat = 8, PositionBeats = 8.2, Bpm = 120, IsPlaying = true,
            DurationSeconds = .1, ElapsedSeconds = .025
        };
        yield return (Near(TransportDisplayPosition.At(s), 8.05), "transport display: interpolates a rendered block between engine updates");
        s = s with { ElapsedSeconds = .075 };
        yield return (Near(TransportDisplayPosition.At(s), 8.15), "transport display: later display frame advances within the same block");
        s = s with { ElapsedSeconds = 5 };
        yield return (Near(TransportDisplayPosition.At(s), 8.2), "transport display: stalled audio or a delayed UI frame holds the exact rendered endpoint");
        s = s with { IsPlaying = false, PositionBeats = 3, ElapsedSeconds = .01 };
        yield return (Near(TransportDisplayPosition.At(s), 3), "transport display: stop/pause uses the authoritative position immediately");
        s = s with { IsPlaying = true, StartBeat = 100, PositionBeats = 100.1, Bpm = 60 };
        yield return (Near(TransportDisplayPosition.At(s), 100.01), "transport display: seek and tempo changes use the new block without old clock drift");
        s = s with { ElapsedSeconds = -.5 };
        yield return (Near(TransportDisplayPosition.At(s), 100), "transport display: a leading count-in cannot move the cursor early");
        s = s with { DurationSeconds = 0 };
        yield return (Near(TransportDisplayPosition.At(s), 100.1), "transport display: a zero-length playing portion uses its exact position");

        s = new() { StartBeat = 3.9, PositionBeats = 3.3, Bpm = 120, IsPlaying = true, IsLooping = true,
            LoopStart = 3, LoopEnd = 4, DurationSeconds = .2, ElapsedSeconds = .075 };
        yield return (Near(TransportDisplayPosition.At(s), 3.05), "transport display: interpolates across a loop seam");
        s = s with { StartBeat = 2, PositionBeats = 2.4, ElapsedSeconds = .05 };
        yield return (Near(TransportDisplayPosition.At(s), 2.1), "transport display: playback before the loop start stays outside the loop");
        s = s with { StartBeat = 3.9, PositionBeats = 4, ElapsedSeconds = .2 };
        yield return (Near(TransportDisplayPosition.At(s), 3), "transport display: an exact loop endpoint wraps to the loop start");
        s = s with { LoopEnd = s.LoopStart };
        yield return (Near(TransportDisplayPosition.At(s), 4), "transport display: an invalid loop range never divides by zero");

        using var engine = new Nota.Engine.Engine();
        yield return (!engine.Transport.TryGetSnapshot(out _), "transport snapshot: unavailable before the first block");
        var buffer = new float[1024];
        engine.Transport.SetBpm(120); engine.Transport.Seek(8); engine.Transport.Play();
        engine.RenderOffline(buffer, 512, null);
        bool got = engine.Transport.TryGetSnapshot(out var native);
        yield return (got && native.IsPlaying && Near(native.StartBeat, 8) && Near(native.Bpm, 120)
            && Near(native.DurationSeconds, 512.0 / 44100) && Near(native.PositionBeats, engine.Transport.PositionBeats)
            && double.IsFinite(native.ElapsedSeconds), "transport snapshot: C ABI returns a coherent rendered block and native clock age");
        engine.Transport.Stop(); engine.RenderOffline(buffer, 512, null);
        yield return (engine.Transport.TryGetSnapshot(out native) && !native.IsPlaying && Near(native.PositionBeats, 8)
            && Near(TransportDisplayPosition.At(native), 8), "transport snapshot: stop rewinds to the authoritative launch anchor");
        engine.Transport.SetBpm(60); engine.Transport.Seek(12); engine.Transport.Play(); engine.RenderOffline(buffer, 512, null);
        yield return (engine.Transport.TryGetSnapshot(out native) && Near(native.StartBeat, 12) && Near(native.Bpm, 60)
            && Near(native.PositionBeats, 12 + 512.0 / 44100), "transport snapshot: a seek and tempo change replace the old block together");
        engine.Transport.SetBpm(120); engine.Transport.SetLoop(true, 3, 4); engine.Transport.Seek(3.9);
        engine.RenderOffline(new float[22050], 11025, null);
        yield return (engine.Transport.TryGetSnapshot(out native) && native.IsLooping && Near(native.StartBeat, 3.9)
            && Near(native.LoopStart, 3) && Near(native.LoopEnd, 4) && Near(native.PositionBeats, 3.4),
            "transport snapshot: a block split at a loop seam retains its original start and wrapped end");
        engine.Transport.SetLoop(true, 1, 1.25); engine.Transport.Seek(1); engine.RenderOffline(buffer, 512, null);
        bool noLoopDrift = true;
        for (int i = 0; i < 2000; ++i)
        {
            double before = engine.Transport.PositionBeats;
            if (before >= 1.25 - .5 / 22050) before = 1;
            engine.RenderOffline(buffer, 512, null);
            noLoopDrift &= engine.Transport.TryGetSnapshot(out native) && Near(native.StartBeat, before);
        }
        yield return (noLoopDrift, "transport snapshot: fractional-sample loop lengths do not accumulate display drift");
        using (var mapped = new Nota.Engine.Engine())
        {
            // Slow, then fast at the loop end: the second pass must not borrow the fast tempo.
            int lane = mapped.MasterTrack.Automation.Add(AutomationTarget.Tempo);
            mapped.MasterTrack.Automation.SetPoints(lane, [new(0, 60, 0), new(2, 60, 0), new(3, 200, 0)]);
            mapped.Transport.SetLoop(true, 0, 4); mapped.Transport.Seek(0); mapped.Transport.Play();
            bool follows = true;
            int passes = 0;
            for (int i = 0; i < 1200 && passes < 3; ++i)
            {
                double before = mapped.Transport.PositionBeats;
                mapped.RenderOffline(buffer, 512, null);
                if (mapped.Transport.PositionBeats < before) { ++passes; continue; }   // the block holding the seam
                follows &= mapped.Transport.TryGetSnapshot(out native) && Math.Abs(native.StartBeat - before) < 1e-3;
            }
            yield return (passes == 3 && follows, "transport snapshot: with tempo automation every loop pass follows the tempo of its own beats");
        }
        engine.Transport.SetLoop(false, 0, 0); engine.Transport.Stop(); engine.Transport.Seek(6); engine.Transport.SetCountIn(1);
        engine.RenderOffline(buffer, 512, null); // apply stop before PlayWithCountIn checks the UI mirror
        engine.Transport.PlayWithCountIn(); engine.RenderOffline(buffer, 512, null);
        yield return (engine.Transport.TryGetSnapshot(out native) && !native.IsPlaying && Near(native.PositionBeats, 6),
            "transport snapshot: count-in leaves the transport cursor stationary");
        engine.RenderOffline(new float[44100 * 4], 44100 * 2, null);
        yield return (engine.Transport.TryGetSnapshot(out native) && native.IsPlaying && Near(native.StartBeat, 6)
            && native.DurationSeconds > 0 && native.DurationSeconds < .02,
            "transport snapshot: a block ending its count-in publishes only the playing portion");

        // The UI can overlap publication without waiting on the audio writer. The
        // payload must always describe one block, even during rapid offline rendering.
        engine.Transport.Stop(); engine.Transport.Seek(0); engine.Transport.Play(); engine.RenderOffline(buffer, 512, null);
        bool coherent = true;
        int reads = 0;
        var writer = Task.Run(() => { for (int i = 0; i < 4000; ++i) engine.RenderOffline(buffer, 512, null); });
        do
        {
            if (!engine.Transport.TryGetSnapshot(out native)) continue;
            ++reads;
            coherent &= native.IsPlaying && Near(native.Bpm, 120) && !native.IsLooping
                && Near(native.PositionBeats - native.StartBeat, 512.0 / 22050);
        } while (!writer.IsCompleted);
        writer.GetAwaiter().GetResult();
        yield return (reads > 0 && coherent, "transport snapshot: concurrent reads never mix two published blocks");
    }
}
