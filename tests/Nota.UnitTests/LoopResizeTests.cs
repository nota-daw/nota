// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Presentation.Arrangement;
using Xunit;

namespace Nota.UnitTests;

public class LoopResizeTests
{
    [Theory]
    [InlineData(0, 2, 0, 2, true)]
    [InlineData(0, 2, 4, 1, true)]
    [InlineData(0, 2, -2, 2, true)]
    [InlineData(0, 2, 0.5, 2, false)]
    [InlineData(1, 3, 0, 2, false)]
    [InlineData(0, 0, 0, 1, false)]
    [InlineData(0, 2, 0, 3, false)]
    [InlineData(0, 8, 0, 4, false)]
    [InlineData(0, 8, 0, 5, false)]
    public void ClearsOnlyWhenShorteningToAnAlignedFirstPeriod(
        double begin, double end, double offset, double length, bool clear)
    {
        Assert.Equal(clear, LoopResize.ShouldClear((begin, end, offset), false, 4, length));
    }

    [Fact]
    public void PreservesSavedAudioTimingAndMissingLoops()
    {
        Assert.False(LoopResize.ShouldClear((0, 2, 0), true, 4, 2));
        Assert.False(LoopResize.ShouldClear(null, false, 4, 2));
    }

    [Theory]
    [InlineData(4.0, 4.0, true, 4.0)]
    [InlineData(4.0, 0.25, true, 0.25)]
    [InlineData(4.0, 0.125, true, 0.125)]
    [InlineData(4.0, 1.0 / 4096.0, true, 1.0 / 4096.0)]
    [InlineData(4.0, 4.0 / 16384.0 * 2.0 / 3.0, true, 4.0 / 16384.0 * 2.0 / 3.0)]
    [InlineData(0.05, 1.0, true, 0.05)]
    [InlineData(4.0, 1.0, false, LoopResize.FreeMinTrimBeats)]
    [InlineData(0.00005, 1.0, false, 0.00005)]
    [InlineData(0.0, 0.25, true, 0.0)]
    public void MinTrimLengthAdaptsToActiveGridAndFreeTrim(
        double origLen, double gridStep, bool snapActive, double expected)
    {
        Assert.Equal(expected, LoopResize.MinTrimLength(origLen, gridStep, snapActive), 12);
    }
}
