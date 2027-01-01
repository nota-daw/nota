// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.Collections.Generic;
using System.IO;
using Nota.Engine;

namespace Nota.Infrastructure;

/// <summary>IAudioExporter: renders the master bus (M6-4) or per-track stems (M6-5)
/// offline to WAV / FLAC / MP3 (the format rides on the request). Runs with the
/// audio backend stopped (exclusive engine access) and restarts it afterwards;
/// the caller suspends the UI clock first.</summary>
public sealed class AudioExporter(Nota.Engine.Engine engine, Action<Action>? runOnMainThread = null) : IAudioExporter
{
    private const int Chunk = 8192; // must stay <= engine kMaxBlock

    // −1 dBTP normalize target (true-peak ceiling), as a linear amplitude.
    private const float NormalizeTarget = 0.8912509f; // 10^(-1/20)

    private void RunOnMain(Action action)
    {
        if (runOnMainThread is not null) runOnMainThread(action);
        else action();
    }

    public void ExportMaster(ExportRequest r, IProgress<double>? progress = null)
    {
        ArgumentNullException.ThrowIfNull(engine);
        int sr = r.SampleRate;
        long totalFrames = FramesFor(r);

        bool wasRunning = engine.Audio.IsRunning; // restart afterwards only what was running
        var loop = (engine.Transport.LoopStart, engine.Transport.LoopEnd); // the region to put back afterwards
        engine.Audio.Stop();               // halt the audio backend: no audio thread during render
        engine.Transport.SetLoop(false, 0, 0); // don't wrap; render the whole range once
        engine.Transport.SetMetronome(false);  // keep clicks out of the bounce
        engine.Transport.Stop();

        try
        {
            RunOnMain(() => engine.SetOfflineRender(true, sr));
            bool firstOverall = true;
            if (r.Normalize)
            {
                // Normalize needs the whole-render true peak before it can pick the make-up
                // gain, and the engine's render isn't guaranteed bit-identical across two
                // passes — so render ONCE to a temp float file (scanning the true peak as we
                // go), then transcode those exact samples with the gain applied. This can't
                // overshoot the ceiling the way a scan-then-re-render pass could.
                string tmp = r.Path + ".norm.tmp";
                try
                {
                    var (peak, headerBytes) = RenderToTemp(tmp, totalFrames, sr, r.StartBeats, ref firstOverall, progress, 0.0, 0.7);
                    Transcode(tmp, headerBytes, r.Path, sr, r, GainFor(peak), progress, 0.7, 0.3);
                }
                finally { if (File.Exists(tmp)) File.Delete(tmp); }
            }
            else
            {
                RenderTrackRange(r.Path, totalFrames, sr, r, ref firstOverall, progress,
                                 0.0, 1.0);
            }
        }
        finally
        {
            Restore(r, wasRunning, loop);
        }
        progress?.Report(1.0);
    }

