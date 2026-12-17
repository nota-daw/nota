// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Application;
using Nota.Application.SoundFont;
using Xunit;

namespace Nota.UnitTests.SoundFont;

public class SoundFontFoldersTests
{
    private const string Default = "C:/Data/SoundFonts";

    [Fact]
    public void AnEmptyListMeansTheDefaultFolder()
        => Assert.Equal([Default], SoundFontFolders.Effective([], Default));

    [Fact]
    public void AddingKeepsTheDefaultAndSkipsRepeats()
    {
        var saved = new List<string>();
        Assert.True(SoundFontFolders.Add(saved, Default, "D:/Banks/"));
        Assert.Equal([Default, "D:/Banks"], saved);
        Assert.False(SoundFontFolders.Add(saved, Default, "D:/Banks"));
        Assert.Equal(2, saved.Count);
    }

    [Fact]
    public void RemovingTakesTheSelectedFolder()
    {
        var saved = new List<string> { Default, "D:/Banks" };
        Assert.True(SoundFontFolders.Remove(saved, Default, 0));
        Assert.Equal(["D:/Banks"], saved);
        Assert.False(SoundFontFolders.Remove(saved, Default, 5));
    }

    [Fact]
    public void RemovingTheLastFolderBringsBackTheDefault()
    {
        var saved = new List<string> { "D:/Banks" };
        SoundFontFolders.Remove(saved, Default, 0);
        Assert.Equal([Default], SoundFontFolders.Effective(saved, Default));
    }

    [Fact]
    public void RestoreDefaultsLeavesOnlyTheDefault()
    {
        var saved = new List<string> { "D:/Banks", "E:/More" };
        SoundFontFolders.RestoreDefaults(saved);
        Assert.Equal([Default], SoundFontFolders.Effective(saved, Default));
    }

    [Fact]
    public void AMissingFolderIsUnreadable()
    {
        Assert.False(SoundFontFolders.IsReadable(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))));
        Assert.True(SoundFontFolders.IsReadable(Path.GetTempPath()));
    }

    [Theory]
    [InlineData("D:/Banks/Piano.sfz", true)]
    [InlineData("D:/Banks/PIANO.SFZ", true)]
    [InlineData("D:/Banks/Piano.sf2", false)]
    public void AnEntryKnowsWhetherItIsAnSfz(string path, bool sfz)
    {
        Assert.Equal(sfz, SoundFontEntry.IsSfzPath(path));
        Assert.Equal(sfz, new SoundFontEntry(path, "Piano", "Banks", 1, default, "", [], Sf2Status.Playable).IsSfz);
    }
}
