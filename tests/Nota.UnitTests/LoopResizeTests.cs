// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Application.Editing;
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

    [Theory]
    [InlineData(0.2, -1, 0, true, false, false, 0.125)]   // shorter than a beat: stops at the 1/32 step
    [InlineData(0.125, -1, 1, true, false, false, 0.125)]   // shorter than the 1/16 step: never grows
    [InlineData(0.125, -1, 0, true, true, false, 0.125)]   // an adaptive step is no floor
    [InlineData(0.125, -1, 0, false, false, false, 0.125)]
    [InlineData(0.125, -1, 0, true, false, true, 0.125)]
    [InlineData(1.0, -1, 0, true, false, false, 0.125)]
    [InlineData(1.0, -1, 0, true, false, true, 0.25)]   // the engine's floor for a warped length
    [InlineData(1.0, -1, 0, true, true, false, 0.25)]
    [InlineData(4.0, -1, 5, true, false, false, 3.0)]   // a bar grid doesn't block a beat step
    [InlineData(1.0, -1, 5, true, false, false, 1.0)]
    [InlineData(0.125, 1, 0, true, false, false, 1.125)]
    public void StepLengthFollowsTheGridAndNeverGrowsOnMinus(
        double length, double delta, int gridIndex, bool snapOn, bool adaptive, bool warped, double expected)
    {
        var grid = new GridSetting { FixedIndex = gridIndex, SnapOn = snapOn, Adaptive = adaptive };
        double? next = LoopResize.StepLength(length, delta, grid, 4, warped);
        Assert.Equal(expected, next ?? length, 12);
        Assert.Equal(expected == length, next is null);
    }

    [Theory]
    [InlineData(4.0, 100.0, 0.0, 100.0, false, 4.0)]
    [InlineData(2.0, 100.0, 0.0, 50.0, false, 4.0)]
    [InlineData(2.0, 100.0, 25.0, 75.0, false, 3.0)]
    [InlineData(2.0, 100.0, 25.0, 75.0, true, 3.0)]
    [InlineData(2.0, 100.0, 0.0, 50.0, true, 2.0)]
    public void MaxAudioTrimRightClampsToRemainingMaterial(
        double origLen, double mTotal, double s0, double s1, bool reversed, double expected)
    {
        Assert.Equal(expected, LoopResize.MaxAudioTrimRight(origLen, mTotal, s0, s1, reversed), 9);
    }

    [Theory]
    [InlineData(4.0, 4.0, 100.0, 0.0, 100.0, false, 4.0)]
    [InlineData(4.0, 2.0, 100.0, 25.0, 75.0, false, 3.0)]
    [InlineData(0.5, 2.0, 100.0, 50.0, 100.0, false, 0.0)]
    [InlineData(4.0, 2.0, 100.0, 25.0, 75.0, true, 3.0)]
    [InlineData(4.0, 2.0, 100.0, 50.0, 100.0, true, 4.0)]
    public void MinAudioTrimLeftClampsToLeadingMaterial(
        double origStart, double origLen, double mTotal, double s0, double s1, bool reversed, double expected)
    {
        Assert.Equal(expected, LoopResize.MinAudioTrimLeft(origStart, origLen, mTotal, s0, s1, reversed), 9);
    }

    [Fact]
    public void UnwarpedAudioTrimFollowsTempoMapAcrossTempoChange()
    {
        // 120 BPM (0.5 s/beat) on [0, 4], then 240 BPM (0.25 s/beat) for beats > 4.
        static double BeatToSec(double b) => b <= 4.0 ? b * 0.5 : 2.0 + (b - 4.0) * 0.25;
        static double SecToBeat(double s) => s <= 2.0 ? s / 0.5 : 4.0 + (s - 2.0) / 0.25;

        // 4s sample (192000 frames @ 48 kHz) trimmed to first 2s (4 beats at 120 BPM):
        // remaining 2s at 240 BPM spans 8 more beats -> total max length = 12 beats.
        double maxRight = LoopResize.MaxUnwarpedAudioTrimRight(
            origStart: 0.0, origLen: 4.0, mTotal: 192000.0, s0: 0.0, s1: 96000.0,
            framesPerSec: 48000.0, reversed: false, BeatToSec, SecToBeat);
        Assert.Equal(12.0, maxRight, 9);

        // 4s sample trimmed to last 2s starting at beat 4 (2s..4s -> beats 4..12 at 240 BPM):
        // leading 2s at 120 BPM spans 4 beats -> min start beat = 0.
        double minLeft = LoopResize.MinUnwarpedAudioTrimLeft(
            origStart: 4.0, origLen: 8.0, mTotal: 192000.0, s0: 96000.0, s1: 192000.0,
            framesPerSec: 48000.0, reversed: false, BeatToSec, SecToBeat);
        Assert.Equal(0.0, minLeft, 9);
    }
}
