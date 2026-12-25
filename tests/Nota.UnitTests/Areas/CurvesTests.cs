// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Presentation.Devices;
using Xunit;

namespace Nota.UnitTests.Areas;

/// <summary>The frequency axis the filter and EQ graphs share.</summary>
public sealed class CurvesTests
{
    private static readonly LogAxis Axis = new(20, 20000);

    [Theory]
    [InlineData(20, 0)]
    [InlineData(200, 1 / 3.0)]
    [InlineData(2000, 2 / 3.0)]
    [InlineData(20000, 1)]
    public void EachDecadeTakesTheSameRoom(double hz, double at)
    {
        Assert.Equal(at, Axis.At(hz), 9);
        Assert.Equal(hz, Axis.Hz(at), 6);
    }

    [Fact]
    public void AFrequencyComesBackFromItsPlaceAtEverySize()
    {
        foreach (double width in new[] { 120.0, 300, 1900 })
            for (double hz = 20; hz <= 20000; hz *= 1.07)
                Assert.Equal(hz, Axis.Hz(Axis.At(hz) * width / width), hz * 1e-9);
    }

    [Fact]
    public void PastAnEndIsTheEnd()
    {
        Assert.Equal(0, Axis.Within(0));
        Assert.Equal(1, Axis.Within(96000));
        Assert.Equal(20, Axis.Hz(-3), 9);
        Assert.Equal(20000, Axis.Hz(7), 6);
        Assert.True(Axis.At(10) < 0 && Axis.At(40000) > 1);   // a curve may still be drawn past the edge
    }

    [Fact]
    public void AMoveStopsAtTheEnds()
    {
        Assert.Equal(2000, Axis.Moved(200, 1 / 3.0), 6);
        Assert.Equal(20000, Axis.Moved(200, 5), 6);
        Assert.Equal(20, Axis.Moved(200, -5), 9);
        Assert.Equal(20000, Axis.Moved(30000, 0), 6);
    }

    [Fact]
    public void ClearedReadingsAreGone()
    {
        var recent = new RecentReadings<double>(4);
        recent.Add(1, 3);
        recent.Clear();
        Assert.Equal(0, recent.Count);
        Assert.Equal(0, recent.Last);
        Assert.Empty(recent.At(1));
    }
}
