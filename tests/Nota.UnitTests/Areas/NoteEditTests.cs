// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Application.Editing.EditTools;
using Nota.Application.Midi;
using Nota.Engine;
using Nota.Presentation;
using Nota.Presentation.Piano;
using Xunit;

namespace Nota.UnitTests.Areas;

/// <summary>What cancelling a note drag puts back once the notes were reloaded under it, and the rows it moves over.</summary>
public sealed class NoteEditTests
{
    private const int Min = 0, Max = 127;
    private static readonly MidiNote Take = new(48, 0, 1, 1), A = new(60, 1, 1, 0.8f), B = new(64, 2, 1, 0.5f);

    private static NoteIdentity Key(MidiNote note, int owner) => NoteIdentity.Of(3, owner, 0, note);

    private static Dictionary<int, int>? Reload(NotePress press, NotePress.Lifted edit, MidiNote[] notes, int[] owners,
        Func<int, int>? slotNow = null, double shift = 0)
        => press.Rebase(edit, notes, owners, i => Key(notes[i], owners[i]), slotNow ?? (s => s), shift);

    private static NotePress Press(params MidiNote[] notes)
    {
        var press = new NotePress();
        press.Take(notes, new int[notes.Length]);
        return press;
    }

    [Fact]
    public void A_take_stays_and_only_the_held_note_goes_back()
    {
        var press = Press(A, B);
        var moved = A with { Pitch = 62 };
        var edit = press.Lift([0], [moved, B], [0, 0], Key);
        var now = Reload(press, edit, [Take, moved, B], [0, 0, 0]);
        Assert.Equal(new Dictionary<int, int> { [0] = 1 }, now);
        Assert.Equal([Take, A, B], press.Notes);
    }

    [Fact]
    public void A_preview_that_was_not_played_is_found_by_its_place_at_the_press()
    {
        var press = Press(A, B);
        var edit = press.Lift([0], [A with { Pitch = 62 }, B], [0, 0], Key);
        Assert.Equal(1, Reload(press, edit, [Take, A, B], [0, 0, 0])![0]);
        Assert.Equal([Take, A, B], press.Notes);
    }

    [Fact]
    public void Nothing_goes_back_when_the_held_note_is_gone()
    {
        var press = Press(A, B);
        var edit = press.Lift([0], [A, B], [0, 0], Key);
        Assert.Null(Reload(press, edit, [Take, B], [0, 0]));
        Assert.Equal([Take, B], press.Notes);
    }

    [Fact]
    public void A_note_the_drag_placed_stays_out_of_the_press_wherever_a_reload_sorts_it()
    {
        var press = Press(A, B);
        var drawn = A with { Pitch = 67 };
        var edit = press.Lift([2], [A, B, drawn], [0, 0, 0], Key);
        Assert.Equal(1, Reload(press, edit, [A, drawn, B], [0, 0, 0])![2]);
        Assert.Equal([A, B], press.Notes);
        edit = press.Lift([1], [A, drawn, B], [0, 0, 0], Key);
        Assert.Equal(2, Reload(press, edit, [Take, A, drawn, B], [0, 0, 0, 0])![1]);
        Assert.Equal([Take, A, B], press.Notes);
        Assert.Equal(3, press.Owners.Count);
    }

    [Fact]
    public void A_note_moved_into_another_clip_goes_back_to_its_own()
    {
        var press = Press(A);
        var moved = A with { StartBeat = 5 };
        var edit = press.Lift([0], [moved], [1], Key);
        Assert.NotNull(Reload(press, edit, [moved], [1], slot => slot == 0 ? 2 : slot, shift: 4));
        Assert.Equal([A with { StartBeat = 5 }], press.Notes);
        Assert.Equal([2], press.Owners);

        press = Press(A);
        edit = press.Lift([0], [moved], [1], Key);
        Assert.Null(Reload(press, edit, [moved], [1], slot => slot == 0 ? -1 : slot));
        Assert.Equal([moved], press.Notes);
    }

