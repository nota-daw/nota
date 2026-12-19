// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Sf2Zones — flattens one SF2 preset into the zones Nota Mosaic plays (specs/138 R1, R4).
// It reads the file's preset data ("pdta": phdr/pbag/pgen/inst/ibag/igen/shdr) by seeking past
// the samples, then applies the SF2 inheritance rules (SoundFont 2.04 § 9.4): an instrument
// zone's value comes from the zone, else the instrument's global zone, else the default; the
// preset level then *adds* its zone (else global zone) value to most generators, and key /
// velocity ranges intersect. Generators that only make sense on samples are ignored at the
// preset level, as the format requires. A port of PR #1307's SoundFontRegions.cpp.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Nota.Application.Mosaic;

/// <summary>A sample header from "shdr" (frames are into the file's sample data).</summary>
public sealed record Sf2Sample(string Name, long Start, long End, long LoopStart, long LoopEnd, int Rate,
    int OriginalPitch, int PitchCorrection, int Type);

/// <summary>One playable SF2 zone of a preset, every generator resolved.</summary>
public sealed class Sf2Zone
{
    public int KeyLo, KeyHi = 127, VelLo, VelHi = 127, Instrument, Sample = -1;
    public long Start, End, LoopStart, LoopEnd;     // frames into the file's sample data
    public int SampleMode, RootKey = 60, ExclusiveClass;
    public double TuneCents, AttenCb, Pan;           // pan −1 … +1
    public int ScaleTuning = 100;
    public int DelayTc = -12000, AttackTc = -12000, HoldTc = -12000, DecayTc = -12000, ReleaseTc = -12000, SustainCb;
    public int FilterFc = 13500;                     // absolute cents
    /// <summary>Ignored generator families this zone carries ("vibLfo", "modEnv", …).</summary>
    public HashSet<string> Ignored = new(StringComparer.Ordinal);
}

/// <summary>The preset data of a file: enough to list presets and flatten any of them.</summary>
public sealed class Sf2Data
{
    public required int VersionMajor { get; init; }
    public required List<(string Name, int Program, int Bank, int Bag)> Presets { get; init; }
    public required List<int> PresetBags { get; init; }
    public required List<(int Oper, int Amount)> PresetGens { get; init; }
    public required List<int> PresetMods { get; init; }
    public required List<(string Name, int Bag)> Instruments { get; init; }
    public required List<int> InstBags { get; init; }
    public required List<(int Oper, int Amount)> InstGens { get; init; }
    public required List<int> InstMods { get; init; }
    public required List<Sf2Sample> Samples { get; init; }
    public long SampleFrames { get; init; }
}

public static class Sf2Zones
{
    // SF2 generator numbers (SoundFont 2.04 § 8.1.2).
    public const int StartOffset = 0, EndOffset = 1, LoopStartOffset = 2, LoopEndOffset = 3, StartCoarse = 4,
        FilterFc = 8, EndCoarse = 12, Pan = 17, DelayVol = 33, AttackVol = 34, HoldVol = 35, DecayVol = 36,
        SustainVol = 37, ReleaseVol = 38, KeyToHold = 39, KeyToDecay = 40, InstrumentGen = 41, KeyRange = 43,
        VelRange = 44, LoopStartCoarse = 45, Keynum = 46, Velocity = 47, Attenuation = 48, LoopEndCoarse = 50,
        CoarseTune = 51, FineTune = 52, SampleId = 53, SampleModes = 54, ScaleTuningGen = 56, ExclusiveClassGen = 57,
        RootKeyGen = 58, Count = 61;

