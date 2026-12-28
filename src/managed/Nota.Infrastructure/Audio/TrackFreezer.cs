// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.Threading;
using Nota.Application;

namespace Nota.Infrastructure;

/// <summary>Drives an offline track freeze (M7): stops the audio backend for exclusive
/// engine access, bounces the track's pre-fader chain into its freeze buffer, then
/// restarts the backend. Mirrors <see cref="AudioExporter"/>'s stop/render/restore
/// shape; the caller suspends the UI clock first.</summary>
public sealed class TrackFreezer
{
    private const int Chunk = 8192; // must stay <= engine kMaxBlock
    private readonly Action<Action>? _runOnMainThread;
    internal Action? RestartAudioOverride { get; set; }

    public TrackFreezer() : this(CaptureCurrentContext()) { }

    public TrackFreezer(Action<Action>? runOnMainThread) => _runOnMainThread = runOnMainThread;

    private static Action<Action>? CaptureCurrentContext()
    {
        if (SynchronizationContext.Current is not { } ctx) return null;
        int ownerThread = Environment.CurrentManagedThreadId;
        return action =>
        {
            if (Environment.CurrentManagedThreadId == ownerThread) action();
            else ctx.Send(_ => action(), null);
        };
    }

    private void RunOnMain(Action action)
    {
        if (_runOnMainThread is not null) _runOnMainThread(action);
        else action();
    }

    /// <summary>Freezes <paramref name="trackId"/> over [0, <paramref name="lengthBeats"/>].
    /// Returns false when the engine can't freeze the track (empty/unsupported).</summary>
    public bool Freeze(Nota.Engine.Engine engine, int trackId, double lengthBeats,
                       bool restoreLoop, bool restoreMetronome, IProgress<double>? progress = null)
    {
        ArgumentNullException.ThrowIfNull(engine);
        var track = engine.Tracks.FindById(trackId);
        if (track is null) return false;

        double restoreBeat = engine.Transport.PositionBeats;
        double loopStart = engine.Transport.LoopStart, loopEnd = engine.Transport.LoopEnd; // preserve the loop region

        bool wasRunning = engine.Audio.IsRunning; // restart afterwards only what was running
        engine.Audio.Stop();               // halt the audio backend: no audio thread during capture
        engine.Transport.SetLoop(false, 0, 0); // capture the whole range once, no wrap
        engine.Transport.SetMetronome(false);  // keep clicks out of the freeze
        engine.Transport.Stop();

        bool armed = false;
        try
        {
            // Enter offline mode before BeginFreeze so latency and tail reflect offline processing.
            RunOnMain(() => engine.SetOfflineRender(true));
            long total = track.BeginFreeze(lengthBeats);
            if (total <= 0) return false;
            armed = true;

            engine.Transport.Stop();
            engine.Transport.Seek(0);
            engine.Transport.Play();            // audio/instrument content only renders while playing

            var buf = new float[Chunk * 2]; // discarded: we only want the per-track capture
            long remaining = total, done = 0;
            int lastPct = -1;
            while (remaining > 0)
            {
                int m = (int)Math.Min(Chunk, remaining);
                engine.RenderOffline(buf, m, null); // capture happens inside mixGraph at the device rate
                RunOnMain(() => engine.ServicePluginLoads());
                remaining -= m; done += m;
                if (progress is not null && total > 0)
                {
                    int pct = (int)(100.0 * done / total);
                    if (pct != lastPct) { lastPct = pct; progress.Report((double)done / total); }
                }
            }
            engine.Transport.Stop();
            track.EndFreeze();
            armed = false;
        }
        catch
        {
            if (armed) engine.Tracks.CancelFreeze();
            throw;
        }
        finally
        {
            Restore(engine, restoreLoop, restoreMetronome, loopStart, loopEnd, restoreBeat, wasRunning);
        }

        progress?.Report(1.0);
        return true;
    }

    /// <summary>Paste Bounced Audio (⌘⇧V): renders <paramref name="trackId"/>'s post-device,
    /// pre-fader sound over [<paramref name="startBeat"/>, <paramref name="endBeat"/>) and returns
    /// it as interleaved stereo at the device rate (exactly the range, no tail), without freezing
    /// the track. Null when the engine can't capture the track (unsupported type).</summary>
    public float[]? BounceRange(Nota.Engine.Engine engine, int trackId, double startBeat, double endBeat,
                                bool restoreLoop, bool restoreMetronome, IProgress<double>? progress = null)
    {
        ArgumentNullException.ThrowIfNull(engine);
        if (endBeat <= startBeat) return null;
        var track = engine.Tracks.FindById(trackId);
        if (track is null) return null;

        double restoreBeat = engine.Transport.PositionBeats;
        double loopStart = engine.Transport.LoopStart, loopEnd = engine.Transport.LoopEnd;

        bool wasRunning = engine.Audio.IsRunning;
        engine.Audio.Stop();
        engine.Transport.SetLoop(false, 0, 0);
        engine.Transport.SetMetronome(false);
        engine.Transport.Stop();

        bool armed = false;
        float[] pcm;
        try
        {
            RunOnMain(() => engine.SetOfflineRender(true));
            long total = track.BeginBounceRange(startBeat, endBeat);
            if (total <= 0) return null;
            armed = true;

            engine.Transport.Seek(startBeat);   // capture starts at the range start; held notes are chased
            engine.Transport.Play();

            var buf = new float[Chunk * 2];
            long remaining = total, done = 0;
            int lastPct = -1;
            while (remaining > 0)
            {
                int m = (int)Math.Min(Chunk, remaining);
                engine.RenderOffline(buf, m, null);
                RunOnMain(() => engine.ServicePluginLoads());
                remaining -= m; done += m;
                int pct = (int)(100.0 * done / total);
                if (progress is not null && pct != lastPct) { lastPct = pct; progress.Report((double)done / total); }
            }
            engine.Transport.Stop();
            pcm = new float[total * 2];
            engine.Tracks.TakeFreezeCapture(pcm);   // disarms without freezing the track (short = zero-padded)
            armed = false;
        }
        catch
        {
            if (armed) engine.Tracks.CancelFreeze();
            throw;
        }
        finally
        {
            Restore(engine, restoreLoop, restoreMetronome, loopStart, loopEnd, restoreBeat, wasRunning);
        }

        progress?.Report(1.0);
        return pcm;
    }

    private void Restore(Nota.Engine.Engine engine, bool loop, bool metronome,
                         double loopStart, double loopEnd, double beat, bool wasRunning)
    {
        engine.Transport.Stop();
        engine.Transport.Seek(beat);
        engine.Transport.SetLoop(loop, loopStart, loopEnd);
        engine.Transport.SetMetronome(metronome);
        RunOnMain(() =>
        {
            if (wasRunning)
            {
                try
                {
                    if (RestartAudioOverride is { } restart) restart();
                    else engine.Audio.Start();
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