    [Fact]
    public void A_note_the_drag_added_is_not_part_of_what_goes_back()
    {
        var press = Press(A);
        var edit = press.Lift([1], [A, B], [0, 0], Key);
        Assert.Null(edit.Start);
        Assert.NotNull(Reload(press, edit, [Take, A, B], [0, 0, 0]));
        Assert.Equal([Take, A], press.Notes);
    }

    [Fact]
    public void A_lasso_takes_boxes_by_their_middle_or_where_its_line_runs()
    {
        (double, double)[] loop = [(0, 0), (10, 0), (10, 10), (0, 10)];
        Assert.True(LassoLoop.Takes(loop, 4, 4, 2, 2));      // inside
        Assert.True(LassoLoop.Takes(loop, 9, 9, 8, 8));      // middle outside, a corner of the loop on it
        Assert.False(LassoLoop.Takes(loop, 9, 4, 8, 2));     // middle outside, no point of the loop on it
        Assert.False(LassoLoop.Takes(loop, 20, 20, 2, 2));
        Assert.False(LassoLoop.Takes([(0, 0), (10, 10)], 4, 4, 2, 2));   // not a loop yet
    }

    // ---- rows (moved from the smoke run's FoldTests) ------------------------------------------

    [Fact]
    public void Unfolded_rows_are_the_whole_keyboard_in_semitones()
    {
        var m = PianoRowMap.Chromatic(Min, Max);
        Assert.Equal(128, m.Count);
        for (int p = Min; p <= Max; p++)
        {
            Assert.Equal(Max - p, m.RowOf(p));
            Assert.Equal(p, m.PitchAt(Max - p));
        }
        Assert.Equal(61, m.Step(60, 1));
        Assert.Equal(48, m.Step(60, -12));
        Assert.Equal((-127, 0), m.Reach(Max));
        Assert.Equal((0, 127), m.Reach(Min));
    }

    private static PianoRowMap AMinor(params int[] used) => PianoRowMap.Folded(Min, Max, null, MidiScales.MaskAt(1), 9, used);

    [Fact]
    public void A_scale_folds_to_its_own_notes()
    {
        var m = AMinor();
        Assert.True(m.Count <= 75 && !m.IsChromatic);
        for (int r = 0; r < m.Count; r++)
        {
            Assert.Contains(m.PitchAt(r) % 12, new[] { 9, 11, 0, 2, 4, 5, 7 });
            Assert.Equal(PianoRowMark.InSet, m.Mark(r));
        }
        Assert.Equal((65, 67, 67), (m.Step(64, 1), m.Step(65, 1), m.Step(69, -1)));
        Assert.Equal([59, 62, 65], new[] { 57, 60, 64 }.Select(p => m.Step(p, 1)));   // a chord keeps its shape
    }

    [Fact]
    public void A_note_out_of_the_scale_keeps_a_marked_row()
    {
        var m = AMinor(66);
        Assert.Equal(AMinor().Count + 1, m.Count);
        Assert.Equal(PianoRowMark.OutOfScale, m.Mark(m.RowOf(66)));
    }

    [Fact]
    public void Without_a_scale_only_used_pitches_are_left()
    {
        var m = PianoRowMap.Folded(Min, Max, null, null, 0, [0, 60, 127]);
        Assert.Equal((3, 127, 0), (m.Count, m.PitchAt(0), m.PitchAt(2)));
        var empty = PianoRowMap.Folded(Min, Max, null, null, 0, []);
        Assert.True(empty.IsChromatic && empty.Count == 128);
    }

    [Fact]
    public void NoteTheEngineHasNotHeardOfGoesOnTopOfTheReloadedOnes()
    {
        var press = Press(A);
        var edit = press.Lift([1], [A, B], [0, 0], Key);
        List<MidiNote> notes = [Take, A];
        List<int> owners = [0, 0];
        Assert.Null(press.Add(edit, notes, owners, _ => -1));
        Assert.Equal([Take, A], notes);
        var now = press.Add(edit, notes, owners, s => s + 1);
        Assert.Equal(2, Assert.Single(now!).Value);
        Assert.Equal([Take, A, B], notes);
        Assert.Equal([0, 0, 1], owners);
        Assert.Equal([Take, A], press.Notes);
    }
}
