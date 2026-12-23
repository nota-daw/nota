// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Application.Editing;
using Xunit;

namespace Nota.UnitTests.Editing;

public sealed class SessionClipLengthTests
{
    [Theory]
    [InlineData(0.25, 4, true)]
    [InlineData(0.2, 4, false)]
    [InlineData(0, 4, false)]
    [InlineData(-4, 4, false)]
    [InlineData(1024, 4, true)]     // 256 bars of 4/4
    [InlineData(1024.25, 4, false)]
    [InlineData(768, 3, true)]      // 256 bars of 3/4
    [InlineData(769, 3, false)]
    [InlineData(double.NaN, 4, false)]
    [InlineData(double.PositiveInfinity, 4, false)]
    public void InRangeIsAQuarterBeatTo256Bars(double beats, int bpb, bool expected)
        => Assert.Equal(expected, SessionClipLength.InRange(beats, bpb));

    [Fact]
    public void DoubleAndHalveChangeTheLengthOnly()
    {
        Assert.Equal(8, SessionClipLength.Doubled(4, 4));
        Assert.Equal(2, SessionClipLength.Halved(4, 4));
        Assert.Equal(1.5, SessionClipLength.Halved(3, 4));
    }

    [Fact]
    public void ClampStopsAtEitherLimit()
    {
        Assert.Equal(0.25, SessionClipLength.Clamp(-3, 4));
        Assert.Equal(1.7, SessionClipLength.Clamp(1.7, 4));
        Assert.Equal(768, SessionClipLength.Clamp(5000, 3));
    }

    [Fact]
    public void DoubleStopsAtTheLongestLoop()
    {
        Assert.Equal(1024, SessionClipLength.Doubled(512, 4));
        Assert.Null(SessionClipLength.Doubled(513, 4));
        Assert.Null(SessionClipLength.Doubled(1024, 4));
        Assert.Null(SessionClipLength.Doubled(512, 3));   // 1024 beats is past 256 bars of 3/4
    }

    [Fact]
    public void HalveStopsAtTheShortestLoop()
    {
        Assert.Equal(0.25, SessionClipLength.Halved(0.5, 4));
        Assert.Null(SessionClipLength.Halved(0.25, 4));
        Assert.Null(SessionClipLength.Halved(0.4, 4));
    }

    [Fact]
    public void PresetsCountTheProjectsBars()
    {
        Assert.Equal(new double[] { 1, 2, 4, 8, 16, 32, 64, 128, 256 }, SessionClipLength.Presets(4));
        Assert.Equal(new double[] { 1, 2, 3, 6, 12, 24, 48, 96, 192 }, SessionClipLength.Presets(3));
        Assert.All(SessionClipLength.Presets(7), b => Assert.True(SessionClipLength.InRange(b, 7)));
    }
}
