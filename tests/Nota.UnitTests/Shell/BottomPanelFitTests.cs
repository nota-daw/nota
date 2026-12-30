// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Presentation.Shell;
using Xunit;

namespace Nota.UnitTests.Shell;

public sealed class BottomPanelFitTests
{
    private const double MainMin = 120;
    private static readonly BottomPanel Mixer = new(true, 300, 200, 1), Controller = new(true, 390, 190, 1), Detail = new(true, 380, 180, 1);

    private static BottomPanelFit Fit(double total, BottomPanel mixer, BottomPanel controller, BottomPanel detail,
        double largest = double.PositiveInfinity) => BottomPanelFit.Fit(total, MainMin, mixer, controller, detail, largest);

    // FitBottomPanels as it was with two panels, before the arithmetic moved here.
    private static (double Mixer, double Detail, double MinBody) Before(double total, BottomPanel m, BottomPanel d)
    {
        double mixer = m.Shown ? Math.Max(m.Wanted, m.Min) : 0;
        double minimumBody = MainMin + (d.Shown ? d.Min + d.Splitter : 0) + (m.Shown ? m.Min + m.Splitter : 0);
        double detail = !d.Shown ? 0 : Math.Max(d.Wanted, d.Min);
        double over = mixer + detail - (total - MainMin);
        if (over > 0 && mixer > 0)
        {
            double cut = Math.Min(over, Math.Max(0, mixer - m.Min));
            mixer -= cut;
            over -= cut;
        }
        if (over > 0 && detail > 0) detail -= Math.Min(over, Math.Max(0, detail - d.Min));
        return (mixer, detail, minimumBody);
    }

    [Fact]
    public void TwoPanelsFitAsTheyDid()
    {
        for (double total = 100; total <= 1400; total += 7)
            foreach (double mixerWanted in new double[] { 0, 210, 300, 640 })
                foreach (double detailWanted in new double[] { 0, 250, 380, 700 })
                    foreach (var (mixerShown, detailShown) in new[] { (true, true), (true, false), (false, true), (false, false) })
                    {
                        var m = mixerShown ? Mixer with { Wanted = mixerWanted } : default;
                        var d = detailShown ? Detail with { Wanted = detailWanted } : default;
                        var fit = Fit(total, m, default, d);
                        Assert.Equal(Before(total, m, d), (fit.Mixer, fit.Detail, fit.MinBody));
                        Assert.Equal((0, false), (fit.Controller, fit.MixerFolded));
                    }
    }

    [Theory]
    [InlineData(1300, 300, 390, 380)]   // room for all three
    [InlineData(1130, 240, 390, 380)]   // the Mixer first
    [InlineData(1000, 200, 300, 380)]   // then the controller
    [InlineData(800, 200, 190, 290)]    // then the Detail panel
    [InlineData(500, 200, 190, 180)]    // none under its minimum
    public void PanelsGiveWayInOrder(double total, double mixer, double controller, double detail)
    {
        var fit = Fit(total, Mixer, Controller, Detail);
        Assert.Equal((mixer, controller, detail), (fit.Mixer, fit.Controller, fit.Detail));
        Assert.Equal(MainMin + 201 + 191 + 181, fit.MinBody);
    }

    [Fact]
    public void ALaptopScreenFoldsTheMixer()
    {
        // 768 px high, less the taskbar, title bar, menu and transport.
        const double body = 600;
        var fit = Fit(body, Mixer, Controller, Detail, largest: body);
        Assert.True(fit.MixerFolded);
        Assert.Equal((0, 190, 290), (fit.Mixer, fit.Controller, fit.Detail));
        Assert.Equal(MainMin + 191 + 181, fit.MinBody);

        // It comes back at its own height once there is room, and stays without the controller.
        Assert.Equal((300, false), (Fit(1300, Mixer, Controller, Detail, 1300).Mixer, Fit(1300, Mixer, Controller, Detail, 1300).MixerFolded));
        Assert.False(Fit(body, Mixer, default, Detail, largest: body).MixerFolded);
    }

    [Fact]
    public void AHiddenMixerIsNeverFolded() => Assert.False(Fit(300, default, Controller, Detail, largest: 300).MixerFolded);
}
