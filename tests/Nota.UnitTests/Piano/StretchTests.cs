// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Presentation.Piano;
using Xunit;

namespace Nota.UnitTests.Piano;

/// <summary>G3 (#1247, 010): one owner for the Piano Roll note stretch scale.</summary>
public class StretchTests
{
    private const double Inf = double.PositiveInfinity;

    // Three notes in two clips: [0, 4) holds the first two, [4, 8) the third.
    private static readonly StretchNote[] AcrossClips =
    [
        new(1, 1, 0, 4), new(2, 1, 0, 4), new(5, 1, 4, 8),
    ];

    /// <summary>A grid with explicit lines; snapping picks the nearest one.</summary>
    private sealed class Grid(double step, params double[] lines) : IStretchGrid
    {
        public int Queries { get; private set; }
        public double Snap(double beat) => lines.OrderBy(line => Math.Abs(line - beat)).First();
        public double Step => step;
        public IEnumerable<double> Lines(double from, double to)
        {
            Queries++;
            return lines.Where(line => line >= from - 1e-9 && line <= to + 1e-9);
        }
    }

    private static Grid Quarters(double to = 16) => new(1, Enumerable.Range(0, (int)(to * 4) + 1).Select(i => i / 4.0).ToArray());

    [Fact]
    public void G3_RightEdgeOfTheLastNoteAnchorsAtTheFirstNoteOn()
    {
        var stretch = StretchPolicy.Begin(AcrossClips, grabbedStart: 5, edge: 1, pressBeat: 6, minLength: 0.0625)!;
        Assert.Equal(1, stretch.Anchor);
        Assert.Equal(5, stretch.Edge);
        Assert.Equal(1, stretch.Direction);
        double scale = stretch.Scale(7, grid: null);
        Assert.Equal(1.25, scale, 9);
        Assert.Equal(6, stretch.StartOf(5, scale), 9);
        Assert.Equal(2.25, stretch.StartOf(2, scale), 9);
        Assert.Equal(1.25, StretchPolicy.LengthOf(1, scale), 9);
    }

    [Fact]
    public void G3_LeftEdgeOfTheFirstNoteAnchorsAtTheLastNoteOn()
    {
        var stretch = StretchPolicy.Begin(AcrossClips, grabbedStart: 1, edge: -1, pressBeat: 1, minLength: 0.0625)!;
        Assert.Equal(5, stretch.Anchor);
        Assert.Equal(1, stretch.Edge);
        Assert.Equal(1, stretch.Direction);
        // Moving the first note-on left by half a beat widens the span from 4 to 4.5 beats.
        Assert.Equal(1.125, stretch.Scale(0.5, grid: null), 9);
    }

    [Fact]
    public void G3_LeftEdgeOfAMiddleNoteMovesAgainstThePointer()
    {
        var stretch = StretchPolicy.Begin(AcrossClips, grabbedStart: 2, edge: -1, pressBeat: 2, minLength: 0.0625)!;
        Assert.Equal(1, stretch.Anchor);
        Assert.Equal(5, stretch.Edge);
        Assert.Equal(-1, stretch.Direction);
        Assert.Equal(0.875, stretch.Scale(2.5, grid: null), 9);
    }

    [Fact]
    public void G3_SharedStartUsesTheLongestNoteEnd()
    {
        StretchNote[] chord = [new(1, 1, 0, Inf), new(1, 2, 0, Inf)];
        var stretch = StretchPolicy.Begin(chord, grabbedStart: 1, edge: 1, pressBeat: 3, minLength: 0.0625)!;
        Assert.Equal(1, stretch.Anchor);
        Assert.Equal(3, stretch.Edge);
        Assert.Equal(1.5, stretch.Scale(4, grid: null), 9);
    }

    [Fact]
    public void G3_NotesThatSpanNoTimeDoNotStretch()
    {
        Assert.Null(StretchPolicy.Begin([], 0, 1, 0, 0.0625));
        Assert.Null(StretchPolicy.Begin([new StretchNote(1, 0, 0, 4)], 1, 1, 1, 0.0625));
    }

