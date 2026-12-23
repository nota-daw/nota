// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Presentation.Piano;
using Xunit;

namespace Nota.UnitTests.Piano;

/// <summary>#617: which notes a Piano Roll note drag addresses once the note list changes.</summary>
public class NoteDragTargetsTests
{
    [Fact]
    public void IndicesInsideBothListsFit() =>
        Assert.True(NoteDragTargets.Fit(noteCount: 4, ownerCount: 4, primary: 1, [1, 3], pressCount: 4));

    [Theory]
    [InlineData(4, 3, 1, 4)]   // owners out of step with the notes
    [InlineData(4, 4, -1, 4)]  // no primary note
    [InlineData(2, 2, 1, 4)]   // a held index past the notes now
    [InlineData(4, 4, 1, 3)]   // a held index past the notes at the press
    public void AnIndexPastEitherListDoesNotFit(int notes, int owners, int primary, int press) =>
        Assert.False(NoteDragTargets.Fit(notes, owners, primary, [1, 3], press));

    [Fact]
    public void AReloadThatChangesTheCountDropsTheNextMoveOnce()
    {
        var targets = new NoteDragTargets();
        targets.Reloaded(countsOnPress: true, noteCount: 3, pressCount: 4);
        Assert.True(targets.Drops(true, 3, 3, 0, [0], 3));
        Assert.False(targets.Drops(true, 3, 3, 0, [0], 3));
    }

    [Fact]
    public void AReloadWithTheSameCountKeepsTheDrag()
    {
        var targets = new NoteDragTargets();
        targets.Reloaded(countsOnPress: true, noteCount: 4, pressCount: 4);
        Assert.False(targets.Drops(true, 4, 4, 0, [0], 4));
    }

    [Fact]
    public void ADragThatHoldsNoIndicesIsNeverDroppedAndForgetsTheMark()
    {
        var targets = new NoteDragTargets();
        targets.Reloaded(countsOnPress: true, noteCount: 3, pressCount: 4);
        Assert.False(targets.Drops(false, 0, 0, -1, [], 0));
        Assert.False(targets.Drops(true, 3, 3, 0, [0], 3));
    }

    [Fact]
    public void AValueDragIsNotMarkedByACountChange()
    {
        var targets = new NoteDragTargets();
        targets.Reloaded(countsOnPress: false, noteCount: 5, pressCount: 4);
        Assert.False(targets.Drops(true, 5, 5, 0, [0], 5));
    }

    [Fact]
    public void RemapFollowsNotesRenumberedByAnInsertion()
    {
        // Held: indices 0 and 2 ("a", "c"); a take inserted "x" before them.
        string[] before = ["a", "b", "c"];
        string[] after = ["x", "a", "b", "c"];
        var remapped = NoteDragTargets.Remap([2, 0], i => before[i], after.Length, i => after[i]);
        Assert.Equal(new Dictionary<int, int> { [0] = 1, [2] = 3 }, remapped);
    }

    [Fact]
    public void RemapMatchesEqualNotesOnceEachInOrder()
    {
        string[] before = ["a", "a"];
        string[] after = ["b", "a", "a"];
        var remapped = NoteDragTargets.Remap([1, 0], i => before[i], after.Length, i => after[i]);
        Assert.Equal(new Dictionary<int, int> { [0] = 1, [1] = 2 }, remapped);
    }

    [Fact]
    public void RemapIsNullWhenAHeldNoteIsGone()
    {
        string[] before = ["a", "b"];
        string[] after = ["a"];
        Assert.Null(NoteDragTargets.Remap([0, 1], i => before[i], after.Length, i => after[i]));
    }
}
