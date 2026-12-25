// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Presentation.OnScreenController;
using Xunit;

namespace Nota.UnitTests.OnScreenController;

public sealed class TypedNotePlayerTests
{
    private static readonly NoteHolder A = new(NoteHand.Key, 1), S = new(NoteHand.Key, 2);
    private readonly NoteLog _log = new();
    private readonly NoteHolds _holds;
    private readonly TypedNotePlayer _player;

    public TypedNotePlayerTests() => _player = new(_holds = new(_log));

    [Fact]
    public void PlaysTheArmedTracksUntilATrackIsSet()
    {
        _player.KeyDown(A, 0);
        _player.KeyUp(A);
        _player.TrackId = 7;
        _player.KeyDown(A, 4);
        _player.KeyUp(A);
        Assert.Equal(["on 0:60 100", "off 0:60", "on 7:64 100", "off 7:64"], _log.Sent);
    }

    [Fact]
    public void AHeldKeyEndsWhereItStarted()
    {
        _player.TrackId = 7;
        _player.KeyDown(A, 0);
        _player.TrackId = 8;
        _player.ShiftOctave(1);
        _player.ShiftVelocity(-10);
        _player.KeyDown(S, 2);
        Assert.True(_player.KeyUp(A));
        Assert.False(_player.KeyUp(A));
        Assert.Equal(["on 7:60 100", "on 8:74 90", "off 7:60"], _log.Sent);
    }

    [Fact]
    public void OctaveAndVelocityStopAtTheirEnds()
    {
        int changes = 0;
        _player.Changed += () => changes++;
        Assert.Equal((0, 100), (_player.Octave, _player.Velocity));
        for (int i = 0; i < 9; i++) _player.ShiftOctave(1);
        Assert.Equal(4, _player.Octave);
        for (int i = 0; i < 9; i++) _player.ShiftOctave(-1);
        Assert.Equal(-4, _player.Octave);
        for (int i = 0; i < 20; i++) _player.ShiftVelocity(10);
        Assert.Equal(127, _player.Velocity);
        for (int i = 0; i < 20; i++) _player.ShiftVelocity(-10);
        Assert.Equal(1, _player.Velocity);
        Assert.False(_player.ShiftOctave(-1));
        Assert.False(_player.ShiftVelocity(-10));
        Assert.Equal(4 + 8 + 3 + 13, changes);   // steps that moved: none is raised at an end
    }

    [Fact]
    public void PitchesStayInRange()
    {
        for (int i = 0; i < 4; i++) _player.ShiftOctave(1);
        _player.KeyDown(A, 24);
        Assert.Equal(["on 0:127 100"], _log.Sent);
    }

    [Fact]
    public void AKeyWhoseReleaseWasMissedEndsItsNote()
    {
        _player.KeyDown(A, 0);
        _player.ShiftOctave(1);
        _player.KeyDown(A, 0);
        Assert.Equal(["on 0:60 100", "off 0:60", "on 0:72 100"], _log.Sent);
    }

    [Fact]
    public void APointerAndAKeyShareAPitch()
    {
        var mouse = new NoteHolder(NoteHand.Pointer, 1);
        _player.TrackId = 7;
        _player.KeyDown(A, 0);
        _holds.Press(7, 60, mouse, 1f);
        _player.KeyUp(A);
        Assert.Equal(["on 7:60 100"], _log.Sent);
        _holds.Release(7, 60, mouse);
        Assert.Equal(["on 7:60 100", "off 7:60"], _log.Sent);
    }
}
