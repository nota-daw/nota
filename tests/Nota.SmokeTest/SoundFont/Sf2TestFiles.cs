// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Writes small SoundFont 2 files for the SoundFont instrument's tests (specs/134), so no
// binary fixture is checked in. The C# twin of src/native/nota.engine/tests/devices/
// Sf2TestFiles.h: one looped sine sample (1 kHz at root key 83, 44.1 kHz, 16-bit) and the
// presets a test asks for, plus broken variants. Linked into Nota.UnitTests too.

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Nota.Tests.SoundFont;

/// <summary>A test instrument zone. Sample 1 is the right side when built stereo; Extra adds
/// generators (oper, amount) before the sample ID.</summary>
public sealed record Sf2Zone(int KeyLo = 0, int KeyHi = 127, int VelLo = 0, int VelHi = 127, int LoopMode = 1,
    int ReleaseTc = -3986, int AttenuationCb = 0, int Pan = 0, int ExclusiveClass = 0, int Sample = 0,
    IReadOnlyList<(int Oper, int Amount)>? Extra = null);

/// <summary>A test preset. PresetGens go on its one preset zone (added to every zone's values);
/// Global is the instrument's global zone (inherited by its zones).</summary>
public sealed record Sf2TestPreset(string Name, int Bank, int Program, IReadOnlyList<Sf2Zone>? Zones = null,
    IReadOnlyList<(int Oper, int Amount)>? PresetGens = null, IReadOnlyList<(int Oper, int Amount)>? Global = null);

public static class Sf2TestFiles
{
    public const int Rate = 44100, Frames = 44100, LoopStart = 441 * 10, LoopEnd = 441 * 90, RootKey = 83;

    public static byte[] Single() => Build([new("Sine", 0, 0)]);

    public static byte[] ThreePresets() => Build([new("Zero", 0, 0), new("One", 0, 1), new("Drums", 128, 0)]);

    public static byte[] Build(IReadOnlyList<Sf2TestPreset> presets, int versionMajor = 2, string bankName = "Nota test",
        bool stereo = false, int frames = Frames)
    {
        var phdr = new List<byte>(); var pbag = new List<byte>(); var pgen = new List<byte>();
        var inst = new List<byte>(); var ibag = new List<byte>(); var igen = new List<byte>();
        int pBags = 0, pGens = 0, iBags = 0, iGens = 0;
        for (int p = 0; p < presets.Count; p++)
        {
            Name20(phdr, presets[p].Name);
            U16(phdr, presets[p].Program); U16(phdr, presets[p].Bank); U16(phdr, pBags);
            U32(phdr, 0); U32(phdr, 0); U32(phdr, 0);
            U16(pbag, pGens); U16(pbag, 0);
            foreach (var (oper, amount) in presets[p].PresetGens ?? []) { Gen(pgen, oper, amount); pGens++; }
            Gen(pgen, 41, p);
            pBags++; pGens++;

            Name20(inst, presets[p].Name);
            U16(inst, iBags);
            if (presets[p].Global is { } global)
            {
                U16(ibag, iGens); U16(ibag, 0);
                foreach (var (oper, amount) in global) { Gen(igen, oper, amount); iGens++; }
                iBags++;
            }
            foreach (var z in presets[p].Zones ?? [new Sf2Zone()])
            {
                U16(ibag, iGens); U16(ibag, 0);
                Gen(igen, 43, z.KeyLo | (z.KeyHi << 8));
                Gen(igen, 44, z.VelLo | (z.VelHi << 8));
                Gen(igen, 17, z.Pan);
                Gen(igen, 38, z.ReleaseTc);
                Gen(igen, 48, z.AttenuationCb);
                Gen(igen, 54, z.LoopMode);
                Gen(igen, 57, z.ExclusiveClass);
                foreach (var (oper, amount) in z.Extra ?? []) { Gen(igen, oper, amount); iGens++; }
                Gen(igen, 53, z.Sample);
                iGens += 8; iBags++;
            }
        }
        Name20(phdr, "EOP");
        U16(phdr, 0); U16(phdr, 0); U16(phdr, pBags);
        U32(phdr, 0); U32(phdr, 0); U32(phdr, 0);
        U16(pbag, pGens); U16(pbag, 0);
        Gen(pgen, 0, 0);
        Name20(inst, "EOI");
        U16(inst, iBags);
        U16(ibag, iGens); U16(ibag, 0);
        Gen(igen, 0, 0);

        var shdr = new List<byte>();
        void Sample(string name, int link, int type)
        {
            Name20(shdr, name);
            U32(shdr, 0); U32(shdr, frames); U32(shdr, LoopStart); U32(shdr, LoopEnd); U32(shdr, Rate);
            shdr.Add(RootKey); shdr.Add(0); U16(shdr, link); U16(shdr, type);
        }
        if (stereo) { Sample("Sine L", 1, 4); Sample("Sine R", 0, 2); } // leftSample, rightSample
        else Sample("Sine", 0, 1);
        Name20(shdr, "EOS");
        shdr.AddRange(new byte[26]);

        var smpl = new List<byte>((frames + 46) * 2);
        for (int i = 0; i < frames + 46; i++)
            U16(smpl, i < frames ? (short)Math.Round(Math.Sin(2 * Math.PI * 1000.0 * i / Rate) * 16000.0) : 0);

        var ifil = new List<byte>(); U16(ifil, versionMajor); U16(ifil, 1);
        var inam = new List<byte>(Encoding.ASCII.GetBytes(bankName)) { 0 };

        var body = new List<byte>(Encoding.ASCII.GetBytes("sfbk"));
        body.AddRange(List("INFO", Chunk("ifil", ifil), Chunk("INAM", inam)));
        body.AddRange(List("sdta", Chunk("smpl", smpl)));
        body.AddRange(List("pdta", Chunk("phdr", phdr), Chunk("pbag", pbag), Chunk("pmod", new byte[10]),
            Chunk("pgen", pgen), Chunk("inst", inst), Chunk("ibag", ibag), Chunk("imod", new byte[10]),
            Chunk("igen", igen), Chunk("shdr", shdr)));
        return Chunk("RIFF", body);
    }

