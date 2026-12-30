// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Presentation.OnScreenController;
using Xunit;

namespace Nota.UnitTests.OnScreenController;

public sealed class NoteHoldsTests
{
    private static readonly NoteHolder Mouse = new(NoteHand.Pointer, 1), Key = new(NoteHand.Key, 1);
    private readonly NoteLog _log = new();
    private readonly NoteHolds _holds;

    public NoteHoldsTests() => _holds = new(_log);

    [Fact]
    public void OnlyTheFirstAndLastHolderSend()
    {
        _holds.Press(3, 60, Mouse, 1f);
        _holds.Press(3, 60, Key, 0.5f);   // the same id under another hand is another holder
        _holds.Release(3, 60, Mouse);
        Assert.Equal(["on 3:60 127"], _log.Sent);
        _holds.Release(3, 60, Key);
        Assert.Equal(["on 3:60 127", "off 3:60"], _log.Sent);
    }

    [Fact]
    public void EveryPressReachesTheArmedTracks()
    {
        _holds.Press(NoteHolds.ArmedTracks, 60, Key, 1f);
        _holds.Press(NoteHolds.ArmedTracks, 60, Mouse, 1f);   // another track may be armed by now
        _holds.Press(NoteHolds.ArmedTracks, 60, Mouse, 1f);   // the same press again is not a new one
        _holds.Release(NoteHolds.ArmedTracks, 60, Key);
        Assert.Equal(["on 0:60 127", "off 0:60", "on 0:60 127"], _log.Sent);
        _holds.Release(NoteHolds.ArmedTracks, 60, Mouse);
        Assert.Equal(["on 0:60 127", "off 0:60", "on 0:60 127", "off 0:60"], _log.Sent);
    }

    [Fact]
    public void TracksAndPitchesAreCountedApart()
    {
        _holds.Press(1, 60, Mouse, 1f);
        _holds.Press(2, 60, Mouse, 1f);
        _holds.Press(1, 61, Mouse, 1f);
        _holds.Release(1, 60, Mouse);
        Assert.Equal(["on 1:60 127", "on 2:60 127", "on 1:61 127", "off 1:60"], _log.Sent);
    }

    [Fact]
    public void ReleaseOfSomethingNotHeldSendsNothing()
    {
        _holds.Press(1, 60, Mouse, 1f);
        _holds.Release(1, 60, Key);
        _holds.Release(1, 61, Mouse);
        Assert.Equal(["on 1:60 127"], _log.Sent);
    }

    [Fact]
    public void ReleaseAllEndsEveryNoteOnce()
    {
        _holds.Press(1, 60, Mouse, 1f);
        _holds.Press(1, 60, Key, 1f);
        _holds.Press(2, 64, Key, 1f);
        _log.Sent.Clear();
        _holds.ReleaseAll();
        Assert.Equal(["off 1:60", "off 2:64"], _log.Sent.Order());
        _holds.Release(1, 60, Mouse);
        _holds.ReleaseAll();
        Assert.Equal(2, _log.Sent.Count);
        _holds.Press(1, 60, Mouse, 1f);
        Assert.Equal("on 1:60 127", _log.Sent[^1]);
    }
}
