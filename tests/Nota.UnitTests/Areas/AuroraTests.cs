// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Presentation.Devices;
using Xunit;

namespace Nota.UnitTests.Areas;

public class AuroraTests
{
    [Fact]
    public void MatrixAndFixedRoutesFollowTheirSource()
    {
        var values = new Dictionary<string, float> { ["mtx2_0"] = 0.75f, ["mtx3_1"] = 0.9f };
        var routes = new AuroraModulation(id => values.GetValueOrDefault(id, .5f), 8, ["Pitch", "Pan"]);
        Assert.Equal("→ Pitch", routes.LfoDest(2));
        Assert.Equal("→ Pan", routes.LfoDest(3));
        values["fil1lfo"] = 0.1f;
        Assert.Equal("→ Filter 1", routes.LfoDest(2));
        Assert.Equal("→ Pan", routes.LfoDest(3));
        Assert.Equal(2, routes.RouteCount());
        values["fil1env"] = values["fil2env"] = 1;
        Assert.Equal("→ Cutoff", routes.EnvDest(1));
        Assert.Equal("→ Amp", routes.EnvDest(0));
    }

    [Fact]
    public void ReopeningStartsWithAnIndependentRefresh()
    {
        float[] parameters = [0f, .5f];
        int reads = 0;
        var old = new AuroraRefresh(2, i => { reads++; return parameters[i]; });
        Assert.True(old.ParametersMoved());
        Assert.False(old.ParametersMoved());
        var reopened = new AuroraRefresh(2, i => parameters[i]);
        Assert.True(reopened.ParametersMoved());
        parameters[1] = .25f;
        Assert.True(reopened.ParametersMoved());
        Assert.False(reopened.ParametersMoved());
        Assert.Equal(4, reads);
    }
}
