// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Application;
using Nota.Application.Graphics;
using Nota.Presentation.Preferences;
using Xunit;

namespace Nota.UnitTests.Areas;

public class DisplayTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OnlyCommitSavesTheLastAcceptedAccent(bool cancel)
    {
        var before = new AccentChoice("blue");
        var live = new List<AccentChoice>();
        var saved = new List<AccentChoice>();
        var preview = new AccentPreview(before, live.Add);
        var first = new AccentChoice(Accent.Custom, 0x123456);
        var last = new AccentChoice(Accent.Custom, 0xabcdef);
        preview.Accept(first);
        preview.Accept(last);
        Assert.Equal([first, last], live);
        Assert.Empty(saved);
        var settings = new Settings { ColourTheme = "studio-dark" };
        preview.Close(cancel, choice =>
        {
            AccentSettings.Store(settings, choice);
            saved.Add(choice);
        });
        Assert.Equal("studio-dark", settings.ColourTheme);
        Assert.Equal(cancel ? before : last, live.Last());
        if (cancel) Assert.Empty(saved);
        else Assert.Equal(last, Assert.Single(saved));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReturningKeepsWhatWasAcceptedBefore(bool picked)
    {
        var before = new AccentChoice("aqua");
        var first = new AccentChoice(Accent.Custom, 0x123456);
        var live = new List<AccentChoice>();
        var saved = new List<AccentChoice>();
        var preview = new AccentPreview(before, live.Add);
        if (picked) preview.Accept(first);
        var held = preview.Current;
        preview.Accept(new AccentChoice(Accent.Custom, 0xabcdef));
        preview.Return(held);
        Assert.Equal(picked ? first : before, live.Last());
        preview.Close(false, saved.Add);
        Assert.Equal(picked ? first : before, live.Last());
        Assert.Equal(picked ? [first] : [], saved);
    }

    [Fact]
    public void GraphicsRestartComparesEffectiveChoices()
    {
        var startup = new GraphicsValues("", "", "");
        Assert.False(GraphicsRestart.Required(startup with { Card = GraphicsChoice.ToId(GraphicsCardChoice.HighPerformance) }, startup, GraphicsOs.MacOs));
        Assert.True(GraphicsRestart.Required(startup with { Rendering = GraphicsChoice.ToId(RenderingMethod.Cpu) },
            startup, GraphicsOs.MacOs));
    }
}
