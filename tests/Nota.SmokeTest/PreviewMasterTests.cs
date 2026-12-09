// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Browser preview stays out of the master section (#1226): a file auditioned from the
// Browser sounds at the preview level whatever devices, balance or fader the master has.
// Also part of `dotnet run --project tests/Nota.SmokeTest -- --audition`.

using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class PreviewMasterTests
{
    private const int Rate = 48000;
    private const int Block = 256;
    private const int Frames = Block * 16;

    public static IEnumerable<(bool, string)> Run()
    {
        string wav = Path.Combine(Path.GetTempPath(), $"nota-preview-master-{Guid.NewGuid():N}.wav");
        try
        {
            WavWriter.WriteStereo(wav, 0.5, Rate, i => (0.1 * Math.Sin(2 * Math.PI * 441 * i / Rate), 0.05 * Math.Sin(2 * Math.PI * 441 * i / Rate)));
            float[] plain = Audition(wav, _ => { });
            float[] mastered = Audition(wav, e =>
            {
                int m = e.MasterTrackId;
                int utility = e.AddBuiltinDevice(m, 4); // Utility
                e.DeviceSetParam(m, utility, 0, 12f);  // Gain +12 dB
                e.DeviceSetParam(m, utility, 1, 1f);   // Balance hard right
                e.SetMasterVolume(0.5f);
            });
            double peak = plain.Max(Math.Abs);
            double diff = plain.Zip(mastered, (a, b) => (double)Math.Abs(a - b)).Max();
            yield return (peak > 0.05 && diff < 1e-6,
                $"a Browser preview ignores the master's devices, balance and fader (peak {peak:F3}, diff {diff:E2})");
        }
        finally { try { File.Delete(wav); } catch { } }
    }

    // Prepare the nodes, set up the master, then audition the file block by block as the device does.
    private static float[] Audition(string wav, Action<NotaEngine> setup)
    {
        using var e = new NotaEngine();
        e.SetBpm(120);
        setup(e);
        e.RenderOffline(new float[2], 1, Rate); // a bounce stops the preview, so prepare first
        e.SetPreviewGain(1f);
        e.PreviewFile(wav);
        var all = new float[Frames * 2];
        var b = new float[Block * 2];
        for (int done = 0; done < Frames; done += Block)
        {
            e.RenderDeviceBlock(b, Block);
            Array.Copy(b, 0, all, done * 2, Block * 2);
        }
        e.StopPreview();
        return all;
    }
}
