// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The rows a Pattern grid shows (specs/123). On a Drum Rack the rows are its pads, as before;
// on any other track they are the track's own rows (a pitch and a name), made the first time
// from the pitches already in the clip, or from the General MIDI drum notes on an empty clip.

using Nota.Engine;
using Nota.Application;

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

    /// <summary>An empty clip on a non-rack track starts on one chromatic octave, C2–B2 (36–47).</summary>
    public const int DefaultLow = 36, DefaultHigh = 47;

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

    /// <summary>The first row set of a non-rack track, low on top: every semitone of the octaves
    /// the clip's notes span, or C2–B2 when the clip is empty. No names: rows read as notes.</summary>
    public static List<StoredRow> Seed(IReadOnlyList<MidiNote> notes)
    {
        var pitches = new SortedSet<int>();
        foreach (var n in notes) if (n.Pitch is >= 0 and <= 127) pitches.Add(n.Pitch);
        // Whole chromatic octaves around the clip's notes (an empty clip: C2–B2), so the grid
        // reads like a keyboard; a scale then folds it to the notes it holds.
        int lo = DefaultLow, hi = DefaultHigh;
        if (pitches.Count > 0) { lo = pitches.Min / 12 * 12; hi = Math.Min(127, pitches.Max / 12 * 12 + 11); }
        var rows = new List<StoredRow>(hi - lo + 1);
        for (int p = lo; p <= hi; p++) rows.Add(new StoredRow(p, null));
        return rows;
    }

    /// <summary>Rows of a non-rack track, all in the track's colour.</summary>
    public static List<PatternRow> FromStored(IReadOnlyList<StoredRow> stored, int trackHue)
        => stored.Select(s => new PatternRow(s.Pitch, NoteName(s.Pitch), s.Name, trackHue, FromPad: false)).ToList();
}