    public int ExportStems(ExportRequest r, IProgress<double>? progress = null)
    {
        ArgumentNullException.ThrowIfNull(engine);
        int sr = r.SampleRate;
        long totalFrames = FramesFor(r);

        // Non-return tracks are the stem targets; returns fold into each stem via
        // sends (they're exempt from the solo/mute gate).
        var tracks = new List<(Track Track, TrackKind Kind, TrackMuteSolo Mix)>();
        int n = engine.Tracks.Count;
        for (int i = 0; i < n; i++)
            if (engine.Tracks.TryGetSnapshot(i, out var snap) && snap.Kind != TrackKind.Return &&
                engine.Tracks.FindById(snap.Id) is { } track)
                tracks.Add((track, snap.Kind, track.CaptureMuteSolo()));

        bool wasRunning = engine.Audio.IsRunning;
        var loop = (engine.Transport.LoopStart, engine.Transport.LoopEnd);
        engine.Audio.Stop();
        engine.Transport.SetLoop(false, 0, 0);
        engine.Transport.SetMetronome(false);
        engine.Transport.Stop();

        int written = 0;
        try
        {
            Directory.CreateDirectory(r.Path);
            RunOnMain(() => engine.SetOfflineRender(true, sr));
            bool firstOverall = true;
            // Normalize applies one shared make-up gain (from the full-mix true peak) to every
            // stem, so the stems still sum to a −1 dBTP master and keep their relative balance.
            float gain = 1f;
            double stemsBase = 0.0;
            if (r.Normalize)
            {
                gain = GainFor(ScanPeak(totalFrames, sr, r.StartBeats, ref firstOverall, progress, 0.0, 0.15));
                stemsBase = 0.15;
            }
            int count = tracks.Count;
            double stemsSpan = 1.0 - stemsBase;
            for (int k = 0; k < count; k++)
            {
                for (int j = 0; j < count; j++) tracks[j].Track.SetMute(j != k); // isolate track k
                string label = tracks[k].Kind == TrackKind.Instrument ? "Inst" : "Audio";
                string file = Path.Combine(r.Path, $"{k + 1:00} {label} {tracks[k].Track.Id}{ExtensionFor(r)}");
                // Each stem occupies an equal slice of the stems progress span.
                RenderTrackRange(file, totalFrames, sr, r, ref firstOverall,
                                 progress, stemsBase + stemsSpan * k / count, stemsSpan / count, gain);
                written++;
            }
        }
        finally
        {
            for (int j = 0; j < tracks.Count; j++) tracks[j].Track.ApplyMuteSolo(tracks[j].Mix); // restore Mute/Solo
            Restore(r, wasRunning, loop);
        }
        progress?.Report(1.0);
        return written;
    }

    // Renders `totalFrames` of the current graph to one output file (WAV / FLAC /
    // MP3 per the request). Seeks to the range start and plays (audio clips only render while
    // playing). The first render overall sets the export sample rate; later ones
    // inherit it. Reports progress into [baseFrac, baseFrac+spanFrac] as the render
    // advances (throttled to whole-percent changes).
    private void RenderTrackRange(string path, long totalFrames,
                                  int sr, in ExportRequest r, ref bool firstOverall,
                                         IProgress<double>? progress, double baseFrac, double spanFrac,
                                         float gain = 1f)
    {
        engine.Transport.Stop();
        engine.Transport.Seek(r.StartBeats);
        engine.Transport.Play();

        var buf = new float[Chunk * 2];
        ISink? sink = null;
        try
        {
            sink = OpenSink(path, sr, in r, gain, totalFrames);
            long remaining = totalFrames;
            long done = 0;
            int lastPct = -1;
            while (remaining > 0)
            {
                int m = (int)Math.Min(Chunk, remaining);
                if (firstOverall) { engine.RenderOffline(buf, m, sr); firstOverall = false; } // sets export SR
                else engine.RenderOffline(buf, m, null);
                RunOnMain(() => engine.ServicePluginLoads());
                sink.Write(buf, m);
                remaining -= m;
                done += m;
                if (progress is not null && totalFrames > 0)
                {
                    int pct = (int)(100.0 * done / totalFrames);
                    if (pct != lastPct) { lastPct = pct; progress.Report(baseFrac + spanFrac * done / totalFrames); }
                }
            }
            sink.Dispose();
        }
        catch
        {
            // Never leave a half-written FLAC/MP3 behind: release the errored encoder
            // without finishing (WAV keeps its historic partial-file behaviour).
            sink?.Fail();
            if (r.Format != ExportFormat.Wav && File.Exists(path))
                try { File.Delete(path); } catch { /* best effort */ }
            throw;
        }
        engine.Transport.Stop();
    }

