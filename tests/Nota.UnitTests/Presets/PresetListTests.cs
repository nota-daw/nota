// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Application;
using Nota.Application.Presets;
using Nota.Engine;
using Xunit;

namespace Nota.UnitTests.Presets;

public class PresetListTests
{
    private static PresetEntry Factory(string name, string category) => new("id:" + name, name, category, PresetOrigin.Factory, "preset:" + name);
    private static PresetEntry Mine(string name) => new("C:/p/" + name, name, "", PresetOrigin.User, "preset:file:" + name);
    private static readonly PresetEntry Init = new("", "Init", "", PresetOrigin.Init);

    private readonly HashSet<string> _stars = ["preset:Sub Drop", "preset:file:Dusty chop"];
    private PresetList List(params PresetEntry[] entries) => new(entries, _stars.Contains);
    private PresetList Sampler() => List(Factory("Warm Pad", "Pads"), Init, Factory("Glass Pad", "Pads"), Factory("Sub Drop", "Bass"),
        Mine("Dusty chop"), Mine("Vocal pad low"));
    private static string[] Names(IEnumerable<PresetEntry> rows) => [.. rows.Select(e => e.Name)];

    [Fact]
    public void ListsInitThenTheUsersThenTheDevicesInLibraryOrder()
    {
        var list = Sampler();
        Assert.Equal(["Init", "Dusty chop", "Vocal pad low", "Warm Pad", "Glass Pad", "Sub Drop"], Names(list.Rows(PresetView.All, "", "")));
        Assert.Equal([("Pads", 2), ("Bass", 1)], list.Categories);
        Assert.Equal((5, 2, 2), (list.Count, list.MineCount, list.FavoriteCount));   // Init is not counted
    }

    [Fact]
    public void ACategoryHoldsOnlyItsOwn()
    {
        var list = Sampler();
        Assert.Equal(["Warm Pad", "Glass Pad"], Names(list.Rows(PresetView.Category, "Pads", "")));
        Assert.Equal(["Dusty chop", "Vocal pad low"], Names(list.Rows(PresetView.Mine, "", "")));
        Assert.Equal(["Dusty chop", "Sub Drop"], Names(list.Rows(PresetView.Favorites, "", "")));
    }

    [Theory]
    [InlineData(PresetView.All, "")]
    [InlineData(PresetView.Category, "Bass")]
    public void ASearchLooksThroughEverything(PresetView view, string category)
        => Assert.Equal(["Vocal pad low", "Warm Pad", "Glass Pad"], Names(Sampler().Rows(view, category, " PAD ")));

    [Fact]
    public void SixteenPresetsAreAShortList()
    {
        PresetEntry[] Of(int n) => [Init, .. Enumerable.Range(0, n).Select(i => Factory("P" + i, "All"))];
        Assert.True(List(Of(16)).IsShort);
        Assert.False(List(Of(17)).IsShort);
    }

    [Fact]
    public void TheArrowKeysWrapAndStartAtTheEnds()
    {
        var rows = Sampler().All;
        Assert.Equal("Dusty chop", PresetList.Next(rows, Init, 1)!.Name);
        Assert.Equal("Sub Drop", PresetList.Next(rows, Init, -1)!.Name);
        Assert.Equal("Init", PresetList.Next(rows, rows[^1], 1)!.Name);
        Assert.Equal("Init", PresetList.Next(rows, null, 1)!.Name);
        Assert.Equal("Sub Drop", PresetList.Next(rows, Factory("Elsewhere", ""), -1)!.Name);
        Assert.Null(PresetList.Next([], null, 1));
    }

    [Theory]
    [InlineData("builtin-effect", 7, "", "", true)]
    [InlineData("builtin-effect", 8, "", "", false)]
    [InlineData("builtin-instrument", 7, "", "", false)]
    [InlineData("plugin-effect", -1, "vst:a", "", false)]
    public void ABuiltInTakesPresetsOfItsKind(string type, int kind, string plugin, string device, bool fits)
        => Assert.Equal(fits, new PresetTarget(PresetSurfaceKind.Effect, 7).Fits(new PresetInfo("p", "P", type, device, kind, plugin)));

    [Fact]
    public void APluginTakesItsOwnAndAScriptItsScripts()
    {
        var plugin = new PresetTarget(PresetSurfaceKind.Instrument, -1, "vst:a");
        Assert.True(plugin.Fits(new PresetInfo("p", "P", "plugin-instrument", "", -1, "vst:a")));
        Assert.False(plugin.Fits(new PresetInfo("p", "P", "plugin-instrument", "", -1, "vst:b")));
        var script = new PresetTarget(PresetSurfaceKind.MidiEffect, 7, "", "Echoes");
        Assert.True(script.Fits(new PresetInfo("p", "P", "builtin-midi-effect", "Echoes", 7)));
        Assert.False(script.Fits(new PresetInfo("p", "P", "builtin-midi-effect", "Other", 7)));
    }
}
