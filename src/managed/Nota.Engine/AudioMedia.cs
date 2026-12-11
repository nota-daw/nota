// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Engine.Interop;

namespace Nota.Engine;

/// <summary>Standalone analysis of decoded audio files.</summary>
public static class AudioMedia
{
    /// <summary>Decode up to the supplied duration as mono, or return null on decode failure.</summary>
    public static unsafe float[]? DecodeMono(string path, double maxSeconds, out double sampleRate)
    {
        long count = NativeMethods.FileDecodeMono(path, maxSeconds, null, 0, out sampleRate);
        if (count <= 0 || count > int.MaxValue)
            return null;
        var buffer = new float[count];
        fixed (float* pointer = buffer)
            count = NativeMethods.FileDecodeMono(path, maxSeconds, pointer, buffer.LongLength, out sampleRate);
        if (count <= 0)
            return null;
        if (count < buffer.LongLength)
            Array.Resize(ref buffer, (int)count);
        return buffer;
    }

    /// <summary>Analyze up to the supplied duration, or return null when the source cannot be decoded.</summary>
    public static SampleAnalysis? Analyze(string path, double maxSeconds)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        return NativeMethods.SampleAnalyzeFile(path, maxSeconds, out var analysis) == EngineResult.Ok
            ? ToAnalysis(analysis) : null;
    }

    public static float[][] AnalyzeSpectrum(float[] mono, double sampleRate, int hop, double dt, int maxFrames)
    {
        ArgumentNullException.ThrowIfNull(mono);
        const int points = 256;
        var flat = new float[maxFrames * points];
        int count = NativeMethods.SpectrumAnalyzeOffline(mono, mono.Length, sampleRate, hop, dt, flat, maxFrames);
        int valid = Math.Max(0, count);
        var frames = new float[valid][];
        for (int i = 0; i < valid; i++)
            frames[i] = flat.AsSpan(i * points, points).ToArray();
        return frames;
    }

    internal static unsafe SampleAnalysis ToAnalysis(NativeMethods.NotaSampleAnalysis value)
    {
        var timbre = new ReadOnlySpan<float>(value.Timbre, 16).ToArray();
        return new SampleAnalysis(value.DurationSec, value.SampleRate, value.Channels, value.Bpm,
            value.KeyTonic, value.KeyMode, value.KeyConfidence, value.TailRatio, value.PeakDb, value.RmsDb, timbre);
    }
}

public sealed record SampleAnalysis(double DurationSeconds, double SampleRate, int Channels, double Bpm,
    int KeyTonic, int KeyMode, float KeyConfidence, float TailRatio, float PeakDb, float RmsDb,
    ReadOnlyMemory<float> Timbre);