    // Renders the current graph once to a temp float32 WAV, returning its true peak.
    // Used by master normalize so the transcode pass scales the exact samples measured.
    private (float Peak, int HeaderBytes) RenderToTemp(string tmpPath, long totalFrames, int sr, double startBeats,
                                      ref bool firstOverall, IProgress<double>? progress,
                                      double baseFrac, double spanFrac)
    {
        engine.Transport.Stop();
        engine.Transport.Seek(startBeats);
        engine.Transport.Play();

        var scanner = new TruePeakScanner();
        var buf = new float[Chunk * 2];
        using var wav = new WavWriter(tmpPath, sr, 2, WavBitDepth.Float32, expectedFrames: totalFrames);
        long remaining = totalFrames;
        long done = 0;
        int lastPct = -1;
        while (remaining > 0)
        {
            int m = (int)Math.Min(Chunk, remaining);
            if (firstOverall) { engine.RenderOffline(buf, m, sr); firstOverall = false; }
            else engine.RenderOffline(buf, m, null);
            RunOnMain(() => engine.ServicePluginLoads());
            scanner.Feed(buf, m);
            wav.WriteFrames(buf, m);
            remaining -= m;
            done += m;
            if (progress is not null && totalFrames > 0)
            {
                int pct = (int)(100.0 * done / totalFrames);
                if (pct != lastPct) { lastPct = pct; progress.Report(baseFrac + spanFrac * done / totalFrames); }
            }
        }
        engine.Transport.Stop();
        return (scanner.Peak, wav.HeaderBytes);
    }

    // Reads a temp float32 WAV (which may need RF64 even for a shorter PCM output) and
    // writes the final file in the request's format, applying `gain`. Pure I/O — no
    // engine.
    internal static void Transcode(string tmpPath, int headerBytes, string outPath, int sr, in ExportRequest r,
                                  float gain, IProgress<double>? progress,
                                  double baseFrac, double spanFrac)
    {
        using var fs = new FileStream(tmpPath, FileMode.Open, FileAccess.Read);
        long totalFrames = (fs.Length - headerBytes) / (2 * sizeof(float));
        fs.Seek(headerBytes, SeekOrigin.Begin);

        var bytes = new byte[Chunk * 2 * sizeof(float)];
        var buf = new float[Chunk * 2];
        ISink? sink = null;
        try
        {
            sink = OpenSink(outPath, sr, in r, gain, totalFrames);
            long done = 0;
            int lastPct = -1;
            while (done < totalFrames)
            {
                int m = (int)Math.Min(Chunk, totalFrames - done);
                int want = m * 2 * sizeof(float);
                fs.ReadExactly(bytes, 0, want);
                Buffer.BlockCopy(bytes, 0, buf, 0, want);
                sink.Write(buf, m);
                done += m;
                if (progress is not null && totalFrames > 0)
                {
                    int pct = (int)(100.0 * done / totalFrames);
                    if (pct != lastPct) { lastPct = pct; progress.Report(baseFrac + spanFrac * done / totalFrames); }
                }
            }
            sink.Dispose();
        }
        catch
        {
            sink?.Fail();
            if (r.Format != ExportFormat.Wav && File.Exists(outPath))
                try { File.Delete(outPath); } catch { /* best effort */ }
            throw;
        }
    }

    // Renders the current graph once without writing, returning its true peak (for
    // normalize). Same render path as the write pass, so the measured peak matches.
    private float ScanPeak(long totalFrames, int sr, double startBeats, ref bool firstOverall,
                                  IProgress<double>? progress, double baseFrac, double spanFrac)
    {
        engine.Transport.Stop();
        engine.Transport.Seek(startBeats);
        engine.Transport.Play();

        var scanner = new TruePeakScanner();
        var buf = new float[Chunk * 2];
        long remaining = totalFrames;
        long done = 0;
        int lastPct = -1;
        while (remaining > 0)
        {
            int m = (int)Math.Min(Chunk, remaining);
            if (firstOverall) { engine.RenderOffline(buf, m, sr); firstOverall = false; } // sets export SR
            else engine.RenderOffline(buf, m, null);
            RunOnMain(() => engine.ServicePluginLoads());
            scanner.Feed(buf, m);
            remaining -= m;
            done += m;
            if (progress is not null && totalFrames > 0)
            {
                int pct = (int)(100.0 * done / totalFrames);
                if (pct != lastPct) { lastPct = pct; progress.Report(baseFrac + spanFrac * done / totalFrames); }
            }
        }
        engine.Transport.Stop();
        return scanner.Peak;
    }

