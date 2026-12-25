// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.Collections.Generic;
using System.Linq;

namespace Nota.Application.Editing;

/// <summary>
/// The recent moves that re-indexed clips, so an undo or a redo can take the open editors along. One step
/// can hold several of them: a request to the Assistant is one step however many tools it calls.
/// </summary>
public sealed class ClipMoveHistory
{
    private const int Kept = 64;
    private readonly List<ClipBlockMove> _moves = [];   // oldest first
    private int _done;                                  // the first ones are done, the rest undone

    public void Add(ClipBlockMove move)
    {
        _moves.RemoveRange(_done, _moves.Count - _done);   // a new step drops the redo side
        _moves.Add(move);
        if (_moves.Count > Kept) _moves.RemoveAt(0);
        _done = _moves.Count;
    }

    public void Clear()
    {
        _moves.Clear();
        _done = 0;
    }

    /// <summary>After an undo or a redo: where each clip went when it took back the latest moves, or did the
    /// next ones again, so that the tracks they touched are exactly as before, or after, them. Null for any
    /// other step.</summary>
    /// <param name="startsOf">The clip starts of these tracks as they are now, by index.</param>
    public IReadOnlyDictionary<(int Track, int Clip), (int Track, int Clip)?>? Follow(
        Func<IEnumerable<int>, IReadOnlyDictionary<int, IReadOnlyList<double>>> startsOf)
    {
        var now = startsOf(_moves.SelectMany(m => m.StartsBefore.Keys.Concat(m.StartsAfter.Keys)).Distinct());

        // The fewest moves that explain a track, and earlier ones only when they explain another track too.
        // Moves that cancel out on a track look the same before and after, so they explain nothing.
        ClipBlockMove? found = null, span = null;
        int done = _done;
        for (int i = _done - 1; i >= 0; i--)
        {
            span = span is null ? _moves[i] : ArrangementMoves.Join(_moves[i], span);
            if (Shows(now, span.StartsBefore, i == _done - 1 ? null : span.StartsAfter, found?.StartsBefore)) (found, done) = (span, i);
        }
        if (found is not null)
        {
            _done = done;
            return ArrangementMoves.Invert(found.Map, found.StartsAfter);
        }
        span = null;
        for (int i = _done; i < _moves.Count; i++)
        {
            span = span is null ? _moves[i] : ArrangementMoves.Join(span, _moves[i]);
            if (Shows(now, span.StartsAfter, i == _done ? null : span.StartsBefore, found?.StartsAfter)) (found, done) = (span, i + 1);
        }
        _done = done;
        return found?.Map;
    }

    private static bool Shows(IReadOnlyDictionary<int, IReadOnlyList<double>> now,
        IReadOnlyDictionary<int, IReadOnlyList<double>> here, IReadOnlyDictionary<int, IReadOnlyList<double>>? left,
        IReadOnlyDictionary<int, IReadOnlyList<double>>? explained)
        => here.Count > (explained?.Count ?? 0) && here.All(t => Same(now, t.Key, t.Value) && (left is null || !Same(left, t.Key, t.Value)));

    private static bool Same(IReadOnlyDictionary<int, IReadOnlyList<double>> all, int track, IReadOnlyList<double> starts)
        => all.TryGetValue(track, out var other) && other.Count == starts.Count
           && other.Zip(starts).All(p => Math.Abs(p.First - p.Second) < 1e-9);
}
