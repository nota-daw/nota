// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Application.Palette;
using Nota.Presentation;
using Xunit;

namespace Nota.UnitTests.Areas;

/// <summary>K1–K2 (#1247, 013): the menu, the keyboard and the palette offer and run one set
/// of commands. The window and a focused text field are checked headlessly in
/// <c>--commands</c>.</summary>
public class CommandsTests
{
    private static CommandRegistry Registry(out List<string> log)
    {
        var ran = new List<string>();
        var r = new CommandRegistry(
        [
            new PaletteCommand { Id = "a.toggle", Title = "Toggle", Category = "View" },
            new PaletteCommand { Id = "a.guarded", Title = "Guarded", Category = "Edit" },
            new PaletteCommand { Id = "a.hostOnly", Title = "Host only", Category = "View" },
            new PaletteCommand { Id = "a.hidden", Title = "Palette", Category = "View", HideInPalette = true },
        ]);
        r.Bind("a.toggle", (_, _) => ran.Add("a.toggle"));
        r.Bind("a.guarded", (_, _) => ran.Add("a.guarded"), c => c.SelectedClips > 0 ? Availability.Yes : Availability.No("select"));
        r.Bind("a.hostOnly", (_, _) => ran.Add("a.hostOnly"));
        r.Bind("a.hidden", (_, _) => ran.Add("a.hidden"));
        log = ran;
        return r;
    }

    private static IEnumerable<string> Palette(ICommandRegistry r)
        => new ActionPaletteProvider(r).Build().Select(i => (string)i.Payload!);

    [Fact]
    public void K1_ThePaletteListsEveryOfferedCommandOnce()
    {
        var r = Registry(out _);
        Assert.Equal(["a.guarded", "a.hostOnly", "a.toggle"], Palette(r).Order());
    }

    [Fact]
    public void K1_AWithheldCommandIsOfferedNowhere()
    {
        var r = Registry(out var ran);
        r.Withhold("a.hostOnly");
        Assert.False(r.Get("a.hostOnly")!.IsOffered);
        Assert.DoesNotContain("a.hostOnly", Palette(r));
        Assert.False(r.Run("a.hostOnly"));
        Assert.False(r.Run("a.hostOnly", onlyIfAvailable: true));
        Assert.Empty(ran);
    }

    [Fact]
    public void K1_WithholdingAnUnknownCommandThrows()
        => Assert.Throws<ArgumentException>(() => Registry(out _).Withhold("a.typo"));

    [Fact]
    public void K2_AnEnabledCommandRunsTheSameFromMenuAndPalette()
    {
        var r = Registry(out var ran);
        var heard = new List<string>();
        r.Ran += heard.Add;
        Assert.True(r.Run("a.toggle"));                                   // menu and keys
        Assert.True(r.Run("a.toggle", new PaletteContext(), onlyIfAvailable: true));   // palette
        Assert.Equal(["a.toggle", "a.toggle"], ran);
        Assert.Equal(["a.toggle", "a.toggle"], heard);
    }

    [Fact]
    public void K2_AnUnavailableCommandRunsFromTheMenuOnlyToExplainItself()
    {
        var r = Registry(out var ran);
        Assert.False(r.Run("a.guarded", new PaletteContext(), onlyIfAvailable: true));
        Assert.True(r.Run("a.guarded", new PaletteContext()));
        Assert.True(r.Run("a.guarded", new PaletteContext { SelectedClips = 1 }, onlyIfAvailable: true));
        Assert.Equal(["a.guarded", "a.guarded"], ran);
    }
}
