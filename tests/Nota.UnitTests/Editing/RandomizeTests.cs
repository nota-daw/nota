// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Application.Midi;
using Nota.Engine;
using Xunit;

namespace Nota.UnitTests.Editing;

public sealed class RandomizeTests
{
    private static readonly MidiTool Tool = MidiToolCatalog.Find("randomize")!;
    private static readonly MidiNote[] Notes = Enumerable.Range(0, 8)
        .Select(i => new MidiNote(60 + i, i * .5, .25, .7f)).ToArray();

    [Fact]
    public void DropIsIndependentOfChanceAndAddPreservesTheSource()
    {
        var s = Tool.NewSettings();
        s.Set("chance", 0);
        s.Set("drop", 1);
        var ctx = new MidiToolContext();
        Assert.Equal(Notes.Skip(1), MidiToolRunner.Apply(Tool, Notes, new[] { 0 }, s, ctx));
        Assert.Equal(Notes, MidiToolRunner.Apply(Tool, Notes, null, s, ctx, MidiToolBlend.Add));
        s.Set("drop", .5);
        int dropped = Enumerable.Range(1, 500).Sum(seed =>
            Notes.Length - Tool.Run(Notes, s, new MidiToolContext { Seed = seed }).Count);
        Assert.InRange(dropped, 1800, 2200);
    }

    [Fact]
    public void TimingUsesTempoAndScaleUsesTheEditorRoot()
    {
        var s = Tool.NewSettings();
        s.Set("chance", 1);
        s.Set("timing", 100);
        s.Set("scale", 1);
        var ctx = new MidiToolContext { Seed = 42, Bpm = 60, ScaleOn = true, ScaleRoot = 3, ScaleMask = MidiScales.MaskAt(0) };
        var output = Tool.Run(Notes, s, ctx);
        Assert.All(output, n => Assert.Equal(ctx.Snap(n.Pitch), n.Pitch));
        var offsets = output.Zip(Notes, (a, b) => a.StartBeat - b.StartBeat).ToArray();
        Assert.All(offsets, d => Assert.InRange(d, -.101, .101));
        Assert.Contains(offsets, d => d < 0);
        Assert.Contains(offsets, d => d > 0);
    }
}
