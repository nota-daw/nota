// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Engine;
using Nota.Presentation.Piano;
using Xunit;

namespace Nota.UnitTests.Areas;

public sealed class ExpressionTests
{
    private static readonly MidiNote A = new(60, 1, 2, 0.8f, 7), B = new(64, 2, 1, 0.5f);

    private static Func<int, NoteIdentity> Keys(double origin, params MidiNote[] notes)
        => i => NoteIdentity.Of(3, 0, origin, notes[i]);

    [Fact]
    public void Held_notes_are_found_at_their_new_indices()
    {
        var held = new HeldNotes([1, 0], Keys(4, A, B));
        var now = held.Find(3, Keys(4, new(48, 0, 1, 1), A, B));
        Assert.Equal(new Dictionary<int, int> { [0] = 1, [1] = 2 }, now);
    }

    [Fact]
    public void A_take_that_moves_the_clip_start_keeps_the_notes()
    {
        var held = new HeldNotes([0], Keys(4, A));
        Assert.Equal(0, held.Find(1, Keys(3.7, A with { StartBeat = 1.3 }))![0]);
    }

    [Fact]
    public void A_note_that_changed_or_went_away_is_not_replaced_by_another()
    {
        var held = new HeldNotes([0, 1], Keys(0, A, B));
        Assert.Null(held.Find(1, Keys(0, A)));
        Assert.Null(held.Find(2, Keys(0, A with { ExpressionId = 8 }, B)));
        Assert.Null(held.Find(2, i => NoteIdentity.Of(4, 0, 0, i == 0 ? A : B)));
        Assert.Empty(new HeldNotes([], Keys(0, A)).Find(1, Keys(0, B))!);
    }
}
