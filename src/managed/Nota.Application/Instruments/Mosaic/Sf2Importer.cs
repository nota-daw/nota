// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// SF2 → a Nota Mosaic program (specs/138), the counterpart of SfzImporter. One SF2 preset
// becomes one program: a group per SF2 instrument, a zone per SF2 zone, and a file per SF2
// sample — "file <the .sf2> sf2=<sample index>", so Mosaic reads the samples straight out of
// the file, referenced, never copied (R2). Mosaic has one amp envelope per program, so the
// envelope (and low-pass cutoff) of the zone that plays key 60 at velocity 100 is offered as
// the program's, as SFZ import does; zones with another envelope, and what Mosaic doesn't play
// (modulators, LFOs, the modulation envelope, effects sends…), are counted in the report.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Nota.Application.Mosaic;

public static class Sf2Importer
{
    public static bool IsSf2(string path) => Path.GetExtension(path).Equals(".sf2", StringComparison.OrdinalIgnoreCase);

    /// <summary>Imports preset (<paramref name="bank"/>, <paramref name="program"/>) of <paramref name="path"/>;
    /// bank &lt; 0 takes the file's first preset (lowest bank, then program). <paramref name="toRef"/> turns the
    /// file's absolute path into the reference the program stores. Throws <see cref="InvalidDataException"/>
    /// (with a reason) for a file that isn't a playable SF2, and when the preset doesn't exist.</summary>
    public static SfzResult Import(string path, int bank = -1, int program = -1, Func<string, string>? toRef = null)
    {
        var data = Sf2Zones.Read(path);
        var real = data.Presets.Take(data.Presets.Count - 1).ToList(); // the last is the "EOP" terminal
        if (real.Count == 0) throw new InvalidDataException("the file has no presets");
        if (bank < 0)
        {
            var first = real.OrderBy(p => p.Bank).ThenBy(p => p.Program).First();
            (bank, program) = (first.Bank, first.Program);
        }
        var zones = Sf2Zones.Flatten(data, bank, program, out int skipped)
            ?? throw new InvalidDataException($"no preset {bank:000}:{program:000}");
        return Build(path, data, zones, skipped, bank, program, toRef);
    }

    /// <summary>The program reading its SF2 from <paramref name="path"/> instead (the file moved):
    /// the source and every sample ref that named the old file. Nothing else changes.</summary>
    public static MosaicProgram Relink(MosaicProgram program, string path)
    {
        var p = program.Clone();
        for (int i = 0; i < p.Files.Count; i++)
            if (p.Files[i] == program.SourceRef) p.Files[i] = path;
        p.SourceRef = path;
        return p;
    }

    /// <summary>The presets of a file in (bank, program) order, for the picker; empty when unreadable.</summary>
    public static IReadOnlyList<Nota.Application.SoundFont.Sf2Preset> Presets(string path) =>
        Nota.Application.SoundFont.Sf2Header.Read(path).Presets;

    private static SfzResult Build(string path, Sf2Data data, List<Sf2Zone> zones, int skipped, int bank, int program,
        Func<string, string>? toRef)
    {
        string fileRef = toRef?.Invoke(path) ?? path;
        var p = new MosaicProgram
        {
            Name = Path.GetFileNameWithoutExtension(path),
            SourceKind = "sf2", SourceRef = fileRef, SourcePreset = (bank, program),
        };
        var report = new SfzImportReport { File = path, Regions = zones.Count + skipped, Missing = skipped };
        var fileOf = new Dictionary<(int, long, long), int>();
        var groupOf = new Dictionary<int, int>();
        foreach (var z in zones)
        {
            var s = data.Samples[z.Sample];
            // Offsets may legally reach past the sample header into neighbouring data (Sf2Zones
            // keeps them inside the file's sample data): the buffer then takes those frames too.
            long pre = Math.Max(0, s.Start - z.Start), post = Math.Max(0, z.End - s.End);
            if (!fileOf.TryGetValue((z.Sample, pre, post), out int file))
                fileOf[(z.Sample, pre, post)] = file = p.AddFile(fileRef, z.Sample, pre, post);
            if (!groupOf.TryGetValue(z.Instrument, out int group))
            {
                groupOf[z.Instrument] = group = p.Groups.Count;
                p.Groups.Add(new MosaicGroup { Name = data.Instruments[z.Instrument].Name });
            }
            long origin = s.Start - pre, length = s.End + post - origin; // the frames of the buffer Mosaic reads
            bool loop = z.SampleMode is 1 or 3;
            long start = Math.Clamp(z.Start - origin, 0, length), end = Math.Clamp(z.End - origin, start, length);
            p.Zones.Add(new MosaicZone
            {
                File = file, Group = group, Root = Math.Clamp(z.RootKey, 0, 127),
                KeyLo = z.KeyLo, KeyHi = z.KeyHi, VelLo = z.VelLo, VelHi = z.VelHi,
                Tune = z.TuneCents, GainDb = -z.AttenCb * 0.04, Pan = z.Pan, // 0.4 × cB / 10: the EMU convention
                Start = start, End = end >= length ? -1 : end,
                LoopMode = loop ? 1 : 0,
                LoopStart = loop ? Math.Clamp(z.LoopStart - origin, 0, length) : -1,
                LoopEnd = loop ? Math.Clamp(z.LoopEnd - origin, 0, length) : -1,
                Excl = z.ExclusiveClass, OffBy = z.ExclusiveClass,
            });
            foreach (var fam in z.Ignored) report.Ignored[fam] = report.Ignored.GetValueOrDefault(fam) + 1;
        }
        report.Imported = p.Zones.Count;
        report.Groups = p.Groups.Count;
        if (zones.Count > 0) Envelope(zones, report);
        return new SfzResult(p, report);
    }

    // The program's envelope from the zone that plays key 60 at velocity 100 (else the first).
    private static void Envelope(List<Sf2Zone> zones, SfzImportReport report)
    {
        var rep = zones.FirstOrDefault(z => z.KeyLo <= 60 && z.KeyHi >= 60 && z.VelLo <= 100 && z.VelHi >= 100) ?? zones[0];
        report.Attack = Sf2Zones.Seconds(rep.AttackTc);
        // SF2 gives decay as the time a 100 dB fall would take; Mosaic's straight decay falls
        // from 1 to sustain at 1/decaySec, so scale by both the SF2 fall and Mosaic's span.
        double sustainCb = Math.Clamp(rep.SustainCb, 0, 1000);
        double sustain = Math.Pow(10.0, -rep.SustainCb / 200.0);
        report.Sustain = sustain;
        report.Decay = sustainCb <= 0 ? 0.0
            : Sf2Zones.Seconds(rep.DecayTc) * (sustainCb / 1000.0) / (1.0 - sustain);
        report.Release = Sf2Zones.Seconds(rep.ReleaseTc);
        report.FilterFixed = true;
        if (rep.FilterFc < 13500) report.CutoffHz = 8.176 * Math.Pow(2.0, rep.FilterFc / 1200.0);
        int other = zones.Count(z => z.AttackTc != rep.AttackTc || z.DecayTc != rep.DecayTc
            || z.SustainCb != rep.SustainCb || z.ReleaseTc != rep.ReleaseTc
            || z.DelayTc != rep.DelayTc || z.HoldTc != rep.HoldTc);
        if (other > 0) report.Ignored["otherEnvelope"] = other;
    }
}
