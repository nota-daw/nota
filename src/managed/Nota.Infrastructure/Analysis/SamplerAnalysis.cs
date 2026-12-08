// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System;
using System.Collections.Generic;

namespace Nota.Infrastructure;

public static class SamplerAnalysis
{
    public static long[] Transients(float[] interleaved, int channels, int start, int end, double sampleRate,
        double sensitivity)
    {
        if (channels <= 0 || start < 0 || end <= start || interleaved.Length / channels < end || !double.IsFinite(sampleRate) || sampleRate <= 0)
            return Array.Empty<long>();
        var power = new float[end - start];
        for (int i = start; i < end; i++)
        {
            float peak = 0;
            for (int c = 0; c < channels; c++)
                peak = Math.Max(peak, Math.Abs(interleaved[i * channels + c]));
            power[i - start] = peak;
        }
        var raw = AudioOnsets.Detect(power, sampleRate, 0.75 - 0.69 * Math.Clamp(sensitivity, 0, 1));
        var result = new List<long>(raw.Count);
        int search = Math.Max(1, (int)Math.Round(sampleRate * 0.025));
        foreach (int early in raw)
        {
            int stop = Math.Min(early + search, power.Length - 1);
            // The energy window sees the attack early. Refine to the first
            // sample above a fraction of the local peak.
            float peak = 0;
            for (int i = early; i <= stop; i++) peak = Math.Max(peak, power[i]);
            if (peak < 1e-5f) continue;
            int frame = early;
            while (frame < stop && power[frame] < peak * 0.12f) frame++;
            long source = start + (long)frame;
            if (source > start && (result.Count == 0 || source > result[^1])) result.Add(source);
        }
        return result.ToArray();
    }

    public static double Tempo(IReadOnlyList<long> onsets, double sampleRate)
    {
        if (onsets.Count < 2 || sampleRate <= 0) return 0;
        double best = 0, bestScore = 0;
        for (int reference = 60; reference <= 180; reference++)
        {
            double period = 60 * sampleRate / reference;
            double score = 0;
            for (int i = 1; i < onsets.Count; i++)
            {
                double beats = (onsets[i] - onsets[i - 1]) / period;
                double division = Math.Max(1, Math.Round(beats * 4)) / 4;
                double err = Math.Abs(division - beats);
                double weight = division is 0.5 or 1 ? 1 : 0.55;
                score += Math.Max(0, 1 - err * 16) * weight;
            }
            score *= 1 - Math.Abs(120 - reference) / 400.0;
            if (score > bestScore) { bestScore = score; best = reference; }
        }
        return bestScore >= (onsets.Count - 1) * 0.4 ? best : 0;
    }
}
