// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Application;
using Nota.Presentation;
using Xunit;

namespace Nota.Tests.Browser;

// SoundFonts in the browser's own sample folders (specs/138): the Files tab lists .sf2 and .sfz
// files as Nota Mosaic rows that drag onto a track like any other instrument.
public class SoundFontBrowserTests : IDisposable
{
    private readonly BrowserFixture _fixture = new();

    public void Dispose() => _fixture.Dispose();

    [Fact]
    public async Task FilesTreeListsSoundFontsAsMosaicInstruments()
    {
        File.WriteAllBytes(Path.Combine(_fixture.FolderPath, "Piano.sf2"), [1, 2, 3]);
        File.WriteAllText(Path.Combine(_fixture.FolderPath, "legato.sfz"), "<region> sample=x.wav");
        await _fixture.Model.RebuildSamplesAsync();

        var rows = _fixture.Model.Samples.ToList();
        var sf2 = rows.Single(r => r.Name == "Piano.sf2");
        Assert.Equal(BrowserItemKind.BuiltinInstrument, sf2.Kind);
        Assert.Equal(MosaicModel.Kind, sf2.BuiltinKind);
        Assert.True(sf2.IsSoundFont);
        Assert.Equal(Path.Combine(_fixture.FolderPath, "Piano.sf2"), sf2.SoundFontPath);
        Assert.Equal(3, sf2.SoundFontSize);
        Assert.Null(sf2.Size);
        Assert.Equal("SF2", sf2.Sub);

        var sfz = rows.Single(r => r.Name == "legato.sfz");
        Assert.Equal(BrowserItemKind.BuiltinInstrument, sfz.Kind);
        Assert.Equal(MosaicModel.Kind, sfz.BuiltinKind);
        Assert.True(sfz.IsSoundFont);
        Assert.Equal("SFZ", sfz.Sub);
    }

    [Theory]
    [InlineData("Bank.sf2", true)]
    [InlineData("bank.SF2", true)]
    [InlineData("Kit.sfz", true)]
    [InlineData("bank.sf3", false)]
    [InlineData("kick.wav", false)]
    [InlineData("song.mid", false)]
    public void SoundFontFileExtensions(string name, bool expected)
        => Assert.Equal(expected, SoundFontRows.IsSoundFontFile(name));
}
