// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Application.Samples;
using Nota.Application.Generation;

namespace Nota.Infrastructure.Generation;

/// <summary>What was found in a generated piece, and which stretch of it to use.</summary>
public sealed record FitResult(double HeardBpm, double FittedBpm, bool Aligned, double StartSeconds, double LengthSeconds);

/// <summary>Finds the tempo, the downbeat and the best run of bars in a generated piece (specs/152
/// research R4). A port of the trial's fit.py, whose settings were chosen on 48 rated pieces.</summary>
public static class AudioFit
{
    private const double Hop = 0.005;
    /// <summary>How far off the project's tempo a piece may be and still be warped onto it.</summary>
    private const double TempoTolerance = 0.04;
    private const double SilentLevel = 0.003;

    private sealed record Onsets(double[] Full, double[] Low, double[] High);

    /// <summary>Whether there is nothing to hear in one half of the piece.</summary>
    public static bool IsSilent(float[] mono)
    {
        int half = mono.Length / 2;
        return half == 0 || Math.Min(Level(mono, 0, half), Level(mono, half, mono.Length)) < SilentLevel;
    }

    /// <param name="mono">The whole piece.</param>
    /// <param name="choose">What the bars are chosen by: the voice alone for Voice only, else the piece.</param>
    public static FitResult Fit(float[] mono, int rate, GenerationRequest request, float[]? choose = null, CancellationToken ct = default)
    {
        double bpm = request.Bpm;
        var on = FindOnsets(mono, rate, ct);
        var (heard, fitted) = Tempo(on.Full, bpm, ct);
        if (Math.Abs(fitted / bpm - 1) >= TempoTolerance || on.Full.Max() <= 0)
            return new FitResult(heard, bpm, false, FirstSound(choose ?? mono, rate), request.LengthBeats * 60 / bpm);

        double first = Downbeat(on, fitted, request.StepsPerBar, request.Metre);
        double bar = request.BeatsPerBar * 60 / fitted, length = request.LengthBeats * 60 / fitted;
        int start = BestBars(choose ?? mono, rate, first, bar, length, ct);
        return new FitResult(heard, fitted, true, first + start * bar, length);
    }

    private static Onsets FindOnsets(float[] x, int rate, CancellationToken ct)
    {
        const int size = 1024, bins = size / 2 + 1;
        int hop = (int)Math.Round(rate * Hop), n = x.Length / hop + 1;
        var spec = new float[n][];
        double top = 0;
        ForEachFrame(x, size, hop, n, ct, (t, mag) =>
        {
            spec[t] = mag;
            foreach (float m in mag) top = Math.Max(top, m);
        });
        double[] full = new double[n], low = new double[n], high = new double[n];
        for (int t = 0; t < n; t++)
        {
            for (int k = 0; k < bins; k++) spec[t][k] = (float)Math.Log(1 + 100 * spec[t][k] / (top + 1e-9));
            if (t == 0) continue;
            for (int k = 0; k < bins; k++)
            {
                double up = spec[t][k] - spec[t - 1][k], f = (double)k * rate / size;
                if (up <= 0) continue;
                full[t] += up;
                if (f < 150) low[t] += up;
                else if (f > 1500) high[t] += up;
            }
            spec[t - 1] = null!;
        }
        return new Onsets(full, low, high);
    }

    /// <summary>Magnitudes of Hann-windowed frames centred every <paramref name="hop"/> samples.</summary>
    private static void ForEachFrame(float[] x, int size, int hop, int count, CancellationToken ct, Action<int, float[]> each)
    {
        double[] window = Hann(size), re = new double[size], im = new double[size];
        for (int t = 0; t < count; t++)
        {
            if ((t & 255) == 0) ct.ThrowIfCancellationRequested();
            int from = t * hop - size / 2;
            for (int i = 0; i < size; i++)
            {
                int at = from + i;
                re[i] = at >= 0 && at < x.Length ? x[at] * window[i] : 0;
                im[i] = 0;
            }
            AudioFft.Forward(re, im);
            var mag = new float[size / 2 + 1];
            for (int k = 0; k < mag.Length; k++) mag[k] = (float)Math.Sqrt(re[k] * re[k] + im[k] * im[k]);
            each(t, mag);
        }
    }

    private static double[] Hann(int n)
    {
        var w = new double[n];
        for (int i = 0; i < n; i++) w[i] = 0.5 - 0.5 * Math.Cos(2 * Math.PI * i / Math.Max(1, n - 1));
        return w;
    }

