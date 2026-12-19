// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.ComponentModel;
using System.Text.Json;
using Nota.Application;
using Nota.Presentation.Preferences;
using Xunit;

namespace Nota.UnitTests.Preferences;

// Settings → Layout (specs/138): the view model and the preview's geometry.
public class LayoutTests
{
    private sealed class CountingSettings : ISettingsService
    {
        public Settings Current { get; } = new();
        public int Writes { get; private set; }
        public int Listeners { get; private set; }
        private Action? _changed;
        public event Action? Changed
        {
            add { _changed += value; Listeners++; }
            remove { _changed -= value; Listeners--; }
        }
        public void Save() { Writes++; _changed?.Invoke(); }
        public void External(Action<Settings> edit) { edit(Current); Save(); }
        public string ResolvedSamplesFolder() => "";
        public string ResolvedProjectsFolder() => "";
        public string PresetsFolder() => "";
    }

    private static int Count(INotifyPropertyChanged model, string property, Action act)
    {
        int n = 0;
        void On(object? _, PropertyChangedEventArgs e) { if (e.PropertyName == property) n++; }
        model.PropertyChanged += On;
        act();
        model.PropertyChanged -= On;
        return n;
    }

    [Fact]
    public void Defaults_AreBottomAndLeft()
    {
        var model = new LayoutViewModel(new CountingSettings());
        Assert.Equal(DetailPlacement.Bottom, model.Placement);
        Assert.Equal(BrowserSide.Left, model.BrowserSide);   // specs/139: the old behaviour stays the default
        Assert.False(model.HeadersRight);
        Assert.Equal(LayoutBlock.Detail, model.Highlight);
    }

    [Fact]
    public void ChooseBrowserSide_WritesOnlyAChangedChoice()
    {
        var settings = new CountingSettings();
        var model = new LayoutViewModel(settings);
        model.Attach();
        model.ChooseBrowserSide(BrowserSide.Left);
        Assert.Equal(0, settings.Writes);
        Assert.Equal(1, Count(model, nameof(LayoutViewModel.BrowserSide), () => model.ChooseBrowserSide(BrowserSide.Right)));
        Assert.Equal(BrowserSide.Right, settings.Current.BrowserSide);
        Assert.Equal(1, settings.Writes);
        model.ChooseBrowserSide(BrowserSide.Right);
        Assert.Equal(1, settings.Writes);
    }

    [Fact]
    public void ExternalBrowserSideChange_UpdatesOnceWithoutWriting()
    {
        var settings = new CountingSettings();
        var model = new LayoutViewModel(settings);
        model.Attach();
        Assert.Equal(1, Count(model, nameof(LayoutViewModel.BrowserSide),
            () => settings.External(s => s.BrowserSide = BrowserSide.Right)));
        Assert.Equal(BrowserSide.Right, model.BrowserSide);
        Assert.Equal(1, settings.Writes);
    }

    [Fact]
    public void UnknownStoredBrowserSide_ReadsAsLeft()
    {
        var s = JsonSerializer.Deserialize<Settings>("{\"BrowserSide\": 7}")!;
        Assert.Equal(BrowserSide.Left, BrowserSides.Of(s));
        Assert.Equal(BrowserSide.Left, BrowserSides.Of(JsonSerializer.Deserialize<Settings>("{}")!));
        Assert.Equal(BrowserSide.Right, BrowserSides.Of(JsonSerializer.Deserialize<Settings>("{\"BrowserSide\": 1}")!));
    }

    [Fact]
    public void ChoosePlacement_WritesOnlyAChangedChoice()
    {
        var settings = new CountingSettings();
        var model = new LayoutViewModel(settings);
        model.Attach();
        model.ChoosePlacement(DetailPlacement.Bottom);
        Assert.Equal(0, settings.Writes);
        Assert.Equal(1, Count(model, nameof(LayoutViewModel.Placement), () => model.ChoosePlacement(DetailPlacement.Center)));
        Assert.Equal(1, settings.Writes);
        Assert.Equal(DetailPlacement.Center, settings.Current.DetailPanelPlacement);
        model.ChoosePlacement(DetailPlacement.Center);
        Assert.Equal(1, settings.Writes);
    }

