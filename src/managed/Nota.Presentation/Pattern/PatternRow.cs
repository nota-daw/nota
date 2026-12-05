// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The rows a Pattern grid shows (specs/123). On a Drum Rack the rows are its pads, as before;
// on any other track they are the track's own rows (a pitch and a name), made the first time
// from the pitches already in the clip, or from the General MIDI drum notes on an empty clip.

using Nota.Application;
using Nota.Application.Localization;

namespace Nota.Presentation.Pattern;

/// <summary>One row of the grid. <see cref="Hue"/> is a track-colour slot index.</summary>
public sealed record PatternRow(int Pitch, string DefaultName, string? CustomName, int Hue, bool FromPad)
{
    public string Name => string.IsNullOrEmpty(CustomName) ? DefaultName : CustomName;
    public bool HasCustomName => !string.IsNullOrEmpty(CustomName);
}

/// <summary>A non-rack track's stored row: its pitch and an optional name.</summary>
public sealed record StoredRow(int Pitch, string? Name);

public static class PatternRows
{
    public const int MaxNameLength = 48;

    /// <summary>General MIDI drum notes for an empty clip: kick 36 … ride 51 (C2 … D#3 in Nota's naming).
    /// Names are looked up when the rows are made, so they follow the interface language.</summary>
    public static readonly IReadOnlyList<(int Pitch, Func<string> Name)> GmStarter = new (int, Func<string>)[]
    {
        (36, () => Loc.T("pattern.gm.kick")), (38, () => Loc.T("pattern.gm.snare")),
        (39, () => Loc.T("pattern.gm.clap")), (42, () => Loc.T("pattern.gm.closed_hat")),
        (45, () => Loc.T("pattern.gm.low_tom")), (46, () => Loc.T("pattern.gm.open_hat")),
        (49, () => Loc.T("pattern.gm.crash")), (51, () => Loc.T("pattern.gm.ride")),
    };

    private static readonly string[] Names = { "C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B" };

    /// <summary>Note name in the piano roll's convention (C4 = 60).</summary>
    public static string NoteName(int pitch) => $"{Names[((pitch % 12) + 12) % 12]}{pitch / 12 - 1}";

    /// <summary>Trim and cap a typed name; empty means "no custom name".</summary>
    public static string? CleanName(string? name)
    {
        var t = (name ?? "").Trim();
        if (t.Length == 0) return null;
        return t.Length > MaxNameLength ? t[..MaxNameLength] : t;
    }

    /// <summary>Rows from a Drum Rack's pads: one per trigger note (pads sharing it are joined),
    /// lowest first, each named by the pad unless the user renamed it here.</summary>
    public static List<PatternRow> FromPads(IReadOnlyList<DrumPad> pads, IReadOnlyDictionary<int, string> names)
    {
        var rows = new List<PatternRow>();
        var byNote = DrumPads.ByNote(pads);
        var seen = new HashSet<int>();
        foreach (var p in pads)
        {
            if (!seen.Add(p.Note)) continue;
            names.TryGetValue(p.Note, out var custom);
            rows.Add(new PatternRow(p.Note, byNote[p.Note], custom, p.Chain, FromPad: true));
        }
        return rows;
    }

    /// <summary>The first row set of a non-rack track: one row per pitch in the clip (low on
    /// top), or the GM starter set when the clip is empty.</summary>
    public static List<StoredRow> Seed(IReadOnlyList<NotaNote> notes)
    {
        var pitches = new SortedSet<int>();
        foreach (var n in notes) if (n.Pitch is >= 0 and <= 127) pitches.Add(n.Pitch);
        if (pitches.Count > 0) return pitches.Select(p => new StoredRow(p, null)).ToList();
        return GmStarter.Select(g => new StoredRow(g.Pitch, g.Name())).ToList();
    }

    /// <summary>Rows of a non-rack track, all in the track's colour.</summary>
    public static List<PatternRow> FromStored(IReadOnlyList<StoredRow> stored, int trackHue)
        => stored.Select(s => new PatternRow(s.Pitch, NoteName(s.Pitch), s.Name, trackHue, FromPad: false)).ToList();
}
