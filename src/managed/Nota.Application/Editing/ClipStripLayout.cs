// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The clip editor's clip strip, laid out (specs/125, US7): one row per track — the edited
// track first, then the other tracks in the order given — at most `maxRows` rows, the rest
// listed as overflow (shown behind a "+N" chip). Clips of one track that overlap share their
// row as layers, a later start on top, and each overlapping stretch carries its count. A
// click picks the top clip at that spot; a second click on the same spot steps down.

using System;
using System.Collections.Generic;
using System.Linq;

namespace Nota.Application.Editing;

public sealed class ClipStripLayout
{
    /// <summary>One clip on the strip, in editor beats.</summary>
    public readonly record struct Bar(int Track, int Clip, double Start, double End, bool Reference);

    /// <summary>A stretch of one row where <see cref="Count"/> clips overlap (two or more).</summary>
    public readonly record struct Overlap(int Row, double Start, double End, int Count);

    private const double Eps = 1e-9;
    private readonly IReadOnlyList<Bar> _bars;
    private readonly int[] _rows;

    /// <summary>Each bar's row, by its index in the input; −1 for a bar of an overflow track.</summary>
    public IReadOnlyList<int> Rows => _rows;
    /// <summary>The track shown on each row, row 0 first.</summary>
    public IReadOnlyList<int> RowTracks { get; }
    /// <summary>Tracks with clips that did not get a row, in order.</summary>
    public IReadOnlyList<int> OverflowTracks { get; }
    public IReadOnlyList<Overlap> Overlaps { get; }
    public int RowCount => RowTracks.Count;

    private ClipStripLayout(IReadOnlyList<Bar> bars, int[] rows, IReadOnlyList<int> rowTracks,
        IReadOnlyList<int> overflow, IReadOnlyList<Overlap> overlaps)
    {
        _bars = bars;
        _rows = rows;
        RowTracks = rowTracks;
        OverflowTracks = overflow;
        Overlaps = overlaps;
    }

    /// <summary>Lays out <paramref name="bars"/>. <paramref name="trackOrder"/> orders the
    /// tracks after the edited one (arrangement order); a track it leaves out follows in the
    /// order its first bar appears.</summary>
    public static ClipStripLayout Build(IReadOnlyList<Bar> bars, int editedTrack, IReadOnlyList<int> trackOrder, int maxRows = 3)
    {
        maxRows = Math.Max(1, maxRows);
        var present = new HashSet<int>(bars.Select(b => b.Track));
        var order = new List<int>();
        void Add(int track)
        {
            if (present.Contains(track) && !order.Contains(track)) order.Add(track);
        }
        Add(editedTrack);
        foreach (int t in trackOrder) Add(t);
        foreach (var b in bars) Add(b.Track);

        var rowTracks = order.Take(maxRows).ToList();
        var overflow = order.Skip(maxRows).ToList();
        var rows = new int[bars.Count];
        for (int i = 0; i < bars.Count; i++) rows[i] = rowTracks.IndexOf(bars[i].Track);

        var overlaps = new List<Overlap>();
        for (int row = 0; row < rowTracks.Count; row++)
        {
            // Sweep the row's starts and ends; a stretch with two or more clips is an overlap.
            var edges = new List<(double At, int Delta)>();
            for (int i = 0; i < bars.Count; i++)
                if (rows[i] == row && bars[i].End > bars[i].Start + Eps)
                {
                    edges.Add((bars[i].Start, +1));
                    edges.Add((bars[i].End, -1));
                }
            edges.Sort((a, b) => a.At != b.At ? a.At.CompareTo(b.At) : a.Delta.CompareTo(b.Delta));   // ends before starts
            int depth = 0;
            double from = 0;
            foreach (var (at, delta) in edges)
            {
                if (depth >= 2 && at > from + Eps)
                {
                    if (overlaps.Count > 0 && overlaps[^1] is var last && last.Row == row
                        && last.Count == depth && Math.Abs(last.End - from) <= Eps)
                        overlaps[^1] = last with { End = at };
                    else overlaps.Add(new Overlap(row, from, at, depth));
                }
                depth += delta;
                from = at;
            }
        }
        return new ClipStripLayout(bars, rows, rowTracks, overflow, overlaps);
    }

    /// <summary>The bars under <paramref name="beat"/> on <paramref name="row"/>, top first:
    /// the later start on top, and at the same start the later bar.</summary>
    public IReadOnlyList<int> Stack(int row, double beat)
    {
        var hits = new List<int>();
        for (int i = 0; i < _bars.Count; i++)
            if (_rows[i] == row && row >= 0 && beat >= _bars[i].Start - Eps && beat < _bars[i].End - Eps)
                hits.Add(i);
        hits.Sort((a, b) => _bars[a].Start != _bars[b].Start ? _bars[b].Start.CompareTo(_bars[a].Start) : b.CompareTo(a));
        return hits;
    }

    /// <summary>The bar a click on <paramref name="row"/> at <paramref name="beat"/> picks: the
    /// top one, or the one under <paramref name="lastPick"/> when that bar is in the stack
    /// (wrapping to the top). −1 when the spot is empty.</summary>
    public int Pick(int row, double beat, int lastPick)
    {
        var stack = Stack(row, beat);
        if (stack.Count == 0) return -1;
        int at = lastPick < 0 ? -1 : IndexIn(stack, lastPick);
        return at < 0 ? stack[0] : stack[(at + 1) % stack.Count];
    }

    /// <summary>Bars in paint order: back to front within each row (earlier start first).</summary>
    public IEnumerable<int> PaintOrder() =>
        Enumerable.Range(0, _bars.Count).Where(i => _rows[i] >= 0)
            .OrderBy(i => _rows[i]).ThenBy(i => _bars[i].Start).ThenBy(i => i);

    private static int IndexIn(IReadOnlyList<int> list, int value)
    {
        for (int i = 0; i < list.Count; i++) if (list[i] == value) return i;
        return -1;
    }
}
