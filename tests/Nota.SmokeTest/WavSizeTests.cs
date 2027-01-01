// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Application;
using Writer = Nota.Infrastructure.WavWriter;

internal static class WavSizeTests
{
    public static IEnumerable<(bool, string)> Run()
    {
        // End a planned long export early. This exercises the real header and
        // finalization path without writing several GiB per case on CI.
        foreach (var (depth, align) in new[] {
            (WavBitDepth.Pcm16, 4), (WavBitDepth.Pcm24, 6), (WavBitDepth.Float32, 8) })
        {
            long last = (uint.MaxValue - 36L) / align;
            var small = Write(depth, last);
            yield return (small.Length == 44 + 2 * align &&
                small.AsSpan(0, 4).SequenceEqual("RIFF"u8) &&
                BitConverter.ToUInt32(small, 4) == small.Length - 8 &&
                small.AsSpan(36, 4).SequenceEqual("data"u8) &&
                BitConverter.ToUInt32(small, 40) == 2 * align, $"{depth} last fitting RIFF frame");

            var large = Write(depth, last + 1);
            yield return (large.Length == 80 + 2 * align &&
                large.AsSpan(0, 4).SequenceEqual("RF64"u8) &&
                BitConverter.ToUInt32(large, 4) == uint.MaxValue &&
                large.AsSpan(8, 8).SequenceEqual("WAVEds64"u8) &&
                BitConverter.ToUInt32(large, 16) == 28 &&
                BitConverter.ToInt64(large, 20) == large.Length - 8 &&
                BitConverter.ToInt64(large, 28) == 2 * align &&
                BitConverter.ToInt64(large, 36) == 2 &&
                BitConverter.ToUInt32(large, 44) == 0 &&
                large.AsSpan(48, 24).SequenceEqual(small.AsSpan(12, 24)) &&
                large.AsSpan(72, 4).SequenceEqual("data"u8) &&
                BitConverter.ToUInt32(large, 76) == uint.MaxValue &&
                large.AsSpan(80).SequenceEqual(small.AsSpan(44)), $"{depth} RF64 reports actual frames and preserves samples");
        }

        using var engine = new Nota.Engine.Engine();
        engine.Tracks.AddAudio();
        var exporter = new Nota.Infrastructure.AudioExporter(engine);
        foreach (bool normalize in new[] { false, true })
        {
            var dir = Directory.CreateTempSubdirectory("nota-wav-");
            try
            {
                var request = new ExportRequest(dir.FullName, 2, 120, 48000, WavBitDepth.Pcm24,
                    false, false, Normalize: normalize);
                int stems = exporter.ExportStems(request);
                string master = Path.Combine(dir.FullName, "master.wav");
                exporter.ExportMaster(request with { Path = master });
                var files = dir.GetFiles();
                yield return (stems == 1 && files.Length == 2 && files.All(file =>
                {
                    var wav = File.ReadAllBytes(file.FullName);
                    return wav.Length == 44 + 48000 * 6 && wav.AsSpan(0, 4).SequenceEqual("RIFF"u8)
                        && BitConverter.ToUInt32(wav, 40) == 48000 * 6;
                }), $"Short PCM master and stem keep all frames (normalize={normalize})");
            }
            finally { dir.Delete(recursive: true); }
        }
    }

    private static byte[] Write(WavBitDepth depth, long frames)
    {
        string path = Path.GetTempFileName();
        try
        {
            using (var writer = new Writer(path, 96000, 2, depth, expectedFrames: frames))
            {
                writer.WriteFrames([0.25f, -0.75f, 1f, 1f], 1);
                writer.WriteFrames([-1f, 0.5f], 1);
            }
            return File.ReadAllBytes(path);
        }
        finally { File.Delete(path); }
    }
}
