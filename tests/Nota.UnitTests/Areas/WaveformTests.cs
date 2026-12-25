// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Application.Editing;
using Xunit;

namespace Nota.UnitTests.Areas;

/// <summary>Warp markers and the played part of a clip while they are edited.</summary>
public sealed class WaveformTests
{
    private static readonly double[] Src = [0, 24000, 60000, 96000], Beat = [0, 1, 2.5, 4];

    private static WarpMarkers Markers()
    {
        var markers = new WarpMarkers();
        markers.Load(Src, Beat);
        return markers;
    }

    private static double[] Beats(WarpMarkers m) => m.Live.Select(x => x.Beat).ToArray();
    private static double[] Sources(WarpMarkers m) => m.Live.Select(x => x.Src).ToArray();

    [Theory]
    [InlineData(3, 3)]
    [InlineData(0.2, 1.001)]
    [InlineData(9, 3.999)]
    public void MovedMarkerKeepsItsSourceAndItsPlaceInTheOrder(double to, double beat)
    {
        var m = Markers();
        m.Move(2, to);
        Assert.Equal(beat, m.Live[2].Beat, 9);
        Assert.Equal(Src, Sources(m));
        Assert.True(m.IsRetimed);
        m.Restore();
        Assert.Equal(Beat, Beats(m));
        Assert.False(m.IsRetimed);
    }

    [Theory]
    [InlineData(0, 0.0005, 0.001)]
    [InlineData(1, 1.0003, 1.0006)]
    [InlineData(1, 1.0008, 1.0015)]
    public void MarkerBetweenTwoCloseOnesStaysInOrder(double before, double beat, double after)
    {
        var m = new WarpMarkers();
        m.Load([0, 1, 2], [before, beat, after]);
        foreach (double to in new[] { 5.0, -5.0 })
        {
            m.Move(1, to);
            Assert.InRange(m.Live[1].Beat, Math.BitIncrement(before), Math.BitDecrement(after));
        }
    }

    [Fact]
    public void OnlyInnerMarkersAreEdited()
    {
        var m = Markers();
        Assert.Equal([false, false, true, true, false, false], Enumerable.Range(-1, 6).Select(m.IsInner));
        Assert.False(new WarpMarkers().IsInner(0));
    }

    [Fact]
    public void AddedMarkerMovesNothing()
    {
        var m = Markers();
        Assert.True(m.Add(1.75));
        Assert.Equal((42000, 1.75), m.Live[2]);
        Assert.False(m.Add(1.75));
        Assert.False(m.Add(0));
        Assert.False(m.Add(4));
        Assert.False(m.IsRetimed);   // another marker, the same timing: the peaks stay as they are
        Assert.Equal(2, m.IndexOfSource(42000));
        Assert.Equal(-1, m.IndexOfSource(42001));
    }

    [Fact]
    public void SegmentTempoKeepsTheSourceAndCarriesTheRest()
    {
        var m = Markers();
        Assert.True(m.Retime(1, 60, 48000));   // 36,000 frames at 60 BPM are 0.75 beats
        Assert.Equal([0, 1, 1.75, 3.25], Beats(m));
        Assert.True(m.Retime(1, 120, 48000));  // from the tempo itself, so repeated moves do not drift
        Assert.Equal(Beat, Beats(m));
        Assert.Equal(Src, Sources(m));
        Assert.False(m.Retime(3, 120, 48000));
        Assert.False(m.Retime(-1, 120, 48000));
        Assert.False(m.Retime(0, 0, 48000));
        Assert.False(m.Retime(0, 120, 0));
    }

    [Fact]
    public void PreviewNeedsABeatForEveryMarker()
    {
        var m = Markers();
        Assert.False(m.Preview([0, 1]));
        Assert.True(m.Preview([0, 2, 5, 8]));
        Assert.Equal([0, 2, 5, 8], Beats(m));
        Assert.True(m.Holds(Src, Beat));   // the clip's own are not touched
        Assert.False(m.Holds(Src, [0, 2, 5, 8]));
    }

    private static TrimWindow Window(bool slides = false)
    {
        var w = new TrimWindow(slides);
        w.Load(1, 3, 4);
        return w;
    }

    [Theory]
    [InlineData(TrimEdge.Start, 2, 2, 3)]
    [InlineData(TrimEdge.Start, -1, 0, 3)]
    [InlineData(TrimEdge.Start, 3.5, 2.75, 3)]
    [InlineData(TrimEdge.End, 2, 1, 2)]
    [InlineData(TrimEdge.End, 9, 1, 4)]
    [InlineData(TrimEdge.End, 0, 1, 1.25)]
    public void DraggedEdgeStaysInTheContentAndOffTheOther(TrimEdge edge, double to, double start, double end)
    {
        var w = Window();
        w.Press(edge);
        w.Drag(to, 0.25);
        Assert.Equal((start, end), (w.Start, w.End));
        Assert.Equal(2, w.PressLength);
        Assert.True(w.Release());
        Assert.Equal((start, end), (w.Start, w.End));
        Assert.False(w.Release());
    }

    [Fact]
    public void SlidingStartKeepsTheLength()
    {
        var w = Window(slides: true);
        w.Press(TrimEdge.Start);
        w.Drag(1.5, 0.25);
        Assert.Equal((1.5, 3.5), (w.Start, w.End));
    }

    [Fact]
    public void ContentShorterThanTheMinimumDoesNotThrow()
    {
        var w = new TrimWindow();
        w.Load(0, 100, 100);
        w.Press(TrimEdge.Start);
        w.Drag(50, 256);
        Assert.Equal((0, 100), (w.Start, w.End));
        w.Press(TrimEdge.End);
        w.Drag(50, 256);
        Assert.Equal((0, 100), (w.Start, w.End));
    }

    [Fact]
    public void DragEndsWithTheBoundsItWasPressedOn()
    {
        var w = Window();
        w.Press(TrimEdge.Start);
        w.Drag(2, 0.25);
        Assert.False(w.Load(1, 3, 4));           // the same clip read again
        Assert.Equal((2, 3), (w.Start, w.End));
        Assert.Equal(TrimEdge.Start, w.Held);
        Assert.True(w.Load(0.5, 3, 4));          // other bounds
        Assert.Equal((0.5, 3), (w.Start, w.End));
        Assert.False(w.Release());

        w.Press(TrimEdge.End);
        Assert.True(w.Load(0.5, 3, 8));          // other content
        w.Press(TrimEdge.End);
        Assert.True(w.Load(0, 0, 0));            // none
        Assert.False(w.IsShown);
    }

    [Fact]
    public void CancelledDragRestoresTheBounds()
    {
        var w = Window();
        Assert.False(w.Cancel());
        w.Press(TrimEdge.End);
        w.Drag(2, 0.25);
        Assert.True(w.Cancel());
        Assert.Equal((1, 3), (w.Start, w.End));
        Assert.Equal(TrimEdge.None, w.Held);
    }
}
