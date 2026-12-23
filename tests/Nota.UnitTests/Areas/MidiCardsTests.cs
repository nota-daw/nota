// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Presentation.Devices;
using Xunit;

namespace Nota.UnitTests.Areas;

public class MidiCardsTests
{
    [Fact]
    public void OnlyTheLastViewParameterControlsSize()
    {
        string[] names = ["View", "Rate", "View", "Preview"];
        Assert.Equal(2, MidiCardSize.FindView(names.Length, i => names[i]));
        Assert.Equal(-1, MidiCardSize.FindView(2, i => new[] { "view", "Preview" }[i]));
        Assert.Equal(-1, MidiCardSize.FindView(0, _ => throw new InvalidOperationException()));
    }

    [Fact]
    public void HeaderOrderIsIndependentOfStoredValues()
    {
        Nota.Application.CardSize[] order = [Nota.Application.CardSize.S, Nota.Application.CardSize.L, Nota.Application.CardSize.XL];
        for (int i = 0; i < order.Length; i++)
        {
            Assert.Equal(i, MidiCardSize.Segment(order[i]));
            Assert.Equal(order[i], MidiCardSize.Size(i));
        }
        Assert.Equal(Nota.Application.CardSize.L, MidiCardSize.Size(-1));
    }
}
