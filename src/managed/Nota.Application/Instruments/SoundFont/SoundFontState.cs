// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The SoundFont instrument's state blob (specs/134 contracts/state-blob.md), byte for byte the
// layout SoundFontInstrument::getState writes: "NSF1", uint32 version, uint32 N, N floats,
// uint32 path length + UTF-8 path, int32 bank, int32 program (−1/−1 = the first preset), and
// (version 2) uint32 flags: bit 0 = set the envelope controls from the file once it loads. All
// little-endian. The app builds it to point a new track at a file, and to switch presets.

using System;
using System.Buffers.Binary;
using System.Text;

namespace Nota.Application.SoundFont;

public sealed record SoundFontState(string Path, int Bank, int Program, float[] Params, bool EnvelopeFromFile = false)
{
    private static ReadOnlySpan<byte> Magic => "NSF1"u8;
    public const uint Version = 2;
    private const uint SeedFlag = 1;

    /// <summary>A track playing <paramref name="path"/>'s first preset: the envelope controls take the
    /// file's own values once it loads, the others their defaults.</summary>
    public static SoundFontState ForFile(string path) => new(path, -1, -1, (float[])SoundFontModel.Defaults.Clone(), true);

    public SoundFontState WithPreset(int bank, int program) => this with { Bank = bank, Program = program };

    public byte[] Encode()
    {
        byte[] path = Encoding.UTF8.GetBytes(Path);
        var b = new byte[4 + 4 + 4 + Params.Length * 4 + 4 + path.Length + 12];
        var s = b.AsSpan();
        Magic.CopyTo(s);
        BinaryPrimitives.WriteUInt32LittleEndian(s[4..], Version);
        BinaryPrimitives.WriteUInt32LittleEndian(s[8..], (uint)Params.Length);
        int at = 12;
        foreach (float v in Params)
        {
            BinaryPrimitives.WriteSingleLittleEndian(s[at..], v);
            at += 4;
        }
        BinaryPrimitives.WriteUInt32LittleEndian(s[at..], (uint)path.Length);
        at += 4;
        path.CopyTo(s[at..]);
        at += path.Length;
        BinaryPrimitives.WriteInt32LittleEndian(s[at..], Bank);
        BinaryPrimitives.WriteInt32LittleEndian(s[(at + 4)..], Program);
        BinaryPrimitives.WriteUInt32LittleEndian(s[(at + 8)..], EnvelopeFromFile ? SeedFlag : 0u);
        return b;
    }

    /// <summary>Reads a blob; null when it isn't one. Values a newer build appended are dropped,
    /// ones an older build lacks get their defaults (the engine does the same).</summary>
    public static SoundFontState? Decode(ReadOnlySpan<byte> b)
    {
        if (b.Length < 12 || !b[..4].SequenceEqual(Magic)) return null;
        uint version = BinaryPrimitives.ReadUInt32LittleEndian(b[4..]);
        uint n = BinaryPrimitives.ReadUInt32LittleEndian(b[8..]);
        if (version < 1 || n > (uint)(b.Length - 12) / 4) return null;
        var p = (float[])SoundFontModel.Defaults.Clone();
        int at = 12;
        for (int i = 0; i < n; i++, at += 4)
        {
            float v = BinaryPrimitives.ReadSingleLittleEndian(b[at..]);
            if (i < p.Length && float.IsFinite(v)) p[i] = Math.Clamp(v, 0f, 1f);
        }
        if (b.Length - at < 4) return null;
        uint len = BinaryPrimitives.ReadUInt32LittleEndian(b[at..]);
        at += 4;
        if (len > (uint)(b.Length - at) || b.Length - at - (int)len < 8) return null;
        string path = Encoding.UTF8.GetString(b.Slice(at, (int)len));
        at += (int)len;
        // Version 1 had no flags: its envelope controls come from the file, as the engine reads it.
        // Version 2 must carry them (the engine refuses a blob without).
        if (version >= 2 && b.Length - at < 12) return null;
        bool seed = version < 2 || (BinaryPrimitives.ReadUInt32LittleEndian(b[(at + 8)..]) & SeedFlag) != 0;
        return new SoundFontState(path, BinaryPrimitives.ReadInt32LittleEndian(b[at..]),
            BinaryPrimitives.ReadInt32LittleEndian(b[(at + 4)..]), p, seed);
    }
}
