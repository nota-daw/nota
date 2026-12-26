// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Presentation.Devices;
using Xunit;
using static Nota.Presentation.Devices.PrismDynamics;

namespace Nota.UnitTests.Devices;

public sealed class PrismDynamicsTests
{
    [Theory]
    [InlineData(0, BelowRatio)]
    [InlineData(94, BelowThresh)]
    [InlineData(100, BelowThresh)]
    [InlineData(125, BothThresh)]
    [InlineData(150, AboveThresh)]
    [InlineData(165, AboveRatio)]
    public void EdgesTakePriorityOverTheRegion(double x, int target)
        => Assert.Equal(target, Hit(x, 100, 150, 240));

    [Fact]
    public void MiddleWindowShiftsBothThresholdsPreservingGapAndBounds()
    {
        // Below = −40 dB (0.5), Above = −18 dB (0.7) -> shift +8 dB (+0.1 of 80 dB span).
        var (lo, hi) = DragBothThresholds(0.5, 0.7, 0.1);
        Assert.Equal(-32.0, ThrB(lo), 4);
        Assert.Equal(-10.0, ThrA(hi), 4);
        // Clamp against 0 dB upper ceiling without collapsing the 22 dB gap.
        var (loMax, hiMax) = DragBothThresholds(0.5, 0.7, 0.5);
        Assert.Equal(-22.0, ThrB(loMax), 4);
        Assert.Equal(0.0, ThrA(hiMax), 4);
        // Clamp against Above's −60 dB lower floor without collapsing the gap.
        var (loMin, hiMin) = DragBothThresholds(0.25, 0.25, -0.5); // −60 dB and −45 dB -> shift −15 dB
        Assert.Equal(-75.0, ThrB(loMin), 4);
        Assert.Equal(-60.0, ThrA(hiMin), 4);
    }

    [Fact]
    public void PushThresholdPushesPartnerAcrossInsteadOfStopping()
    {
        // Dragging Above (−18 -> −50 dB) past Below (−40 dB) pushes Below to −50 dB.
        var (lo1, hi1) = PushThreshold(AboveThresh, 10.0 / 60.0, 0.5);
        Assert.Equal(-50.0, ThrA(hi1), 4);
        Assert.Equal(-50.0, ThrB(lo1), 4);
        // Dragging Below (−40 -> −10 dB) past Above (−18 dB) pushes Above to −10 dB.
        var (lo2, hi2) = PushThreshold(BelowThresh, 70.0 / 80.0, 0.7);
        Assert.Equal(-10.0, ThrB(lo2), 4);
        Assert.Equal(-10.0, ThrA(hi2), 4);
        // Dragging away from partner leaves partner untouched.
        var (lo3, hi3) = PushThreshold(AboveThresh, 0.9, 0.5);
        Assert.Equal(0.5, lo3, 6);
        Assert.Equal(0.9, hi3, 6);
    }

    [Fact]
    public void CoincidentEdgeWallAndReversedEdgesCanBeSeparated()
    {
        Assert.Equal(BelowThresh, Hit(98, 100, 100, 240));
        Assert.Equal(AboveThresh, Hit(102, 100, 100, 240));
        // Both pushed to 0 dB (right edge): left handle stays grabbable to the left of right handle.
        var (loW, hiW) = HandleCenters(240, 240, 240);
        Assert.True(hiW - loW >= HandleHalf * 2);
        Assert.Equal(BelowThresh, Hit(loW, 240, 240, 240));
        Assert.Equal(AboveThresh, Hit(hiW, 240, 240, 240));
        // Legacy overlapping project.
        Assert.Equal(BelowThresh, Hit(140, 140, 110, 240));
        Assert.Equal(AboveThresh, Hit(110, 140, 110, 240));
    }

    [Fact]
    public void TouchingThresholdsUnstickInDragDirection()
    {
        // Both at −40 dB: loNorm = 0.5, hiNorm = 1/3.
        double lo = 0.5, hi = 20.0 / 60.0;
        Assert.Equal(BelowThresh, ResolveThresholdTarget(AboveThresh, -5, lo, hi));
        Assert.Equal(AboveThresh, ResolveThresholdTarget(BelowThresh, 5, lo, hi));
        // Separated thresholds never switch target.
        Assert.Equal(BelowThresh, ResolveThresholdTarget(BelowThresh, 10, 0.25, 0.75));
        Assert.Equal(AboveThresh, ResolveThresholdTarget(AboveThresh, -10, 0.25, 0.75));
        // Both at 0 dB: dragging left always frees BelowThresh.
        Assert.Equal(BelowThresh, ResolveThresholdTarget(AboveThresh, -5, 1.0, 1.0));
    }

    [Fact]
    public void BothThresholdsMoveByEightDbForOneTenthOfTheGraph()
    {
        Assert.Equal(.6, Drag(BelowThresh, .5, .1, 200), 6);
        Assert.Equal(.5 + 8.0 / 60, Drag(AboveThresh, .5, .1, 200), 6);
        Assert.Equal(.625, Position(AboveThresh, .5), 6);
        Assert.Equal(.5, Position(BelowThresh, .5), 6);
    }

    [Fact]
    public void DraggingUpIncreasesLiftAndCompressionConsistently()
    {
        Assert.Equal(0, Drag(BelowRatio, .5, -1, -70));
        Assert.Equal(1, Drag(BelowRatio, .5, 0, 70));
        Assert.Equal(.75, Drag(AboveRatio, .5, 1, -35));
        Assert.Equal(1, Drag(AboveRatio, .5, 0, -144));
        Assert.Equal(-.75, BelowSlope(0, 1, 1), 6);
        Assert.Equal(-.1875, BelowSlope(0, .5, .5), 6);
        Assert.Equal(0, BelowSlope(0, 1, 0));
        Assert.Equal(3, BelowSlope(1, 1, 0));
    }

    [Fact]
    public void TypingARatioPreservesTheCurrentMode()
    {
        Assert.Equal(.25, BelowPosition(2, false), 6);
        Assert.Equal(.75, BelowPosition(2, true), 6);
        Assert.Equal(.5, BelowPosition(1, false));
    }

    [Fact]
    public void OneAndTwoBandModesMatchTheEngine()
    {
        Assert.True(IsActive(1, 1));
        Assert.False(IsActive(0, 1));
        Assert.True(IsActive(0, 2));
        Assert.False(IsActive(2, 2));
        Assert.True(IsActive(2, 3));
    }

    [Fact]
    public void CrossoverLimitsRespectTheOtherLineOnlyWhenItIsActive()
    {
        Assert.Equal(.5 - SplitGap, LimitSplit(false, .7, .5, 3), 6);
        Assert.Equal(.5 + SplitGap, LimitSplit(true, .3, .5, 3), 6);
        Assert.Equal(.7, LimitSplit(false, .7, .5, 2), 6);
    }
}
