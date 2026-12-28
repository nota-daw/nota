// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.Presentation.Piano;

/// <summary>
/// Which notes a Piano Roll note drag addresses once the note list changes under it. A Move,
/// Resize, Place, Velocity, Stretch or Duplicate drag keeps the note indices it took at the
/// press. A reload that brings a different number of notes (the engine merged two, an edit
/// landed meanwhile) or a delete leaves them addressing other notes, or none (#617): such a drag
/// ends rather than index past the list, and <see cref="NotePress"/> says what goes back. A
/// recording take that only renumbers the notes keeps a value drag going on the notes it held.
/// </summary>
public sealed class NoteDragTargets
{
    private bool _stale;

    /// <summary>A reload replaced the notes. A drag whose indices count on the note count at
    /// the press is stale when that count changed.</summary>
    public void Reloaded(bool countsOnPress, int noteCount, int pressCount)
    {
        if (countsOnPress && noteCount != pressCount) _stale = true;
    }

    /// <summary>True when an index drag must be dropped: a reload marked it stale, or its
    /// indices no longer fit the notes. Either way the mark is cleared.</summary>
    public bool Drops(bool indexDrag, int noteCount, int ownerCount, int primary,
        IEnumerable<int> indices, int pressCount)
    {
        bool drop = indexDrag && (_stale || !Fit(noteCount, ownerCount, primary, indices, pressCount));
        _stale = false;
        return drop;
    }

    /// <summary>True when the primary note and every held index address both the notes now
    /// and the notes as they were at the press.</summary>
    public static bool Fit(int noteCount, int ownerCount, int primary, IEnumerable<int> indices, int pressCount)
    {
        if (ownerCount != noteCount || primary < 0 || primary >= noteCount) return false;
        foreach (int i in indices)
            if (i < 0 || i >= noteCount || i >= pressCount) return false;
        return true;
    }

    /// <summary>Matches each held index, once and in index order, to the first index now whose
    /// key equals its own: old index to new. Null when any held note has no match. A take can
    /// insert notes before the selection or renumber owner slots, so the preview and the next
    /// pointer move must target the same notes.</summary>
    public static Dictionary<int, int>? Remap<TKey>(IEnumerable<int> held, Func<int, TKey> keyOfHeld,
        int count, Func<int, TKey> keyAt) where TKey : notnull
    {
        var targets = new Dictionary<TKey, Queue<int>>();
        int wanted = 0;
        foreach (int oldIndex in held.Order())
        {
            var key = keyOfHeld(oldIndex);
            if (!targets.TryGetValue(key, out var indices)) targets[key] = indices = new();
            indices.Enqueue(oldIndex);
            wanted++;
        }
        var remapped = new Dictionary<int, int>();
        for (int i = 0; i < count && remapped.Count < wanted; i++)
        {
            if (targets.TryGetValue(keyAt(i), out var indices) && indices.TryDequeue(out int oldIndex))
                remapped.Add(oldIndex, i);
        }
        return remapped.Count == wanted ? remapped : null;
    }
}
