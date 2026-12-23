// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Presentation.Devices;
using Xunit;

namespace Nota.UnitTests.Areas;

public class TwinTests
{
    [Fact]
    public void AContinuousGestureAndASwitchEachBracketOneEdit()
    {
        string[] ids = ["lo.a.cut", "lo.b.cut"];
        var calls = new List<string>();
        var parameters = new TwinParameters(ids.Length, i => ids[i], _ => 0,
            (i, v) => calls.Add($"set {i} {v:0}"), id => calls.Add("begin " + id), id => calls.Add("end " + id));
        parameters.Begin(ids[1]);
        parameters.Set(ids[1], -1);
        parameters.Set(ids[1], 2);
        parameters.End(ids[1]);
        parameters.Once(ids[0], 1);
        parameters.Once("missing", 1);
        Assert.Equal(new[] { "begin lo.b.cut", "set 1 0", "set 1 1", "end lo.b.cut",
            "begin lo.a.cut", "set 0 1", "end lo.a.cut" }, calls);
    }

    [Fact]
    public void ARebuildReadsExistingValuesAndUsesOnlyTheCurrentTarget()
    {
        float value = 0.4f;
        int retired = 0;
        var first = new TwinParameters(1, _ => "a", _ => value, (_, _) => retired++, _ => retired++, _ => retired++);
        Assert.Equal(value, first.Get("a"));
        var next = new TwinParameters(2, i => i == 0 ? "b" : "a", _ => value,
            (i, v) => { Assert.Equal(1, i); value = v; }, _ => { }, _ => { });
        Assert.Equal(0.4f, next.Get("a"));
        next.Once("a", 0.7f);
        Assert.Equal(0.7f, value);
        Assert.Equal(0, retired);
    }
}
