// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Disk-streamed audio sources (`StreamingAudioSource`) and low-latency live +
// anticipative lookahead buffering (`HybridBufferController`) (#1050).

using Nota.Application.Samples;
using Nota.Engine;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class DiskStreamingAndHybridBufferTests
{
    private const int Rate = 48000;
    private const int EqKind = 0, ReverbKind = 2;

    public static IEnumerable<(bool Ok, string Label)> Run()
    {
        string tmpDir = Path.Combine(Path.GetTempPath(), $"nota-streaming-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tmpDir);
        try
        {
            string longWav = Path.Combine(tmpDir, "stem_45s_stereo.wav");
            WriteLargeStemWav(longWav, 45.0, Rate);

            yield return CheckStreamingMemoryReductionAndParity(longWav);
            yield return CheckRtAsyncStreamingNoUnderruns(longWav);
            yield return CheckSessionStreamingFromStopped(longWav, launchScene: false);
            yield return CheckSessionStreamingFromStopped(longWav, launchScene: true);
            yield return CheckAudioImportStreaming(longWav);
            yield return CheckStreamedMonoRead(longWav, playing: false);
            yield return CheckStreamedMonoRead(longWav, playing: true);
            yield return CheckStreamedMonoReadOutsideFile(longWav);
            yield return CheckStreamedWarpDuringPlayback(longWav, 3, "Complex");
            yield return CheckStreamedWarpDuringPlayback(longWav, 5, "RePitch");
            yield return CheckHybridLiveBypassAndLookaheadHits(longWav);
            yield return CheckHybridInvalidationAndParity(longWav);
            yield return CheckStreamedStemsPersistAcrossSaveAndCleanup(tmpDir);
            yield return CheckUnlinkedStreamedSourceFallback(tmpDir);
            yield return CheckShortenedSourceIsNotSaved(tmpDir);
        }
        finally
        {
            try { Directory.Delete(tmpDir, recursive: true); } catch { }
        }
    }

    private static void WriteLargeStemWav(string path, double seconds, int sr)
    {
        long frames = (long)(seconds * sr);
        using var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16);
        using var w = new BinaryWriter(fs);
        int dataBytes = checked((int)(frames * 4));
        w.Write("RIFF"u8.ToArray());
        w.Write(36 + dataBytes);
        w.Write("WAVE"u8.ToArray());
        w.Write("fmt "u8.ToArray());
        w.Write(16);
        w.Write((short)1);
        w.Write((short)2);
        w.Write(sr);
        w.Write(sr * 4);
        w.Write((short)4);
        w.Write((short)16);
        w.Write("data"u8.ToArray());
        w.Write(dataBytes);

        // Write in buffered chunks using an exact phase-continuous sweep + stereo offset.
        var chunk = new byte[16384 * 4];
        long done = 0;
        double phaseL = 0.0, phaseR = 0.0;
        double twoPiOverSr = 2.0 * Math.PI / sr;
        while (done < frames)
        {
            int n = (int)Math.Min(16384, frames - done);
            for (int i = 0; i < n; i++)
            {
                long f = done + i;
                double t = (double)f / sr;
                double freqL = 220.0 + (t * 6.0);
                double freqR = 330.0 + (t * 4.0);
                double env = 0.25 + 0.5 * Math.Abs(Math.Sin(2.0 * Math.PI * 0.25 * t));
                short sL = (short)(Math.Clamp(Math.Sin(phaseL) * env, -1.0, 1.0) * short.MaxValue);
                short sR = (short)(Math.Clamp(Math.Sin(phaseR) * env, -1.0, 1.0) * short.MaxValue);
                phaseL += twoPiOverSr * freqL;
                phaseR += twoPiOverSr * freqR;
                int off = i * 4;
                chunk[off] = (byte)(sL & 0xff);
                chunk[off + 1] = (byte)((sL >> 8) & 0xff);
                chunk[off + 2] = (byte)(sR & 0xff);
                chunk[off + 3] = (byte)((sR >> 8) & 0xff);
            }
            w.Write(chunk, 0, n * 4);
            done += n;
        }
    }

    private static (bool Ok, string Label) CheckStreamingMemoryReductionAndParity(string longWav)
    {
        using var eMem = new Nota.Engine.Engine();
        eMem.Samples.LoadingPolicy = SampleLoadingPolicy.MemoryOnly;
        eMem.Diagnostics.RenderThreads = 0;
        using var eStrm = new Nota.Engine.Engine();
        eStrm.Samples.LoadingPolicy = SampleLoadingPolicy.Auto;
        eStrm.Diagnostics.RenderThreads = 4;
        using var eStrm0 = new Nota.Engine.Engine();
        eStrm0.Samples.LoadingPolicy = SampleLoadingPolicy.Auto;
        eStrm0.Diagnostics.RenderThreads = 0;

        foreach (var e in new[] { eMem, eStrm, eStrm0 })
        {
            e.RenderOffline(new float[512 * 2], 512, Rate);
            e.Transport.SetBpm(120);
            e.Transport.SetMetronome(false);
        }

        // Default 16 MiB threshold triggers automatically for 45s 48kHz stereo (~16.5 MiB f32).
        var tMem = eMem.Tracks.AddAudio();
        int cMem0 = tMem.Clips.AddAudio(longWav, 0.0);
        int cMem1 = tMem.Clips.AddAudio(longWav, 4.0, 480000, 96000, 0.75f);
        tMem.Clips.SetReverse(cMem1, true);

        var tStrm = eStrm.Tracks.AddAudio();
        int cStrm0 = tStrm.Clips.AddAudio(longWav, 0.0);
        int cStrm1 = tStrm.Clips.AddAudio(longWav, 4.0, 480000, 96000, 0.75f);
        tStrm.Clips.SetReverse(cStrm1, true);

        var tStrm0 = eStrm0.Tracks.AddAudio();
        _ = tStrm0.Clips.AddAudio(longWav, 0.0);
        int cStrm0_1 = tStrm0.Clips.AddAudio(longWav, 4.0, 480000, 96000, 0.75f);
        tStrm0.Clips.SetReverse(cStrm0_1, true);

        tMem.Clips.TryGetAudioClipInfo(cMem0, out var infoMem);
        tStrm.Clips.TryGetAudioClipInfo(cStrm0, out var infoStrm);

        bool memIsStrm = eMem.Samples.IsStreaming(infoMem.SampleId);
        bool strmIsStrm = eStrm.Samples.IsStreaming(infoStrm.SampleId);
        var stMem = eMem.Samples.ReadStatistics();
        var stStrm = eStrm.Samples.ReadStatistics();

        // Peaks & RMS overview parity.
        var pkMem = new float[256 * 2];
        var rmsMem = new float[256];
        var pkStrm = new float[256 * 2];
        var rmsStrm = new float[256];
        int nMem = tMem.Clips.ReadPeaks(cMem0, pkMem, 256, rmsMem);
        int nStrm = tStrm.Clips.ReadPeaks(cStrm0, pkStrm, 256, rmsStrm);
        double maxPeakDiff = 0.0;
        for (int i = 0; i < Math.Min(nMem, nStrm) * 2; i++)
            maxPeakDiff = Math.Max(maxPeakDiff, Math.Abs(pkMem[i] - pkStrm[i]));
        for (int i = 0; i < Math.Min(nMem, nStrm); i++)
            maxPeakDiff = Math.Max(maxPeakDiff, Math.Abs(rmsMem[i] - rmsStrm[i]));

        // ReadSample full extraction parity (for project bundling).
        float[] fullMem = eMem.Audio.ReadSample(infoMem.SampleId);
        float[] fullStrm = eStrm.Audio.ReadSample(infoStrm.SampleId);
        double maxReadDiff = fullMem.Length == fullStrm.Length ? 0.0 : 1.0;
        if (fullMem.Length == fullStrm.Length)
            for (int i = 0; i < fullMem.Length; i += 17)
                maxReadDiff = Math.Max(maxReadDiff, Math.Abs(fullMem[i] - fullStrm[i]));

        // Offline render across start, mid-file offset+reverse, and seek (0 vs 4 threads vs RAM).
        static float[] BounceSegments(Nota.Engine.Engine e)
        {
            var dst = new float[32 * 512 * 2];
            var tmp = new float[512 * 2];
            e.Transport.Seek(0.0);
            e.Transport.Play();
            for (int b = 0; b < 16; b++)
            {
                e.RenderOffline(tmp, 512, Rate);
                tmp.CopyTo(dst, b * 512 * 2);
            }
            e.Transport.Seek(4.0);
            for (int b = 16; b < 32; b++)
            {
                e.RenderOffline(tmp, 512, Rate);
                tmp.CopyTo(dst, b * 512 * 2);
            }
            return dst;
        }

        float[] outMem = BounceSegments(eMem);
        float[] outStrm4 = BounceSegments(eStrm);
        float[] outStrm0 = BounceSegments(eStrm0);

        double maxAudioDiff = 0.0;
        double peak = 0.0;
        for (int i = 0; i < outMem.Length; i++)
        {
            peak = Math.Max(peak, Math.Abs(outMem[i]));
            maxAudioDiff = Math.Max(maxAudioDiff, Math.Abs(outMem[i] - outStrm4[i]));
            maxAudioDiff = Math.Max(maxAudioDiff, Math.Abs(outStrm0[i] - outStrm4[i]));
        }

        double memSavePct = stMem.ResidentSampleBytes > 0
            ? (1.0 - (double)stStrm.ResidentSampleBytes / stMem.ResidentSampleBytes) * 100.0
            : 0.0;

        bool ok = !memIsStrm && strmIsStrm && stStrm.ActiveStreams >= 1 && memSavePct >= 80.0 &&
                  maxPeakDiff < 1e-5 && maxReadDiff == 0.0 && peak > 0.05 && maxAudioDiff == 0.0;
        return (ok, $"disk streaming RAM (-{memSavePct:0.0}%, {stStrm.ResidentSampleBytes / 1024} KiB vs {stMem.ResidentSampleBytes / 1024} KiB) & bit-exact parity (diff={maxAudioDiff:0.0e0}, pkDiff={maxPeakDiff:0.0e0})");
    }

    private static (bool Ok, string Label) CheckRtAsyncStreamingNoUnderruns(string longWav)
    {
        using var e = new Nota.Engine.Engine();
        e.Samples.LoadingPolicy = SampleLoadingPolicy.Auto;
        e.Diagnostics.RenderThreads = 2;
        e.Diagnostics.Lookahead = LookaheadMode.Off;
        e.RenderOffline(new float[512 * 2], 512, Rate);
        e.Transport.SetBpm(120);
        e.Transport.SetMetronome(false);

        var t = e.Tracks.AddAudio();
        t.Clips.AddAudio(longWav, 0.0);

        // Seek far past the head cache (> 20s) to force async ring streaming in real-time callbacks.
        e.Transport.Seek(44.0); // beat 44 @ 120 bpm = 22.0 s into file
        e.Transport.Play();
        Thread.Sleep(25); // allow message-thread prime + async prefetch ahead of playhead

        var buf = new float[512 * 2];
        double peak = 0.0;
        for (int b = 0; b < 40; b++)
        {
            e.Diagnostics.RenderDeviceBlock(buf, 512);
            foreach (float x in buf) peak = Math.Max(peak, Math.Abs(x));
            if (b % 10 == 0) Thread.Sleep(4);
        }
        e.Transport.Stop();

        var st = e.Samples.ReadStatistics();
        bool ok = st.ActiveStreams == 1 && st.RtUnderruns == 0 && st.PagesFaulted > 0 && peak > 0.05;
        return (ok, $"RT async disk streaming zero underruns (faulted={st.PagesFaulted}, async={st.PagesServedAsync}, sync={st.PagesServedSync}, underruns={st.RtUnderruns}, peak={peak:0.000})");
    }

    private static (bool Ok, string Label) CheckSessionStreamingFromStopped(string path, bool launchScene)
    {
        string launch = launchScene ? "scene" : "slot";
        using var e = new Nota.Engine.Engine();
        e.Samples.LoadingPolicy = SampleLoadingPolicy.StreamAlways;
        e.Diagnostics.Lookahead = LookaheadMode.Off;
        const int blockFrames = 512;
        var block = new float[blockFrames * 2];
        e.RenderOffline(block, blockFrames, Rate);
        e.Transport.SetBpm(120);
        e.Transport.SetMetronome(false);
        e.Session.SetLaunchQuantization(0);
        var track = e.Tracks.AddAudio();
        if (e.Session.AddAudioFile(track, 0, path) == 0)
            return (false, $"Session {launch} launch loads a streamed audio file");

        Thread.Sleep(100); // let the initial prefetch drain and the disk worker go idle
        var before = e.Samples.ReadStatistics();
        if (launchScene) e.Session.LaunchScene(0);
        else e.Session.LaunchSlot(track, 0);

        float lateBlockPeak = float.MaxValue;
        for (int frame = 0; frame < Rate * 4; frame += blockFrames)
        {
            e.Diagnostics.RenderDeviceBlock(block, blockFrames);
            if (frame >= Rate * 3)
                lateBlockPeak = Math.Min(lateBlockPeak, block.Max(sample => Math.Abs(sample)));
            if ((frame / blockFrames) % 4 == 0) Thread.Sleep(2);
        }

        var after = e.Samples.ReadStatistics();
        bool ok = after.ActiveStreams == 1 && after.PagesServedAsync > before.PagesServedAsync &&
                  after.PagesServedSync == before.PagesServedSync && after.RtUnderruns == 0 && lateBlockPeak > 0.05f;
        return (ok, $"Session {launch} launch streams past priming (async={after.PagesServedAsync - before.PagesServedAsync}, underruns={after.RtUnderruns}, late peak={lateBlockPeak:F3})");
    }

    private static (bool Ok, string Label) CheckAudioImportStreaming(string longWav)
    {
        using var engine = new Nota.Engine.Engine();
        engine.Samples.LoadingPolicy = SampleLoadingPolicy.Auto;
        engine.Diagnostics.RenderThreads = 2;
        engine.RenderOffline(new float[512 * 2], 512, Rate);
        engine.Transport.SetBpm(120);
        var t = engine.Tracks.AddAudio();

        using var job = AudioImport.Open(longWav);
        if (job == null) return (false, "AudioImportJob open returned null");
        while (!job.GetStatus().IsDone)
        {
            int rc = job.Step(1 << 16);
            if (rc < 0) return (false, "AudioImportJob step error");
        }
        var midPeaks = new float[64 * 2];
        int pkCount = job.ReadPeaks(midPeaks, 64);
        int clip = t.Clips.AddImported(job, 0.0);
        t.Clips.TryGetAudioClipInfo(clip, out var info);

        bool streamed = engine.Samples.IsStreaming(info.SampleId);
        var statsBeforePeaks = engine.Samples.ReadStatistics();
        const int displayBuckets = 2048;
        var peaks = new float[displayBuckets * 2];
        var rms = new float[displayBuckets];
        bool displays = t.Clips.ReadPeaks(clip, peaks, displayBuckets, rms, useOverview: true) == displayBuckets
            && t.Clips.ReadSourcePeaks(clip, peaks, displayBuckets, useOverview: true) == displayBuckets
            && t.Clips.ReadSourcePeaksRange(clip, 48000, 96000, peaks, displayBuckets, rms, useOverview: true) == displayBuckets
            && peaks.Max(Math.Abs) > 0.05 && rms.Max() > 0.01;
        engine.Tracks.SetDeferWarpBuild(true);
        try { displays &= t.Clips.AutoWarp(clip, 100) > 0; }
        finally { engine.Tracks.SetDeferWarpBuild(false); }
        displays &= t.Clips.ReadPeaks(clip, peaks, displayBuckets, rms, useOverview: true) == displayBuckets
            && t.Clips.ReadWarpFullPeaks(clip, peaks, displayBuckets, rms, useOverview: true) == displayBuckets
            && t.Clips.ReadWarpPeaksRange(clip, 5, 9, peaks, displayBuckets, rms, useOverview: true) == displayBuckets
            && peaks.Max(Math.Abs) > 0.05 && rms.Max() > 0.01
            && engine.Samples.ReadStatistics().PagesServedSync == statsBeforePeaks.PagesServedSync;
        t.Clips.SetWarp(clip, false, (WarpMode)(-1));

        // Arrangement import also refreshes Session, which can display an existing streamed slot.
        bool sessionDisplays = engine.Session.AddAudioFile(t, 0, longWav) != 0;
        var statsBeforeSession = engine.Samples.ReadStatistics();
        sessionDisplays &= engine.Session.ReadSlotPeaks(t, 0, peaks, 44) == 44
            && peaks.Take(88).Max(Math.Abs) > 0.05
            && engine.Samples.ReadStatistics().PagesServedSync == statsBeforeSession.PagesServedSync;

        engine.Transport.Seek(10.0);
        engine.Transport.Play();
        var pcm = new float[512 * 2];
        engine.RenderOffline(pcm, 512, Rate);
        double peak = pcm.Max(Math.Abs);

        bool ok = clip >= 0 && pkCount == 64 && streamed && displays && sessionDisplays && peak > 0.05;
        return (ok, $"background AudioImportJob streaming (>16 MiB auto-stream={streamed}, peaks={pkCount}, display without sync reads={displays}, Session without sync reads={sessionDisplays}, peak={peak:0.000})");
    }

    private static (bool Ok, string Label) CheckStreamedWarpDuringPlayback(string longWav, int mode, string modeName)
    {
        using var stopped = new Nota.Engine.Engine();
        stopped.Samples.LoadingPolicy = SampleLoadingPolicy.Auto;
        stopped.Diagnostics.RenderThreads = 0;
        using var playing = new Nota.Engine.Engine();
        playing.Samples.LoadingPolicy = SampleLoadingPolicy.Auto;
        playing.Diagnostics.RenderThreads = 0;

        bool BuildWarp(Nota.Engine.Engine engine, bool transportRunning)
        {
            engine.Transport.SetBpm(120);
            engine.RenderOffline(new float[128], 64, Rate);
            var track = engine.Tracks.AddAudio();
            int clip = track.Clips.AddAudio(longWav, 0);
            if (clip < 0 || !track.Clips.TryGetAudioClipInfo(clip, out var info)
                || !engine.Samples.IsStreaming(info.SampleId)) return false;
            if (transportRunning) engine.Transport.Play();

            engine.Tracks.SetDeferWarpBuild(true);
            try
            {
                if (track.Clips.AutoWarp(clip, 100) <= 0) return false;
                track.Clips.SetWarp(clip, true, (WarpMode)mode);
            }
            finally { engine.Tracks.SetDeferWarpBuild(false); }

            var elapsed = System.Diagnostics.Stopwatch.StartNew();
            while (engine.Tracks.WarpBuildPoll() > 0)
            {
                if (elapsed.Elapsed.TotalSeconds > 30) return false;
                Thread.Sleep(1);
            }
            engine.Transport.Stop();
            engine.Transport.Seek(0);
            engine.Transport.Play();
            return true;
        }

        if (!BuildWarp(stopped, false) || !BuildWarp(playing, true))
            return (false, $"streamed {modeName} warp cache builds with the transport running or stopped");

        const int block = 8000;
        var expected = new float[block * 2];
        var actual = new float[block * 2];
        double maxDiff = 0;
        float minPeak = float.MaxValue;
        for (int i = 0; i < 37 * Rate / block; i++)
        {
            stopped.RenderOffline(expected, block, Rate);
            playing.RenderOffline(actual, block, Rate);
            float peak = 0;
            for (int sample = 0; sample < actual.Length; sample++)
            {
                peak = Math.Max(peak, Math.Abs(actual[sample]));
                maxDiff = Math.Max(maxDiff, Math.Abs(actual[sample] - expected[sample]));
            }
            minPeak = Math.Min(minPeak, peak);
        }
        bool ok = maxDiff < 1e-5 && minPeak > 0.02f;
        return (ok, $"streamed {modeName} warp matches stopped transport during playback (max diff {maxDiff:E1}, min block peak {minPeak:0.000})");
    }

    private static (bool Ok, string Label) CheckHybridLiveBypassAndLookaheadHits(string longWav)
    {
        using var e = new Nota.Engine.Engine();
        e.Diagnostics.RenderThreads = 4;
        e.Diagnostics.Lookahead = LookaheadMode.Auto;
        e.Samples.ThresholdBytes = 256 * 1024;
        e.RenderOffline(new float[128 * 2], 128, Rate);
        e.Transport.SetBpm(120);
        e.Transport.SetMetronome(false);

        // Two heavy non-live Arrangement tracks (eligible for anticipative buffering).
        var tInst = e.Tracks.AddInstrument(InstrumentKind.VoltSynth);
        tInst.Devices.AddAudioEffectIndex(EqKind);
        tInst.Devices.AddAudioEffectIndex(ReverbKind);
        int cInst = tInst.Clips.AddMidi(0.0, 16.0);
        tInst.Clips.SetNotes(cInst,
        [
            new MidiNote(48, 0.0, 4.0, 0.8f),
            new MidiNote(55, 0.0, 4.0, 0.8f),
            new MidiNote(60, 0.0, 4.0, 0.8f)
        ]);

        var tAud = e.Tracks.AddAudio();
        tAud.Clips.AddAudio(longWav, 0.0);

        // One record-armed live track that MUST bypass anticipative lookahead.
        var tLive = e.Tracks.AddInstrument();
        tLive.SetArmed(true);

        e.Transport.Seek(0.0);
        e.Transport.Play();

        var buf = new float[128 * 2];
        e.Diagnostics.RenderDeviceBlock(buf, 128); // Block 0 hands off non-live tracks to background lookahead
        Thread.Sleep(20);             // Let background worker pre-render >= 1024-frame chunks

        for (int b = 0; b < 24; b++) e.Diagnostics.RenderDeviceBlock(buf, 128);
        var stMid = e.Diagnostics.ReadLookaheadStatistics();

        // Mute the non-live tracks briefly and inject a live note on the armed track: must respond immediately.
        tInst.SetMute(true);
        tAud.SetMute(true);
        e.Midi.NoteOn(72, 0.95f);
        e.Diagnostics.RenderDeviceBlock(buf, 128);
        double livePeakImmediate = buf.Max(Math.Abs);
        e.Midi.NoteOff(72);

        tInst.SetMute(false);
        tAud.SetMute(false);
        e.Transport.Stop();

        bool ok = stMid.Active && stMid.AnticipativeTracks >= 2 && stMid.LiveTracks >= 1 &&
                  stMid.CacheHits > 0 && stMid.DropTicks == 0 && livePeakImmediate > 0.01;
        return (ok, $"hybrid lookahead (hits={stMid.CacheHits}, ant={stMid.AnticipativeTracks}, live={stMid.LiveTracks}, misses={stMid.CacheMisses}, drops={stMid.DropTicks}, immediateLivePeak={livePeakImmediate:0.000})");
    }

    private static (bool Ok, string Label) CheckHybridInvalidationAndParity(string longWav)
    {
        float[] RunSession(LookaheadMode mode, out LookaheadStatistics stats, out long invAfterEdits)
        {
            using var e = new Nota.Engine.Engine();
            e.Diagnostics.RenderThreads = 4;
            e.Diagnostics.Lookahead = mode;
            e.Samples.ThresholdBytes = 256 * 1024;
            e.RenderOffline(new float[128 * 2], 128, Rate);
            e.Transport.SetBpm(120);
            e.Transport.SetMetronome(false);

            var t1 = e.Tracks.AddInstrument(InstrumentKind.VoltSynth);
            int eq = t1.Devices.AddAudioEffectIndex(EqKind);
            int c1 = t1.Clips.AddMidi(0.0, 16.0);
            t1.Clips.SetNotes(c1,
            [
                new MidiNote(45, 0.0, 2.0, 0.8f),
                new MidiNote(52, 0.0, 2.0, 0.8f),
                new MidiNote(57, 0.5, 2.0, 0.7f)
            ]);

            var t2 = e.Tracks.AddAudio();
            t2.Clips.AddAudio(longWav, 0.0);

            e.Transport.Seek(0.0);
            e.Transport.Play();

            var pcm = new float[32 * 128 * 2];
            var blk = new float[128 * 2];
            e.Diagnostics.RenderDeviceBlock(blk, 128);
            blk.CopyTo(pcm, 0);
            if (mode == LookaheadMode.Auto) Thread.Sleep(25);

            for (int b = 1; b < 32; b++)
            {
                e.Diagnostics.RenderDeviceBlock(blk, 128);
                blk.CopyTo(pcm, b * 128 * 2);
                if (mode == LookaheadMode.Auto && (b % 6 == 0)) Thread.Sleep(4);
            }
            stats = e.Diagnostics.ReadLookaheadStatistics();

            // Exercise explicit invalidation triggers (seek, device param edit, track arming).
            long inv0 = stats.Invalidations;
            e.Transport.Seek(1.5);
            e.Diagnostics.RenderDeviceBlock(blk, 128);
            long inv1 = e.Diagnostics.ReadLookaheadStatistics().Invalidations;

            t1.Devices.SetAudioEffectParameter(eq, 0, 0.65f);
            e.Diagnostics.RenderDeviceBlock(blk, 128);
            long inv2 = e.Diagnostics.ReadLookaheadStatistics().Invalidations;

            t1.SetArmed(true);
            e.Diagnostics.RenderDeviceBlock(blk, 128);
            invAfterEdits = e.Diagnostics.ReadLookaheadStatistics().Invalidations - inv0;
            bool invMonotonic = inv1 > inv0 && inv2 >= inv1;
            if (!invMonotonic) invAfterEdits = -1;

            e.Transport.Stop();
            return pcm;
        }

        var pcmOff = RunSession(LookaheadMode.Off, out _, out _);
        var pcmAuto = RunSession(LookaheadMode.Auto, out var stAuto, out long invDelta);

        double maxDiff = 0.0;
        double peak = 0.0;
        for (int i = 0; i < pcmOff.Length; i++)
        {
            peak = Math.Max(peak, Math.Abs(pcmOff[i]));
            maxDiff = Math.Max(maxDiff, Math.Abs(pcmOff[i] - pcmAuto[i]));
        }

        bool ok = stAuto.CacheHits > 0 && invDelta > 0 && pcmAuto.All(float.IsFinite) &&
                  peak > 0.02 && maxDiff < 1e-4;
        return (ok, $"hybrid invalidation & parity (hits={stAuto.CacheHits}, invDelta={invDelta}, maxDiff={maxDiff:0.0e0}, peak={peak:0.000})");
    }

    // Regression for #1549: Separate Stems writes temp WAVs that exceed the disk-streaming
    // threshold on real songs; disposing StemFiles must not delete them while streamed,
    // ProjectService.Save + reload + offline render must keep all 4 distinct non-silent stems,
    // and Engine.Reset / Dispose must clean up retained temp files with no leaks.
    private static (bool Ok, string Label) CheckStreamedStemsPersistAcrossSaveAndCleanup(string tmpDir)
    {
        const double seconds = 3.0; // ~1.1 MiB float32 stereo @ 48 kHz (> 256 KiB test threshold)
        string srcWav = Path.Combine(tmpDir, "stem_source.wav");
        Nota.SmokeTest.WavWriter.WriteStereo(srcWav, seconds, Rate,
            i => (0.35 * Math.Sin(2 * Math.PI * 180.0 * i / Rate), 0.35 * Math.Sin(2 * Math.PI * 180.0 * i / Rate)));

        double[] freqs = [220.0, 330.0, 440.0, 550.0];
        var stemPaths = new string[4];
        for (int s = 0; s < 4; s++)
        {
            double f = freqs[s];
            stemPaths[s] = Path.Combine(tmpDir, $"nota-stem-test-{s}-{Guid.NewGuid():N}.wav");
            Nota.SmokeTest.WavWriter.WriteStereo(stemPaths[s], seconds, Rate,
                i => (0.4 * Math.Sin(2 * Math.PI * f * i / Rate), 0.4 * Math.Sin(2 * Math.PI * (f + 7.0) * i / Rate)));
        }

        string bundleDir = Path.Combine(tmpDir, $"stems-bundle-{Guid.NewGuid():N}.nota");
        var transport = new TransportState(120.0, 1.0, false, false);

        bool allStreamed = false;
        bool keptAfterDispose = false;
        int saveWarnings = -1;
        int distinctSampleFiles = 0;
        double offlinePeakPastHead = 0.0;
        bool reloadedAllAudible = false;
        bool cleanedOnReset = false;
        bool shortDeletedImmediately = false;
        string? freezeTempPath = null;

        using (var eng = new Nota.Engine.Engine())
        {
            eng.Samples.LoadingPolicy = SampleLoadingPolicy.Auto;
            eng.Samples.ThresholdBytes = 256 * 1024;
            eng.Transport.SetBpm(120);
            eng.Transport.SetMetronome(false);

            var samples = new SampleProvenance(eng.Tracks);
            var srcTrack = eng.Tracks.AddAudio();
            srcTrack.Name = "Mix";
            int srcClip = srcTrack.Clips.AddAudio(srcWav, 0, 0, 0, 1f);

            var ai = eng.ClipAi(new ModelStore(tmpDir, [], null), samples);
            var job = ai.ReadStemSource(srcTrack.Id, srcClip);
            int groupId;
            using (var stems = new StemFiles { Paths = [.. stemPaths] })
                groupId = ai.ApplyStems(job, stems);

            keptAfterDispose = stemPaths.All(File.Exists);

            var stemTracks = Enumerable.Range(0, eng.Tracks.Count)
                .Select(i => { eng.Tracks.TryGetSnapshot(i, out var ti); return ti; })
                .Where(ti => ti.GroupId == groupId)
                .Select(ti => eng.Tracks.FindById(ti.Id)!)
                .ToList();

            allStreamed = stemTracks.Count == 4 && stemTracks.All(t =>
                t.Clips.TryGetAudioClipInfo(0, out var ci) && eng.Samples.IsStreaming(ci.SampleId));

            // Offline render well past StreamingAudioSource::kHeadPages (16384 frames ≈ 0.34s @ 48 kHz).
            eng.Transport.Seek(3.0); // 1.5s at 120 BPM
            eng.Transport.Play();
            var blk = new float[2048 * 2];
            eng.RenderOffline(blk, 2048, Rate);
            eng.Transport.Stop();
            offlinePeakPastHead = blk.Max(Math.Abs);

            // Save to bundle and verify 4 distinct non-silent stem files (+ 1 source = 5 WAVs).
            var warnings = new List<string>();
            var doc = ProjectService.Capture(eng.Project(samples), transport, warnings);
            saveWarnings = warnings.Count;
            ProjectService.Save(doc, bundleDir, eng.Audio);
            string samplesDir = Path.Combine(bundleDir, "samples");
            distinctSampleFiles = Directory.Exists(samplesDir) ? Directory.GetFiles(samplesDir, "*.wav").Length : 0;

            // Reload into a fresh engine and verify all 4 stems read back non-zero audio.
            using (var dst = new Nota.Engine.Engine())
            {
                dst.Samples.ThresholdBytes = 256 * 1024;
                var rw = ProjectService.Apply(ProjectService.Load(bundleDir), dst.Project(), bundleDir);
                var reloadedStems = Enumerable.Range(0, dst.Tracks.Count)
                    .Select(i => dst.Tracks.At(i)!)
                    .Where(t => StemSeparator.Stems.Contains(t.Name))
                    .ToList();
                reloadedAllAudible = rw.Count == 0 && reloadedStems.Count == 4 && reloadedStems.All(t =>
                {
                    if (!t.Clips.TryGetAudioClipInfo(0, out var ci)) return false;
                    var pcm = dst.Audio.ReadSample(ci.SampleId);
                    return pcm.Length > 0 && pcm.Max(Math.Abs) > 0.1f;
                });
            }

            // A reset deletes the retained temp files. Windows can't delete one that is still open, and the
            // engine keeps the old graph until renders have moved past it: those go with a later reset.
            eng.Reset();
            bool firstReset = OperatingSystem.IsWindows() || stemPaths.All(p => !File.Exists(p));
            for (int i = 0; i < 3; i++) eng.RenderOffline(blk, 2048, Rate);
            eng.Reset();
            cleanedOnReset = firstReset && stemPaths.All(p => !File.Exists(p));

            // Short RAM-resident stems (< threshold) are still deleted immediately on ApplyStems/Dispose.
            string shortSrcWav = Path.Combine(tmpDir, "stem_source_short.wav");
            Nota.SmokeTest.WavWriter.WriteSine(shortSrcWav, seconds: 0.25, freq: 180.0, sampleRate: Rate);
            var shortPaths = new string[4];
            for (int s = 0; s < 4; s++)
            {
                shortPaths[s] = Path.Combine(tmpDir, $"nota-stem-short-{s}-{Guid.NewGuid():N}.wav");
                Nota.SmokeTest.WavWriter.WriteSine(shortPaths[s], seconds: 0.25, freq: freqs[s], sampleRate: Rate);
            }
            var shortTrack = eng.Tracks.AddAudio();
            int shortClip = shortTrack.Clips.AddAudio(shortSrcWav, 0, 0, 0, 1f);
            var shortAi = eng.ClipAi(new ModelStore(tmpDir, [], null), new SampleProvenance(eng.Tracks));
            var shortJob = shortAi.ReadStemSource(shortTrack.Id, shortClip);
            using (var shortStems = new StemFiles { Paths = [.. shortPaths] })
                shortAi.ApplyStems(shortJob, shortStems);
            shortDeletedImmediately = shortPaths.All(p => !File.Exists(p));

            // AddTempAudio (used by Flatten / Live Freeze) retains a streamed temp WAV even if a
            // caller's finally block invokes ReleaseOrRetainTempFile(0, path), then cleans on Dispose.
            string freezeWav = Path.Combine(tmpDir, $"nota-freeze-test-{Guid.NewGuid():N}.wav");
            Nota.SmokeTest.WavWriter.WriteStereo(freezeWav, seconds, Rate,
                i => (0.3 * Math.Sin(2 * Math.PI * 293.66 * i / Rate), 0.3 * Math.Sin(2 * Math.PI * 293.66 * i / Rate)));
            var freezeTrack = eng.Tracks.AddAudio();
            eng.Samples.AddTempAudio(freezeTrack, freezeWav, 0);
            eng.Samples.ReleaseOrRetainTempFile(0, freezeWav);
            keptAfterDispose &= File.Exists(freezeWav);
            // Verified deleted after the using block disposes `eng`.
            freezeTempPath = freezeWav;
        }
        bool cleanedOnDispose = freezeTempPath is not null && !File.Exists(freezeTempPath);

        bool ok = allStreamed && keptAfterDispose && saveWarnings == 0 && distinctSampleFiles == 5
                  && offlinePeakPastHead > 0.05 && reloadedAllAudible && cleanedOnReset && cleanedOnDispose && shortDeletedImmediately;
        return (ok, $"streamed stems/temp persist across save/reload & clean up (#1549: streamed={allStreamed}, kept={keptAfterDispose}, warnings={saveWarnings}, files={distinctSampleFiles}, peak={offlinePeakPastHead:0.000}, reloaded={reloadedAllAudible}, resetClean={cleanedOnReset}, disposeClean={cleanedOnDispose}, shortDeleted={shortDeletedImmediately})");
    }

    // A streamed file that lost its end after it was loaded: saving goes on, says so and writes no
    // file for it, whether or not its content name was known before.
    // #1566: Convert to MIDI reads the clip as mono. A streamed buffer holds no samples of its own,
    // and during playback the page cache answers with silence.
    private static (bool Ok, string Label) CheckStreamedMonoRead(string longWav, bool playing)
    {
        (float[] Data, int Read, bool Streamed) Read(SampleLoadingPolicy policy, double offset, long length)
        {
            using var e = new Nota.Engine.Engine();
            e.Samples.LoadingPolicy = policy;
            e.RenderOffline(new float[128], 64, Rate);
            var t = e.Tracks.AddAudio();
            int c = t.Clips.AddAudio(longWav, 0, offset, length, 1f);
            bool streamed = t.Clips.TryGetAudioClipInfo(c, out var info) && e.Samples.IsStreaming(info.SampleId);
            if (playing && policy == SampleLoadingPolicy.Auto)
            {
                e.Transport.Play();
                e.RenderOffline(new float[128], 64, Rate);
            }
            var data = new float[t.Clips.ReadAudioMono(c, null, out _)];
            return (data, t.Clips.ReadAudioMono(c, data, out _), streamed);
        }

        bool ok = true;
        double worst = 0;
        foreach (var (offset, length) in new (double, long)[] { (0, 0), (40.0 * Rate, 2 * Rate) })
        {
            var want = Read(SampleLoadingPolicy.MemoryOnly, offset, length);
            var got = Read(SampleLoadingPolicy.Auto, offset, length);
            ok &= got.Streamed && !want.Streamed && want.Read > 0 && got.Read == want.Read && want.Data.Max(Math.Abs) > 0.1;
            for (int i = 0; i < Math.Min(want.Data.Length, got.Data.Length); i++)
                worst = Math.Max(worst, Math.Abs(want.Data[i] - got.Data[i]));
        }
        return (ok && worst < 1e-6, $"#1566 a streamed clip reads as mono like one in memory (playing={playing}, max diff {worst:E1})");
    }

    private static (bool Ok, string Label) CheckStreamedMonoReadOutsideFile(string longWav)
    {
        using var e = new Nota.Engine.Engine();
        e.Samples.LoadingPolicy = SampleLoadingPolicy.Auto;
        var t = e.Tracks.AddAudio();
        int c = t.Clips.AddAudio(longWav, 0, 44.0 * Rate, 2 * Rate, 1f);   // the file ends one second in
        var data = new float[t.Clips.ReadAudioMono(c, null, out _)];
        int read = t.Clips.ReadAudioMono(c, data, out _);
        int inside = Math.Min(Rate, data.Length);
        bool ok = read == data.Length && read > 0 && data[..inside].Max(Math.Abs) > 0.1f && data[inside..].All(v => v == 0f);
        return (ok, $"#1566 the part of a clip past the end of its file reads as silence ({read} frames)");
    }

    private static (bool Ok, string Label) CheckShortenedSourceIsNotSaved(string tmpDir)
    {
        string wav = Path.Combine(tmpDir, $"shortened-{Guid.NewGuid():N}.wav");
        Nota.SmokeTest.WavWriter.WriteStereo(wav, 3.0, Rate,
            i => (0.4 * Math.Sin(2 * Math.PI * 370.0 * i / Rate), 0.4 * Math.Sin(2 * Math.PI * 370.0 * i / Rate)));
        using var eng = new Nota.Engine.Engine();
        eng.Samples.LoadingPolicy = SampleLoadingPolicy.Auto;
        eng.Samples.ThresholdBytes = 256 * 1024;
        var track = eng.Tracks.AddAudio();
        int clip = track.Clips.AddAudio(wav, 0, 0, 0, 1f);
        bool streaming = track.Clips.TryGetAudioClipInfo(clip, out var info) && eng.Samples.IsStreaming(info.SampleId);
        var transport = new TransportState(120.0, 1.0, false, false);
        var known = ProjectService.Capture(eng.Project(), transport, []);   // names the sample while it is whole

        // In place, as another program would: the engine has the file open.
        try
        {
            using var file = new FileStream(wav, FileMode.Open, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
            file.SetLength(file.Length / 3);
        }
        catch (IOException) when (OperatingSystem.IsWindows())
        {
            return (streaming, "a shortened streamed source is not saved (skipped: Windows keeps the open file from changing)");
        }

        int read = eng.Audio.ReadSample(info.SampleId).Length;
        string bundle = Path.Combine(tmpDir, $"shortened-{Guid.NewGuid():N}.nota");
        var warnings = new List<string>();
        string error = "";
        try { ProjectService.Save(known, bundle, eng.Audio, warnings); }
        catch (Exception e) { error = e.GetType().Name; }
        string samples = Path.Combine(bundle, "samples");
        int files = Directory.Exists(samples) ? Directory.GetFiles(samples).Length : 0;
        bool ok = streaming && read < (int)(3.0 * Rate) * 2 && error.Length == 0 && warnings.Count == 1 && files == 0;
        return (ok, $"a shortened streamed source is not saved (streaming={streaming}, read={read}, warnings={warnings.Count}, files={files}, error={error})");
    }

    // Defensive fallback for #1549: on POSIX (macOS/Linux), if an external streamed source file
    // is unlinked while open, ReadSample and offline RenderOffline past the head cache must still
    // decode real audio through asyncDec_ instead of silently returning zeros.
    private static (bool Ok, string Label) CheckUnlinkedStreamedSourceFallback(string tmpDir)
    {
        if (OperatingSystem.IsWindows())
            return (true, "unlinked streamed source POSIX fallback (skipped on Windows: open file prevents unlink)");

        string wav = Path.Combine(tmpDir, $"unlinked-stream-{Guid.NewGuid():N}.wav");
        Nota.SmokeTest.WavWriter.WriteStereo(wav, 3.0, Rate,
            i => (0.45 * Math.Sin(2 * Math.PI * 370.0 * i / Rate), 0.45 * Math.Sin(2 * Math.PI * 370.0 * i / Rate)));

        using var eng = new Nota.Engine.Engine();
        eng.Samples.LoadingPolicy = SampleLoadingPolicy.Auto;
        eng.Samples.ThresholdBytes = 256 * 1024;
        eng.Transport.SetBpm(120);
        eng.Transport.SetMetronome(false);

        var tr = eng.Tracks.AddAudio();
        int clip = tr.Clips.AddAudio(wav, 0, 0, 0, 1f);
        AudioClipInfo info = default;
        bool infoOk = clip >= 0 && tr.Clips.TryGetAudioClipInfo(clip, out info);
        bool streaming = infoOk && eng.Samples.IsStreaming(info.SampleId);

        // Unlink the file on disk while the stream's asyncDec_ still holds the open descriptor.
        File.Delete(wav);

        float[] full = infoOk ? eng.Audio.ReadSample(info.SampleId) : [];
        float readPeak = full.Length > 0 ? full.Max(Math.Abs) : 0f;

        eng.Transport.Seek(3.0); // 1.5s at 120 BPM — past kHeadPages (0.34s)
        eng.Transport.Play();
        var blk = new float[2048 * 2];
        eng.RenderOffline(blk, 2048, Rate);
        eng.Transport.Stop();
        float offlinePeak = blk.Max(Math.Abs);

        bool ok = streaming && full.Length == (int)(3.0 * Rate * 2) && readPeak > 0.3f && offlinePeak > 0.2f;
        return (ok, $"unlinked streamed source POSIX fallback (streaming={streaming}, readLen={full.Length}, readPeak={readPeak:0.000}, offlinePeak={offlinePeak:0.000})");
    }
}
