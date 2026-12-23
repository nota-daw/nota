// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Buffers;
using Nota.Engine.Interop;

namespace Nota.Engine;

public sealed partial class ClipCollection
{
    /// <summary>Place a finished decode job on this track without reading the file again.</summary>
    public int AddImported(AudioImport source, double startBeat)
    {
        ArgumentNullException.ThrowIfNull(source);
        _track.EnsureAvailable();
        return AddImported(_engine, _track.Id, source, startBeat);
    }

    public int AddAudio(string path, double startBeat, double sourceOffsetFrames, long lengthFrames, float gain)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        _track.EnsureAvailable();
        return NativeMethods.AddAudioClipEx(_engine.Handle, _track.Id, path, startBeat, sourceOffsetFrames, lengthFrames, gain);
    }

    public int ReadAudioMono(int index, float[]? destination, out double sampleRate)
    {
        _track.EnsureAvailable();
        return NativeMethods.ClipAudioMono(_engine.Handle, _track.Id, index, destination, destination?.Length ?? 0, out sampleRate);
    }

    public bool TryGetAudioClipInfo(int index, out AudioClipInfo info)
    {
        _track.EnsureAvailable();
        bool ok = NativeMethods.GetAudioClipInfo(_engine.Handle, _track.Id, index, out var native) != 0;
        info = ok
            ? new AudioClipInfo(native.StartBeat, native.SourceOffsetFrames, native.LengthFrames, native.Gain,
                native.SampleId, native.PitchSemitones, native.WarpEnabled != 0, (WarpMode)native.WarpMode,
                native.WarpBeats, native.WarpPlayStart, native.WarpPlayEnd, native.Reversed != 0)
            : default;
        return ok;
    }

    public ClipAdsrSettings GetAdsr(int index)
    {
        _track.EnsureAvailable();
        if (NativeMethods.ClipGetAdsr(_engine.Handle, _track.Id, index, out var native) == 0)
            return ClipAdsrSettings.Identity;
        return new ClipAdsrSettings(native.AttackBeats, native.DecayBeats, native.ReleaseBeats, native.Sustain,
            native.AttackCurve, native.DecayCurve, native.ReleaseCurve);
    }

    public void SetAdsr(int index, ClipAdsrSettings adsr)
    {
        _track.EnsureAvailable();
        var native = new NativeClipAdsr
        {
            AttackBeats = adsr.AttackBeats,
            DecayBeats = adsr.DecayBeats,
            ReleaseBeats = adsr.ReleaseBeats,
            Sustain = adsr.Sustain,
            AttackCurve = adsr.AttackCurve,
            DecayCurve = adsr.DecayCurve,
            ReleaseCurve = adsr.ReleaseCurve,
        };
        EngineException.Check(NativeMethods.ClipSetAdsr(_engine.Handle, _track.Id, index, in native), nameof(SetAdsr));
    }

    public void SetWarpMarkers(int index, double[] sourceFrames, double[] beats)
    {
        ArgumentNullException.ThrowIfNull(sourceFrames);
        ArgumentNullException.ThrowIfNull(beats);
        _track.EnsureAvailable();
        EngineException.Check(NativeMethods.ClipSetWarpMarkers(_engine.Handle, _track.Id, index,
            sourceFrames, beats, sourceFrames.Length), nameof(SetWarpMarkers));
    }

    public int GetWarpMarkers(int index, double[] outSourceFrames, double[] outBeats)
    {
        ArgumentNullException.ThrowIfNull(outSourceFrames);
        ArgumentNullException.ThrowIfNull(outBeats);
        _track.EnsureAvailable();
        return NativeMethods.ClipGetWarpMarkers(_engine.Handle, _track.Id, index,
            outSourceFrames, outBeats, Math.Min(outSourceFrames.Length, outBeats.Length));
    }

    /// <summary>Read all markers in source-frame order, including dense transient warps.</summary>
    public (double[] SourceFrames, double[] Beats) GetWarpMarkers(int index)
    {
        _track.EnsureAvailable();
        var handle = _engine.Handle;
        int capacity = NativeMethods.ClipGetWarpMarkers(handle, _track.Id, index, null, null, 0);
        while (capacity > 0)
        {
            var sourceFrames = new double[capacity];
            var beats = new double[capacity];
            int count = NativeMethods.ClipGetWarpMarkers(handle, _track.Id, index, sourceFrames, beats, capacity);
            if (count <= 0) break;
            if (count == capacity) return (sourceFrames, beats);
            if (count < capacity) return (sourceFrames[..count], beats[..count]);
            capacity = count;
        }
        return ([], []);
    }

    public unsafe bool HasRetainedAudioTiming(int index)
    {
        _track.EnsureAvailable();
        return NativeMethods.GetRetainedAudioTiming(_engine.Handle, _track.Id, index, out _, null, 0) >= 0;
    }

    public unsafe bool TryGetRetainedAudioTiming(int index, out RetainedAudioTimingInfo timing, out AutomationPoint[] points)
    {
        _track.EnsureAvailable();
        EngineHandle handle = _engine.Handle;
        int count = NativeMethods.GetRetainedAudioTiming(handle, _track.Id, index, out var nativeTiming, null, 0);
        if (count < 0)
        {
            timing = default;
            points = [];
            return false;
        }
        if (count == 0)
        {
            timing = new RetainedAudioTimingInfo(nativeTiming.OriginalStartBeat, nativeTiming.FlatBpm,
                nativeTiming.StartSeconds, nativeTiming.EndSeconds);
            points = [];
            return true;
        }
        NativeAutomationPoint[]? rented = null;
        Span<NativeAutomationPoint> nativePoints = count <= 128
            ? stackalloc NativeAutomationPoint[count]
            : (rented = ArrayPool<NativeAutomationPoint>.Shared.Rent(count)).AsSpan(0, count);
        try
        {
            int written;
            fixed (NativeAutomationPoint* pointer = nativePoints)
                written = NativeMethods.GetRetainedAudioTiming(handle, _track.Id, index, out nativeTiming, pointer, count);
            timing = new RetainedAudioTimingInfo(nativeTiming.OriginalStartBeat, nativeTiming.FlatBpm,
                nativeTiming.StartSeconds, nativeTiming.EndSeconds);
            if (written != count)
            {
                points = [];
                return false;
            }
            points = new AutomationPoint[count];
            for (int i = 0; i < count; i++)
                points[i] = new AutomationPoint(nativePoints[i].Beat, nativePoints[i].Value, nativePoints[i].Curve);
            return true;
        }
        finally
        {
            if (rented is not null)
                ArrayPool<NativeAutomationPoint>.Shared.Return(rented);
        }
    }

    public unsafe bool RestoreRetainedAudioTiming(int index, RetainedAudioTimingInfo timing, ReadOnlySpan<AutomationPoint> points)
    {
        _track.EnsureAvailable();
        var nativeTiming = new NativeRetainedAudioTiming
        {
            OriginalStartBeat = timing.OriginalStartBeat,
            FlatBpm = timing.FlatBpm,
            StartSeconds = timing.StartSeconds,
            EndSeconds = timing.EndSeconds,
        };
        return WithNativePoints(points, (pointer, count) =>
            NativeMethods.RestoreRetainedAudioTiming(_engine.Handle, _track.Id, index, in nativeTiming, pointer, count)) == EngineResult.Ok;
    }

    public int ReadRetainedWarpPeaks(int index, double from, double to, float[] peaks, int count, float[] rms)
    {
        ArgumentNullException.ThrowIfNull(peaks);
        ArgumentNullException.ThrowIfNull(rms);
        _track.EnsureAvailable();
        return NativeMethods.RetainedWarpPeaks(_engine.Handle, _track.Id, index, from, to, peaks,
            Math.Min(count, Math.Min(peaks.Length / 2, rms.Length)), rms);
    }

    public int ReadPeaks(int index, float[] outMinMax, int maxPoints, float[]? outRms = null, bool useOverview = false, PeakChannel channel = PeakChannel.Mix)
    {
        _track.EnsureAvailable();
        return outRms is null && !useOverview && channel == PeakChannel.Mix
            ? NativeMethods.ClipGetPeaks(_engine.Handle, _track.Id, index, outMinMax, maxPoints)
            : ReadLevels(NativeMethods.ClipLevelsPlayed, index, 0, 0, outMinMax, maxPoints, outRms, useOverview, channel);
    }

    public int ReadSourcePeaks(int index, float[] outMinMax, int maxPoints, float[]? outRms = null, bool useOverview = false, PeakChannel channel = PeakChannel.Mix)
    {
        _track.EnsureAvailable();
        return outRms is null && !useOverview && channel == PeakChannel.Mix
            ? NativeMethods.ClipGetSourcePeaks(_engine.Handle, _track.Id, index, outMinMax, maxPoints)
            : ReadLevels(NativeMethods.ClipLevelsSource, index, 0, 0, outMinMax, maxPoints, outRms, useOverview, channel);
    }

    public int ReadWarpFullPeaks(int index, float[] outMinMax, int maxPoints, float[]? outRms = null, bool useOverview = false, PeakChannel channel = PeakChannel.Mix)
    {
        _track.EnsureAvailable();
        return outRms is null && !useOverview && channel == PeakChannel.Mix
            ? NativeMethods.ClipGetWarpFullPeaks(_engine.Handle, _track.Id, index, outMinMax, maxPoints)
            : ReadLevels(NativeMethods.ClipLevelsWarpFull, index, 0, 0, outMinMax, maxPoints, outRms, useOverview, channel);
    }

    public int ReadWarpPeaksRange(int index, double beat0, double beat1, float[] outMinMax, int maxPoints, float[]? outRms = null, bool useOverview = false, PeakChannel channel = PeakChannel.Mix)
    {
        _track.EnsureAvailable();
        return outRms is null && !useOverview && channel == PeakChannel.Mix
            ? NativeMethods.ClipGetWarpPeaksRange(_engine.Handle, _track.Id, index, beat0, beat1, outMinMax, maxPoints)
            : ReadLevels(NativeMethods.ClipLevelsWarpRange, index, beat0, beat1, outMinMax, maxPoints, outRms, useOverview, channel);
    }

    public int ReadSourcePeaksRange(int index, double frame0, double frame1, float[] outMinMax, int maxPoints, float[]? outRms = null, bool useOverview = false, PeakChannel channel = PeakChannel.Mix)
    {
        _track.EnsureAvailable();
        return outRms is null && !useOverview && channel == PeakChannel.Mix
            ? NativeMethods.ClipGetSourcePeaksRange(_engine.Handle, _track.Id, index, frame0, frame1, outMinMax, maxPoints)
            : ReadLevels(NativeMethods.ClipLevelsSourceRange, index, frame0, frame1, outMinMax, maxPoints, outRms, useOverview, channel);
    }

    private int ReadLevels(int view, int index, double a, double b, float[] outMinMax, int maxPoints, float[]? outRms, bool useOverview, PeakChannel channel)
    {
        int capacity = Math.Min(maxPoints, outMinMax.Length / 2);
        if (outRms is not null)
            capacity = Math.Min(capacity, outRms.Length);
        if (useOverview)
            view |= NativeMethods.ClipLevelsOverview;
        if (channel == PeakChannel.Left)
            view |= NativeMethods.ClipLevelsLeft;
        else if (channel == PeakChannel.Right)
            view |= NativeMethods.ClipLevelsRight;
        return NativeMethods.ClipGetLevels(_engine.Handle, _track.Id, index, view, a, b, outMinMax, outRms, capacity);
    }

    public bool TryStretchAudio(int index, double startBeat, double lengthBeats)
    {
        _track.EnsureAvailable();
        return StretchAudio(_engine, _track.Id, index, startBeat, lengthBeats) == EngineResult.Ok;
    }

    public void ResizeAudio(int index, double startBeat, double lengthBeats)
    {
        _track.EnsureAvailable();
        EngineException.Check(ResizeAudio(_engine, _track.Id, index, startBeat, lengthBeats), nameof(ResizeAudio));
    }

    public void SetSourceRegion(int index, double offsetFrames, long lengthFrames)
    {
        _track.EnsureAvailable();
        EngineException.Check(WriteSourceRegion(_engine, _track.Id, index, offsetFrames, lengthFrames), nameof(SetSourceRegion));
    }

    public void SetWarpTrim(int index, double startBeat, double endBeat)
    {
        _track.EnsureAvailable();
        EngineException.Check(WriteWarpTrim(_engine, _track.Id, index, startBeat, endBeat), nameof(SetWarpTrim));
    }

    public void SetGain(int index, float gain)
    {
        _track.EnsureAvailable();
        EngineException.Check(WriteGain(_engine, _track.Id, index, gain), nameof(SetGain));
    }

    public void SetPitch(int index, float semitones)
    {
        _track.EnsureAvailable();
        EngineException.Check(WritePitch(_engine, _track.Id, index, semitones), nameof(SetPitch));
    }

    public void SetReverse(int index, bool reversed)
    {
        _track.EnsureAvailable();
        EngineException.Check(WriteReverse(_engine, _track.Id, index, reversed), nameof(SetReverse));
    }

    public void SetWarp(int index, bool enabled, WarpMode mode)
    {
        _track.EnsureAvailable();
        EngineException.Check(WriteWarp(_engine, _track.Id, index, enabled, mode), nameof(SetWarp));
    }

    public void SetWarpLength(int index, double beats)
    {
        _track.EnsureAvailable();
        EngineException.Check(WriteWarpLength(_engine, _track.Id, index, beats), nameof(SetWarpLength));
    }

    /// <summary>Detect the source tempo and apply warp. Returns zero if detection fails.</summary>
    public double AutoWarp(int index)
    {
        _track.EnsureAvailable();
        return AutoWarp(_engine, _track.Id, index);
    }

    public double AutoWarp(int index, double sourceBpm)
    {
        _track.EnsureAvailable();
        return AutoWarp(_engine, _track.Id, index, sourceBpm);
    }

    /// <summary>Apply a Beats warp by detecting transients. Returns zero if detection fails.</summary>
    public double BeatWarp(int index)
    {
        _track.EnsureAvailable();
        return BeatWarp(_engine, _track.Id, index);
    }

    private static EngineResult StretchAudio(Engine engine, int trackId, int index, double beat, double length) =>
        NativeMethods.ClipStretchAudio(engine.Handle, trackId, index, beat, length);
    private static EngineResult ResizeAudio(Engine engine, int trackId, int index, double beat, double length) =>
        NativeMethods.ClipResizeAudio(engine.Handle, trackId, index, beat, length);
    private static EngineResult WriteSourceRegion(Engine engine, int trackId, int index, double offset, long length) =>
        NativeMethods.ClipSetSourceRegion(engine.Handle, trackId, index, offset, length);
    private static EngineResult WriteWarpTrim(Engine engine, int trackId, int index, double start, double end) =>
        NativeMethods.ClipSetWarpTrim(engine.Handle, trackId, index, start, end);
    private static EngineResult WriteGain(Engine engine, int trackId, int index, float gain) =>
        NativeMethods.ClipSetGain(engine.Handle, trackId, index, gain);
    private static EngineResult WritePitch(Engine engine, int trackId, int index, float semitones) =>
        NativeMethods.ClipSetPitch(engine.Handle, trackId, index, semitones);
    private static EngineResult WriteReverse(Engine engine, int trackId, int index, bool reversed) =>
        NativeMethods.ClipSetReverse(engine.Handle, trackId, index, reversed ? 1 : 0);
    private static EngineResult WriteWarp(Engine engine, int trackId, int index, bool enabled, WarpMode mode) =>
        NativeMethods.ClipSetWarp(engine.Handle, trackId, index, enabled ? 1 : 0, (int)mode);
    private static EngineResult WriteWarpLength(Engine engine, int trackId, int index, double beats) =>
        NativeMethods.ClipSetWarpLength(engine.Handle, trackId, index, beats);
    private static double AutoWarp(Engine engine, int trackId, int index) => NativeMethods.ClipAutoWarp(engine.Handle, trackId, index);
    private static double AutoWarp(Engine engine, int trackId, int index, double sourceBpm) =>
        NativeMethods.ClipAutoWarpBpm(engine.Handle, trackId, index, sourceBpm);
    private static double BeatWarp(Engine engine, int trackId, int index) => NativeMethods.ClipBeatWarp(engine.Handle, trackId, index);
    private static int AddImported(Engine engine, int trackId, AudioImport source, double startBeat) =>
        NativeMethods.TrackAddImportedClip(engine.Handle, trackId, source.Handle, startBeat);
}