    [Fact]
    public void G3_MultipleOwnersStopAtTheTightestClip()
    {
        var stretch = StretchPolicy.Begin(AcrossClips, grabbedStart: 5, edge: 1, pressBeat: 6, minLength: 0.0625)!;
        // The second clip ends at 8: (8 − 1) / (6 − 1) = 1.4. The first clip's notes alone
        // would allow (4 − 1) / (3 − 1) = 1.5.
        Assert.Equal(1.4, stretch.Max, 9);
        Assert.Equal(1.4, stretch.Scale(100, grid: null), 9);
        // Compressing towards the anchor keeps each note-on inside its clip: the third note
        // may not start before 4, so (4 − 1) / (5 − 1) = 0.75.
        Assert.Equal(0.75, stretch.Min, 9);
        Assert.Equal(0.75, stretch.Scale(-100, grid: null), 9);
    }

    [Fact]
    public void G3_MinimumLengthBoundsTheScale()
    {
        StretchNote[] notes = [new(0, 0.5, 0, Inf), new(4, 1, 0, Inf)];
        var stretch = StretchPolicy.Begin(notes, grabbedStart: 4, edge: 1, pressBeat: 5, minLength: 0.25)!;
        Assert.Equal(0.5, stretch.Min, 9);
        Assert.Equal(Inf, stretch.Max);
        Assert.Equal(0.5, stretch.Scale(-10, grid: null), 9);
        Assert.Equal(3, stretch.Scale(13, grid: null), 9);
    }

    [Fact]
    public void G3_FreeInputIgnoresTheGrid()
    {
        var stretch = StretchPolicy.Begin(AcrossClips, grabbedStart: 5, edge: 1, pressBeat: 6, minLength: 0.0625)!;
        Assert.Equal((5.53 - 1) / 4, stretch.Scale(6.53, grid: null), 9);
        Assert.Equal(1.125, stretch.Scale(6.53, Quarters()), 9);
    }

    [Fact]
    public void G3_PressWithoutMovementDoesNotSnap()
    {
        var stretch = StretchPolicy.Begin([new StretchNote(0.1, 1, 0, Inf), new StretchNote(1.1, 1, 0, Inf)], 1.1, 1, 2.1, 0.0625)!;
        var grid = Quarters();
        Assert.Equal(1, stretch.Scale(2.1, grid), 9);
    }

    [Fact]
    public void G3_SnappedEdgePastTheLimitLandsOnTheLastLineInside()
    {
        var stretch = StretchPolicy.Begin(AcrossClips, grabbedStart: 5, edge: 1, pressBeat: 6, minLength: 0.0625)!;
        // The limit edge is 1 + 4 × 1.4 = 6.6; the nearest quarter inside is 6.5.
        Assert.Equal(1.375, stretch.Scale(100, Quarters(200)), 9);
    }

    [Fact]
    public void G3_MeterChangeSearchesTheWidestStep()
    {
        var stretch = StretchPolicy.Begin(AcrossClips, grabbedStart: 5, edge: 1, pressBeat: 6, minLength: 0.0625)!;
        // Bars of 4 before beat 4, then bars of 3 from beat 4: the bar grid there is 4, 7, 10.
        // 6.6 is the limit; the widest step (4) reaches back to the line at 4.
        var bars = new Grid(4, 0, 4, 7, 10);
        Assert.Equal(0.75, stretch.Scale(100, bars), 9);
        // A narrower step (2) searches only [4.6, 6.6], finds no line and keeps the edge.
        var narrow = new Grid(2, 0, 4, 7, 10);
        Assert.Equal(1, stretch.Scale(100, narrow), 9);
    }

    [Fact]
    public void G3_NoLegalGridLineKeepsTheOriginalEdge()
    {
        var stretch = StretchPolicy.Begin(AcrossClips, grabbedStart: 5, edge: 1, pressBeat: 6, minLength: 0.0625)!;
        var empty = new Grid(1, 0, 16);
        Assert.Equal(1, stretch.Scale(100, empty), 9);
        Assert.Equal(1, empty.Queries);
    }

    [Fact]
    public void G3_RepeatedPreviewDerivesFromTheOriginals()
    {
        var stretch = StretchPolicy.Begin(AcrossClips, grabbedStart: 5, edge: 1, pressBeat: 6, minLength: 0.0625)!;
        var grid = Quarters(200);
        double first = stretch.Scale(7, grid);
        stretch.Scale(100, grid);
        stretch.Scale(-100, grid);
        stretch.Scale(6.53, grid: null);
        Assert.Equal(first, stretch.Scale(7, grid));
        Assert.Equal(1.25, first, 9);
        Assert.Equal(stretch.StartOf(2, first), stretch.StartOf(2, stretch.Scale(7, grid)));
    }
}