    // Make-up gain that lifts (or lowers) `peak` to the −1 dBTP target. Silence → unity.
    private static float GainFor(float peak)
        => peak > 1e-6f ? NormalizeTarget / peak : 1f;

    private static string ExtensionFor(in ExportRequest r)
        => r.Format switch { ExportFormat.Flac => ".flac", ExportFormat.Mp3 => ".mp3", _ => ".wav" };

    // --- Output sinks ----------------------------------------------------------
    // One output file, two implementations: WavWriter (gain/dither applied inside
    // it, unchanged M6-4 path) and the native FLAC/MP3 encoder (gain applied to
    // the float buffer here — the ABI takes a plain stream). Dither rides only on
    // 16-bit targets, WAV or FLAC; MP3 has no integer stage.

    private interface ISink : IDisposable
    {
        void Write(float[] interleaved, int frames);
        void Fail();   // failure-path release: no finish, no success semantics
    }

    private sealed class WavSink : ISink
    {
        private readonly WavWriter _w;
        public WavSink(string path, int sr, WavBitDepth depth, float gain, bool dither, long frames)
            => _w = new WavWriter(path, sr, 2, depth, gain, dither, frames);
        public void Write(float[] interleaved, int frames) => _w.WriteFrames(interleaved, frames);
        public void Dispose() => _w.Dispose();
        public void Fail() => _w.Dispose();   // historic WAV behaviour: partial file stays
    }

    private sealed class NativeSink : ISink
    {
        private readonly AudioEncoder _e;
        private readonly float _gain;
        public NativeSink(AudioEncoder e, float gain) { _e = e; _gain = gain; }
        public void Write(float[] interleaved, int frames)
        {
            if (_gain != 1f)
                for (int i = 0; i < frames * 2; i++) interleaved[i] *= _gain;
            _e.Write(interleaved, frames);
        }
        public void Dispose() => _e.Dispose();   // close: flush + finish
        public void Fail() => _e.Discard();      // free without finishing
    }

    private static ISink OpenSink(string path, int sr, in ExportRequest r, float gain, long frames)
    {
        switch (r.Format)
        {
            case ExportFormat.Flac:
                if (r.Depth == WavBitDepth.Float32)
                    throw new NotSupportedException("FLAC has no 32-bit float target.");
                return new NativeSink(AudioEncoder.OpenFlac(path, sr, r.Depth == WavBitDepth.Pcm16 ? 16 : 24,
                                        dither: r.Dither && r.Depth == WavBitDepth.Pcm16), gain);
            case ExportFormat.Mp3:
                return new NativeSink(AudioEncoder.OpenMp3(path, sr, r.Mp3BitrateKbps), gain);
            default:
                return new WavSink(path, sr, r.Depth, gain, r.Dither, frames);
        }
    }

    private long FramesFor(ExportRequest r)
        => (long)Math.Ceiling((engine.Transport.BeatToSeconds(r.StartBeats + r.TotalBeats) - engine.Transport.BeatToSeconds(r.StartBeats)) * r.SampleRate);

    private void Restore(ExportRequest r, bool wasRunning, (double Start, double End) loop)
    {
        engine.Transport.Stop();
        engine.Transport.Seek(0);
        engine.Transport.SetLoop(r.RestoreLoop, loop.Start, loop.End);   // the user's region, not a fixed 1–5 (#102)
        engine.Transport.SetMetronome(r.RestoreMetronome);
        // Resume live audio at the device sample rate — only if it was live: an engine that
        // was never started (headless, no output device) has nothing to resume.
        RunOnMain(() =>
        {
            if (wasRunning)
            {
                try
                {
                    engine.Audio.Start();
                }
                finally
                {
                    if (!engine.Audio.IsRunning) engine.SetOfflineRender(false);
                }
            }
            else
            {
                engine.SetOfflineRender(false);
            }
        });
    }
}
