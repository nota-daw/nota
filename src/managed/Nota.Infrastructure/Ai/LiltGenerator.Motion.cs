// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.Infrastructure;

public sealed partial class LiltGenerator
{
    // Third-order Butterworth, 3.5–10 Hz at 200 Hz. Odd padding and steady-state
    // initial conditions match the forward/backward SOS filter in the v5 reference.
    private static double[] BandPass(double[] x)
    {
        const int pad = 21;
        var y = new double[x.Length + 2 * pad];
        x.CopyTo(y, pad);
        for (int i = 1; i <= pad; i++)
        {
            y[pad - i] = 2 * x[0] - x[i];
            y[pad + x.Length - 1 + i] = 2 * x[^1] - x[^(i + 1)];
        }
        void Section(double b0, double b1, double b2, double a1, double a2)
        {
            double dc = y[0] * (b0 + b1 + b2) / (1 + a1 + a2);
            double u = dc - b0 * y[0], v = b2 * y[0] - a2 * dc;
            for (int i = 0; i < y.Length; i++)
            {
                double input = y[i];
                y[i] = b0 * input + u;
                u = b1 * input - a1 * y[i] + v;
                v = b2 * input - a2 * y[i];
            }
        }
        for (int pass = 0; pass < 2; pass++)
        {
            const double b = .0008765934484990588;
            Section(b, 2 * b, b, -1.7827758601313244, .8141279961986292);
            Section(1, 0, -1, -1.7816075802347648, .8640305658597406);
            Section(1, -2, 1, -1.931249884854917, .9442735191709296);
            Array.Reverse(y);
        }
        return y[pad..^pad];
    }

    private static double[] Gaussian(double[] x, int sigma)
    {
        int radius = 4 * sigma;
        var weights = Enumerable.Range(-radius, radius * 2 + 1)
            .Select(i => Math.Exp(-.5 * i * i / (sigma * sigma))).ToArray();
        double sum = weights.Sum();
        var y = new double[x.Length];
        for (int i = 0; i < y.Length; i++)
        {
            for (int j = -radius; j <= radius; j++)
            {
                int k = i + j;
                if (k < 0) k = -1 - k;
                if (k >= x.Length) k = 2 * x.Length - k - 1;
                y[i] += weights[j + radius] * x[k];
            }
            y[i] /= sum;
        }
        return y;
    }

    // Circular Hilbert transform for the fixed even decoder length. Even taps vanish.
    private static readonly double[] Hilbert = Enumerable.Range(0, 200)
        .Select(i => 2.0 / 400 / Math.Tan(Math.PI * (2 * i + 1) / 400)).ToArray();

    private static (double[], double[]) Analyze(double[] x)
    {
        var phase = new double[400];
        var magnitude = new double[400];
        var frequency = new double[400];
        for (int i = 0; i < x.Length; i++)
        {
            double q = 0;
            for (int j = 0; j < Hilbert.Length; j++)
                q += Hilbert[j] * x[(i + 399 - 2 * j) % 400];
            magnitude[i] = Math.Sqrt(x[i] * x[i] + q * q);
            double angle = Math.Atan2(q, x[i]);
            phase[i] = i == 0 ? angle : phase[i - 1] + Math.IEEERemainder(angle - phase[i - 1], Math.Tau);
        }
        for (int i = 0; i < x.Length; i++)
        {
            int lo = Math.Max(0, i - 1), hi = Math.Min(399, i + 1);
            frequency[i] = (phase[hi] - phase[lo]) * Rate / (Math.Tau * (hi - lo));
        }
        var f = Gaussian(frequency, 10)[40..^40];
        var a = Gaussian(magnitude, 10)[40..^40];
        var sorted = f.Order().ToArray();
        double median = (sorted[159] + sorted[160]) / 2, mean = Math.Max(1e-6, a.Average());
        for (int i = 0; i < f.Length; i++)
        {
            f[i] = Math.Clamp(f[i] - median, -1, 1);
            a[i] = Math.Clamp(a[i] / mean, .5, 1.5);
        }
        return (f, a);
    }

    private (double[], double[]) Motion(int n, float[] condition, ulong seed)
    {
        var frequency = new double[n];
        var amplitude = new double[n];
        var weight = new double[n];
        for (int start = -120; start < n; start += 120)
        {
            var (f, a) = Analyze(BandPass(Decode(_vibrato, seed++, condition)));
            for (int i = Math.Max(0, start); i < Math.Min(n, start + 240); i++)
            {
                int j = i - start;
                double w = .5 - .5 * Math.Cos(Math.Tau * j / 239);
                frequency[i] += f[j] * w;
                amplitude[i] += a[j] * w;
                weight[i] += w;
            }
        }
        for (int i = 0; i < n; i++)
        {
            frequency[i] /= weight[i];
            amplitude[i] /= weight[i];
        }
        return (frequency, amplitude);
    }
}
