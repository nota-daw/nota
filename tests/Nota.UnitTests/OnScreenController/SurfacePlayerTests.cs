// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Presentation.OnScreenController;
using Xunit;

namespace Nota.UnitTests.OnScreenController;

public sealed class SurfacePlayerTests
{
    private readonly NoteLog _log = new();
    private readonly NoteHolds _holds;
    private readonly SurfacePlayer _surface;

    public SurfacePlayerTests() => _surface = new(_holds = new(_log));

    [Fact]
    public void ASlideEndsOneNoteAndStartsTheNext()
    {
        _surface.Down(1, 3, [60], 1f);
        Assert.False(_surface.Move(1, [60], 1f));
        Assert.True(_surface.Move(1, [62], 1f));
        Assert.True(_surface.Move(1, [], 1f));      // off the keys
        Assert.True(_surface.Move(1, [64], 1f));    // and back
        _surface.Up(1);
        Assert.Equal(["on 3:60 127", "off 3:60", "on 3:62 127", "off 3:62", "on 3:64 127", "off 3:64"], _log.Sent);
    }

    [Fact]
    public void FingersPlayApartAndShareAKey()
    {
        _surface.Down(1, 3, [60], 1f);
        _surface.Down(2, 3, [64], 1f);
        _surface.Down(3, 3, [60], 1f);
        _surface.Up(1);
        Assert.True(_holds.IsHeld(3, 60));
        Assert.Equal(["on 3:60 127", "on 3:64 127"], _log.Sent);
        _surface.Up(3);
        _surface.Up(2);
        Assert.Equal(["off 3:60", "off 3:64"], _log.Sent.Skip(2));
    }

    [Fact]
    public void AComputerKeyKeepsTheNoteTheMouseLeaves()
    {
        var typed = new TypedNotePlayer(_holds) { TrackId = 3 };
        _surface.Down(1, 3, [60], 1f);
        typed.KeyDown(new(NoteHand.Key, 1), 0);
        _surface.Up(1);
        Assert.True(_holds.IsHeld(3, 60));
        Assert.Single(_log.Sent);
        typed.KeyUp(new(NoteHand.Key, 1));
        Assert.Equal("off 3:60", _log.Sent[^1]);
        Assert.False(_holds.IsHeld(3, 60));
    }

    [Fact]
    public void AfterReleaseAllAFingerStillDownIsSilent()
    {
        _surface.Down(1, 3, [60, 64, 67], 1f);
        _surface.ReleaseAll();
        Assert.Equal(3, _log.Sent.Count(s => s.StartsWith("off")));
        Assert.False(_surface.Move(1, [62], 1f));
        _surface.Up(1);
        Assert.Equal(6, _log.Sent.Count);
    }

    [Fact]
    public void ChordsThatShareAPitchDoNotCutIt()
    {
        _surface.Down(1, 3, [60, 64, 67], 1f);
        _surface.Down(2, 3, [64, 67, 71], 1f);
        _surface.Up(1);
        Assert.Equal(["off 3:60"], _log.Sent.Skip(4));
    }
}
