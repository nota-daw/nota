// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Engine;

namespace Nota.Presentation.Piano;

/// <summary>What a note is whatever its index: its clip, its place in the Arrangement and its content.</summary>
public readonly record struct NoteIdentity(int Track, int Clip, double Start, MidiNote Note)
{
    /// <summary>The key of <paramref name="note"/>, whose start counts from <paramref name="origin"/>.
    /// A take can move the origin, so the start is kept in Arrangement beats, rounded because the
    /// same place comes out of two sums.</summary>
    public static NoteIdentity Of(int track, int clip, double origin, MidiNote note)
        => new(track, clip, Math.Round(origin + note.StartBeat, 6), note with { StartBeat = 0 });
}

/// <summary>
/// The notes an expression stroke or an open menu was started on. A reload renumbers the notes
/// while it is under way; the edit then belongs to the same notes at their new indices, or to
/// none when one of them is gone or was changed meanwhile.
/// </summary>
public sealed class HeldNotes
{
    private readonly Dictionary<int, NoteIdentity> _keys;

    public HeldNotes(IEnumerable<int> indices, Func<int, NoteIdentity> keyAt)
        => _keys = indices.Distinct().ToDictionary(i => i, keyAt);

    /// <summary>Old index to index now, or null unless every note is still there.</summary>
    public Dictionary<int, int>? Find(int count, Func<int, NoteIdentity> keyAt)
        => NoteDragTargets.Remap(_keys.Keys, i => _keys[i], count, keyAt);

    /// <summary>Moves what is kept per note to the indices <see cref="Find"/> gave.</summary>
    public static void Renumber<T>(Dictionary<int, T> byNote, IReadOnlyDictionary<int, int> now)
    {
        var kept = byNote.Where(p => now.ContainsKey(p.Key)).ToArray();
        byNote.Clear();
        foreach (var (note, value) in kept) byNote[now[note]] = value;
    }
}
