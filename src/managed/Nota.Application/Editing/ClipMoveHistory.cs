// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.Collections.Generic;
using System.Linq;

namespace Nota.Application.Editing;

/// <summary>The clip starts of these tracks, by index.</summary>
public delegate IReadOnlyDictionary<int, IReadOnlyList<double>> StartsOf(IEnumerable<int> tracks);

/// <summary>
/// The recent moves that re-indexed clips, so an undo or a redo can take the open editors along. One step
/// can hold several of them: a request to the Assistant is one step however many tools it calls.
/// </summary>
public sealed class ClipMoveHistory
{
    private const int Kept = 64;
    private readonly List<(ClipBlockMove Move, ulong Edit)> _moves = [];   // oldest first
    private int _done;                                                     // the first ones are done, the rest undone

    /// <param name="edit">How many edits the engine had counted once the move was made.</param>
    public void Add(ClipBlockMove move, ulong edit)
    {
        _moves.RemoveRange(_done, _moves.Count - _done);   // a new step drops the redo side
        _moves.Add((move, edit));
        if (_moves.Count > Kept) _moves.RemoveAt(0);
        _done = _moves.Count;
    }

    public void Clear()
    {
        _moves.Clear();
        _done = 0;
    }

    /// <summary>After an undo or a redo: where each clip went when it took back the latest step that moved
    /// clips, or did the next one again: the tracks it touched went from exactly how it left them to how it
    /// found them, or the other way. Null for any other step.</summary>
    /// <param name="was">The clip starts of these tracks right before, by index.</param>
    /// <param name="now">And as they are now.</param>
    /// <param name="sameStep">Whether two edits, by the count after each, undo together.</param>
    public IReadOnlyDictionary<(int Track, int Clip), (int Track, int Clip)?>? Follow(
        StartsOf was, StartsOf now, Func<ulong, ulong, bool> sameStep)
    {
        bool Went(IReadOnlyDictionary<int, IReadOnlyList<double>> from, IReadOnlyDictionary<int, IReadOnlyList<double>> to)
            => ArrangementMoves.SameStarts(was(from.Keys), from) && ArrangementMoves.SameStarts(now(to.Keys), to);

        int from = _done;
        while (from > 0 && sameStep(_moves[from - 1].Edit, _moves[_done - 1].Edit)) from--;
        if (Step(from, _done) is { } undone && Went(undone.StartsAfter, undone.StartsBefore))
        {
            _done = from;
            return ArrangementMoves.Invert(undone.Map, undone.StartsAfter);
        }
        int to = _done;
        while (to < _moves.Count && sameStep(_moves[_done].Edit, _moves[to].Edit)) to++;
        if (Step(_done, to) is not { } redone || !Went(redone.StartsBefore, redone.StartsAfter)) return null;
        _done = to;
        return redone.Map;
    }

    // The moves of one step as one, or null when it has none, or they left every clip start as it was: then
    // nothing tells whether the step is done or undone.
    private ClipBlockMove? Step(int from, int to)
    {
        if (from == to) return null;
        var step = _moves[from].Move;
        for (int i = from + 1; i < to; i++) step = ArrangementMoves.Join(step, _moves[i].Move);
        return ArrangementMoves.SameStarts(step.StartsBefore, step.StartsAfter) ? null : step;
    }
}
