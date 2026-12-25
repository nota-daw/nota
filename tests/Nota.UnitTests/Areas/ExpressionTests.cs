// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Application.Editing;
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

    [Fact]
    public void Picked_points_follow_their_note_and_let_go_when_it_changes()
    {
        (float, float)[] curve = [(0, 0), (1, 1)];
        var picked = new PickedPoints();
        picked.Add((0, 1), A, curve);
        Assert.False(picked.DropStale([A], _ => curve));

        var lifted = picked.Lift();
        Assert.Empty(picked);
        picked.PutBack(lifted, new Dictionary<int, int> { [0] = 1 });
        Assert.Equal([(1, 1)], picked);
        Assert.False(picked.DropStale([B, A], _ => curve));

        Assert.True(picked.DropStale([B, A], _ => [(0, 0)]));
        picked.Add((0, 0), A, curve);
        Assert.True(picked.DropStale([B], _ => curve));
        Assert.Empty(picked);
    }

    private const ExpressionDimension Bend = ExpressionDimension.Bend, Pressure = ExpressionDimension.Pressure;
    private static ExpressionPoint P(ExpressionDimension d, float beat, float value) => new((int)d, beat, value);

    [Fact]
    public void An_edit_of_one_dimension_leaves_the_others()
    {
        ExpressionPoint[] stored = [P(Bend, 0, 1), P(ExpressionDimension.BendRoute, 0, 5), P(Pressure, 1, 0.4f)];
        var changed = ExpressionCurve.With(stored, Pressure, [(0, 0.1f)]);
        Assert.Equal([P(Bend, 0, 1), P(ExpressionDimension.BendRoute, 0, 5), P(Pressure, 0, 0.1f)], changed);
        Assert.Equal([P(Pressure, 1, 0.4f)], ExpressionCurve.With(stored, Bend, null));   // the route goes with the bend
        Assert.Contains(P(ExpressionDimension.BendRoute, 0, BendRouting.StandardMidi), ExpressionCurve.With([], Bend, [(0, 1)]));
    }

    [Fact]
    public void A_stroke_changes_only_the_stretch_it_covers()
    {
        var drawn = ExpressionCurve.Draw([(0, 0), (4, 1)], [(3, 1), (4, 0.5f)], start: 2, length: 4, neutral: 0);
        Assert.Equal(0.25f, ExpressionCurve.ValueAt(drawn, 0.999f, 0), 3);
        Assert.Equal((1f, 1f), drawn[2]);
        Assert.Equal(0.5f, ExpressionCurve.ValueAt(drawn, 2, 0));
        Assert.Equal(0.75f, ExpressionCurve.ValueAt(drawn, 3, 0), 3);
        // With nothing after the stroke its last value holds, and a stroke past the note stays inside it.
        Assert.Equal([(0f, 1f), (1f, 0.5f)], ExpressionCurve.Draw([], [(2, 1), (9, 0.5f)], 2, 1, 0));
    }

    [Fact]
    public void Both_halves_of_a_split_keep_the_value_at_the_cut()
    {
        var (before, after) = ExpressionCurve.Split([P(Pressure, 0, 0), P(Pressure, 2, 1), P(ExpressionDimension.BendRoute, 0, 5)], 1);
        Assert.Equal([P(Pressure, 0, 0), P(Pressure, 1, 0.5f), P(ExpressionDimension.BendRoute, 0, 5)], before);
        Assert.Equal([P(Pressure, 1, 1), P(Pressure, 0, 0.5f), P(ExpressionDimension.BendRoute, 0, 5)], after);
    }

    [Fact]
    public void Resizing_a_note_stretches_its_pitch_only()
    {
        Assert.Equal([P(Bend, 2, 1), P(Pressure, 1, 1), P(ExpressionDimension.LiltSettings, 3, 1)],
            ExpressionCurve.StretchPitch([P(Bend, 1, 1), P(Pressure, 1, 1), P(ExpressionDimension.LiltSettings, 3, 1)], 2));
        Assert.Null(ExpressionCurve.StretchPitch([P(Pressure, 1, 1)], 2));
    }

    [Fact]
    public void Thinning_keeps_the_points_that_shape_the_curve()
    {
        (double, float)[] line = [(0, 0), (1, 0.5f), (2, 1), (3, 0)];
        Assert.Equal([(0, 0), (2, 1), (3, 0)], CurveThinning.Thin(line, 0.01f, q => (q.Item1, q.Item2)));
    }

    [Fact]
    public void Switch_blocks_move_without_touching_their_neighbours()
    {
        AutomationPoint[] pedal = [new(0, 0), new(1, 1), new(2, 0), new(6, 1)];
        var blocks = ControllerBlocks.Of(pedal, 8);
        Assert.Equal([new ControllerBlock(1, 2, 1, 2), new ControllerBlock(6, 8, 3, -1)], blocks);
        var moved = ControllerBlocks.Overwrite(ControllerBlocks.Without(pedal, blocks[0]), 3, 4, [new(3, 1)], 8);
        Assert.Equal([new(0, 0), new(3, 1), new(4, 0), new(6, 1)], moved);
        Assert.Equal((1f, 0f), (ControllerBlocks.ValueAt(moved, 3.5), ControllerBlocks.ValueAt(moved, 5)));
    }

    [Fact]
    public void A_stored_controller_keeps_one_point_per_beat()
    {
        AutomationPoint[] raw = [new(2, 0.3f), new(1, 1), new(1, 0.6f)];
        Assert.Equal([new(1, 0.6f), new(2, 0.3f)], ControllerBlocks.Normalize(raw, isSwitch: false));
        Assert.Equal([new(0, 0), new(1, 1)], ControllerBlocks.Normalize([new(1, 1), new(2, 1)], isSwitch: true));
    }
}
