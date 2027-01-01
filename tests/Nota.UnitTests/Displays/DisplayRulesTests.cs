// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Application.Controllers;
using Nota.Application.Displays;
using Xunit;

namespace Nota.UnitTests.Displays;

/// <summary>The rules behind the LED screens that need no engine (specs/163).</summary>
public sealed class DisplayRulesTests
{
    [Fact]
    public void ShortNamesFitAndDiffer()
    {
        string?[] names = ["Filter Frequency", "Filter Resonance", "Filter Envelope", "Filter Envelope", null, "Pan"];
        var cut = DeviceDisplays.ShortNames(names, 7);
        Assert.All(cut, n => Assert.InRange(n.Length, 0, 7));
        var given = cut.Where(n => n.Length > 0).ToList();
        Assert.Equal(given.Count, given.Distinct().Count());
        Assert.Equal("", cut[4]);
        Assert.Equal("PAN", cut[5]);
    }

    [Theory]
    [InlineData("1/4", 1)]
    [InlineData("1/8", 0.5)]
    [InlineData("1/8T", 1.0 / 3)]
    [InlineData("1/8.", 0.75)]
    [InlineData("1/4D", 1.5)]
    [InlineData("1/1", 4)]
    [InlineData("2 bars", 8)]
    [InlineData("free", 0)]
    public void NoteValuesInBeats(string name, double beats) => Assert.Equal(beats, DeviceDisplays.DivisionBeats(name), 6);

    [Fact]
    public void AnEnvelopeFollowsTheNewestNote()
    {
        var clock = new NoteClock();
        Assert.Equal((-1, -1), clock.Update(0, 0, 1));
        Assert.Equal((0, -1), clock.Update(1, 0, 2));
        Assert.Equal((0.5, -1), clock.Update(1, 0, 2.5));
        Assert.Equal((0, -1), clock.Update(1, 4, 3));      // another key above the first
        Assert.Equal((1, -1), clock.Update(1, 0, 4));      // it goes, the first still sounds
        Assert.Equal((-1, 0), clock.Update(0, 0, 5));
        Assert.Equal((-1, 2), clock.Update(0, 0, 7));
    }

    [Fact]
    public void AKnobReadsAsItsCardDoes()
    {
        static double Off(string _) => 0;
        static double On(string _) => 1;
        Assert.Equal("0.0 dB", Units.Db(-0.01));
        Assert.Equal("300 ms", EffectUnits.Audio(3, "Time L", 0.15, 0.15, Off)!.Value.Text);
        Assert.Equal("1/2", EffectUnits.Audio(3, "Time L", 0.15, 0.15, On)!.Value.Text);
        Assert.Equal("C4", Units.Note(60));
        Assert.Equal("off", EffectUnits.Audio(2, "Low Cut", 0, 0, Off)!.Value.Text);
        Assert.Null(EffectUnits.Audio(1, "No such parameter", 0.5, 0.5, Off));
    }
}
