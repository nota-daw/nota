// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Presentation.Devices;
using Xunit;

namespace Nota.UnitTests.Areas;

public class MosaicTests
{
    [Fact]
    public void SampleAndZoneChangesRefreshOnce()
    {
        var loads = new List<long>();
        var selection = new MosaicSampleSelection(loads.Add);
        selection.Update(-1, 0);
        selection.Update(0, 8);
        selection.Update(0, 8);
        selection.Update(1, 8);
        selection.Update(1, 9);
        selection.Invalidate();
        selection.Update(1, 9);
        selection.Update(-1, 0);
        Assert.Equal(new long[] { 8, 8, 9, 9, 0 }, loads);
    }

    [Fact]
    public void RebuildLoadsTheCurrentSampleOnlyIntoTheNewView()
    {
        var previous = new List<long>();
        new MosaicSampleSelection(previous.Add).Update(1, 42);
        var current = new List<long>();
        var selection = new MosaicSampleSelection(current.Add);
        selection.Update(1, 42);
        selection.Update(1, 43);
        Assert.Equal(new long[] { 42 }, previous);
        Assert.Equal(new long[] { 42, 43 }, current);
    }
}