    // ---- broken variants ------------------------------------------------------------------
    public static byte[] WrongMagic()
    {
        var b = Single();
        Encoding.ASCII.GetBytes("WAVE").CopyTo(b, 8);
        return b;
    }
    public static byte[] Truncated() => Single()[..(Single().Length / 2)];
    public static byte[] Sf3() => Build([new("Sine", 0, 0)], versionMajor: 3);
    /// <summary>A phdr chunk whose size isn't a multiple of 38.</summary>
    public static byte[] BadPhdrSize()
    {
        var b = Single();
        int at = IndexOf(b, "phdr"u8);
        uint len = BitConverter.ToUInt32(b, at + 4);
        BitConverter.GetBytes(len - 2).CopyTo(b, at + 4);
        return b;
    }

    public static string Write(string folder, string name, byte[] bytes)
    {
        Directory.CreateDirectory(folder);
        string p = Path.Combine(folder, name);
        File.WriteAllBytes(p, bytes);
        return p;
    }

    // ---- RIFF helpers -----------------------------------------------------------------------
    private static void U16(List<byte> b, int v) { b.Add((byte)v); b.Add((byte)(v >> 8)); }
    private static void U32(List<byte> b, uint v) { U16(b, (int)(v & 0xffff)); U16(b, (int)(v >> 16)); }
    private static void U32(List<byte> b, int v) => U32(b, (uint)v);
    private static void Gen(List<byte> b, int oper, int amount) { U16(b, oper); U16(b, amount); }
    private static void Name20(List<byte> b, string s)
    {
        for (int i = 0; i < 20; i++) b.Add(i < s.Length ? (byte)s[i] : (byte)0);
    }
    private static byte[] Chunk(string id, IReadOnlyCollection<byte> data)
    {
        var b = new List<byte>(Encoding.ASCII.GetBytes(id));
        U32(b, data.Count);
        b.AddRange(data);
        if ((data.Count & 1) != 0) b.Add(0);
        return [.. b];
    }
    private static byte[] List(string type, params byte[][] chunks)
    {
        var d = new List<byte>(Encoding.ASCII.GetBytes(type));
        foreach (var c in chunks) d.AddRange(c);
        return Chunk("LIST", d);
    }
    private static int IndexOf(byte[] b, ReadOnlySpan<byte> id) => b.AsSpan().IndexOf(id);
}
