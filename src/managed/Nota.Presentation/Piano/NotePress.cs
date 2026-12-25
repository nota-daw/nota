// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Engine;

namespace Nota.Presentation.Piano;

/// <summary>
/// The notes as they were when a note drag began, which is what cancelling it puts back. Notes
/// reloaded during the drag (a recording take, an undo, another edit) become the new ground:
/// only the held notes go back to where they were, everything else stays as it was loaded.
/// </summary>
public sealed class NotePress
{
    private readonly List<MidiNote> _notes = new();
    private readonly List<int> _owners = new();
    private readonly HashSet<int> _added = new();   // notes the drag placed itself, by their index after the last reload

    public IReadOnlyList<MidiNote> Notes => _notes;
    public IReadOnlyList<int> Owners => _owners;

    public void Take(IReadOnlyList<MidiNote> notes, IReadOnlyList<int> owners)
    {
        _notes.Clear(); _notes.AddRange(notes);
        _owners.Clear(); _owners.AddRange(owners);
        _added.Clear();
    }

    // Before the first reload a note the drag placed comes after those of the press; a reload sorts it in.
    private bool IsAdded(int index) => index >= _notes.Count || _added.Contains(index);

    /// <summary>A drag's held notes taken off the note list for the length of a reload: as the drag
    /// shows them, and as they were at the press (null when the drag itself added one).</summary>
    public sealed record Lifted(HeldNotes Shown, HeldNotes? Start, IReadOnlyDictionary<int, (MidiNote Note, int Owner)> Preview);

    public Lifted Lift(IEnumerable<int> held, IReadOnlyList<MidiNote> notes, IReadOnlyList<int> owners, Func<MidiNote, int, NoteIdentity> keyOf)
    {
        var preview = held.Distinct().Where(i => i >= 0 && i < notes.Count).ToDictionary(i => i, i => (notes[i], owners[i]));
        return new Lifted(new HeldNotes(preview.Keys, i => keyOf(notes[i], owners[i])),
            !preview.Keys.Any(IsAdded) ? new HeldNotes(preview.Keys, i => keyOf(_notes[i], _owners[i])) : null, preview);
    }

    /// <summary>Takes the reloaded notes and puts the held ones back to their place at the press.
    /// <paramref name="slotNow"/> maps a clip slot from before the reload (−1 when it is gone) and
    /// <paramref name="shift"/> is how far the editor's beats moved. Returns old index to index now;
    /// null when a held note or its clip is gone, and then nothing is put back.</summary>
    public Dictionary<int, int>? Rebase(Lifted edit, IReadOnlyList<MidiNote> notes, IReadOnlyList<int> owners,
        Func<int, NoteIdentity> keyAt, Func<int, int> slotNow, double shift)
    {
        var (before, beforeOwners, added) = (_notes.ToArray(), _owners.ToArray(), edit.Preview.Keys.Where(IsAdded).ToHashSet());
        Take(notes, owners);
        // The engine holds what the drag last played, or the press when nothing was played yet.
        var now = edit.Shown.Find(notes.Count, keyAt) ?? edit.Start?.Find(notes.Count, keyAt);
        if (now is null || now.Keys.Any(i => slotNow(added.Contains(i) ? edit.Preview[i].Owner : beforeOwners[i]) < 0)) return null;
        foreach (var (old, index) in now.OrderByDescending(p => p.Value))
        {
            if (added.Contains(old)) { _notes.RemoveAt(index); _owners.RemoveAt(index); _added.Add(index); continue; }
            _notes[index] = before[old] with { StartBeat = before[old].StartBeat + shift };
            _owners[index] = slotNow(beforeOwners[old]);
        }
        return now;
    }

    /// <summary>Takes the reloaded notes and adds the held ones to them: the drag placed them, and
    /// the engine has not heard of them yet. Returns old index to index now; null when their clip
    /// is gone, and then nothing is added.</summary>
    public Dictionary<int, int>? Add(Lifted edit, List<MidiNote> notes, List<int> owners, Func<int, int> slotNow)
    {
        Take(notes, owners);
        if (edit.Preview.Values.Any(n => slotNow(n.Owner) < 0)) return null;
        var now = new Dictionary<int, int>();
        foreach (var (old, (note, owner)) in edit.Preview.OrderBy(n => n.Key))
        {
            now[old] = notes.Count;
            notes.Add(note);
            owners.Add(slotNow(owner));
        }
        return now;
    }
}
