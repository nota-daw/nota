// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Application.Editing;
using Xunit;

namespace Nota.UnitTests.Areas;

/// <summary>Where a clip is after an undo or a redo of one move, or of several made in one step.</summary>
public sealed class ClipMoveHistoryTests
{
    private readonly Dictionary<int, IReadOnlyList<double>> _now = new() { [1] = [0, 4, 8, 12], [2] = [0, 4] };
    private readonly ClipMoveHistory _history = new();

    private void Edit(int track, params double[] starts)
    {
        Dictionary<int, IReadOnlyList<double>> before = new() { [track] = _now[track] }, after = new() { [track] = starts };
        _now[track] = starts;
        _history.Add(new ClipBlockMove(ArrangementMoves.AfterRemoval(before, after), before, after));
    }

    private string Step(int track, params double[] starts)
    {
        _now[track] = starts;
        var map = _history.Follow(tracks => tracks.ToDictionary(t => t, t => _now[t]));
        return map is null ? "-" : string.Join(' ', map.Where(m => m.Value is not null).OrderBy(m => m.Key).Select(m => $"{m.Key.Track}.{m.Key.Clip}>{m.Value!.Value.Track}.{m.Value.Value.Clip}"));
    }

    [Fact]
    public void FollowsOneMoveBackAndForth()
    {
        Edit(1, 4, 8, 12);
        Assert.Equal("1.0>1.1 1.1>1.2 1.2>1.3", Step(1, 0, 4, 8, 12));
        Assert.Equal("1.1>1.0 1.2>1.1 1.3>1.2", Step(1, 4, 8, 12));
    }

    [Fact]
    public void FollowsSeveralMovesOfOneStep()
    {
        Edit(1, 4, 8, 12);
        Edit(1, 8, 12);
        Assert.Equal("1.0>1.2 1.1>1.3", Step(1, 0, 4, 8, 12));
        Assert.Equal("1.2>1.0 1.3>1.1", Step(1, 8, 12));
    }

    [Fact]
    public void FollowsMovesOnSeveralTracks()
    {
        Edit(1, 4, 8, 12);
        Edit(2, 4);
        _now[1] = [0, 4, 8, 12];
        Assert.Equal("1.0>1.1 1.1>1.2 1.2>1.3 2.0>2.1", Step(2, 0, 4));
    }

    [Fact]
    public void ALaterStepElsewhereDoesNotTakeEarlierMovesBack()
    {
        Edit(1, 0, 4, 8, 13);
        Edit(1, 0, 4, 8, 12);
        Edit(2, 4);
        Assert.Equal("2.0>2.1", Step(2, 0, 4));
        Assert.Equal("1.0>1.0 1.1>1.1 1.2>1.2", Step(1, 0, 4, 8, 13));
    }

    [Fact]
    public void AnOlderMoveFromTheSamePlaceIsNotPartOfTheStep()
    {
        Edit(1, 0, 4, 8);
        _now[1] = [0, 4, 8, 12];   // put back by an edit nobody told of
        Edit(1, 4, 8, 12);
        Assert.Equal("1.0>1.1 1.1>1.2 1.2>1.3", Step(1, 0, 4, 8, 12));
    }

    [Fact]
    public void LeavesOtherStepsAlone()
    {
        Edit(1, 4, 8, 12);
        Assert.Equal("-", Step(1, 4, 8, 12));   // a note edit undone
        Assert.Equal("-", Step(1, 4, 8, 20));
        _history.Clear();
        Assert.Equal("-", Step(1, 0, 4, 8, 12));
    }

    [Fact]
    public void MovesThatCancelOutAreNotTakenBackByAnotherStep()
    {
        Edit(1, 4, 8, 12);
        Edit(1, 0, 4, 8, 12);
        Assert.Equal("-", Step(1, 0, 4, 8, 12));
    }
}
