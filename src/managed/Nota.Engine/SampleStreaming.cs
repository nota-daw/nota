// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Engine.Interop;

namespace Nota.Engine;

/// <summary>Sample loading policy and disk-streaming statistics.</summary>
public sealed class SampleStreaming
{
    private readonly Engine _engine;

    internal SampleStreaming(Engine engine) => _engine = engine;

    public long ThresholdBytes
    {
        get => NativeMethods.StreamThresholdBytes(_engine.Handle);
        set => EngineException.Check(NativeMethods.SetStreamThresholdBytes(_engine.Handle, value), nameof(ThresholdBytes));
    }

    public SampleLoadingPolicy LoadingPolicy
    {
        get => (SampleLoadingPolicy)NativeMethods.SampleLoadPolicy(_engine.Handle);
        set => EngineException.Check(NativeMethods.SetSampleLoadPolicy(_engine.Handle, (int)value), nameof(LoadingPolicy));
    }

    public bool IsStreaming(long sampleId) => NativeMethods.IsSampleStreaming(_engine.Handle, sampleId) != 0;

    public StreamingStatistics ReadStatistics()
    {
        EngineException.Check(NativeMethods.StreamingStats(_engine.Handle, out var stats), nameof(ReadStatistics));
        return new StreamingStatistics(stats.ActiveStreams, stats.StreamThresholdBytes, stats.StreamCacheBytes,
            stats.ResidentSampleBytes, stats.PagesFaulted, stats.PagesServedAsync, stats.PagesServedSync, stats.RtUnderruns);
    }
}

public enum SampleLoadingPolicy { Auto = 0, MemoryOnly = 1, StreamAlways = 2 }
public readonly record struct StreamingStatistics(int ActiveStreams, long StreamThresholdBytes, long StreamCacheBytes,
    long ResidentSampleBytes, long PagesFaulted, long PagesServedAsync, long PagesServedSync, long RtUnderruns);
