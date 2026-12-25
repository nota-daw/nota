// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Presentation.OnScreenController;
using Xunit;

namespace Nota.UnitTests.OnScreenController;

public sealed class PadsTests
{
    [Theory]
    [InlineData(300, 200, 4)]
    [InlineData(400, 200, 4)]
    [InlineData(500, 200, 8)]
    public void SixteenPadsWithTheLowestNoteAtTheBottomLeft(double width, double height, int columns)
    {
        var pads = KeySurface.Pads(width, height, null).Keys;
        Assert.Equal(Enumerable.Range(36, 16), pads.Select(p => p.Pitches.Single()));
        Assert.Equal(columns, pads.Select(p => p.Area.X).Distinct().Count());
        Assert.Equal(0, pads[0].Area.X);
        Assert.Equal(height, pads[0].Area.Bottom, 6);
        Assert.Equal((width, 0.0), (Math.Round(pads[15].Area.Right, 6), pads[15].Area.Y));
        Assert.Equal(("C2", "D#3"), (pads[0].Label, pads[15].Label));
    }

    [Fact]
    public void ADrumRacksPadsHaveItsNames()
    {
        var pads = KeySurface.Pads(300, 200, new Dictionary<int, string> { [36] = "Kick", [38] = "Snare" }).Keys;
        Assert.Equal([("Kick", SurfaceKeyKind.Pad), ("C#2", SurfaceKeyKind.EmptyPad), ("Snare", SurfaceKeyKind.Pad)], pads.Take(3).Select(p => (p.Label, p.Kind)));
    }

    [Theory]
    [InlineData(60, 60)]
    [InlineData(120, 112)]   // the last pad is the top note
    [InlineData(51, 36)]
    public void AKitWithNoSoundInTheUsualPlaceStartsWithItsFirst(int note, int lowest)
        => Assert.Equal(lowest, KeySurface.Pads(300, 200, new Dictionary<int, string> { [note] = "Bell" }).Keys[0].Pitches[0]);
}
