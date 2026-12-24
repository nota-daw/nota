// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Diagnostics;
using Nota.Presentation;
using Xunit;

namespace Nota.UnitTests.Areas;

public class ParamPickerTests
{
    private static string Fallback(int n) => $"Parameter {n}";

    private static List<ParamPickerEntry> Entries()
    {
        var seen = ParamPickerModel.NewSeen();
        return
        [
            ParamPickerEntry.Heading("Delay"),
            ParamPickerEntry.Item(ParamPickerModel.Label("Time", 0, seen, Fallback), 0, "Delay"),
            ParamPickerEntry.Item(ParamPickerModel.Label("Feedback", 1, seen, Fallback), 1, "Delay"),
            ParamPickerEntry.Item(ParamPickerModel.Label("", 2, seen, Fallback), 2, "Delay"),
            ParamPickerEntry.Item(ParamPickerModel.Label("time", 3, seen, Fallback), 3, "Delay"),
            ParamPickerEntry.Heading("Auto Filter"),
            ParamPickerEntry.Item("Frequency", 10, "Auto Filter"),
            ParamPickerEntry.Item("Resonance", 11, "Auto Filter"),
        ];
    }

    [Fact]
    public void EmptyAndRepeatedNamesGetTheirOwnLabels()
    {
        var entries = Entries();
        Assert.Equal("Parameter 3", entries[3].Label);
        Assert.Equal("time (2)", entries[4].Label);
        var seen = ParamPickerModel.NewSeen();
        var gains = new[] { "Gain", "Gain", "Gain (2)", "Gain (2)" }.Select((g, i) => ParamPickerModel.Label(g, i, seen, Fallback)).ToList();
        Assert.Equal(4, gains.Distinct().Count());
    }

    [Fact]
    public void FilterKeepsMatchesUnderTheirHeading()
    {
        var model = new ParamPickerModel(Entries(), grouped: true);
        Assert.Equal((8, 1), (model.Visible.Count, model.Highlight));
        model.Query = "FREQ";
        Assert.Equal(["Auto Filter", "Frequency"], model.Visible.Select(v => v.Label));
        Assert.True(model.Visible[0].IsHeading);
        Assert.Equal(1, model.Highlight);
        model.Query = "delay";   // also matches the group's name
        Assert.Equal(4, model.Visible.Count(v => !v.IsHeading));
    }

    [Fact]
    public void HighlightSkipsHeadingsAndStopsAtTheEnds()
    {
        var model = new ParamPickerModel(Entries(), grouped: true);
        model.MoveHighlight(4);
        Assert.Equal(6, model.Highlight);
        Assert.False(model.Visible[model.Highlight].IsHeading);
        model.MoveHighlight(100);
        Assert.Equal(7, model.Highlight);
        model.MoveHighlight(-100);
        Assert.Equal(1, model.Highlight);
    }

    [Fact]
    public void AnEmptyListSaysWhy()
    {
        var model = new ParamPickerModel(Entries(), grouped: true) { Query = "zzz" };
        Assert.Equal(-1, model.Highlight);
        Assert.Null(model.Pick());
        Assert.Equal(ParamPickerModel.NoMatchesKey, model.EmptyKey);
        Assert.Equal(ParamPickerModel.NoParamsKey, new ParamPickerModel([]).EmptyKey);
    }

    [Fact]
    public void FiveThousandEntriesFilterWithinAKeystroke()
    {
        var model = new ParamPickerModel(Enumerable.Range(0, 5000).Select(i => ParamPickerEntry.Item($"Osc {i % 7} Param {i}", i)).ToList());
        double worst = 0;
        foreach (var q in new[] { "o", "os", "osc 3", "param 4", "param 49", "x", "", "Osc", "99", "param 4999" })
        {
            var clock = Stopwatch.StartNew();
            model.Query = q;
            worst = Math.Max(worst, clock.Elapsed.TotalMilliseconds);
        }
        Assert.True(worst < 50, $"worst {worst:0.0} ms");
    }
}
