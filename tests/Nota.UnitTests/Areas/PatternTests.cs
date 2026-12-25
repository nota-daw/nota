// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Engine;
using Nota.Presentation.Pattern;
using Xunit;

namespace Nota.UnitTests.Areas;

/// <summary>The clip under the step grid: step and row edits, addressed by the row's pitch.</summary>
public sealed class PatternTests
{
    private static readonly MidiNote Kick = new(36, 0, 0.25, 0.8f), Snare = new(38, 1, 0.25, 0.7f), Hat = new(42, 0.5, 0.25, 0.6f);

    private static PatternClip Clip(params MidiNote[] notes)
    {
        var clip = new PatternClip();
        clip.Load(notes, 4);
        return clip;
    }

    [Fact]
    public void It_knows_its_own_notes_from_another_edit()
    {
        var clip = Clip(Kick, Snare);
        Assert.True(clip.Holds([Kick, Snare]));
        Assert.True(clip.Holds([Snare, Kick]));   // the engine's order, not the grid's
        Assert.False(clip.Holds([Kick]));
        Assert.False(clip.Holds([Kick, Snare with { Velocity = 0.5f }]));
        Assert.True(clip.Paint(36, StepResolution.Quarter, 1, true, 0.5f));
        Assert.False(clip.Holds([Kick, Snare]));
    }

    [Fact]
    public void A_step_that_already_is_as_asked_changes_nothing()
    {
        var clip = Clip(Kick);
        Assert.False(clip.Paint(36, StepResolution.Quarter, 0, true, 0.5f));
        Assert.False(clip.Paint(36, StepResolution.Quarter, 1, false, 0.5f));
        Assert.False(clip.Paint(36, StepResolution.Quarter, 4, true, 0.5f));   // past the clip's end
        Assert.True(clip.Holds([Kick]));
    }

    [Fact]
    public void Every_step_size_reads_the_same_notes()
    {
        var clip = Clip(Kick, new(36, 1.0 / 3, 0.2, 0.7f), new(36, 3.3, 0.2, 0.7f));
        foreach (var res in StepResolution.DetectOrder) Assert.Equal(3, clip.Cells(36, res).Sum(c => c.Notes.Length));
        Assert.True(clip.Holds([Kick, new(36, 1.0 / 3, 0.2, 0.7f), new(36, 3.3, 0.2, 0.7f)]));
    }

    [Fact]
    public void A_new_note_on_a_silenced_row_comes_in_muted()
    {
        var clip = Clip(Kick, Snare);
        clip.ToggleMute(36);
        clip.Paint(36, StepResolution.Quarter, 2, true, 0.5f);
        clip.SetVelocity(36, StepResolution.Quarter, 3, 0.5f, addWhenEmpty: true);
        Assert.All(clip.Notes.Where(n => n.Pitch == 36), n => Assert.True(n.IsMuted));
        clip = Clip(Kick, Snare);
        clip.ToggleSolo(36);
        clip.Accent(42, StepResolution.Quarter, 0);   // an empty row beside the soloed one
        Assert.True(clip.Muted(42));
        Assert.True(clip.Soloed(36));
    }

    [Fact]
    public void Unsolo_puts_back_the_mutes_from_before()
    {
        var clip = Clip(Kick, Snare with { IsMuted = true }, Hat);
        Assert.True(clip.ToggleSolo(36));
        Assert.True(clip.ToggleSolo(42));   // the solo moves; what it puts back stays the same
        Assert.True(clip.ToggleSolo(42));
        Assert.True(clip.Holds([Kick, Snare with { IsMuted = true }, Hat]));
    }

    [Fact]
    public void A_row_moved_while_another_is_soloed_keeps_its_own_mute()
    {
        var clip = Clip(Kick, Snare with { IsMuted = true }, Hat);
        clip.ToggleSolo(36);
        Assert.True(clip.Repitch(38, 39));
        clip.ToggleSolo(36);
        Assert.True(clip.Muted(39));
        Assert.False(clip.Muted(42));
    }

    [Fact]
    public void Clearing_takes_only_the_named_rows()
    {
        var clip = Clip(Kick, Snare, Hat);
        Assert.False(clip.Clear(40));
        Assert.True(clip.Clear(36, 42));
        Assert.True(clip.Holds([Snare]));
        Assert.False(clip.HasNotes(36));
    }
}
