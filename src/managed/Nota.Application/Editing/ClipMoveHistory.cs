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

        var (undone, from) = Next(-1, sameStep);
        if (undone is not null && Went(undone.StartsAfter, undone.StartsBefore))
        {
            _done = from;
            return ArrangementMoves.Invert(undone.Map, undone.StartsAfter);
        }
        var (redone, to) = Next(+1, sameStep);
        if (redone is null || !Went(redone.StartsBefore, redone.StartsAfter)) return null;
        _done = to;
        return redone.Map;
    }

    // The latest step done (back) or the first undone (on) as one move, and where it ends. A step that left
    // every clip start as it was cannot be told from one that moved nothing, so its undo goes unseen: it is
    // taken along with the next one that did move.
    private (ClipBlockMove? Move, int End) Next(int way, Func<ulong, ulong, bool> sameStep)
    {
        ClipBlockMove? step = null;
        int end = _done;
        bool More() => way < 0 ? end > 0 : end < _moves.Count;
        (ClipBlockMove Move, ulong Edit) Ahead() => _moves[way < 0 ? end - 1 : end];
        while (More() && StaysPut(step))
        {
            ulong edit = Ahead().Edit;
            for (; More() && sameStep(edit, Ahead().Edit); end += way)
            {
                var move = Ahead().Move;
                step = step is null ? move : way < 0 ? ArrangementMoves.Join(move, step) : ArrangementMoves.Join(step, move);
            }
        }
        return (StaysPut(step) ? null : step, end);
    }

    private static bool StaysPut(ClipBlockMove? move) => move is null || ArrangementMoves.SameStarts(move.StartsBefore, move.StartsAfter);
}