    /// <summary>Reads the preset data of <paramref name="path"/>; throws <see cref="InvalidDataException"/>
    /// with a reason when it isn't a playable SF2.</summary>
    public static Sf2Data Read(string path)
    {
        using var s = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096);
        return Read(s);
    }

    public static Sf2Data Read(Stream s)
    {
        var r = new BinaryReader(s);
        if (s.Length < 12 || Tag(r, 0) != "RIFF" || Tag(r, 8) != "sfbk") throw new InvalidDataException("not an SF2 file");
        long riffEnd = Math.Min(s.Length, 8 + (long)U32(r, 4));
        var chunks = new Dictionary<string, (long At, long Len)>(StringComparer.Ordinal);
        int major = 0;
        for (long at = 12; at + 12 <= riffEnd;)
        {
            long len = U32(r, at + 4), end = at + 8 + len;
            if (end > s.Length) throw new InvalidDataException("truncated");
            if (Tag(r, at) == "LIST")
                for (long sub = at + 12; sub + 8 <= end;)
                {
                    long n = U32(r, sub + 4);
                    if (sub + 8 + n > end) throw new InvalidDataException("truncated");
                    chunks[Tag(r, sub)] = (sub + 8, n);
                    sub += 8 + n + (n & 1);
                }
            at = end + (len & 1);
        }
        if (chunks.TryGetValue("ifil", out var ifil) && ifil.Len >= 2) { s.Position = ifil.At; major = r.ReadUInt16(); }
        if (major >= 3) throw new InvalidDataException("SF3 (compressed samples) is not supported");
        byte[] Blob(string id, int rec, int min)
        {
            if (!chunks.TryGetValue(id, out var c) || c.Len % rec != 0 || c.Len / rec < min || c.Len > 256L << 20)
                throw new InvalidDataException($"bad {id} chunk");
            s.Position = c.At;
            return r.ReadBytes((int)c.Len);
        }
        var phdr = Blob("phdr", 38, 2); var pbag = Blob("pbag", 4, 1); var pgen = Blob("pgen", 4, 1);
        var inst = Blob("inst", 22, 2); var ibag = Blob("ibag", 4, 1); var igen = Blob("igen", 4, 1);
        var shdr = Blob("shdr", 46, 2);
        long frames = chunks.TryGetValue("smpl", out var smpl) ? smpl.Len / 2 : throw new InvalidDataException("no sample data");
        var data = new Sf2Data
        {
            VersionMajor = major,
            Presets = Recs(phdr, 38).Select(b => (Text(b[..20]), (int)U16(b, 20), (int)U16(b, 22), (int)U16(b, 24))).ToList(),
            PresetBags = Recs(pbag, 4).Select(b => (int)U16(b, 0)).ToList(),
            PresetMods = Recs(pbag, 4).Select(b => (int)U16(b, 2)).ToList(),
            PresetGens = Recs(pgen, 4).Select(b => ((int)U16(b, 0), (int)U16(b, 2))).ToList(),
            Instruments = Recs(inst, 22).Select(b => (Text(b[..20]), (int)U16(b, 20))).ToList(),
            InstBags = Recs(ibag, 4).Select(b => (int)U16(b, 0)).ToList(),
            InstMods = Recs(ibag, 4).Select(b => (int)U16(b, 2)).ToList(),
            InstGens = Recs(igen, 4).Select(b => ((int)U16(b, 0), (int)U16(b, 2))).ToList(),
            Samples = Recs(shdr, 46).Select(b => new Sf2Sample(Text(b[..20]), U32(b, 20), U32(b, 24), U32(b, 28), U32(b, 32),
                (int)U32(b, 36), b[40], (sbyte)b[41], U16(b, 44))).ToList(),
            SampleFrames = frames,
        };
        if (!Ordered(data.Presets.Select(p => p.Bag), data.PresetBags.Count) || !Ordered(data.PresetBags, data.PresetGens.Count + 1)
            || !Ordered(data.Instruments.Select(i => i.Bag), data.InstBags.Count) || !Ordered(data.InstBags, data.InstGens.Count + 1))
            throw new InvalidDataException("inconsistent zone indices");
        return data;
    }

    /// <summary>The zones of preset (bank, program), or null when the file has no such preset.
    /// Zones whose sample is missing, a ROM sample, or too short are left out and counted.</summary>
    public static List<Sf2Zone>? Flatten(Sf2Data f, int bank, int program, out int skipped)
    {
        skipped = 0;
        int pi = f.Presets.FindIndex(p => p.Bank == bank && p.Program == program);
        if (pi < 0 || pi + 1 >= f.Presets.Count) return null;
        var outZones = new List<Sf2Zone>();
        var none = new Gens();
        int pFirst = f.Presets[pi].Bag, pLast = f.Presets[pi + 1].Bag;
        var pGlobal = none;
        if (pLast > pFirst && !EndsWith(f.PresetBags, f.PresetGens, pFirst, InstrumentGen))
            pGlobal = ZoneGens(f.PresetBags, f.PresetGens, f.PresetMods, pFirst++, none);
        for (int pz = pFirst; pz < pLast; pz++)
        {
            if (!EndsWith(f.PresetBags, f.PresetGens, pz, InstrumentGen)) continue;
            var pg = ZoneGens(f.PresetBags, f.PresetGens, f.PresetMods, pz, pGlobal);
            int pKey = pg.Set[KeyRange] ? pg.V[KeyRange] : 127 << 8, pVel = pg.Set[VelRange] ? pg.V[VelRange] : 127 << 8;
            int ii = pg.V[InstrumentGen];
            if (ii < 0 || ii + 1 >= f.Instruments.Count) continue;
            int iFirst = f.Instruments[ii].Bag, iLast = f.Instruments[ii + 1].Bag;
            var iGlobal = Gens.Defaults();
            if (iLast > iFirst && !EndsWith(f.InstBags, f.InstGens, iFirst, SampleId))
                iGlobal = ZoneGens(f.InstBags, f.InstGens, f.InstMods, iFirst++, Gens.Defaults());
            for (int iz = iFirst; iz < iLast; iz++)
            {
                if (!EndsWith(f.InstBags, f.InstGens, iz, SampleId)) continue;
                var ig = ZoneGens(f.InstBags, f.InstGens, f.InstMods, iz, iGlobal);
                int kLo = Math.Max(pKey & 0xff, ig.V[KeyRange] & 0xff), kHi = Math.Min(Math.Min(pKey >> 8 & 0xff, ig.V[KeyRange] >> 8 & 0xff), 127);
                int vLo = Math.Max(pVel & 0xff, ig.V[VelRange] & 0xff), vHi = Math.Min(Math.Min(pVel >> 8 & 0xff, ig.V[VelRange] >> 8 & 0xff), 127);
                if (kLo > kHi || vLo > vHi) continue;
                if (Zone(f, ig, pg, ii) is { } z) { z.KeyLo = kLo; z.KeyHi = kHi; z.VelLo = vLo; z.VelHi = vHi; outZones.Add(z); }
                else skipped++;
            }
        }
        return outZones;
    }

    private static Sf2Zone? Zone(Sf2Data f, Gens ig, Gens pg, int instrument)
    {
        int sid = ig.V[SampleId];
        if (sid < 0 || sid + 1 >= f.Samples.Count) return null;
        var s = f.Samples[sid];
        if ((s.Type & 0x8000) != 0 || (s.Type & 0x10) != 0) return null; // ROM / compressed
        int Add(int g) => ig.V[g] + (pg.Set[g] ? pg.V[g] : 0);
        var z = new Sf2Zone { Instrument = instrument, Sample = sid };
        z.Start = Math.Clamp(s.Start + ig.V[StartOffset] + 32768L * ig.V[StartCoarse], 0, Math.Max(0, f.SampleFrames - 1));
        z.End = Math.Clamp(s.End + ig.V[EndOffset] + 32768L * ig.V[EndCoarse], z.Start, f.SampleFrames);
        if (z.End - z.Start < 4) return null;
        z.LoopStart = s.LoopStart + ig.V[LoopStartOffset] + 32768L * ig.V[LoopStartCoarse];
        z.LoopEnd = s.LoopEnd + ig.V[LoopEndOffset] + 32768L * ig.V[LoopEndCoarse];
        z.SampleMode = ig.V[SampleModes] & 3;
        if (z.SampleMode is 1 or 3 && !(z.LoopStart >= z.Start && z.LoopEnd <= z.End && z.LoopEnd - z.LoopStart >= 2))
            z.SampleMode = 0; // junk loop points on an unlooped sample
        z.RootKey = ig.V[RootKeyGen] >= 0 ? ig.V[RootKeyGen] : s.OriginalPitch <= 127 ? s.OriginalPitch : 60;
        z.TuneCents = Math.Clamp(Add(CoarseTune), -120, 120) * 100 + Math.Clamp(Add(FineTune), -99, 99) + s.PitchCorrection;
        z.ScaleTuning = Math.Clamp(Add(ScaleTuningGen), 0, 1200);
        z.AttenCb = Math.Clamp(Add(Attenuation), 0, 1440);
        z.Pan = Math.Clamp(Add(Pan), -500, 500) / 500.0;
        if (!ig.Set[Pan] && !pg.Set[Pan]) z.Pan = (s.Type & 4) != 0 ? -1 : (s.Type & 2) != 0 ? 1 : z.Pan; // a stereo side
        z.ExclusiveClass = ig.V[ExclusiveClassGen];
        z.DelayTc = Add(DelayVol); z.AttackTc = Add(AttackVol); z.HoldTc = Add(HoldVol);
        z.DecayTc = Add(DecayVol); z.ReleaseTc = Add(ReleaseVol); z.SustainCb = Math.Clamp(Add(SustainVol), 0, 1440);
        z.FilterFc = Math.Clamp(Add(FilterFc), 1500, 13500);
        foreach (var g in new[] { ig, pg }) z.Ignored.UnionWith(g.Ignored);
        if (ig.V[KeyToHold] != 0 || ig.V[KeyToDecay] != 0 || pg.V[KeyToHold] != 0 || pg.V[KeyToDecay] != 0) z.Ignored.Add("keynumTo*");
        if (ig.V[Keynum] >= 0 || ig.V[Velocity] >= 0) z.Ignored.Add("fixed key/velocity");
        if (z.ScaleTuning != 100) z.Ignored.Add("scaleTuning");
        if (z.SampleMode == 3) z.Ignored.Add("releaseLoop");
        if (z.DelayTc > -12000 || z.HoldTc > -12000) z.Ignored.Add("delay / hold");
        return z;
    }

    public static double Seconds(int timecents) => Math.Pow(2.0, Math.Clamp(timecents, -12000, 8000) / 1200.0);

    // ---- generator sets ------------------------------------------------------------------------
    private sealed class Gens
    {
        public readonly int[] V = new int[Count];
        public readonly bool[] Set = new bool[Count];
        public readonly HashSet<string> Ignored = new(StringComparer.Ordinal);

        public static Gens Defaults()
        {
            var d = new Gens();
            foreach (var t in new[] { DelayVol, AttackVol, HoldVol, DecayVol, ReleaseVol }) d.V[t] = -12000;
            d.V[KeyRange] = d.V[VelRange] = 127 << 8;
            d.V[ScaleTuningGen] = 100;
            d.V[FilterFc] = 13500;
            d.V[RootKeyGen] = d.V[Keynum] = d.V[Velocity] = -1;
            return d;
        }

        public Gens Copy()
        {
            var g = new Gens();
            Array.Copy(V, g.V, Count); Array.Copy(Set, g.Set, Count); g.Ignored.UnionWith(Ignored);
            return g;
        }

        public void Apply(int oper, int amount)
        {
            if (oper is < 0 or >= Count) return;
            bool raw = oper is KeyRange or VelRange or InstrumentGen or SampleId; // unsigned
            V[oper] = raw ? amount : (short)amount;
            Set[oper] = true;
            if (Family(oper) is { } fam) Ignored.Add(fam);
        }
    }

    // What Mosaic doesn't play, by family (FR-003). FilterFc is used (cutoff); resonance isn't.
    private static string? Family(int g) => g switch
    {
        5 or 6 or 7 or 10 or 11 or 13 or 25 or 26 or 27 or 28 or 29 or 30 or 31 or 32 => "modEnv / modLfo",
        9 => "filterQ",
        21 or 22 or 23 or 24 => "vibLfo",
        15 or 16 => "effects",
        _ => null,
    };

    private static Gens ZoneGens(List<int> bags, List<(int Oper, int Amount)> gens, List<int> mods, int z, Gens baseGens)
    {
        var g = baseGens.Copy();
        for (int k = bags[z]; k < bags[z + 1] && k < gens.Count; k++) g.Apply(gens[k].Oper, gens[k].Amount);
        if (z + 1 < mods.Count && mods[z + 1] > mods[z]) g.Ignored.Add("modulators");
        return g;
    }

    private static bool EndsWith(List<int> bags, List<(int Oper, int Amount)> gens, int z, int terminal)
    {
        int a = bags[z], b = bags[z + 1];
        return b > a && b <= gens.Count && gens[b - 1].Oper == terminal;
    }

    private static bool Ordered(IEnumerable<int> idx, int limit)
    {
        int prev = 0;
        foreach (int i in idx) { if (i < prev || i >= limit) return false; prev = i; }
        return true;
    }

    // ---- bytes ---------------------------------------------------------------------------------
    private static IEnumerable<byte[]> Recs(byte[] b, int size)
    {
        for (int i = 0; i + size <= b.Length; i += size) yield return b[i..(i + size)];
    }
    private static ushort U16(byte[] b, int at) => BitConverter.ToUInt16(b, at);
    private static uint U32(byte[] b, int at) => BitConverter.ToUInt32(b, at);
    private static uint U32(BinaryReader r, long at) { r.BaseStream.Position = at; return r.ReadUInt32(); }
    private static string Tag(BinaryReader r, long at) { r.BaseStream.Position = at; return System.Text.Encoding.ASCII.GetString(r.ReadBytes(4)); }
    private static string Text(byte[] b)
    {
        int n = Array.IndexOf(b, (byte)0);
        return System.Text.Encoding.Latin1.GetString(b, 0, n < 0 ? b.Length : n).Trim();
    }
}
