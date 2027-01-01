// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Globalization;
using Nota.Presentation.Devices;
using Xunit;

namespace Nota.UnitTests.Areas;

/// <summary>What a graph of the last seconds shows, by the time its readings were taken.</summary>
public sealed class MetersTests
{
    private static string Shown(RecentReadings<int> readings, double now)
        => string.Join(' ', readings.At(now).Select(r => $"{(r.Apart ? "|" : "")}{r.Value}@{r.X.ToString("0.##", CultureInfo.InvariantCulture)}"));

    [Theory]
    [InlineData(0.033)]
    [InlineData(0.016)]
    [InlineData(0.1)]
    public void KeepsItsTimeScaleHoweverOftenItIsFed(double tick)
    {
        var readings = new RecentReadings<int>(8);
        double now = 0;
        for (; now < 20; now += tick) readings.Add(now, (int)now);
        var shown = readings.At(now).ToList();
        Assert.InRange(shown[0].X, 0, 0.02);
        Assert.InRange(shown[^1].X, 0.98, 1);
        Assert.Single(shown, r => r.Apart);
        Assert.InRange(shown.First(r => r.Value == 16).X, 0.48, 0.52);
    }

    [Fact]
    public void ShowsAGapWhereItWasNotFed()
    {
        var readings = new RecentReadings<int>(8);
        readings.Add(0, 1);
        readings.Add(0.25, 2);
        readings.Add(4, 3);
        readings.Add(4.25, 4);
        Assert.Equal("|1@0.47 2@0.5 |3@0.97 4@1", Shown(readings, 4.25));
    }

    [Fact]
    public void ForgetsWhatIsOlderThanTheGraph()
    {
        var readings = new RecentReadings<int>(8);
        readings.Add(0, 1);
        readings.Add(1, 2);
        Assert.Equal("", Shown(readings, 60));
        readings.Add(60, 3);
        Assert.Equal("|3@1", Shown(readings, 60));
        Assert.Equal((1, 3), (readings.Count, readings.Last));
    }

    [Fact]
    public void ShowsNothingBeforeTheFirstReading()
    {
        var readings = new RecentReadings<int>(8);
        Assert.Equal("", Shown(readings, 5));
        Assert.Equal(0, readings.Count);
    }
}
