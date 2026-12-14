// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class CeilingTruePeakTests
{
    public static IEnumerable<(bool ok, string label)> Run()
    {
        string path = Path.Combine(Path.GetTempPath(), $"nota-ceiling-burst-{Guid.NewGuid():N}.wav");
        WavWriter.WriteStereo(path, 0.2, 44100, i =>
        {
            double x = i >= 2048 && i < 2064 ? ((i - 2048) % 4 < 2 ? 0.85 : -0.85) : 0;
            return (x, x);
        });
        try
        {
            foreach (int block in new[] { 32, 257 })
            foreach (float lookahead in new[] { 0f, 3f, 10f })
            foreach (float character in new[] { 0f, 1f, 2f })
            {
                using var e = new Nota.Engine.Engine();
                int t = e.Tracks.AddAudio().Id;
                e.Tracks.FindById(t)!.Clips.AddAudio(path, 0);
                int d = e.Tracks.FindById(t)?.Devices.AddAudioEffectIndex(14) ?? -1;
                e.Tracks.FindById(t)!.Devices.SetAudioEffectParameter(d, 0, -1);
                e.Tracks.FindById(t)!.Devices.SetAudioEffectParameter(d, 4, character);
                e.Tracks.FindById(t)!.Devices.SetAudioEffectParameter(d, 5, lookahead);
                e.Tracks.FindById(t)!.Devices.SetAudioEffectParameter(d, 6, 100);
                e.Tracks.FindById(t)!.Devices.SetAudioEffectParameter(d, 7, 1);
                e.Transport.Play();
                var buf = new float[block * 2];
                for (int n = 0; n < 8192; n += block) e.RenderOffline(buf, Math.Min(block, 8192 - n), null);
                var scope = new float[40];
                e.Tracks.FindById(t)?.Devices.ReadAudioEffectScope(d, scope, scope.Length);
                yield return (scope[10] <= -0.95f && scope[10] > -2.5f,
                    $"#1088 Ceiling burst, block {block}, lookahead {lookahead}, character {character}: {scope[10]:F2} dBTP");
            }
        }
        finally { if (File.Exists(path)) File.Delete(path); }

        float RenderTail(bool withTransient)
        {
            const int block = 257;
            WavWriter.WriteStereo(path, 1.0, 44100, i =>
            {
                double amplitude = withTransient && i < 256 ? 0.95 : 0.55;
                double sample = amplitude * Math.Sin(2 * Math.PI * i / 32);
                return (sample, sample);
            });
            using var e = new Nota.Engine.Engine();
            int t = e.Tracks.AddAudio().Id;
            e.Tracks.FindById(t)!.Clips.AddAudio(path, 0);
            int d = e.Tracks.FindById(t)?.Devices.AddAudioEffectIndex(14) ?? -1;
            e.Tracks.FindById(t)!.Devices.SetAudioEffectParameter(d, 1, 6);
            e.Tracks.FindById(t)!.Devices.SetAudioEffectParameter(d, 4, 1); // Punch
            e.Tracks.FindById(t)!.Devices.SetAudioEffectParameter(d, 7, 1);
            e.Transport.Play();
            var buf = new float[block * 2];
            float peak = 0f;
            for (int n = 0; n < 44000; n += block)
            {
                e.RenderOffline(buf, block, null);
                if (n > 35000) peak = Math.Max(peak, buf.Max(x => Math.Abs(x)));
            }
            return peak;
        }
        try
        {
            float plain = RenderTail(withTransient: false);
            float afterTransient = RenderTail(withTransient: true);
            yield return (plain > 0.55f && Math.Abs(plain - afterTransient) < 0.02f,
                $"#1088 quieter above-ceiling tone recovers after the transient ({plain:F3} / {afterTransient:F3})");
        }
        finally { if (File.Exists(path)) File.Delete(path); }
    }
}
