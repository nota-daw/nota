// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Application.Editing;
using Xunit;

namespace Nota.UnitTests.Areas;

/// <summary>Which clip is which after an edit that only left other indices behind.</summary>
public sealed class ClipFollowTests
{
    // "content@start" for clips of four beats.
    private static ClipFace[] Clips(string text) => text.Split(' ', StringSplitOptions.RemoveEmptyEntries)
        .Select(c => new ClipFace(double.Parse(c[2..]), 4, c[0])).ToArray();

    [Theory]
    [InlineData("a@0 b@4 c@8", "a@0 b@4 c@8", "0 1 2")]   // untouched
    [InlineData("a@0 b@4 c@8", "b@4 c@8", "- 0 1")]       // the first one went
    [InlineData("a@0 b@4 c@8", "b@0 c@4", "- 0 1")]       // went, and the rest closed the gap
    [InlineData("a@0 b@4 c@8", "a@0 x@4 c@8", "0 1 2")]   // one was edited
    [InlineData("a@0 b@4 c@8", "a@0 b@6 c@8", "0 1 2")]   // one was moved
    [InlineData("a@0 b@4 c@8", "x@4 c@8", "- 0 1")]       // edited, and the first one went
    [InlineData("a@0 b@4", "n@2 a@0 b@4", "1 2")]         // a new one came first
    [InlineData("a@0 a@4 a@8", "a@4 a@8", "- 0 1")]       // copies are told apart by where they are
    [InlineData("a@0 b@4", "c@2", "- -")]
    [InlineData("a@0", "", "-")]
    public void FollowsEachClip(string before, string after, string want)
        => Assert.Equal(want, string.Join(' ', ClipFollow.Map(Clips(before), Clips(after)).Select(i => i?.ToString() ?? "-")));

    [Fact]
    public void KnowsWhenNothingMoved()
    {
        Assert.True(ClipFollow.IsIdentity([0, 1]));
        Assert.False(ClipFollow.IsIdentity([0, null]));
        Assert.False(ClipFollow.IsIdentity([1, 0]));
    }
}
