// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Collections.Concurrent;
using Nota.Engine.Interop;

namespace Nota.Engine;

/// <summary>Sample loading policy and disk-streaming statistics.</summary>
public sealed class SampleStreaming
{
    private readonly Engine _engine;
    private readonly object _tempGate = new();
    private readonly HashSet<string> _retainedTempFiles = new(
        OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);

    private readonly ConcurrentDictionary<long, byte> _missing = new();

    internal SampleStreaming(Engine engine) => _engine = engine;

    /// <summary>Marks a silent sample that stands in for a file that isn't there (#1573).</summary>
    public void MarkMissing(long sampleId) => _missing[sampleId] = 0;

    /// <summary>True for a silent sample that stands in for a file that isn't there.</summary>
    public bool IsMissing(long sampleId) => _missing.ContainsKey(sampleId);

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

    /// <summary>
    /// Adds a temporary audio file to <paramref name="track"/> at <paramref name="startBeat"/> and
    /// hands its lifetime to <see cref="ReleaseOrRetainTempFile"/> so it is deleted immediately when
    /// decoded into memory or retained until <see cref="Engine.Reset"/> / <see cref="Engine.Dispose"/>
    /// when disk-streamed.
    /// </summary>
    public int AddTempAudio(Track track, string path, double startBeat = 0)
    {
        ArgumentNullException.ThrowIfNull(track);
        long sampleId = 0;
        try
        {
            int clip = track.Clips.AddAudio(path, startBeat);
            if (clip >= 0 && track.Clips.TryGetAudioClipInfo(clip, out var info))
                sampleId = info.SampleId;
            return clip;
        }
        finally
        {
            ReleaseOrRetainTempFile(sampleId, path);
        }
    }

    /// <summary>
    /// Deletes a temporary audio file immediately when <paramref name="sampleId"/> was decoded into
    /// memory, or retains it until <see cref="Engine.Reset"/> / <see cref="Engine.Dispose"/> closes
    /// the native stream handles when the sample is disk-streamed.
    /// </summary>
    public void ReleaseOrRetainTempFile(long sampleId, string? path)
    {
        if (string.IsNullOrEmpty(path)) return;
        if (sampleId > 0 && !_engine.IsDisposed && IsStreaming(sampleId))
        {
            lock (_tempGate) _retainedTempFiles.Add(path);
            return;
        }
        lock (_tempGate)
        {
            if (_retainedTempFiles.Contains(path)) return;
        }
        _ = TryDeleteFile(path);
    }

    /// <summary>Deletes the retained files. One that is still open stays on the list for the next call: after
    /// a reset the engine keeps the old graph, and its streams, until later renders have moved past it.</summary>
    internal void DeleteRetainedTempFiles()
    {
        lock (_tempGate) _retainedTempFiles.RemoveWhere(TryDeleteFile);
    }

    private static bool TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;   // best-effort temp cleanup
        }
    }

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