public enum WarpMode { Beats = 0, Tones = 1, Texture = 2, Complex = 3, ComplexPro = 4, RePitch = 5 }
public enum PeakChannel { Mix = 0, Left = 1, Right = 2 }
/// <summary>An audio clip's ADSR. A curve is −1…1, 0 = a straight stage, with the shape of an
/// automation segment's curve.</summary>
public readonly record struct ClipAdsrSettings(double AttackBeats, double DecayBeats, double ReleaseBeats, float Sustain,
    float AttackCurve = 0, float DecayCurve = 0, float ReleaseCurve = 0)
{
    public static ClipAdsrSettings Identity => new(0, 0, 0, 1f);
    public bool IsIdentity => AttackBeats <= 0 && DecayBeats <= 0 && ReleaseBeats <= 0 && Sustain >= 1f;
}
public readonly record struct RetainedAudioTimingInfo(double OriginalStartBeat, double FlatBpm, double StartSeconds, double EndSeconds);
public readonly record struct AudioClipInfo(double StartBeat, double SourceOffsetFrames, long LengthFrames, float Gain,
    long SampleId, float PitchSemitones, bool WarpEnabled, WarpMode WarpMode, double WarpBeats,
    double WarpPlayStart, double WarpPlayEnd, bool Reversed);
