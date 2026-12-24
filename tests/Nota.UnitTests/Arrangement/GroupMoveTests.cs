// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Application.Editing;
using Nota.Presentation.Arrangement;
using Xunit;

namespace Nota.UnitTests.Arrangement;

public class GroupMoveTests
{
    // Rows: 0 instrument, 1 instrument, 2 audio, 3 instrument, 4 instrument, 5 group, 6 audio,
    // 7 instrument.
    private static readonly GroupMoveRow[] Rows =
    [
        new(10, true, true), new(11, true, true), new(12, false, true),
        new(13, true, true), new(14, true, true), new(15, false, false), new(16, false, true),
        new(17, true, true),
    ];

    private static GroupMovePolicy Policy(params GroupMoveMember[] members) => new(Rows, members);

    [Theory]
    [InlineData(3, false)]
    [InlineData(3, true)]
    [InlineData(-3, false)]
    public void G1_LegalShiftIsKeptWhole(int requested, bool copy)
    {
        var policy = requested < 0 ? Policy(new(3, false), new(4, false)) : Policy(new(0, false), new(1, false));
        Assert.Equal(requested, policy.Shift(requested, copy));
    }

    [Theory]
    [InlineData(1)]    // row 1 + 1 is the audio row: the whole group stays
    [InlineData(4)]    // row 1 + 4 is the group row and not an instrument
    [InlineData(7)]    // row 0 + 7 exists, row 1 + 7 does not
    [InlineData(-1)]   // row 0 - 1 does not exist
    public void G1_OneInvalidDestinationZeroesTheWholeShift(int requested)
    {
        var policy = Policy(new(0, false), new(1, false));
        Assert.Equal(0, policy.Shift(requested, copy: false));
        Assert.Equal(0, policy.Shift(requested, copy: true));
    }

    [Fact]
    public void G1_MixedKindsNeedMatchingRowsForEveryClip()
    {
        // An audio clip on row 2 and an instrument clip on row 3: one or two rows down puts the
        // audio clip on an instrument row; four rows down puts each on its own kind.
        var policy = Policy(new(2, false), new(3, false));
        Assert.Equal(0, policy.Shift(1, copy: false));
        Assert.Equal(0, policy.Shift(2, copy: false));
        Assert.Equal(4, policy.Shift(4, copy: false));
    }

    [Fact]
    public void G1_ZeroRequestIsZeroEvenWithoutMembers()
    {
        Assert.Equal(0, Policy(new GroupMoveMember(0, false)).Shift(0, copy: false));
        Assert.Equal(0, Policy().Shift(0, copy: true));
        Assert.Equal(2, Policy().Shift(2, copy: false));
    }

    [Fact]
    public void G1_TheShiftDoesNotDependOnHowOftenItIsAsked()
    {
        // Preview and drop ask the same policy: the answer never drifts with repeated calls.
        var policy = Policy(new(0, false), new(1, false));
        int[] asked = [1, 3, 2, 3, -1, 3];
        Assert.Equal([0, 3, 0, 3, 0, 3], asked.Select(r => policy.Shift(r, copy: false)));
    }

    [Fact]
    public void G2_PartnerKeepsItsTrackOnMoveAndDoesNotLimitTheShift()
    {
        // Picked clip on row 0, its linked partner on row 1. Two rows down would put the partner
        // on the audio row, but a moved partner stays home.
        var policy = Policy(new(0, false), new(1, true));
        Assert.Equal(3, policy.Shift(3, copy: false));
        Assert.Equal(1, policy.Shift(1, copy: false));
    }

    [Fact]
    public void G2_CopyChecksThePartnersDestination()
    {
        var policy = Policy(new(0, false), new(1, true));
        Assert.Equal(0, policy.Shift(1, copy: true));
        Assert.Equal(3, policy.Shift(3, copy: true));
    }

