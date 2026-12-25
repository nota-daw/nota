// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Application.Editing;
using Nota.Application.Editing.EditTools;
using Xunit;

namespace Nota.UnitTests.Areas;

/// <summary>The slot on the clip clipboard and the shared tool state (#1247, 046).</summary>
public sealed class ClipToolsTests
{
    private static readonly object Project = new();

    private static SlotClipboard<string> Take(string?[] slots, int scene, bool cut = true)
        => new(Project, 7, scene, cut, slots);

    private static void Look(SlotClipboard<string> slot, params string?[] slots) => slot.Look(slots);

    [Fact]
    public void ARowEditMovesTheReferenceWithItsClip()
    {
        var slot = Take(["a", "b", "c"], 1);
        slot.RowsMoved(s => s + 1, [null, "a", "b", "c"]);
        Assert.Equal((7, 2, true, false), (slot.TrackId, slot.Scene, slot.Cut, slot.IsEmpty));
        slot.RowsMoved(s => s == 2 ? -1 : s, [null, "a", "c"]);
        Assert.True(slot.IsEmpty);
    }

    [Fact]
    public void AnIdenticalClipDoesNotTakeThePlaceOfTheOneTheGridMoved()
    {
        var slot = Take(["b", "b", "c"], 1);
        slot.RowsMoved(s => s - 1, ["b", "c"]);
        Look(slot, "b", "c");
        Assert.Equal(0, slot.Scene);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void UndoOfARowMoveFindsItAmongItsCopies(int scene)
    {
        var slot = Take(["a", "b", "b", "c"], scene);
        slot.RowsMoved(s => s == 0 ? 3 : s - 1, ["b", "b", "c", "a"]);
        Look(slot, "a", "b", "b", "c");
        Assert.Equal((scene, false), (slot.Scene, slot.IsEmpty));
    }

    [Fact]
    public void OnlyAnotherClipInItsOwnSlotReplacesIt()
    {
        var slot = Take(["a", "b"], 1);
        slot.Replaced(7, 0);
        slot.Replaced(8, 1);
        Assert.False(slot.IsEmpty);
        slot.Replaced(7, 1);
        Assert.True(slot.IsEmpty);
    }

    [Fact]
    public void ALookFindsTheClipWhereAnUnannouncedEditPutIt()
    {
        var slot = Take(["a", "b", "c"], 1);
        Look(slot, "b", "c");
        Assert.Equal((0, false), (slot.Scene, slot.IsEmpty));
        Look(slot, "x", "y", "b");
        Assert.Equal((2, false), (slot.Scene, slot.IsEmpty));
    }

    [Fact]
    public void AnEditInPlaceKeepsTheReferenceAndIsWhatALaterLookFinds()
    {
        var slot = Take(["a", "b", "c"], 1);
        Look(slot, "a", "b2", "c");
        Assert.Equal((1, false), (slot.Scene, slot.IsEmpty));
        Look(slot, "b2", "c");
        Assert.Equal((0, false), (slot.Scene, slot.IsEmpty));
    }

    [Theory]
    [InlineData(1, false, "b", "b2", "b")]        // renamed or resized: still this clip
    [InlineData(1, true, "b", null, "b")]         // deleted: no copy takes its place
    [InlineData(2, false, "x", "b", "b", "b")]    // a row above it
    public void ACopyOfTheClipIsNotTakenForIt(int scene, bool gone, params string?[] slots)
    {
        var slot = Take(["b", "b", "b"], 1);
        Look(slot, slots);
        Assert.Equal((scene, gone), (slot.Scene, slot.IsEmpty));
    }

    [Theory]
    [InlineData(0, true)]    // either of the two may be the one that went
    [InlineData(1, true)]
    [InlineData(2, false)]   // the one below them only moved up
    public void DeletingOneOfTwoCopiesLeavesNeither(int scene, bool gone)
    {
        var slot = Take(["b", "b", "c"], scene);
        Look(slot, "b", "c");
        Assert.Equal(gone, slot.IsEmpty);
        if (!gone) Assert.Equal(1, slot.Scene);
    }

    // Dragged to the empty slot while a copy stays behind: which one is this clip cannot be told.
    [Theory]
    [InlineData("a", "a", "c", null, null, "a", "c", "a")]
    [InlineData("a", "c", "a", null, null, "c", "a", "a")]
    public void AMoveAmongCopiesLeavesNothingToPaste(string? a, string? b, string? c, string? d, params string?[] now)
    {
        var slot = Take([a, b, c, d], 0);
        Look(slot, now);
        Assert.True(slot.IsEmpty);
    }

    [Fact]
    public void AMoveWithoutACopyIsFollowed()
    {
        var slot = Take(["a", "b", "b", null], 0);
        Look(slot, null, "b", "b", "a");
        Assert.Equal((3, false), (slot.Scene, slot.IsEmpty));
    }

    [Theory]
    [InlineData("a", null, "c")]   // its slot is empty
    [InlineData("a", "c")]         // its row is gone and the next one moved up
    public void AClipThatIsGoneLeavesNothingToPaste(params string?[] slots)
    {
        var slot = Take(["a", "b", "c"], 1);
        Look(slot, slots);
        Assert.True(slot.IsEmpty);
        Look(slot, "a", "b", "c");
        Assert.True(slot.IsEmpty);
    }

    [Fact]
    public void APastedCutIsACopyFromItsNewPlace()
    {
        var slot = Take(["a", "b", null], 1);
        Look(slot, "a", null, "c");   // the move emptied its slot before the paste is told of it
        slot.Moved(9, 2, [null, null, "b"]);
        Assert.Equal((9, 2, false, false), (slot.TrackId, slot.Scene, slot.Cut, slot.IsEmpty));
        Assert.True(slot.IsFrom(Project));
        Assert.False(slot.IsFrom(new object()));
    }

    [Fact]
    public void AToolThatAnEditorDoesNotOfferStaysPickedForTheOther()
    {
        var state = new ToolState();
        state.SetPrimary(EditTool.Paint);
        Assert.Equal(EditTool.Select, state.ActiveFor(ToolEditor.Audio));
        Assert.Equal(EditTool.Paint, state.ActiveFor(ToolEditor.Midi));
        state.Hold(true);
        Assert.Equal(EditTool.Draw, state.ActiveFor(ToolEditor.Audio));
        state.Hold(false);
        Assert.Equal(EditTool.Paint, state.Primary);
    }
}
