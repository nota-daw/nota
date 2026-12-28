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

    // A move of these tracks, made in the undo step with this number.
    private void Edit(ulong step, params (int Track, double[] Starts)[] tracks)
    {
        Dictionary<int, IReadOnlyList<double>> before = tracks.ToDictionary(t => t.Track, t => _now[t.Track]);
        Dictionary<int, IReadOnlyList<double>> after = tracks.ToDictionary(t => t.Track, t => (IReadOnlyList<double>)t.Starts);
        foreach (var (track, starts) in tracks) _now[track] = starts;
        _history.Add(new ClipBlockMove(ArrangementMoves.AfterRemoval(before, after), before, after), step);
    }

    // Clips moved along their track, none past another.
    private void Shift(ulong step, int track, double[] starts)
    {
        var before = new Dictionary<int, IReadOnlyList<double>> { [track] = _now[track] };
        _now[track] = starts;
        var after = new Dictionary<int, IReadOnlyList<double>> { [track] = starts };
        var map = Enumerable.Range(0, starts.Length).ToDictionary(i => (track, i), i => ((int, int)?)(track, i));
        _history.Add(new ClipBlockMove(map, before, after), step);
    }

    // The tracks after an undo or a redo, and the clips it moved, by track.
    private string Step(params (int Track, double[] Starts)[] tracks)
    {
        var was = new Dictionary<int, IReadOnlyList<double>>(_now);
        foreach (var (track, starts) in tracks) _now[track] = starts;
        var map = _history.Follow(ids => ids.ToDictionary(t => t, t => was[t]), ids => ids.ToDictionary(t => t, t => _now[t]), (a, b) => a == b);
        return map is null ? "-" : string.Join(' ', map.Where(m => m.Value is { } to && to != m.Key).OrderBy(m => m.Key)
            .Select(m => $"{m.Key.Track}.{m.Key.Clip}>{m.Value!.Value.Track}.{m.Value.Value.Clip}"));
    }

    [Fact]
    public void FollowsOneMoveBackAndForth()
    {
        Edit(1, (1, [4, 8, 12]));
        Assert.Equal("1.0>1.1 1.1>1.2 1.2>1.3", Step((1, [0, 4, 8, 12])));
        Assert.Equal("1.1>1.0 1.2>1.1 1.3>1.2", Step((1, [4, 8, 12])));
    }

    [Fact]
    public void FollowsSeveralMovesOfOneStep()
    {
        Edit(1, (1, [4, 8, 12]));
        Edit(1, (1, [8, 12]));
        Assert.Equal("1.0>1.2 1.1>1.3", Step((1, [0, 4, 8, 12])));
        Assert.Equal("1.2>1.0 1.3>1.1", Step((1, [8, 12])));
    }

    [Fact]
    public void FollowsOneStepOnSeveralTracks()
    {
        Edit(1, (1, [4, 8, 12]));
        Edit(1, (2, [4]));
        Assert.Equal("1.0>1.1 1.1>1.2 1.2>1.3 2.0>2.1", Step((1, [0, 4, 8, 12]), (2, [0, 4])));
    }

    [Fact]
    public void ATrackTheStepLeftAloneDoesNotHideIt()
    {
        Edit(1, (1, [4, 8, 12]), (2, [0, 4]));
        Edit(1, (1, [8, 12]), (2, [0, 4]));
        Assert.Equal("1.0>1.2 1.1>1.3", Step((1, [0, 4, 8, 12])));
    }

    [Fact]
    public void AnEarlierStepIsNotTakenAlong()
    {
        Edit(1, (2, [0]));
        _now[2] = [0, 4];   // another clip drawn where that one was
        Edit(2, (1, [4, 8, 12]));
        Assert.Equal("1.0>1.1 1.1>1.2 1.2>1.3", Step((1, [0, 4, 8, 12])));
        Assert.Equal("1.1>1.0 1.2>1.1 1.3>1.2", Step((1, [4, 8, 12])));
    }

    [Fact]
    public void AClipDrawnBackAndUndoneIsNotTheMove()
    {
        Edit(1, (2, [0]));
        _now[2] = [0, 4];   // drawn
        Assert.Equal("-", Step((1, [0, 4, 8])));   // something else undone
        Assert.Equal("-", Step((2, [0])));         // the drawn clip undone
        Assert.Equal("", Step((2, [0, 4])));       // and now the move
    }

    [Fact]
    public void AStepThatEndsWhereItBeganIsPassed()
    {
        Edit(1, (1, [4, 8, 12]));
        Shift(2, 1, [4, 8, 20]);   // away and back in one step
        Shift(2, 1, [4, 8, 12]);
        Assert.Equal("-", Step());
        Assert.Equal("1.0>1.1 1.1>1.2 1.2>1.3", Step((1, [0, 4, 8, 12])));
        Assert.Equal("1.1>1.0 1.2>1.1 1.3>1.2", Step((1, [4, 8, 12])));
        Assert.Equal("-", Step());
        Assert.Equal("1.0>1.1 1.1>1.2 1.2>1.3", Step((1, [0, 4, 8, 12])));
    }

    [Fact]
    public void LeavesOtherStepsAlone()
    {
        Edit(1, (1, [4, 8, 12]));
        Assert.Equal("-", Step());   // a note edit undone
        Assert.Equal("-", Step((1, [4, 8, 20])));
        _history.Clear();
        Assert.Equal("-", Step((1, [0, 4, 8, 12])));
    }

    [Fact]
    public void AStepThatEndsWhereItBeganIsNotTakenBackByAnother()
    {
        Edit(1, (1, [4, 8, 12]));
        Edit(1, (1, [0, 4, 8, 12]));
        Assert.Equal("-", Step());
    }
}
