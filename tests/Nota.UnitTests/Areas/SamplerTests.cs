// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Presentation.Devices;
using Xunit;

namespace Nota.UnitTests.Areas;

public class SamplerTests
{
    [Fact]
    public void SelectionRequiresTheSameSourceAndAnActiveInteriorCut()
    {
        var selection = new SamplerSliceSelection(8);
        var program = new Nota.Application.SamplerSliceProgram { Enabled = true, Cuts = [new(12, true)] };
        selection.Select(12);
        selection.Reconcile(8, program, 0, 24);
        Assert.Equal(12, selection.Frame);
        selection.Reconcile(9, program, 0, 24);
        Assert.Equal(0, selection.Frame);
        selection.Select(12);
        selection.Reconcile(8, program, 12, 24);
        Assert.Equal(0, selection.Frame);
        selection.Select(12);
        selection.Reconcile(8, program with { Cuts = [] }, 0, 24);
        Assert.Equal(0, selection.Frame);
    }

    [Fact]
    public void GridsExcludeTheEndpoints()
    {
        Assert.Equal(new long[] { 12, 14, 16 }, SamplerSliceGrid.Frames(false, 4, 0, 48000, 10, 18));
        Assert.Equal(new long[] { 24010 }, SamplerSliceGrid.Frames(true, 4, 120, 48000, 10, 48010));
        Assert.Empty(SamplerSliceGrid.Frames(true, 4, 0, 48000, 10, 48010));
    }
}
