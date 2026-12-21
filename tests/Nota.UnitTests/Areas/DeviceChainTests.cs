// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Presentation;
using Xunit;

namespace Nota.UnitTests.Areas;

public class DeviceChainTests
{
    [Fact]
    public void SelectionAndDropShareTheSameGap()
    {
        var selection = new DeviceSelection();
        selection.Set([new(DeviceSection.Audio, 3), new(DeviceSection.Midi, 0), new(DeviceSection.Audio, 1)]);
        Assert.Equal(4, ChainInsertion.AfterSelection(selection, DeviceSection.Audio));
        Assert.Equal(1, ChainInsertion.AfterSelection(selection, DeviceSection.Midi));
        Assert.Equal(4, ChainInsertion.GapAfter(3));
        Assert.Equal(0, ChainInsertion.GapAfter(-1));
        selection.Clear();
        Assert.Equal(-1, ChainInsertion.AfterSelection(selection, DeviceSection.Audio));
    }

    [Theory]
    [InlineData(24, InsertPlacement.Insert)]
    [InlineData(25, InsertPlacement.Replace)]
    [InlineData(75, InsertPlacement.Replace)]
    [InlineData(76, InsertPlacement.Default)]
    public void DropKeepsQuarterBoundaries(double x, InsertPlacement expected)
        => Assert.Equal(expected, ChainInsertion.Hit(x, 0, 100));
}
