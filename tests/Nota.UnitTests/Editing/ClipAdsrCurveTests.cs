// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Application;
using Nota.Engine;
using Xunit;

namespace Nota.UnitTests.Editing;

public sealed class ClipAdsrCurveTests
{
    private const double Len = 8;
    private static readonly ClipAdsrSettings Shape = new(2, 2, 3, 0.4f);

    // A 800 × 100 view of the clip.
    private static AdsrStage? At(ClipAdsrSettings a, double beat, double level, double dy = 0)
        => a.StageAt(beat * 100, 100 - level * 100 + dy, Len, b => b * 100, x => x / 100, v => 100 - v * 100);

    [Theory]
    [InlineData(AdsrStage.Attack, 0.8)]
    [InlineData(AdsrStage.Attack, 0.2)]
    [InlineData(AdsrStage.Decay, 0.5)]
    [InlineData(AdsrStage.Release, 0.3)]
    [InlineData(AdsrStage.Release, 0.1)]
    public void TheMiddleOfABentStageComesToThePointer(AdsrStage stage, double level)
        => Assert.Equal(level, Shape.Bend(stage, level, Len).MiddleLevel(stage, Len), 3);

    [Fact]
    public void PositiveReachesTheEndLevelSooner()
    {
        Assert.True((Shape with { AttackCurve = 0.5f }).GainAt(1, Len) > Shape.GainAt(1, Len));
        Assert.True((Shape with { DecayCurve = 0.5f }).GainAt(3, Len) < Shape.GainAt(3, Len));
        Assert.True((Shape with { ReleaseCurve = 0.5f }).GainAt(6.5, Len) < Shape.GainAt(6.5, Len));
    }

    [Fact]
    public void StraightStagesAreUnchanged()
    {
        Assert.Equal(0.5, Shape.GainAt(1, Len), 9);
        Assert.Equal(0.7, Shape.GainAt(3, Len), 6);
        Assert.Equal(0.2, Shape.GainAt(6.5, Len), 6);
        Assert.Equal(0.2, (Shape with { DecayBeats = 0 }).GainAt(1, Len), 6);
    }

    [Fact]
    public void OnlyTheLineItselfIsGrabbed()
    {
        Assert.Equal(AdsrStage.Attack, At(Shape, 1, 0.5));
        Assert.Equal(AdsrStage.Attack, At(Shape, 1, 0.5, dy: 5));
        Assert.Null(At(Shape, 1, 0.5, dy: 20));
        Assert.Equal(AdsrStage.Decay, At(Shape, 3, 0.7));
        Assert.Null(At(Shape, 4.5, 0.4));                              // the sustain has no curve
        Assert.Equal(AdsrStage.Release, At(Shape, 6.5, 0.2));
        Assert.Null(At(Shape, 2, 1));                                  // the attack handle
        Assert.Null(At(Shape with { Sustain = 1 }, 3, 1));             // a level decay
    }

    [Fact]
    public void AStronglyBentLineIsGrabbedWhereItIsSteep()
    {
        var bent = Shape with { AttackCurve = 1 };
        Assert.Equal(AdsrStage.Attack, At(bent, 0.1, bent.GainAt(0.1, Len)));
        Assert.Equal(AdsrStage.Attack, At(bent, 0.14, bent.GainAt(0.1, Len)));
    }

    [Fact]
    public void AStageWithoutLengthKeepsNoCurve()
        => Assert.Equal(0f, (Shape with { DecayBeats = 0 }).WithCurve(AdsrStage.Decay, 0.7).DecayCurve);
}
