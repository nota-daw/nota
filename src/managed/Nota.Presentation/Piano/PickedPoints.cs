// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Collections;
using Nota.Engine;

namespace Nota.Presentation.Piano;

/// <summary>
/// The expression points picked to be moved together, by note and by place in the note's curve. A
/// pick is let go when its note is gone, another note has taken its index, or its curve gained or
/// lost points: an index would then name another point.
/// </summary>
public sealed class PickedPoints : IEnumerable<(int Note, int Idx)>
{
    private readonly HashSet<(int Note, int Idx)> _points = new();
    private readonly Dictionary<int, (int Pitch, double Start, (float Beat, float Value)[] Curve)> _of = new();

    public bool Contains((int Note, int Idx) point) => _points.Contains(point);

    /// <summary>Picks a point of <paramref name="note"/>, whose curve is <paramref name="curve"/>.</summary>
    public void Add((int Note, int Idx) point, MidiNote note, IEnumerable<(float Beat, float Value)> curve)
    {
        _points.Add(point);
        _of[point.Note] = (note.Pitch, note.StartBeat, curve.ToArray());
    }

    public void Clear() { _points.Clear(); _of.Clear(); }

    /// <summary>Lets go of the points that no longer name what was picked. True when any was.</summary>
    public bool DropStale(IReadOnlyList<MidiNote> notes, Func<int, IEnumerable<(float Beat, float Value)>> curveOf)
        => _points.RemoveWhere(p => p.Note >= notes.Count || !_of.TryGetValue(p.Note, out var of)
            || of.Pitch != notes[p.Note].Pitch || of.Start != notes[p.Note].StartBeat || !curveOf(p.Note).SequenceEqual(of.Curve)) > 0;

    /// <summary>Takes the picks out while the notes are reloaded; <see cref="PutBack"/> returns them.</summary>
    public PickedPoints Lift()
    {
        var lifted = new PickedPoints();
        lifted._points.UnionWith(_points);
        foreach (var (note, of) in _of) lifted._of[note] = of;
        Clear();
        return lifted;
    }

    /// <summary>Returns lifted picks to the notes' new indices.</summary>
    public void PutBack(PickedPoints lifted, IReadOnlyDictionary<int, int> now)
    {
        foreach (var (note, idx) in lifted)
        {
            if (!now.TryGetValue(note, out int index)) continue;
            _points.Add((index, idx));
            _of[index] = lifted._of[note];
        }
    }

    public IEnumerator<(int Note, int Idx)> GetEnumerator() => _points.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}
