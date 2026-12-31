// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Application.Controllers;
using Xunit;

namespace Nota.UnitTests.Displays;

/// <summary>Which pad the Drum Rack's Pad page shows (specs/163 FR-007).</summary>
public sealed class PadFocusTests
{
    private const int Track = 1;
    private long _now = 10_000;
    private readonly PadFocus _focus;

    public PadFocusTests() => _focus = new(() => _now);

    private static PadReading Silent(long id) => new(id, -1, 0);
    private static PadReading Plays(long id, float at, float level = 0.5f) => new(id, at, level);

    private int Take(params PadReading[] pads)
    {
        _now += 33;
        return _focus.Update(Track, pads);
    }

    [Fact]
    public void ARackWithoutPadsShowsNone() => Assert.Equal(-1, Take());

    [Fact]
    public void TheLastPadStruckIsShownAndStays()
    {
        Assert.Equal(0, Take(Silent(5), Silent(6)));
        Assert.Equal(1, Take(Silent(5), Plays(6, 0)));
        Assert.Equal(1, Take(Silent(5), Silent(6)));
        Assert.Equal(0, Take(Plays(5, 0), Silent(6)));
    }

    [Fact]
    public void OfTwoStruckTogetherTheLouderIsShown() => Assert.Equal(1, Take(Plays(5, 0, 0.2f), Plays(6, 0, 0.8f)));

    [Fact]
    public void ATailIsNotAHit()
    {
        Take(Plays(5, 0.1f), Silent(6));
        Take(Plays(5, 0.2f), Plays(6, 0));
        Assert.Equal(1, Take(Plays(5, 0.3f), Plays(6, 0.1f)));   // 5 only plays on
        Assert.Equal(0, Take(Plays(5, 0), Plays(6, 0.2f)));      // from its start again
    }

    [Fact]
    public void AReversedSampleIsStruckWhenItJumpsBackToItsEnd()
    {
        static PadReading Back(float at) => new(5, at, 0.5f, PadRun.Backward);
        Take(Back(0.9f), Silent(6));
        Assert.Equal(1, Take(Back(0.6f), Plays(6, 0, 0.1f)));
        Assert.Equal(1, Take(Back(0.3f), Plays(6, 0.1f, 0.1f)));   // 5 only plays on
        Assert.Equal(0, Take(Back(0.9f), Plays(6, 0.2f, 0.1f)));
    }

    [Fact]
    public void ALoopedSampleIsStruckWhenItsLevelRises()
    {
        static PadReading Loops(float at, float level) => new(5, at, level, PadRun.Looped);
        Take(Loops(0.8f, 0.5f), Silent(6));
        Assert.Equal(1, Take(Loops(0.2f, 0.4f), Plays(6, 0, 0.1f)));
        Assert.Equal(1, Take(Loops(0.7f, 0.4f), Plays(6, 0.1f, 0.1f)));   // its loop goes round
        Assert.Equal(1, Take(Loops(0.2f, 0.4f), Plays(6, 0.2f, 0.1f)));
        Assert.Equal(0, Take(Loops(0.1f, 0.9f), Plays(6, 0.3f, 0.1f)));
    }

    [Fact]
    public void AHeldKnobKeepsItsPadForTwoSecondsAfter()
    {
        var hand = new object();
        Take(Plays(5, 0), Silent(6));
        _focus.Hold(Track, hand);
        Assert.Equal(0, Take(Silent(5), Plays(6, 0)));
        _focus.Release(hand);
        Take(Silent(5), Silent(6));
        Assert.Equal(0, Take(Silent(5), Plays(6, 0)));
        _now += PadFocus.HoldMs;
        Take(Silent(5), Silent(6));
        Assert.Equal(1, Take(Silent(5), Plays(6, 0)));
    }

    [Fact]
    public void AHoldWhoseReleaseIsLostEnds()
    {
        Take(Plays(5, 0), Silent(6));
        _focus.Hold(Track, new object(), 5000);
        _now += 4000;
        Assert.Equal(0, Take(Silent(5), Plays(6, 0)));
        _now += 1000;
        Take(Silent(5), Silent(6));
        Assert.Equal(1, Take(Silent(5), Plays(6, 0)));
    }

    [Fact]
    public void APadThatMovesIsStillTheOneShown()
    {
        Take(Silent(5), Plays(6, 0));
        Assert.Equal(0, Take(Plays(6, 0.1f), Silent(5)));
        Assert.Equal(0, Take(Silent(5)));   // it went: the first there is
    }

    [Fact]
    public void AHitKeepsItsLevelsFromTheStart()
    {
        Take(new PadReading(5, -1, 0.5f));
        Take(new PadReading(5, -1, 0.3f));
        Assert.Equal([0.5f, 0.3f], _focus.Hit(Track).Select(h => h.Level));
        Assert.Equal(0, _focus.Hit(Track)[0].Ms);
    }
}