    /// <summary>The tempo heard on its own, and the same folded by octaves towards the target and refined.</summary>
    private static (double Heard, double Fitted) Tempo(double[] env, double target, CancellationToken ct)
    {
        double mean = env.Average();
        var w = Hann(env.Length);
        var x = new double[env.Length];
        for (int i = 0; i < x.Length; i++) x[i] = (env[i] - mean) * w[i];

        // How strongly the onsets repeat at a tempo: the beat, the 8ths and the 16ths.
        double Comb(double bpm)
        {
            double sum = 0;
            for (int k = 1; k <= 4; k *= 2)
            {
                double step = 2 * Math.PI * k * bpm / 60 * Hop, c = 0, s = 0;
                for (int i = 0; i < x.Length; i++)
                {
                    var (sin, cos) = Math.SinCos(step * i);
                    c += cos * x[i];
                    s += sin * x[i];
                }
                sum += Math.Sqrt(c * c + s * s);
            }
            return sum;
        }

        double Best(double from, double to, double step)
        {
            var scores = new double[(int)Math.Ceiling((to - from) / step - 1e-9)];
            Parallel.For(0, scores.Length, new ParallelOptions { CancellationToken = ct, MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) },
                i => scores[i] = Comb(from + i * step));
            return from + Array.IndexOf(scores, scores.Max()) * step;
        }

