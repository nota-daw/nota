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
        Assert.False(model.HeadersRight);
        Assert.Equal(LayoutBlock.Detail, model.Highlight);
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

    public static TheoryData<DetailPlacement, bool> Combos => new()
    {
        { DetailPlacement.Bottom, false }, { DetailPlacement.Bottom, true },
        { DetailPlacement.Center, false }, { DetailPlacement.Center, true },
    };

    [Theory]
    [MemberData(nameof(Combos))]
    public void Schematic_PanelsDoNotOverlap_AndHeadersSitInsideMain(DetailPlacement placement, bool headersRight)
    {
        var blocks = LayoutSchematic.Blocks(placement, headersRight);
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
    public void Schematic_SideIsTheRightmostFullHeightColumn(DetailPlacement placement, bool headersRight)
    {
        var blocks = LayoutSchematic.Blocks(placement, headersRight);
        var side = Block(blocks, LayoutBlock.Side);
        Assert.Equal(0, side.Y);
        Assert.Equal(1, side.H, 9);
        Assert.Equal(1, side.Right, 9);
        Assert.All(blocks.Where(b => b.Kind != LayoutBlock.Side), b => Assert.True(b.Right < side.X));
    }

    [Fact]
    public void Schematic_Bottom_DetailSpansBrowserAndMain()
    {
        var blocks = LayoutSchematic.Blocks(DetailPlacement.Bottom, false);
        var (browser, main, detail) = (Block(blocks, LayoutBlock.Browser), Block(blocks, LayoutBlock.Main), Block(blocks, LayoutBlock.Detail));
        Assert.Equal(browser.X, detail.X);
        Assert.Equal(main.Right, detail.Right, 9);
        Assert.Equal(main.H, browser.H, 9);
    }

    [Fact]
    public void Schematic_Center_DetailUnderMainOnly_BrowserFullHeight()
    {
        var blocks = LayoutSchematic.Blocks(DetailPlacement.Center, false);
        var (browser, main, detail) = (Block(blocks, LayoutBlock.Browser), Block(blocks, LayoutBlock.Main), Block(blocks, LayoutBlock.Detail));
        Assert.Equal(main.X, detail.X);
        Assert.Equal(main.W, detail.W, 9);
        Assert.Equal(detail.Bottom, browser.Bottom, 9);
        Assert.Equal(0, browser.Y);
    }
}