    [Fact]
    public void ChooseHeadersRight_WritesOnlyAChangedChoice()
    {
        var settings = new CountingSettings();
        var model = new LayoutViewModel(settings);
        model.Attach();
        model.ChooseHeadersRight(false);
        Assert.Equal(0, settings.Writes);
        Assert.Equal(1, Count(model, nameof(LayoutViewModel.HeadersRight), () => model.ChooseHeadersRight(true)));
        Assert.True(settings.Current.ArrangementHeadersRight);
        Assert.Equal(1, settings.Writes);
    }

    [Fact]
    public void ExternalHeaderChange_UpdatesOnceWithoutWriting()
    {
        // The View menu saves the header side; an open Layout page follows it.
        var settings = new CountingSettings();
        var model = new LayoutViewModel(settings);
        model.Attach();
        Assert.Equal(1, Count(model, nameof(LayoutViewModel.HeadersRight),
            () => settings.External(s => s.ArrangementHeadersRight = true)));
        Assert.True(model.HeadersRight);
        Assert.Equal(1, settings.Writes);
    }

    [Fact]
    public void RepeatedAttach_KeepsOneSubscription_AndReattachRereads()
    {
        var settings = new CountingSettings();
        var model = new LayoutViewModel(settings);
        model.Attach();
        model.Attach();
        Assert.Equal(1, settings.Listeners);
        model.Detach();
        model.Detach();
        Assert.Equal(0, settings.Listeners);
        settings.External(s => s.DetailPanelPlacement = DetailPlacement.Center);
        Assert.Equal(DetailPlacement.Bottom, model.Placement);
        model.Attach();
        Assert.Equal(DetailPlacement.Center, model.Placement);
    }

    [Fact]
    public void UnknownStoredPlacement_ReadsAsBottom()
    {
        var s = JsonSerializer.Deserialize<Settings>("{\"DetailPanelPlacement\": 7}")!;
        Assert.Equal(DetailPlacement.Bottom, DetailPlacements.Of(s));
        Assert.Equal(DetailPlacement.Bottom, DetailPlacements.Of(JsonSerializer.Deserialize<Settings>("{}")!));
        Assert.Equal(DetailPlacement.Center, DetailPlacements.Of(JsonSerializer.Deserialize<Settings>("{\"DetailPanelPlacement\": 1}")!));
    }

    // ---- the preview's blocks ---------------------------------------------------------------

    private static SchematicBlock Block(IReadOnlyList<SchematicBlock> blocks, LayoutBlock kind) => blocks.Single(b => b.Kind == kind);

    private static bool Overlap(SchematicBlock a, SchematicBlock b) =>
        a.X < b.Right - 1e-9 && b.X < a.Right - 1e-9 && a.Y < b.Bottom - 1e-9 && b.Y < a.Bottom - 1e-9;

    public static TheoryData<DetailPlacement, BrowserSide, bool> Combos => new()
    {
        { DetailPlacement.Bottom, BrowserSide.Left, false }, { DetailPlacement.Bottom, BrowserSide.Left, true },
        { DetailPlacement.Bottom, BrowserSide.Right, false }, { DetailPlacement.Bottom, BrowserSide.Right, true },
        { DetailPlacement.Center, BrowserSide.Left, false }, { DetailPlacement.Center, BrowserSide.Left, true },
        { DetailPlacement.Center, BrowserSide.Right, false }, { DetailPlacement.Center, BrowserSide.Right, true },
    };

    [Theory]
    [MemberData(nameof(Combos))]
    public void Schematic_PanelsDoNotOverlap_AndHeadersSitInsideMain(DetailPlacement placement, BrowserSide side, bool headersRight)
    {
        var blocks = LayoutSchematic.Blocks(placement, side, headersRight);
        var panels = blocks.Where(b => b.Kind != LayoutBlock.Headers).ToArray();
        for (int i = 0; i < panels.Length; i++)
            for (int j = i + 1; j < panels.Length; j++)
                Assert.False(Overlap(panels[i], panels[j]), $"{panels[i].Kind} overlaps {panels[j].Kind}");
        var main = Block(blocks, LayoutBlock.Main);
        var headers = Block(blocks, LayoutBlock.Headers);
        Assert.True(headers.X >= main.X && headers.Right <= main.Right + 1e-9);
        Assert.Equal(headersRight ? main.Right : main.X, headersRight ? headers.Right : headers.X, 9);
        foreach (var b in blocks) Assert.True(b.X >= 0 && b.Y >= 0 && b.Right <= 1 + 1e-9 && b.Bottom <= 1 + 1e-9);
    }

