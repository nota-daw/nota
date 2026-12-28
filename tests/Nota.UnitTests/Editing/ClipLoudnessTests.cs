// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Application;
using Nota.Application.Editing;
using Nota.Engine;
using Xunit;

namespace Nota.UnitTests.Editing;

public sealed class ClipLoudnessTests
{
    private static readonly ClipAdsrSettings Plain = ClipAdsrSettings.Identity;

    [Fact]
    public void WithoutShapeTheSamplePlaysAsItIs()
    {
        var flat = new ClipLoudness(Plain, 4, []);
        Assert.True(flat.IsFlat);
        Assert.Equal(1, flat.At(2, 2));
        Assert.False(new ClipLoudness(Plain, 4, [new(0, 1)]).IsFlat);
        Assert.False(new ClipLoudness(new(1, 0, 0, 1), 4, []).IsFlat);
    }

    [Fact]
    public void VolumeFollowsTheEnvelopeEverywhere()
    {
        AutomationPoint[] points = [new(1, 0.8f, 0.6f), new(2, 0.2f), new(2, 0.5f), new(3, 1, -0.4f), new(3.5, 0)];
        var loudness = new ClipLoudness(Plain, 4, points);
        for (double beat = 0.01; beat < 4; beat += 0.037)
            Assert.Equal(AutomationRangeShift.ValueAt(points, beat, 1), loudness.At(beat, beat), 5);
        Assert.Equal(0.8, loudness.At(0, 0), 5);
        Assert.Equal(0, loudness.At(4, 4), 5);
        Assert.Equal(0.5, loudness.At(2, 2), 5);   // at a step the later point plays
    }

    [Fact]
    public void TheAdsrMultipliesAndSpansTheWholeClip()
    {
        var adsr = new ClipAdsrSettings(1, 1, 1, 0.5f);
        var loudness = new ClipLoudness(adsr, 8, [new(0, 0.5f), new(2, 0.5f)]);
        Assert.Equal(0.5 * adsr.GainAt(0.5, 8), loudness.At(0.5, 0.5), 5);
        Assert.Equal(0.25, loudness.At(5, 1), 5);   // a later pass of a looped clip
    }

    [Fact]
    public void ALevelStaysBetweenSilenceAndFull()
    {
        var loudness = new ClipLoudness(Plain, 4, [new(0, 1.5f), new(4, -1)]);
        Assert.Equal(1, loudness.At(0, 0));
        Assert.Equal(0, loudness.At(4, 4));
    }
}
