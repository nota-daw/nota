// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Presentation.OnScreenController;
using Xunit;
using static Nota.Presentation.OnScreenController.ControllerPart;

namespace Nota.UnitTests.OnScreenController;

public sealed class ControllerLayoutTests
{
    private const double Slack = 0.01;
    private static readonly ControllerPart[] Always = [Keys, Transport, Display, Knobs];

    private static IEnumerable<(double W, double H)> Sizes()
    {
        for (double w = 340; w <= 1400; w += 53)
            for (double h = 190; h <= 760; h += 19)
                yield return (w, h);
        yield return (1400, 760);
    }

    private static IEnumerable<(ControllerLayout Layout, bool Pages, string At)> Sweep()
    {
        foreach (var (w, h) in Sizes())
            foreach (var tab in Enum.GetValues<ControllerTab>().Cast<ControllerTab?>().Prepend(null))
                foreach (bool pages in new[] { true, false })
                    yield return (ControllerLayout.Plan(w, h, tab, pages), pages, $"{w} × {h}, {tab}, pages {pages}");
    }

    private static bool Inside(LayoutRect r, double x, double y, double right, double bottom) =>
        r.Width > 0 && r.Height > 0 && r.X >= x - Slack && r.Y >= y - Slack && r.Right <= right + Slack && r.Bottom <= bottom + Slack;

    private static bool Overlap(LayoutRect a, LayoutRect b) =>
        a.X < b.Right - Slack && b.X < a.Right - Slack && a.Y < b.Bottom - Slack && b.Y < a.Bottom - Slack;

    [Fact]
    public void NothingOverlapsOrLeavesTheArea()
    {
        int count = 0;
        foreach (var (p, _, at) in Sweep())
        {
            count++;
            var rects = p.Parts.Values.ToList();
            if (p.Wheels is { } wheels) rects.Add(wheels);
            double top = ControllerLayout.HeaderHeight + (p.TabRow ? ControllerLayout.TabRowHeight : 0);
            Assert.NotEmpty(rects);
            Assert.All(rects, r => Assert.True(Inside(r, 12, top, p.Width - 12, p.Height - 12), $"{r} at {at}"));
            for (int i = 0; i < rects.Count; i++)
                for (int j = i + 1; j < rects.Count; j++)
                    Assert.False(Overlap(rects[i], rects[j]), $"{rects[i]} over {rects[j]} at {at}");
        }
        Assert.True(count >= 1000);
    }

    [Fact]
    public void EveryPartIsOnePressAway()
    {
        foreach (var (p, pages, at) in Sweep())
        {
            ControllerPart[] parts = [.. Always, Pads, .. p.Strip.Complete ? Array.Empty<ControllerPart>() : [Perform]];
            foreach (var part in parts)
                Assert.True(p.Shows(part) || p.Tabs.Any(t => ControllerLayout.Plan(p.Width, p.Height, t, pages).Shows(part)), $"{part} at {at}");
            Assert.True(p.Tabs.Count != 1, at);
            Assert.Equal(p.Tabs.Count == 0, p.ActiveTab is null);
            // What the strip or the place beside the keys has lost is in Perform, and only then.
            Assert.Equal(!p.Strip.Complete, p.Tabs.Contains(ControllerTab.Perform));
            Assert.Equal(p.Strip.Wheels && p.Shows(Keys), p.Wheels is not null);
        }
    }

    [Fact]
    public void TheGlassFillsItsFrame()
    {
        foreach (var (p, _, at) in Sweep())
        {
            Assert.Equal(p.Shows(Display), p.Display is not null);
            if (p.Display is not { } d) continue;
            var s = p.Parts[Display];
            // 128 : 48 inside an equal bezel.
            Assert.Equal(48 / 128.0, (d.Glass.Height - 12) / (d.Glass.Width - 12), 6);
            Assert.True(d.Glass.Width - 12 >= 128, $"{d.Glass} at {at}");
            var rects = new[] { d.Glass, d.Above, d.Beside }.Where(r => r != default).ToArray();
            Assert.True(rects.Length > 1, at);
            Assert.All(rects, r => Assert.True(Inside(r, s.X + 6, s.Y + 5, s.Right - 6, s.Bottom - 6), $"{r} in {s} at {at}"));
            // Glass, buttons and the gaps between them are the whole section: nothing is left over.
            double gaps = d.Above == default ? 5 * d.Glass.Height : 5 * d.Above.Width + (d.Beside == default ? 0 : 5 * d.Glass.Height);
            Assert.Equal((s.Width - 12) * (s.Height - 11), rects.Sum(r => r.Width * r.Height) + gaps, 3);
            if (d.Above != default) Assert.True(d.Above.Height >= 23.5 - Slack, $"{d.Above} at {at}");
        }
    }

    [Fact]
    public void StopPlayRecordAndTheTrackAreAlwaysPlaced()
    {
        foreach (var (p, _, at) in Sweep())
        {
            Assert.True(p.TransportInHeader || p.Shows(Transport) || p.Display?.Side == DisplaySide.Transport, at);
            Assert.True(p.TrackInHeader || p.Shows(Display), at);
        }
    }

    [Fact]
    public void PartsLeaveByImportance()
    {
        ControllerPart[] order = [Display, Knobs, Transport, Pads];
        foreach (var (w, h) in Sizes())
        {
            var p = ControllerLayout.Plan(w, h, ControllerTab.Main, true);
            if (p.Tabs.Count > 0 && p.ActiveTab != ControllerTab.Main) continue;
            var shown = order.Select(p.Shows).ToArray();
            Assert.Equal(shown.OrderDescending(), shown);
        }
    }

    [Theory]   // the agreed mockup's sizes: what it shows with no tab picked, and its tabs
    [InlineData(1400, 390, "Keys Transport Display Knobs Pads", "")]
    [InlineData(980, 420, "Keys Transport Display Knobs Pads", "")]
    [InlineData(760, 400, "Keys Transport Display Knobs", "Main Pads")]
    [InlineData(560, 380, "Keys Display Knobs", "Main Transport Perform Pads")]
    [InlineData(420, 640, "Keys Display Knobs", "Main Transport Perform Pads")]
    [InlineData(360, 300, "Keys", "Keys Main Knobs Transport Perform Pads")]
    [InlineData(1100, 190, "Keys", "Keys Main")]
    public void MockupSizes(double w, double h, string parts, string tabs)
    {
        var p = ControllerLayout.Plan(w, h, null, true);
        Assert.Equal((parts, tabs), (string.Join(' ', p.Parts.Keys.Order()), string.Join(' ', p.Tabs)));
    }

    [Fact]
    public void ATabThatIsNotOfferedFallsBackToTheFirst()
    {
        Assert.Null(ControllerLayout.Plan(1400, 390, ControllerTab.Pads, true).ActiveTab);
        Assert.Equal(ControllerTab.Main, ControllerLayout.Plan(560, 380, ControllerTab.Knobs, true).ActiveTab);
    }

    [Fact]
    public void ASmallerSizeIsLaidOutAtTheSmallest()
    {
        var p = ControllerLayout.Plan(100, 50, null, true);
        Assert.Equal((340.0, 190.0), (p.Width, p.Height));
    }
}
