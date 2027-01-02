// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Application;
using Xunit;

namespace Nota.UnitTests.Devices;

/// <summary>The units of the cycle modulators (specs/170).</summary>
public sealed class CycleUnitsTests
{
    [Fact]
    public void NotesRunFromEightBarsDottedToASixtyFourthTriplet()
    {
        var notes = CycleUnits.Notes;
        Assert.Equal(30, notes.Count);
        Assert.Equal(new NoteLength("8/1.", CycleUnits.LongestBeats), notes[0]);
        Assert.Equal("1/64T", notes[^1].Label);
        Assert.Equal(CycleUnits.ShortestBeats, notes[^1].Beats, 9);
        Assert.All(notes.Zip(notes.Skip(1)), p => Assert.True(p.First.Beats > p.Second.Beats));
    }

    [Theory]
    [InlineData(1.0, "1/4")]
    [InlineData(0.75, "1/8.")]
    [InlineData(0.3334, "1/8T")]
    [InlineData(100, "8/1.")]
    public void NearestNamesTheClosestLength(double beats, string label) => Assert.Equal(label, CycleUnits.Nearest(beats).Label);

    [Theory]
    [InlineData(true, 48)]
    [InlineData(true, 0.5)]
    [InlineData(false, 0.01)]
    [InlineData(false, 3.5)]
    [InlineData(false, 20)]
    public void ARateComesBackFromItsPlaceOnTheBar(bool synced, double rate) =>
        Assert.Equal(rate, CycleUnits.RateAt(synced, CycleUnits.RateShare(synced, rate)), 6);

    [Fact]
    public void FasterIsToTheRight()
    {
        Assert.True(CycleUnits.RateShare(true, 0.25) > CycleUnits.RateShare(true, 1));
        Assert.True(CycleUnits.RateShare(false, 10) > CycleUnits.RateShare(false, 1));
    }

    [Theory]
    [InlineData(440, "A4")]
    [InlineData(8.1758, "C−1")]
    [InlineData(13.75, "A−1")]
    public void PitchNamesTheNote(double hz, string name) => Assert.Equal(name, CycleUnits.PitchName(hz));

    [Fact]
    public void SnapKeepsToTheStepsOfItsUnit()
    {
        Assert.Equal(0.5, CycleUnits.Snap(RateUnit.Note, 0.52));
        Assert.Equal(13.75, CycleUnits.Snap(RateUnit.Pitch, 13.9), 6);
        Assert.Equal(1.234, CycleUnits.Snap(RateUnit.Hz, 1.234));
        Assert.InRange(CycleUnits.Snap(RateUnit.Pitch, 20), 19, CycleUnits.FastestHz);
    }

    [Fact]
    public void ASlideCanBeNothing()
    {
        Assert.Equal("0", CycleUnits.NearestTime(0.001, CycleUnits.LongestSlideBeats).Label);
        Assert.Equal("1/1", CycleUnits.NearestTime(9, CycleUnits.LongestSlideBeats).Label);
    }
}
