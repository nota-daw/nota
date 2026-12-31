// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Application.Samples;
using Nota.Presentation.OnScreenController;
using Xunit;

namespace Nota.UnitTests.OnScreenController;

public sealed class KeySurfaceTests
{
    private static readonly MusicalKey CMinor = new(0, KeyMode.Minor);

    [Fact]
    public void EveryPitchIsInRangeAndEveryKeyInsideAtAnySize()
    {
        foreach (var mode in Enum.GetValues<SurfaceMode>())
            for (double width = 300; width <= 1800; width += 37)
                foreach (double height in new[] { 60, 110, 230 })
                    for (int octave = TypedNotePlayer.MinOctave; octave <= TypedNotePlayer.MaxOctave; octave++)
                        foreach (var key in new MusicalKey?[] { null, CMinor, new(11, KeyMode.Major) })
                        {
                            var surface = KeySurface.Plan(mode, width, height, octave, key);
                            Assert.NotEmpty(surface.Keys);
                            foreach (var k in surface.Keys)
                            {
                                Assert.All(k.Pitches, p => Assert.InRange(p, 0, 127));
                                Assert.True(k.Area.X >= 0 && k.Area.Y >= 0 && k.Area.Right <= width + 0.01 && k.Area.Bottom <= height + 0.01, $"{mode} {width}×{height}");
                                Assert.True(k.Area.Width >= 18, $"{mode} {width}: a key {k.Area.Width:0} wide");
                            }
                        }
    }

    [Fact]
    public void ThePianoAlwaysHoldsTheTypingOctave()
    {
        for (double width = 300; width <= 1800; width += 11)
            for (int octave = TypedNotePlayer.MinOctave; octave <= TypedNotePlayer.MaxOctave; octave++)
            {
                var pitches = KeySurface.Plan(SurfaceMode.Keys, width, 100, octave, null).Keys.SelectMany(k => k.Pitches).Order().ToArray();
                int first = KeySurface.OctaveStart(octave);
                Assert.True(Enumerable.Range(first, 13).All(pitches.Contains), $"width {width}, octave {octave}");
                Assert.Equal(Enumerable.Range(pitches[0], pitches.Length), pitches);   // no gap, none twice
            }
    }

    [Fact]
    public void ABlackKeyIsOverTheWhiteOnes()
    {
        var surface = KeySurface.Plan(SurfaceMode.Keys, 34 * 8, 100, 0, null);
        Assert.Equal("C4", surface.At(5, 90)!.Label);
        Assert.Equal([61], surface.At(34, 20)!.Pitches);
        Assert.Equal([60], surface.At(33, 90)!.Pitches);
        Assert.Equal([62], surface.At(35, 90)!.Pitches);
        Assert.Equal([64], surface.At(34 * 3 - 1, 20)!.Pitches);   // no black key between E and F
        Assert.Null(surface.At(34 * 8, 20));
        Assert.Null(surface.At(5, 100));
    }

    [Fact]
    public void ScaleRowsStartThreeDegreesApart()
    {
        var keys = KeySurface.Plan(SurfaceMode.Scale, 62 * 7, 80, 0, CMinor).Keys;
        Assert.Equal(14, keys.Count);
        Assert.Equal([60, 62, 63, 65, 67, 68, 70], keys.Take(7).Select(k => k.Pitches[0]));
        Assert.Equal(65, keys[7].Pitches[0]);
        Assert.True(keys[7].Area.Y < keys[0].Area.Y);   // higher notes are higher up
        Assert.Equal((SurfaceKeyKind.Tonic, "C4"), (keys[0].Kind, keys[0].Label));
        Assert.Equal((SurfaceKeyKind.Degree, "D#"), (keys[2].Kind, keys[2].Label));
    }

    [Fact]
    public void AFlatTonicKeepsItsOctave() =>
        Assert.Equal("Eb4", KeySurface.Plan(SurfaceMode.Scale, 400, 80, 0, new(3, KeyMode.Major)).Keys[0].Label);

    [Fact]
    public void ChordsAreTheKeysTriads()
    {
        var wide = KeySurface.Plan(SurfaceMode.Chords, 700, 100, 0, CMinor).Keys;
        Assert.Equal(["Cm i", "D° ii°", "D# III", "Fm iv", "Gm v", "G# VI", "A# VII"], wide.Select(k => $"{k.Label} {k.Detail}"));
        Assert.Equal([60, 63, 67], wide[0].Pitches);
        Assert.Single(wide.Select(k => k.Area.Y).Distinct());
        Assert.Equal(2, KeySurface.Plan(SurfaceMode.Chords, 400, 100, 0, null).Keys.Select(k => k.Area.Y).Distinct().Count());
        // In the top octave a chord that would go past the last pitch is an octave lower.
        Assert.All(KeySurface.Plan(SurfaceMode.Chords, 700, 100, 4, new(11, KeyMode.Major)).Keys, k => Assert.Equal(3, k.Pitches.Count));
    }
}
