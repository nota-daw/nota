// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Application;
using Nota.Presentation;
using Xunit;

namespace Nota.UnitTests.SoundFont;

// A SoundFont browser row's favorites / tags key (specs/134).
public class SoundFontBrowserKeyTests
{
    private static BrowserItem Row(string path, long size) => new()
    {
        Name = Path.GetFileNameWithoutExtension(path), Kind = BrowserItemKind.BuiltinInstrument,
        BuiltinKind = SoundFontModel.Kind, SoundFontPath = path, SoundFontSize = size,
    };

    [Fact]
    public void TwoFilesOfOneNameHaveTheirOwnKeys()
        => Assert.NotEqual(Row("C:/Banks/Piano.sf2", 1000).LibraryKey, Row("D:/Other/Piano.sf2", 2000).LibraryKey);

    [Fact]
    public void AMovedFileKeepsItsKey()
        => Assert.Equal(Row("C:/Banks/Piano.sf2", 1000).LibraryKey, Row("E:/Moved/Sub/piano.SF2", 1000).LibraryKey);
}
