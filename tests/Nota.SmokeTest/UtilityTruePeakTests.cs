// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class UtilityTruePeakTests
{
    private const int UtilityKind = 4;
    private const int TpLimitParam = 15;
    private const int TpCeilingParam = 16;
    private const int STruePeak = 11;

    public static IEnumerable<(bool ok, string label)> Run()
    {
        const int sampleRate = 48000;
        const int totalFrames = 16384;
        string path = Path.Combine(Path.GetTempPath(), $"nota-utility-tp-{Guid.NewGuid():N}.wav");
        WavWriter.WriteStereo(path, (double)totalFrames / sampleRate, sampleRate, i =>
        {
            double x = i >= 2048 && i < 2064 ? ((i - 2048) % 4 < 2 ? 0.85 : -0.85) : 0.0;
            return (x, x);
        });
        try
        {
            float busGain = MeasureDrySamplePeak(path, sampleRate, totalFrames, 256) / 0.85f;
            foreach (int block in new[] { 32, 257 })
            {
                var (limitedMeter, limitedKaiser) = Measure(path, sampleRate, totalFrames, block, busGain, tpLimit: true, ceilingDb: -1.0f);
                yield return (limitedMeter <= -0.95f && limitedMeter > -2.5f
                              && limitedKaiser <= -0.90f && limitedKaiser > -2.5f
                              && Math.Abs(limitedMeter - limitedKaiser) < 0.15f,
                    $"Utility TP Limit on (block {block}): meter {limitedMeter:F3} dBTP, 16x Kaiser {limitedKaiser:F3} dBTP <= -1 dBTP ceiling");

                var (unlimMeter, unlimKaiser) = Measure(path, sampleRate, totalFrames, block, busGain, tpLimit: false, ceilingDb: -1.0f);
                yield return (unlimMeter > 1.5f && unlimKaiser > 1.5f && Math.Abs(unlimMeter - unlimKaiser) < 0.15f,
                    $"Utility TP Limit off (block {block}): meter {unlimMeter:F3} dBTP tracks 16x Kaiser {unlimKaiser:F3} dBTP");
            }
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }

        // Regression: sudden gain drop on nonzero audio preceding a loud transient must not ring past the ceiling.
        string plateauPath = Path.Combine(Path.GetTempPath(), $"nota-utility-tp-drop-{Guid.NewGuid():N}.wav");
        WavWriter.WriteStereo(plateauPath, (double)totalFrames / sampleRate, sampleRate, i =>
        {
            double x = 0.0;
            if (i >= 1024 && i < 2048)
                x = 0.085 * Math.Min(1.0, (i - 1024) / 64.0);
            else if (i == 2048)
                x = 1.0;
            return (x, x);
        });
        try
        {
            float busGain = MeasureDrySamplePeak(plateauPath, sampleRate, totalFrames, 256);
            var (dropMeter, dropKaiser) = Measure(
                plateauPath, sampleRate, totalFrames, 256, busGain, tpLimit: true, ceilingDb: -1.0f, gainDb: 20.0f);
            yield return (dropMeter <= -0.95f && dropMeter > -2.5f
                          && dropKaiser <= -0.90f && dropKaiser > -2.5f,
                $"Utility TP Limit on plateau + +20 dB spike: meter {dropMeter:F3} dBTP, 16x Kaiser {dropKaiser:F3} dBTP <= -1 dBTP ceiling");
        }
        finally
        {
            if (File.Exists(plateauPath)) File.Delete(plateauPath);
        }

        // Two-track PDC alignment and non-automatable latency-configuration contract for TP Limit.
        string sinePath = Path.Combine(Path.GetTempPath(), $"nota-utility-pdc-{Guid.NewGuid():N}.wav");
        WavWriter.WriteStereo(sinePath, 0.5, sampleRate, i =>
        {
            double x = 0.25 * Math.Sin(2.0 * Math.PI * 1000.0 * i / sampleRate);
            return (x, x);
        });
        try
        {
            using var e = new Nota.Engine.Engine();
            var t1 = e.Tracks.AddAudio();
            var t2 = e.Tracks.AddAudio();
            t1.SetVolume(1.0f);
            t2.SetVolume(1.0f);
            t1.Clips.AddAudio(sinePath, 0);
            t2.Clips.AddAudio(sinePath, 0);
            int d1 = t1.Devices.AddAudioEffectIndex(UtilityKind);
            int d2 = t2.Devices.AddAudioEffectIndex(UtilityKind);
            // Invert track 1 so identical, phase-aligned tracks cancel to silence.
            t1.Devices.SetAudioEffectParameter(d1, 7, 1f); // InvertL
            t1.Devices.SetAudioEffectParameter(d1, 8, 1f); // InvertR

            int autoLane = t2.Automation.Add(Nota.Engine.AutomationTarget.DeviceParameter, d2, TpLimitParam);
            yield return (autoLane < 0, "Utility TP Limit is rejected from automation (latency configuration param)");

            float RenderPeakAfterSettle()
            {
                e.Transport.Seek(0);
                e.Transport.Play();
                var buf = new float[256 * 2];
                float peak = 0f;
                for (int b = 0; b < 12; b++)
                {
                    e.RenderOffline(buf, 256, sampleRate);
                    if (b >= 2)
                        for (int i = 0; i < buf.Length; i++) peak = Math.Max(peak, Math.Abs(buf[i]));
                }
                e.Transport.Stop();
                return peak;
            }

            float offPeak = RenderPeakAfterSettle();
            t2.Devices.SetAudioEffectParameter(d2, TpLimitParam, 1f);
            float onPeak = RenderPeakAfterSettle();
            t2.Devices.SetAudioEffectParameter(d2, TpLimitParam, 0f);
            float restoredPeak = RenderPeakAfterSettle();
            yield return (offPeak < 1e-4f && onPeak < 1e-4f && restoredPeak < 1e-4f,
                $"Utility TP Limit toggle keeps two tracks phase-aligned via PDC (off {offPeak:E2}, on {onPeak:E2}, back {restoredPeak:E2})");
        }
        finally
        {
            if (File.Exists(sinePath)) File.Delete(sinePath);
        }
    }

    private static float MeasureDrySamplePeak(string wavPath, int sampleRate, int totalFrames, int block)
    {
        using var e = new Nota.Engine.Engine();
        var t = e.Tracks.AddAudio();
        t.SetVolume(1.0f);
        t.Clips.AddAudio(wavPath, 0);
        e.Transport.Play();
        float peak = 0f;
        var buf = new float[block * 2];
        for (int n = 0; n < totalFrames; n += block)
        {
            int chunk = Math.Min(block, totalFrames - n);
            e.RenderOffline(buf, chunk, sampleRate);
            for (int i = 0; i < chunk * 2; i++) peak = Math.Max(peak, Math.Abs(buf[i]));
        }
        return peak;
    }

    private static (float meterDbTp, float kaiserDbTp) Measure(
        string wavPath, int sampleRate, int totalFrames, int block, float busGain, bool tpLimit, float ceilingDb, float gainDb = 0f)
    {
        using var e = new Nota.Engine.Engine();
        var t = e.Tracks.AddAudio();
        t.SetVolume(1.0f);
        t.Clips.AddAudio(wavPath, 0);
        int d = t.Devices.AddAudioEffectIndex(UtilityKind);
        t.Devices.SetAudioEffectParameter(d, 0, gainDb);
        t.Devices.SetAudioEffectParameter(d, TpCeilingParam, ceilingDb);
        t.Devices.SetAudioEffectParameter(d, TpLimitParam, tpLimit ? 1f : 0f);
        e.Transport.Play();

        var capturedL = new float[totalFrames];
        var capturedR = new float[totalFrames];
        var buf = new float[block * 2];
        float invBus = busGain > 1e-6f ? 1f / busGain : 1f;
        for (int n = 0; n < totalFrames; n += block)
        {
            int chunk = Math.Min(block, totalFrames - n);
            e.RenderOffline(buf, chunk, sampleRate);
            for (int i = 0; i < chunk; i++)
            {
                capturedL[n + i] = buf[i * 2] * invBus;
                capturedR[n + i] = buf[i * 2 + 1] * invBus;
            }
        }

        var scope = new float[48];
        t.Devices.ReadAudioEffectScope(d, scope, scope.Length);
        float kaiserLin = Math.Max(MeasureTruePeakKaiser16x(capturedL), MeasureTruePeakKaiser16x(capturedR));
        float kaiserDb = kaiserLin > 1e-6f ? 20f * MathF.Log10(kaiserLin) : -120f;
        return (scope[STruePeak], kaiserDb);
    }

    // Independent 16x Kaiser-windowed sinc true-peak estimator (beta = 8.6, 32 taps per phase).
    private static float MeasureTruePeakKaiser16x(float[] samples)
    {
        const int oversample = 16;
        const int halfWidth = 16;
        const double beta = 8.6;
        double i0Beta = BesselI0(beta);
        var phases = new double[oversample][];
        for (int p = 0; p < oversample; p++)
        {
            double frac = (double)p / oversample;
            var taps = new double[halfWidth * 2];
            double sum = 0;
            for (int k = -halfWidth; k < halfWidth; k++)
            {
                double x = k - frac;
                double u = x / halfWidth;
                double w = Math.Abs(u) <= 1.0 ? BesselI0(beta * Math.Sqrt(Math.Max(0.0, 1.0 - u * u))) / i0Beta : 0.0;
                double s = Math.Abs(x) < 1e-12 ? 1.0 : Math.Sin(Math.PI * x) / (Math.PI * x);
                double tap = s * w;
                taps[k + halfWidth] = tap;
                sum += tap;
            }
            for (int k = 0; k < taps.Length; k++) taps[k] /= sum;
            phases[p] = taps;
        }

        double peak = 0;
        for (int i = 0; i < samples.Length; i++)
        {
            double a = Math.Abs(samples[i]);
            if (a > peak) peak = a;
            if (i < halfWidth || i + halfWidth >= samples.Length) continue;
            // Skip silent regions for speed.
            if (a < 1e-5 && Math.Abs(samples[i + 1]) < 1e-5 && Math.Abs(samples[i - 1]) < 1e-5) continue;
            for (int p = 1; p < oversample; p++)
            {
                var taps = phases[p];
                double acc = 0;
                for (int k = -halfWidth; k < halfWidth; k++)
                    acc += samples[i + k] * taps[k + halfWidth];
                double v = Math.Abs(acc);
                if (v > peak) peak = v;
            }
        }
        return (float)peak;
    }

    private static double BesselI0(double x)
    {
        double sum = 1.0, term = 1.0, y = 0.25 * x * x;
        for (int k = 1; k <= 25; k++)
        {
            term *= y / (k * k);
            sum += term;
            if (term < 1e-15 * sum) break;
        }
        return sum;
    }
}