        double heard = Best(60, 220, 0.25);
        double folded = Enumerable.Range(-2, 5).Select(n => heard * Math.Pow(2, n)).MinBy(b => Math.Abs(Math.Log(b / target)));
        return (heard, Best(folded - 1, folded + 1, 0.02));
    }

    private static double At(double[] env, double time)
    {
        double p = time / Hop;
        int i = (int)Math.Floor(p);
        return i < 0 || i >= env.Length - 1 ? 0 : env[i] + (env[i + 1] - env[i]) * (p - i);
    }

    /// <summary>The time of the first downbeat, from an even 16th grid at this tempo.</summary>
    private static double Downbeat(Onsets on, double bpm, int perBar, string metre)
    {
        double step = 60 / bpm / 4, total = on.Full.Length * Hop, phase = 0, most = -1;
        for (double o = 0; o < step; o += 0.001)
        {
            double sum = 0;
            for (double t = o; t < total; t += step) sum += At(on.Full, t);
            if (sum > most) (most, phase) = (sum, o);
        }
        int bars = Math.Max(1, (int)((total - phase) / (step * perBar)));

        double[] Fold(double[] e)
        {
            var v = new double[perBar];
            for (int i = 0; i < bars * perBar; i++) v[i % perBar] += At(e, phase + step * i);
            double top = v.Max() + 1e-9;
            return Array.ConvertAll(v, a => a / top);
        }

        double[] lo = Fold(on.Low), hi = Fold(on.High), full = Fold(on.Full);
        // Low hits on the one, bright hits on the backbeats; the models tend to start on a downbeat.
        int[] back = metre == "6" ? [6] : perBar == 12 ? [4, 8] : [4, 12];
        double loud = 0.2 * on.Full.Max();
        int first = Mod((int)Math.Round((Array.FindIndex(on.Full, v => v > loud) * Hop - phase) / step), perBar);
        double Score(int d) => lo[d] + 0.5 * full[d] - 0.5 * lo[(d + 4) % perBar]
            + 0.4 * back.Sum(b => hi[(d + b) % perBar]) + (d == first ? 0.8 : 0);
        return phase + step * Enumerable.Range(0, perBar).MaxBy(Score);
    }

    /// <summary>The start bar whose following bar sounds most like it, so that the cut repeats well.</summary>
    private static int BestBars(float[] x, int rate, double first, double bar, double length, CancellationToken ct)
    {
        int want = (int)Math.Ceiling(length / bar - 1e-6);
        int have = (int)((x.Length / (double)rate - first) / bar);
        if (have <= want) return 0;
        var prints = new (float[] Sound, double Level)[have];
        for (int b = 0; b < have; b++)
        {
            int from = (int)((first + b * bar) * rate), to = Math.Min(x.Length, from + (int)(bar * rate));
            var seg = x[from..to];
            var sound = new List<float>();
            ForEachFrame(seg, 2048, 1024, (int)(bar * rate) / 1024 + 1, ct, (_, mag) =>
            {
                for (int k = 0; k < 400; k++) sound.Add((float)Math.Log(1 + mag[k]));
            });
            prints[b] = (sound.ToArray(), Level(seg, 0, seg.Length));
        }
        double loudest = prints.Max(p => p.Level) + 1e-9, best = double.MinValue;
        int start = 0;
        for (int s = 0; s <= have - want; s++)
        {
            double level = prints[s..(s + want)].Min(p => p.Level) / loudest;
            double same = s + want < have ? Correlation(prints[s].Sound, prints[s + want].Sound) : 0;
            if (same + 0.5 * level > best) (best, start) = (same + 0.5 * level, s);
        }
        return start;
    }

    private static double Correlation(float[] a, float[] b)
    {
        int n = Math.Min(a.Length, b.Length);
        double ma = a.Take(n).Average(v => (double)v), mb = b.Take(n).Average(v => (double)v), ab = 0, aa = 0, bb = 0;
        for (int i = 0; i < n; i++)
        {
            double p = a[i] - ma, q = b[i] - mb;
            ab += p * q; aa += p * p; bb += q * q;
        }
        return aa * bb > 0 ? ab / Math.Sqrt(aa * bb) : 0;
    }

    private static double FirstSound(float[] x, int rate)
    {
        float top = 0;
        foreach (float v in x) top = Math.Max(top, Math.Abs(v));
        int at = Array.FindIndex(x, v => Math.Abs(v) > 0.05f * top);
        return Math.Max(0, at / (double)rate - 0.002);
    }

    private static double Level(float[] x, int from, int to)
    {
        double sum = 0;
        for (int i = from; i < to; i++) sum += (double)x[i] * x[i];
        return Math.Sqrt(sum / Math.Max(1, to - from));
    }

    /// <summary>Cuts the stretch out of each channel. The end is blended into the sound just before
    /// the start, so the file repeats without a click and its first hit keeps its attack; what the
    /// piece is too short for stays silent.</summary>
    public static float[][] Cut(float[][] channels, int rate, FitResult fit)
    {
        int start = Math.Max(0, (int)Math.Round(fit.StartSeconds * rate)), n = (int)Math.Round(fit.LengthSeconds * rate);
        int blend = Math.Min(n / 2, (int)(0.005 * rate));
        return Array.ConvertAll(channels, x =>
        {
            var o = new float[n];
            Array.Copy(x, Math.Min(start, x.Length), o, 0, Math.Clamp(x.Length - start, 0, n));
            for (int i = 0; i < blend; i++)
            {
                float t = (i + 1f) / blend;
                int before = start - blend + i;
                o[n - blend + i] = o[n - blend + i] * (1 - t) + (before >= 0 && before < x.Length ? x[before] * t : 0);
            }
            return o;
        });
    }

    /// <summary>How much of the sound lies on each of the twelve notes, C first: spectral peaks
    /// between 50 Hz and 2.5 kHz that stand out from their surroundings, as Nota's own key
    /// detection takes them. The thresholds of <see cref="KeyFit"/> were measured on this.</summary>
    public static double[] Chroma(float[] mono, int rate, CancellationToken ct = default)
    {
        const int size = 16384, around = 16;
        double hz = (double)rate / size;
        int from = Math.Max(2, (int)Math.Ceiling(50 / hz)), to = Math.Min(size / 2 - 2, (int)(2500 / hz));
        var chroma = new double[12];
        ForEachFrame(mono, size, size / 2, mono.Length / (size / 2) + 1, ct, (_, mag) =>
        {
            var sum = new double[mag.Length + 1];
            for (int k = 0; k < mag.Length; k++) sum[k + 1] = sum[k] + mag[k];
            for (int k = from; k <= to; k++)
            {
                double m = mag[k];
                int a = Math.Max(0, k - around), b = Math.Min(mag.Length - 1, k + around);
                if (m <= 1e-9 || m <= mag[k - 1] || m < mag[k + 1] || m < 4 * (sum[b + 1] - sum[a]) / (b - a + 1)) continue;
                double l = Math.Log(mag[k - 1] + 1e-12), c = Math.Log(m), r = Math.Log(mag[k + 1] + 1e-12), d = l - 2 * c + r;
                double p = k + (Math.Abs(d) > 1e-12 ? Math.Clamp(0.5 * (l - r) / d, -0.5, 0.5) : 0);
                chroma[Mod((int)Math.Round(69 + 12 * Math.Log2(p * hz / 440)), 12)] += m;
            }
        });
        return chroma;
    }

    private static int Mod(int a, int n) => ((a % n) + n) % n;
}
