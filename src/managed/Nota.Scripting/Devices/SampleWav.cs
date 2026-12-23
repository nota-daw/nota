// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// A Custom instrument's sample as it is kept (specs/127 step 6): a mono 32-bit float WAV, named
// by the SHA-256 of its bytes, which the instrument's saved state records. Written and read
// here only, so the reader takes just this shape and the frames come back bit for bit.

using System.Buffers.Binary;
using System.Security.Cryptography;

namespace Nota.Scripting.Devices;

public static class SampleWav
{
    private const int HeaderSize = 44;

    /// <summary>The WAV bytes for mono frames at a rate.</summary>
    public static byte[] Write(ReadOnlySpan<float> frames, double rate)
    {
        int dataBytes = frames.Length * sizeof(float);
        var bytes = new byte[HeaderSize + dataBytes];
        var s = bytes.AsSpan();
        int r = (int)Math.Round(Math.Clamp(rate, 1, int.MaxValue / 4));
        "RIFF"u8.CopyTo(s);
        BinaryPrimitives.WriteInt32LittleEndian(s[4..], 36 + dataBytes);
        "WAVEfmt "u8.CopyTo(s[8..]);
        BinaryPrimitives.WriteInt32LittleEndian(s[16..], 16);
        BinaryPrimitives.WriteInt16LittleEndian(s[20..], 3); // IEEE float
        BinaryPrimitives.WriteInt16LittleEndian(s[22..], 1); // mono
        BinaryPrimitives.WriteInt32LittleEndian(s[24..], r);
        BinaryPrimitives.WriteInt32LittleEndian(s[28..], r * sizeof(float));
        BinaryPrimitives.WriteInt16LittleEndian(s[32..], sizeof(float));
        BinaryPrimitives.WriteInt16LittleEndian(s[34..], 32);
        "data"u8.CopyTo(s[36..]);
        BinaryPrimitives.WriteInt32LittleEndian(s[40..], dataBytes);
        for (int i = 0; i < frames.Length; i++)
            BinaryPrimitives.WriteSingleLittleEndian(s[(HeaderSize + i * sizeof(float))..], frames[i]);
        return bytes;
    }

    /// <summary>The frames and rate of bytes <see cref="Write"/> made; null for anything else.</summary>
    public static (float[] Frames, double Rate)? Read(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < HeaderSize || !bytes[..4].SequenceEqual("RIFF"u8) || !bytes[8..16].SequenceEqual("WAVEfmt "u8)
            || BinaryPrimitives.ReadInt16LittleEndian(bytes[20..]) != 3 || BinaryPrimitives.ReadInt16LittleEndian(bytes[22..]) != 1
            || BinaryPrimitives.ReadInt16LittleEndian(bytes[34..]) != 32 || !bytes[36..40].SequenceEqual("data"u8))
            return null;
        int rate = BinaryPrimitives.ReadInt32LittleEndian(bytes[24..]);
        int dataBytes = BinaryPrimitives.ReadInt32LittleEndian(bytes[40..]);
        if (rate <= 0 || dataBytes < 0 || dataBytes % sizeof(float) != 0 || dataBytes > bytes.Length - HeaderSize) return null;
        var frames = new float[dataBytes / sizeof(float)];
        for (int i = 0; i < frames.Length; i++)
            frames[i] = BinaryPrimitives.ReadSingleLittleEndian(bytes[(HeaderSize + i * sizeof(float))..]);
        return (frames, rate);
    }

    /// <summary>The fingerprint that names a sample: the SHA-256 of its bytes, 64 hex digits.</summary>
    public static string FingerprintOf(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    /// <summary>A sample's length in seconds, from its bytes; 0 when they are not a sample.</summary>
    public static double Seconds(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length < HeaderSize) return 0;
        int rate = BinaryPrimitives.ReadInt32LittleEndian(bytes[24..]);
        int dataBytes = BinaryPrimitives.ReadInt32LittleEndian(bytes[40..]);
        return rate > 0 && dataBytes > 0 ? dataBytes / (double)sizeof(float) / rate : 0;
    }
}