    [Fact]
    public void G2_CopyRefusesAGroupRow()
    {
        // An audio clip on row 6 copied one row up lands on the group row.
        var policy = Policy(new GroupMoveMember(6, false));
        Assert.Equal(0, policy.Shift(-1, copy: true));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void G1_NoClipLandsOnARowThatHoldsNone(bool copy)
    {
        // The audio clip on row 6 one row up is the group row: an audio-kind row that holds no
        // clips. The drag preview used to draw it there and the engine refused it on drop.
        var policy = Policy(new GroupMoveMember(6, false));
        Assert.Equal(0, policy.Shift(-1, copy));
        GroupMoveRow[] withReturn = [new(1, false, true), new(2, false, false)];
        Assert.Equal(0, new GroupMovePolicy(withReturn, [new(0, false)]).Shift(1, copy));
    }

    [Fact]
    public void G2_ThePolicyKeepsTheRowsItStartedWith()
    {
        var rows = new List<GroupMoveRow>(Rows);
        var policy = new GroupMovePolicy(rows, [new(0, false)]);
        rows.RemoveAt(2);
        Assert.Equal(Rows, policy.Rows);
        Assert.Equal(0, policy.Shift(2, copy: false));
    }

    [Fact]
    public void G2_ARowChangeUnderTheDragIsSeen()
    {
        var policy = Policy(new GroupMoveMember(0, false));
        int[] same = Rows.Select(r => r.TrackId).ToArray();
        Assert.True(policy.Matches(same, static id => id));
        Assert.False(policy.Matches(same.Skip(1).ToArray(), static id => id));              // a row removed
        Assert.False(policy.Matches(same.Append(99).ToArray(), static id => id));           // a row added
        Assert.False(policy.Matches(same.Reverse().ToArray(), static id => id));            // rows reordered
    }

    [Fact]
    public void G2_EachClipLandsOnTheTrackThePreviewDrew()
    {
        var policy = Policy(new GroupMoveMember(0, false), new GroupMoveMember(1, true));
        int shift = policy.Shift(3, copy: false);
        Assert.Equal([13, 11], new[] { policy.TrackFor(0, shift, copy: false), policy.TrackFor(1, shift, copy: false) });
        Assert.Equal([13, 14], new[] { policy.TrackFor(0, shift, copy: true), policy.TrackFor(1, shift, copy: true) });
        Assert.Equal([10, 11], new[] { policy.TrackFor(0, 0, copy: false), policy.TrackFor(1, 0, copy: true) });
    }

    [Fact]
    public void G1_RefusesAMemberOutsideItsRows()
        => Assert.Throws<ArgumentOutOfRangeException>(() => Policy(new GroupMoveMember(8, false)));

    // Keyboard moves (⌥↑/⌥↓) skip rows instead of refusing them. These cases moved here from the
    // smoke test unchanged; the engine reindexing and undo cases stay in the smoke test.
    private static readonly bool[] FourRows = [true, false, true, true];
    private static bool Accepts(int from, int to) => FourRows[from] == FourRows[to];

    [Fact]
    public void RowShift_SkipsATrackThatCannotTakeTheClip()
        => Assert.Equal(2, ArrangementMoves.RowShift([0], 4, +1, Accepts));

    [Fact]
    public void RowShift_AtTheLastTrackDoesNothing()
        => Assert.Equal(0, ArrangementMoves.RowShift([2, 3], 4, +1, Accepts));

    [Fact]
    public void RowShift_ABlockMovesUntilEveryClipLandsOnATrackThatTakesIt()
    {
        bool[] five = [true, true, false, true, true];
        Assert.Equal(-3, ArrangementMoves.RowShift([3, 4], 5, -1, (f, t) => five[f] == five[t]));
    }

    [Fact]
    public void RowShift_NoShiftWhenTheBlockCannotFitOnMatchingTracks()
        => Assert.Equal(0, ArrangementMoves.RowShift([2, 3], 4, -1, Accepts));
}
