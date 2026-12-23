// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Presentation.Devices;
using Xunit;

namespace Nota.UnitTests.Areas;

public class DynamicsTests
{
    [Fact]
    public void GestureKeepsItsTargetAndDefersPositionReads()
    {
        var events = new List<(int, double)>();
        int reads = 0;
        var binding = new DynamicsParameter(13, i => { reads++; return .7; },
            (i, v) => events.Add((i, v)), i => events.Add((i, -1)), i => events.Add((i, -2)));
        binding.Begin();
        binding.Set(.4);
        Assert.Null(binding.PendingPosition(true, .4));
        Assert.Equal(0, reads);
        binding.End();
        Assert.Equal(new[] { (13, -1d), (13, .4), (13, -2d) }, events);
        Assert.Equal(.7, binding.PendingPosition(false, .4));
        Assert.Null(binding.PendingPosition(false, .70001));
        Assert.Equal(.5, DynamicsParameter.Snap(.47, 5));
        Assert.Equal(.47, DynamicsParameter.Snap(.47, 0));
    }
}
