// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Engine.Interop;

namespace Nota.Engine;

/// <summary>Standalone analysis of decoded audio files.</summary>
public static class AudioMedia
{
    /// <summary>Analyze up to the supplied duration, or return null when the source cannot be decoded.</summary>
    public static SampleAnalysis? Analyze(string path, double maxSeconds)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        return NativeMethods.SampleAnalyzeFile(path, maxSeconds, out var analysis) == EngineResult.Ok
            ? ToAnalysis(analysis) : null;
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
