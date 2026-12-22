// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System;

namespace Nota.Application;

/// <summary>A bounded snapshot. Eight octave bands become eight pitched partials,
/// with transient density and residual energy controlling noise and duration.</summary>
public static class FossilModel
{
    public const int Kind = 21;
    public const int Bands = 8;
    public const int ProfileSize = Bands + 3;
    public static int Layer(int layer) => 20 + layer * (ProfileSize + 2);

    // A capture key is persisted as a hash. It must not depend on translated
    // fallback names, display precision or the current project tempo.
    public static string SourceKey(string track, string? clip, double startBeat, int occurrence)
        => FormattableString.Invariant($"{track}\u001f{clip}\u001f{startBeat:R}\u001f{occurrence}");

    // A label hint only. The patch never dereferences a clip by this number.
    public static float SourceTag(string name)
    {
        uint hash = 2166136261;
        foreach (char c in name) hash = unchecked((hash ^ c) * 16777619);
        return (1 + hash % 65534) / 65535f;
    }

    public static float[]? Capture(ReadOnlySpan<float> mono, double sampleRate, int layer, string name)
    {
        if (layer is < 0 or > 3 || !double.IsFinite(sampleRate) || sampleRate < 8000 || mono.Length < 16) return null;
        float peak = 0;
        foreach (float sample in mono)
        {
            if (!float.IsFinite(sample)) return null;
            peak = Math.Max(peak, Math.Abs(sample));
        }
        if (peak < 1e-5f) return null;
        int first = 0, last = mono.Length - 1;
        while (Math.Abs(mono[first]) < peak * .04f) first++;
        while (Math.Abs(mono[last]) < peak * .005f) last--;
        int length = last - first + 1;
        int window = Math.Min(length, (int)(sampleRate * (layer == 0 ? .09 : .35)));
        int start = first + (layer == 3 ? length - window : layer == 0 ? 0 : (length - window) / 3);
        var region = mono.Slice(start, window);
        var profile = new float[ProfileSize];
        double total = 0, late = 0, difference = 0;
        for (int i = 0; i < region.Length; i++)
        {
            double x = region[i] / peak;
            total += x * x;
            if (i >= window / 2) late += x * x;
            if (i > 0) difference += Math.Abs(x - region[i - 1] / peak);
        }
        if (total < 1e-9) return null;

        // Cascaded one-pole splits. Each band measures the difference between
        // adjacent low passes. The top band includes the remaining air.
        double sum = 0;
        for (int band = 0; band < Bands; band++)
        {
            double k = Math.Tau * (100 << band) / sampleRate;
            double fast = band == Bands - 1 ? 1 : 1 - Math.Exp(-k);
            double slow = band == 0 ? 0 : 1 - Math.Exp(-k / 2);
            double a = 0, b = 0, energy = 0;
            foreach (float sample in region)
            {
                double x = sample / peak;
                a += fast * (x - a);
                b += slow * (x - b);
                energy += (a - b) * (a - b);
            }
            sum += profile[band] = (float)Math.Sqrt(energy);
        }
        for (int i = 0; i < Bands; i++) profile[i] = (float)Math.Min(1, 2 * profile[i] / sum);
        profile[Bands] = (float)Math.Clamp(difference / Math.Sqrt(total * window), 0, 1);
        profile[Bands + 1] = (float)Math.Clamp(late / total * 1.6, 0, 1);
        profile[Bands + 2] = SourceTag(name);
        return profile;
    }
}
