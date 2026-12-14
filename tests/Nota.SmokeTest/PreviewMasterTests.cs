// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Browser preview stays out of the master section (#1226): a file auditioned from the
// Browser sounds at the preview level whatever devices, balance or fader the master has,
// and the project playing under it keeps going through all of them.
// Also part of `dotnet run --project tests/Nota.SmokeTest -- --audition`.

using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class PreviewMasterTests
{
    private const int Rate = 48000;
    private const int Block = 256;
    private const int Blocks = 18;
    private const int PreviewFrom = 6, PreviewTo = 12; // blocks [from, to) audition the file

    public static IEnumerable<(bool, string)> Run()
    {
        string tmp = Path.GetTempPath(), id = Guid.NewGuid().ToString("N");
        string preview = Path.Combine(tmp, $"nota-preview-master-{id}.wav");
        string song = Path.Combine(tmp, $"nota-preview-song-{id}.wav");
        try
        {
            WavWriter.WriteStereo(preview, 0.5, Rate, i => (0.1 * Math.Sin(2 * Math.PI * 441 * i / Rate), 0.05 * Math.Sin(2 * Math.PI * 441 * i / Rate)));
            WavWriter.WriteStereo(song, 0.5, Rate, i => (0.03 * Math.Sin(2 * Math.PI * 220 * i / Rate), 0.03 * Math.Sin(2 * Math.PI * 330 * i / Rate)));

            // The preview alone, through a bare master and through a busy one.
            float[] plain = Render(preview, null, bareMaster: true);
            float[] mastered = Render(preview, null, bareMaster: false);
            double peak = plain.Max(Math.Abs);
            double diff = MaxDiff(plain, mastered, 0, Blocks);
            yield return (peak > 0.05 && diff < 1e-6,
                $"a Browser preview ignores the master's devices, balance and fader (peak {peak:F3}, diff {diff:E2})");

            // The project under a preview: the busy master keeps shaping it before, during and
            // after the preview, and the preview just adds on top.
            float[] song0 = Render(null, song, bareMaster: false);
            float[] both = Render(preview, song, bareMaster: false);
            float[] added = both.Zip(song0, (a, b) => a - b).ToArray();
            double songPeak = song0.Max(Math.Abs);
            double before = MaxDiff(both, song0, 0, PreviewFrom);
            double after = MaxDiff(both, song0, PreviewTo, Blocks);
            double during = MaxDiff(added, plain, PreviewFrom, PreviewTo);
            yield return (songPeak > 0.02 && before < 1e-6 && after < 1e-6 && during < 1e-5,
                $"the project keeps the master's devices and fader while a preview plays over it (peak {songPeak:F3}; before {before:E2}, during {during:E2}, after {after:E2})");
        }
        finally
        {
            try { File.Delete(preview); } catch { }
            try { File.Delete(song); } catch { }
        }
    }

    // The largest sample difference over blocks [from, to).
    private static double MaxDiff(float[] a, float[] b, int from, int to)
    {
        double d = 0;
        for (int i = from * Block * 2; i < to * Block * 2; i++) d = Math.Max(d, Math.Abs(a[i] - b[i]));
        return d;
    }

    // Render `Blocks` device blocks from bar 1, auditioning `preview` (if any) over blocks
    // [PreviewFrom, PreviewTo) and playing `song` (if any) on an audio track.
    // A busy master: Utility at +12 dB, balance hard right, and the fader at 0.5.
    private static float[] Render(string? preview, string? song, bool bareMaster)
    {
        using var e = new Nota.Engine.Engine();
        e.Transport.SetBpm(120);
        if (song != null) e.Tracks.AddAudio().Clips.AddAudio(song, 0.0);
        if (!bareMaster)
        {
            int m = e.MasterTrackId;
            int utility = e.Tracks.FindById(m)?.Devices.AddAudioEffectIndex(4) ?? -1; // Utility
            e.Tracks.FindById(m)!.Devices.SetAudioEffectParameter(utility, 0, 12f);  // Gain +12 dB
            e.Tracks.FindById(m)!.Devices.SetAudioEffectParameter(utility, 1, 1f);   // Balance hard right
            e.Mixer.SetMasterVolume(0.5f);
        }
        e.RenderOffline(new float[2], 1, Rate); // a bounce stops the preview, so prepare first
        e.Transport.Seek(0.0);
        if (song != null) e.Transport.Play();
        e.Preview.SetGain(1f);
        var all = new float[Blocks * Block * 2];
        var b = new float[Block * 2];
        for (int k = 0; k < Blocks; k++)
        {
            if (preview != null && k == PreviewFrom) e.Preview.PlayFile(preview);
            if (preview != null && k == PreviewTo) e.Preview.Stop();
            e.Diagnostics.RenderDeviceBlock(b, Block);
            Array.Copy(b, 0, all, k * Block * 2, Block * 2);
        }
        return all;
    }
}
