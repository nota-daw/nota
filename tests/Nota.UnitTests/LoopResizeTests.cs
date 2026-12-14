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
}
