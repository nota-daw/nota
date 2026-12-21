// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Engine;
using Nota.Presentation;
using Xunit;

namespace Nota.UnitTests.Areas;

public class RackTests
{
    [Fact]
    public void OnlyTheSelectedPathMatches()
    {
        var target = new MacroTarget(2, -1, 4);
        var selected = new RackMapping(3, 2, -1, 4, 0, 1);
        var other = selected with { Chain = 1 };
        var mappings = new List<RackMapping> { other, selected, selected with { Device = 0 },
            selected with { Parameter = 5 }, selected with { Macro = 0 } };
        Assert.Equal(1, mappings.RemoveAll(m => target.Matches(m, 3)));
        Assert.Contains(other, mappings);
        Assert.Single(mappings, m => target.Matches(m));
    }

    [Fact]
    public void RebuildResolvesTheCurrentNote()
    {
        var notes = new List<int> { 36, 42, 38 };
        int Resolve(int note) => PadLookup.Find(note, notes.Count, i => notes[i]);
        Assert.Equal([0, 2, 1], PadLookup.Loaded(notes.Count, i => notes[i]));
        Assert.Equal(1, Resolve(42));
        notes.RemoveAt(1);
        Assert.Equal(-1, Resolve(42));
        Assert.Equal(1, Resolve(38));
        notes.Add(-1);
        notes.Add(42);
        Assert.Equal(3, Resolve(42));
        Assert.Equal([0, 1, 3], PadLookup.Loaded(notes.Count, i => notes[i]));
    }
}
