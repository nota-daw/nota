// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Buffers.Binary;
using System.Text;

namespace Nota.Infrastructure.Generation;

/// <summary>Audio in memory, a channel per array.</summary>
public sealed record AudioData(int Rate, float[][] Channels)
{
    public float[] Mono()
    {
        if (Channels.Length == 1) return Channels[0];
        var m = new float[Channels[0].Length];
        foreach (var c in Channels)
            for (int i = 0; i < m.Length; i++) m[i] += c[i] / Channels.Length;
        return m;
    }

    public void Save(string path)
    {
        int n = Channels[0].Length, ch = Channels.Length;
        var x = new float[n * ch];
        for (int c = 0; c < ch; c++)
            for (int i = 0; i < n; i++) x[i * ch + c] = Channels[c][i];
        using var w = new WavWriter(path, Rate, ch, WavBitDepth.Pcm24);
        w.WriteFrames(x, n);
    }

    /// <summary>Reads a 16 or 24-bit PCM WAV: what the generators answer with, and Nota's own files.
    /// It may come from another process, so every size in it is checked. Null when it isn't one.</summary>
    public static AudioData? FromWav(ReadOnlySpan<byte> b)
    {
        if (b.Length < 12 || !b[..4].SequenceEqual("RIFF"u8) || !b[8..12].SequenceEqual("WAVE"u8)) return null;
        int channels = 0, rate = 0, width = 0;
        for (int at = 12; at + 8 <= b.Length;)
        {
            var id = b.Slice(at, 4);
            uint said = BinaryPrimitives.ReadUInt32LittleEndian(b[(at + 4)..]);
            at += 8;
            int size = (int)Math.Min(said, (uint)(b.Length - at));   // a streamed file may state no size
            if (id.SequenceEqual("fmt "u8))
            {
                if (size < 16) return null;
                width = BinaryPrimitives.ReadUInt16LittleEndian(b[(at + 14)..]) / 8;
                channels = BinaryPrimitives.ReadUInt16LittleEndian(b[(at + 2)..]);
                rate = BinaryPrimitives.ReadInt32LittleEndian(b[(at + 4)..]);
            }
            else if (id.SequenceEqual("data"u8))
            {
                if (channels is < 1 or > 2 || rate is < 8000 or > 192000 || width is < 2 or > 3) return null;
                int n = size / width / channels;
                if (n == 0) return null;
                var x = new float[channels][];
                for (int c = 0; c < channels; c++)
                {
                    x[c] = new float[n];
                    for (int i = 0; i < n; i++) 
                    {
                        // The top two bytes as a signed number, and the low byte of a 24-bit sample.
                        int p = at + (i * channels + c) * width;
                        int v = BinaryPrimitives.ReadInt16LittleEndian(b[(p + width - 2)..]) << 8;
                        if (width == 3) v |= b[p];
                        x[c][i] = v / 8388608f;
                    }
                }
                return new AudioData(rate, x);
            }
            at += size + (size & 1);
        }
        return null;
    }
}
