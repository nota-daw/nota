// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Engine.Interop;

namespace Nota.Engine;

/// <summary>Render diagnostics and device-free audio callback tests.</summary>
public sealed class EngineDiagnostics
{
    private readonly Engine _engine;

    internal EngineDiagnostics(Engine engine) => _engine = engine;

    public int XrunCount => NativeMethods.XrunCount(_engine.Handle);
    public float CpuLoad => NativeMethods.CpuLoad(_engine.Handle);
    public double RenderThreadsCpuSeconds => NativeMethods.RenderThreadsCpuSeconds(_engine.Handle);

    /// <summary>Control thread only. Cumulative CPU seconds for the live device callback followed by
    /// each render worker. A stopped device or unavailable counter yields NaN for that thread.</summary>
    public double[] ReadAudioThreadCpuSeconds()
    {
        var seconds = new double[1 + RenderThreads];
        if (NativeMethods.AudioThreadCpuSeconds(_engine.Handle, seconds, seconds.Length) != seconds.Length)
            Array.Fill(seconds, double.NaN);
        return seconds;
    }

    public TelemetryMode DeviceTelemetry
    {
        get => (TelemetryMode)NativeMethods.DeviceTelemetry(_engine.Handle);
        set => EngineException.Check(NativeMethods.SetDeviceTelemetry(_engine.Handle, (int)value), nameof(DeviceTelemetry));
    }

    /// <summary>Set with audio stopped. Zero renders on the audio thread alone. A negative count restores the default.</summary>
    public int RenderThreads
    {
        get => NativeMethods.RenderThreads(_engine.Handle);
        set => EngineException.Check(NativeMethods.SetRenderThreads(_engine.Handle, value), nameof(RenderThreads));
    }

    public LookaheadMode Lookahead
    {
        get => (LookaheadMode)NativeMethods.HybridBuffering(_engine.Handle);
        set => EngineException.Check(NativeMethods.SetHybridBuffering(_engine.Handle, (int)value), nameof(Lookahead));
    }

    public LookaheadStatistics ReadLookaheadStatistics()
    {
        EngineException.Check(NativeMethods.HybridStats(_engine.Handle, out var stats), nameof(ReadLookaheadStatistics));
        return new LookaheadStatistics(stats.Active != 0, stats.LiveTracks, stats.AnticipativeTracks,
            stats.LookaheadFrames, stats.ChunkFrames, stats.CacheHits, stats.CacheMisses, stats.Invalidations,
            stats.DropTicks);
    }

    public void SetTestTone(bool enabled) => EngineException.Check(
        NativeMethods.SetTestTone(_engine.Handle, enabled ? 1 : 0), nameof(SetTestTone));

    public void SetTestToneFrequency(float hz) => EngineException.Check(
        NativeMethods.SetFrequency(_engine.Handle, hz), nameof(SetTestToneFrequency));

    /// <summary>Render a callback block with the device stopped. Each output buffer holds interleaved stereo.</summary>
    public void RenderDeviceBlock(float[] main, int frames)
    {
        ArgumentNullException.ThrowIfNull(main);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(frames, main.Length / 2);
        EngineException.Check(NativeMethods.RenderDeviceBlock(_engine.Handle, main, frames), nameof(RenderDeviceBlock));
    }

    /// <summary>Render a callback block with separate main and cue outputs.</summary>
    public void RenderDeviceBlock(float[] main, float[]? cue, int frames)
    {
        ArgumentNullException.ThrowIfNull(main);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(frames, main.Length / 2);
        if (cue is not null)
            ArgumentOutOfRangeException.ThrowIfGreaterThan(frames, cue.Length / 2);
        EngineException.Check(NativeMethods.RenderDeviceBlockCue(_engine.Handle, main, cue, frames), nameof(RenderDeviceBlock));
    }

    public bool RunXrunSelfTest() => NativeMethods.XrunSelfTest(_engine.Handle) != 0;
    public bool RunGraphRetireSelfTest() => NativeMethods.GraphRetireSelfTest(_engine.Handle) != 0;
    public bool RunTimedEventsSelfTest() => NativeMethods.TimedEventsSelfTest(_engine.Handle) != 0;
    public int RunArticulationSelfTest() => NativeMethods.ArticulationSelfTest(_engine.Handle);

    public void FeedTestInput(float[] interleaved, int frames, int channels) =>
        NativeMethods.EngineFeedInputTest(_engine.Handle, interleaved, frames, channels);

    public void SetTestInputDevice(int channels) => NativeMethods.EngineSetTestInputDevice(_engine.Handle, channels);
    public void SetTestOutputDevice(int channels) => NativeMethods.EngineSetTestOutputDevice(_engine.Handle, channels);

    public AudioOutputRoutingState ScatterTestOutputs(float[] main, float[]? cue, float[] device, int channels, int frames) =>
        (AudioOutputRoutingState)NativeMethods.AudioScatterTest(_engine.Handle, main, cue, device, channels, frames);

    public void PushTestMonitorFrames(float[] interleavedStereo, int frames) =>
        NativeMethods.EnginePushMonitorFrames(_engine.Handle, interleavedStereo, frames);

    public void SetTestMonitorInput(double sampleRate, int blockFrames) =>
        NativeMethods.EngineSetMonitorInputTest(_engine.Handle, sampleRate, blockFrames);
}

public enum TelemetryMode { OnDemand = 0, AlwaysOff = 1, AlwaysOn = 2 }
public enum LookaheadMode { Off = 0, Auto = 1 }
public readonly record struct LookaheadStatistics(bool Active, int LiveTracks, int AnticipativeTracks,
    int LookaheadFrames, int ChunkFrames, long CacheHits, long CacheMisses, long Invalidations,
    long DropTicks);
