// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Application.Input;
using Nota.Presentation.OnScreenController;
using Nota.UnitTests.OnScreenController;
using Xunit;

namespace Nota.UnitTests.Areas;

public sealed class KeysTests
{
    private readonly NoteLog _log = new();

    // The keyboard goes to another window with keys down (#1247, 051).
    [Fact]
    public void LeavingEndsEachHeldNoteOnce()
    {
        var player = new TypedNotePlayer(new NoteHolds(_log));
        NoteHolder a = new(NoteHand.Key, 1), d = new(NoteHand.Key, 2), plugin = new(NoteHand.EditorKey, 1);
        player.KeyDown(a, 0);
        player.KeyDown(d, 4);
        player.KeyDown(plugin, 7);
        _log.Sent.Clear();

        player.ReleaseAll(NoteHand.Key);
        player.ReleaseAll(NoteHand.Key);
        Assert.False(player.KeyUp(a));
        Assert.Equal(["off 0:60", "off 0:64"], _log.Sent.Order());

        player.ReleaseAll(NoteHand.EditorKey);
        Assert.Equal("off 0:67", _log.Sent[^1]);
    }

    [Fact]
    public void ANoteTwoHandsHoldEndsWithTheLast()
    {
        var player = new TypedNotePlayer(new NoteHolds(_log));
        player.KeyDown(new(NoteHand.Key, 1), 0);
        player.KeyDown(new(NoteHand.EditorKey, 1), 0);
        int before = _log.Sent.Count;
        player.ReleaseAll(NoteHand.Key);
        Assert.Equal(before, _log.Sent.Count);
        player.ReleaseAll(NoteHand.EditorKey);
        Assert.Equal("off 0:60", _log.Sent[^1]);
    }

    [Fact]
    public void AKeyNoteMapsToOneAction()
    {
        // No two notes share a default key, so a press plays one note.
        var keys = KeyActionCatalog.NoteKeys.Select(n => n.Id).ToArray();
        Assert.Equal(keys.Length, keys.Distinct().Count());
        var bindings = new KeyBindings(KeyActionCatalog.Create(), new Nota.Application.Settings());
        var chords = keys.Select(k => bindings.Current(k)).ToArray();
        Assert.DoesNotContain(null, chords);
        Assert.Equal(chords.Length, chords.Distinct().Count());
    }
}