    [Theory]
    [MemberData(nameof(Combos))]
    public void Schematic_SideIsTheRightmostFullHeightColumn(DetailPlacement placement, BrowserSide side, bool headersRight)
    {
        var blocks = LayoutSchematic.Blocks(placement, side, headersRight);
        var sideArea = Block(blocks, LayoutBlock.Side);
        Assert.Equal(0, sideArea.Y);
        Assert.Equal(1, sideArea.H, 9);
        Assert.Equal(1, sideArea.Right, 9);
        Assert.All(blocks.Where(b => b.Kind != LayoutBlock.Side), b => Assert.True(b.Right < sideArea.X));
    }

    [Theory]
    [InlineData(BrowserSide.Left)]
    [InlineData(BrowserSide.Right)]
    public void Schematic_Bottom_DetailSpansBrowserAndMain(BrowserSide side)
    {
        var blocks = LayoutSchematic.Blocks(DetailPlacement.Bottom, side, false);
        var (browser, main, detail) = (Block(blocks, LayoutBlock.Browser), Block(blocks, LayoutBlock.Main), Block(blocks, LayoutBlock.Detail));
        // The bottom Detail spans the whole body — under the browser too, whichever side it's on.
        Assert.Equal(0, detail.X);
        Assert.Equal(Math.Max(browser.Right, main.Right), detail.Right, 9);
        Assert.All(new[] { browser, main }, b => Assert.True(b.Right <= detail.Right + 1e-9));
        Assert.Equal(main.H, browser.H, 9);
    }

    [Theory]
    [InlineData(BrowserSide.Left)]
    [InlineData(BrowserSide.Right)]
    public void Schematic_Center_DetailUnderMainOnly_BrowserFullHeight(BrowserSide side)
    {
        var blocks = LayoutSchematic.Blocks(DetailPlacement.Center, side, false);
        var (browser, main, detail) = (Block(blocks, LayoutBlock.Browser), Block(blocks, LayoutBlock.Main), Block(blocks, LayoutBlock.Detail));
        Assert.Equal(main.X, detail.X);
        Assert.Equal(main.W, detail.W, 9);
        Assert.Equal(detail.Bottom, browser.Bottom, 9);
        Assert.Equal(0, browser.Y);
    }

    [Theory]
    [InlineData(DetailPlacement.Bottom)]
    [InlineData(DetailPlacement.Center)]
    public void Schematic_BrowserRight_MirrorsTheLeftLayout(DetailPlacement placement)
    {
        var left = LayoutSchematic.Blocks(placement, BrowserSide.Left, false);
        var right = LayoutSchematic.Blocks(placement, BrowserSide.Right, false);
        var (lBrowser, lMain) = (Block(left, LayoutBlock.Browser), Block(left, LayoutBlock.Main));
        var (rBrowser, rMain) = (Block(right, LayoutBlock.Browser), Block(right, LayoutBlock.Main));
        // Same widths on both sides — only the positions swap.
        Assert.Equal(lBrowser.W, rBrowser.W, 9);
        Assert.Equal(lMain.W, rMain.W, 9);
        // The browser sits flush against the body's right edge; the main view starts at 0;
        // the seam gap is kept on both sides of the swap.
        var side = Block(right, LayoutBlock.Side);
        Assert.Equal(side.X - LayoutSchematic.Gap, rBrowser.Right, 9);
        Assert.Equal(0, rMain.X);
        Assert.Equal(rBrowser.X - LayoutSchematic.Gap, rMain.Right, 9);
        Assert.False(Overlap(rBrowser, rMain));
    }
}
