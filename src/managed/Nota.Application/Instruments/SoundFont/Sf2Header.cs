// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Sf2Header — reads just enough of a SoundFont 2 file for the browser and the card's preset
// picker: the version, the bank name and the preset list. It seeks past the sample data by
// chunk size, so listing a 500 MB file reads a few kilobytes. The engine's reader
// (Sf2Reader.cpp) does the full validation when the file is played; this one refuses only
// what is plainly not a playable SF2 (specs/134 data-model.md § SoundFontFile).

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Nota.Application.SoundFont;

public enum Sf2Status { Playable, Unsupported, Invalid, Missing }

public sealed record Sf2Preset(string Name, int Bank, int Program)
{
    /// <summary>"000:001 Name" — how players usually list presets.</summary>
    public string Label => $"{Bank:000}:{Program:000} {Name}";
}

public sealed record Sf2Header(Sf2Status Status, string BankName, IReadOnlyList<Sf2Preset> Presets)
{
    private const int PhdrSize = 38;
    private static readonly Encoding Latin1 = Encoding.Latin1;

    public static Sf2Header Read(string path)
    {
        try
        {
            using var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096);
            return Read(f);
        }
        catch (FileNotFoundException) { return new(Sf2Status.Missing, "", []); }
        catch (DirectoryNotFoundException) { return new(Sf2Status.Missing, "", []); }
        catch (IOException) { return Invalid; }
        catch (UnauthorizedAccessException) { return Invalid; }
    }

    private static Sf2Header Invalid => new(Sf2Status.Invalid, "", []);

    public static Sf2Header Read(Stream s)
    {
        long size = s.Length;
        Span<byte> h = stackalloc byte[12];
        if (size < 12 || !ReadExact(s, 0, h)) return Invalid;
        if (!h[..4].SequenceEqual("RIFF"u8) || !h[8..12].SequenceEqual("sfbk"u8)) return Invalid;
        long riffEnd = Math.Min(size, 8 + (long)BitConverter.ToUInt32(h[4..8]));

        int major = 0;
        string bankName = "";
        byte[]? phdr = null;
        Span<byte> c = stackalloc byte[12], sh = stackalloc byte[8], v = stackalloc byte[2];
        for (long at = 12; at + 12 <= riffEnd;)
        {
            if (!ReadExact(s, at, c)) return Invalid;
            uint listSize = BitConverter.ToUInt32(c[4..8]);
            long listEnd = at + 8 + listSize;
            if (listEnd > size) return Invalid;
            if (c[..4].SequenceEqual("LIST"u8))
            {
                bool info = c[8..12].SequenceEqual("INFO"u8), pdta = c[8..12].SequenceEqual("pdta"u8);
                for (long sub = at + 12; (info || pdta) && sub + 8 <= listEnd;)
                {
                    if (!ReadExact(s, sub, sh)) return Invalid;
                    uint len = BitConverter.ToUInt32(sh[4..8]);
                    if (sub + 8 + len > listEnd) return Invalid;
                    if (info && sh[..4].SequenceEqual("ifil"u8) && len >= 4)
                    {
                        if (ReadExact(s, sub + 8, v)) major = BitConverter.ToUInt16(v);
                    }
                    else if (info && sh[..4].SequenceEqual("INAM"u8) && len is > 0 and < 4096)
                        bankName = Text(ReadBytes(s, sub + 8, (int)len));
                    else if (pdta && sh[..4].SequenceEqual("phdr"u8))
                    {
                        if (len % PhdrSize != 0 || len / PhdrSize < 2 || len > 64 * 1024 * 1024) return Invalid;
                        phdr = ReadBytes(s, sub + 8, (int)len);
                    }
                    sub += 8 + len + (len & 1);
                }
            }
            at = listEnd + (listSize & 1);
        }

        if (major >= 3) return new(Sf2Status.Unsupported, bankName, []);
        if (major != 2 || phdr is null) return Invalid;
        var presets = new List<Sf2Preset>();
        for (int i = 0; i + 1 < phdr.Length / PhdrSize; i++) // the last record is the "EOP" terminal
        {
            var r = phdr.AsSpan(i * PhdrSize, PhdrSize);
            presets.Add(new Sf2Preset(Text(r[..20]), BitConverter.ToUInt16(r[22..24]), BitConverter.ToUInt16(r[20..22])));
        }
        return new(Sf2Status.Playable, bankName,
            presets.OrderBy(p => p.Bank).ThenBy(p => p.Program).ToList());
    }

    private static string Text(ReadOnlySpan<byte> b)
    {
        int n = b.IndexOf((byte)0);
        return Latin1.GetString(n < 0 ? b : b[..n]).Trim();
    }

    private static bool ReadExact(Stream s, long at, Span<byte> into)
    {
        s.Position = at;
        return s.ReadAtLeast(into, into.Length, throwOnEndOfStream: false) == into.Length;
    }

    private static byte[] ReadBytes(Stream s, long at, int n)
    {
        var b = new byte[n];
        return ReadExact(s, at, b) ? b : [];
    }
}
