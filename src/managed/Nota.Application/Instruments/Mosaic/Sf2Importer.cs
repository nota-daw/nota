// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// SF2 → a Nota Mosaic program (specs/138), backed by the single native SF2 parser
// (Sf2Reader.cpp / Sf2Inspect.cpp). This class only maps the native flattened preset records
// onto MosaicProgram (applying toRef) and SfzImportReport.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Nota.Application.SoundFont;
using Nota.Engine;

namespace Nota.Application.Mosaic;

public static class Sf2Importer
{
    public static bool IsSf2(string path) => Path.GetExtension(path).Equals(".sf2", StringComparison.OrdinalIgnoreCase);

    public static double Seconds(int timecents) => Math.Pow(2.0, Math.Clamp(timecents, -12000, 8000) / 1200.0);

    /// <summary>Imports preset (<paramref name="bank"/>, <paramref name="program"/>) of <paramref name="path"/>;
    /// pass <paramref name="presetIndex"/> &gt;= 0 to target an exact phdr entry (disambiguates duplicate
    /// bank:program entries); bank &lt; 0 takes the file's lowest (bank, program) preset.
    /// Throws <see cref="InvalidDataException"/> (with a reason) for a file that isn't a playable SF2,
    /// and when the preset doesn't exist.</summary>
    public static SfzResult Import(string path, int bank = -1, int program = -1, Func<string, string>? toRef = null,
        int presetIndex = -1)
    {
        string text = Sf2Native.ImportPreset(path, bank, program, presetIndex);
        if (string.IsNullOrEmpty(text)) throw new InvalidDataException("not an SF2 file");
        return Parse(path, text, toRef);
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
    public static IReadOnlyList<Sf2Preset> Presets(string path) => Sf2Header.Read(path).Presets;

    private static SfzResult Parse(string path, string text, Func<string, string>? toRef)
    {
        string fileRef = toRef?.Invoke(path) ?? path;
        var p = new MosaicProgram { Name = Path.GetFileNameWithoutExtension(path), SourceKind = "sf2", SourceRef = fileRef };
        var report = new SfzImportReport { File = path, FilterFixed = true };
        var inv = CultureInfo.InvariantCulture;

        foreach (var raw in text.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            if (raw.StartsWith("error ", StringComparison.Ordinal))
            {
                var parts = raw.AsSpan(6).ToString().Split('\t', 2);
                string kind = parts[0];
                string msg = parts.Length > 1 ? Unescape(parts[1]) : kind;
                if (kind == "missing") throw new FileNotFoundException(msg, path);
                throw new InvalidDataException(msg);
            }
            if (raw.StartsWith("meta ", StringComparison.Ordinal))
            {
                var t = raw.AsSpan(5).ToString().Split('\t');
                p.SourcePreset = (int.Parse(t[0], inv), int.Parse(t[1], inv));
                if (t.Length >= 5 && int.TryParse(t[4], NumberStyles.Integer, inv, out int pidx) && pidx >= 0)
                    p.SourcePresetIndex = pidx;
                report.Missing = int.Parse(t[2], inv);
                report.Regions = int.Parse(t[3], inv);
            }
            else if (raw.StartsWith("env ", StringComparison.Ordinal))
            {
                var t = raw.AsSpan(4).ToString().Split('\t');
                report.Attack = double.Parse(t[0], inv);
                report.Decay = double.Parse(t[1], inv);
                report.Sustain = double.Parse(t[2], inv);
                report.Release = double.Parse(t[3], inv);
                double cutoff = double.Parse(t[4], inv);
                report.CutoffHz = cutoff >= 0 ? cutoff : null;
            }
            else if (raw.StartsWith("ignored ", StringComparison.Ordinal))
            {
                var t = raw.AsSpan(8).ToString().Split('\t', 2);
                report.Ignored[Unescape(t[0])] = int.Parse(t[1], inv);
            }
            else if (raw.StartsWith("group ", StringComparison.Ordinal))
            {
                p.Groups.Add(new MosaicGroup { Name = Unescape(raw.AsSpan(6).ToString()) });
            }
            else if (raw.StartsWith("file ", StringComparison.Ordinal))
            {
                var t = raw.AsSpan(5).ToString().Split('\t');
                p.AddFile(fileRef, int.Parse(t[0], inv), long.Parse(t[1], inv), long.Parse(t[2], inv));
            }
            else if (raw.StartsWith("zone ", StringComparison.Ordinal))
            {
                var t = raw.AsSpan(5).ToString().Split('\t');
                p.Zones.Add(new MosaicZone
                {
                    File = int.Parse(t[0], inv), Group = int.Parse(t[1], inv), Root = int.Parse(t[2], inv),
                    KeyLo = int.Parse(t[3], inv), KeyHi = int.Parse(t[4], inv),
                    VelLo = int.Parse(t[5], inv), VelHi = int.Parse(t[6], inv),
                    Tune = double.Parse(t[7], inv), GainDb = double.Parse(t[8], inv), Pan = double.Parse(t[9], inv),
                    Start = long.Parse(t[10], inv), End = long.Parse(t[11], inv), LoopMode = int.Parse(t[12], inv),
                    LoopStart = long.Parse(t[13], inv), LoopEnd = long.Parse(t[14], inv),
                    Excl = int.Parse(t[15], inv), OffBy = int.Parse(t[16], inv),
                });
            }
        }
        report.Imported = p.Zones.Count;
        report.Groups = p.Groups.Count;
        p.ImportReport = report;
        return new SfzResult(p, report);
    }

    private static string Unescape(string s) => s.IndexOf('%') < 0 ? s : Uri.UnescapeDataString(s);
}
