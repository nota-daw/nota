// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Application;
using Xunit;

namespace Nota.UnitTests.Areas;

/// <summary>Which theme is worn, also while the chosen one cannot be loaded.</summary>
public sealed class ThemesTests
{
    private static readonly AppearanceChoice Single = new(false, "mine", "mine", "paper");
    private static readonly AppearanceChoice System = Single with { FollowSystem = true };

    [Fact]
    public void AChosenThemeIsWornWhateverTheSystemDoes()
    {
        Assert.Equal("mine", Single.Worn(true, _ => true));
        Assert.Equal("mine", Single.Worn(false, _ => true));
    }

    [Fact]
    public void FollowingTheSystemWearsTheThemeOfItsMode()
    {
        Assert.Equal("mine", System.Worn(true, _ => true));
        Assert.Equal("paper", System.Worn(false, _ => true));
    }

    [Theory]
    [InlineData(false, true, Appearance.StudioDark)]
    [InlineData(false, false, Appearance.StudioDark)]
    [InlineData(true, true, Appearance.StudioDark)]
    [InlineData(true, false, Appearance.StudioLight)]
    public void AMissingThemeLeavesTheStudioThemeOfTheKindNeeded(bool follow, bool dark, string worn)
        => Assert.Equal(worn, (Single with { FollowSystem = follow }).Worn(dark, id => id is not ("mine" or "paper")));

    [Fact]
    public void WithoutStudioLightTheDefaultIsWorn()
        => Assert.Equal(Appearance.StudioDark, System.Worn(false, _ => false));

    [Fact]
    public void AThemeWhoseFileIsBackIsWornAgain()
    {
        bool there = false;
        Assert.Equal(Appearance.StudioDark, Single.Worn(true, id => there || id != "mine"));
        there = true;
        Assert.Equal("mine", Single.Worn(true, id => there || id != "mine"));
    }
}
