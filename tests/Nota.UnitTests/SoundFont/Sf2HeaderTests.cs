// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Application.SoundFont;
using Nota.Tests.SoundFont;
using Xunit;

namespace Nota.UnitTests.SoundFont;

public class Sf2HeaderTests
{
    private static Sf2Header Read(byte[] bytes) => Sf2Header.Read(new MemoryStream(bytes));

    [Fact]
    public void ListsTheOnlyPresetOfASingleFile()
    {
        var h = Read(Sf2TestFiles.Single());
        Assert.Equal(Sf2Status.Playable, h.Status);
        Assert.Equal("Nota test", h.BankName);
        Assert.Equal([new Sf2Preset("Sine", 0, 0, 0)], h.Presets);
    }

    [Fact]
    public void SortsPresetsByBankThenProgram()
    {
        var h = Read(Sf2TestFiles.Build([new("Drums", 128, 0), new("One", 0, 1), new("Zero", 0, 0)]));
        Assert.Equal(["Zero", "One", "Drums"], h.Presets.Select(p => p.Name));
        Assert.Equal("128:000 Drums", h.Presets[2].Label);
    }

    [Fact]
    public void RefusesFilesThatAreNotPlayable()
    {
        Assert.Equal(Sf2Status.Invalid, Read(Sf2TestFiles.WrongMagic()).Status);
        Assert.Equal(Sf2Status.Invalid, Read(Sf2TestFiles.Truncated()).Status);
        Assert.Equal(Sf2Status.Invalid, Read(Sf2TestFiles.BadPhdrSize()).Status);
        Assert.Equal(Sf2Status.Unsupported, Read(Sf2TestFiles.Sf3()).Status);
        Assert.Equal(Sf2Status.Invalid, Read([]).Status);
        Assert.Equal(Sf2Status.Missing, Sf2Header.Read(Path.Combine(Path.GetTempPath(), "nota-no-such", "x.sf2")).Status);
    }

    [Fact]
    public void ReadsFromDisk()
    {
        string dir = Path.Combine(Path.GetTempPath(), "nota-sf2-unit");
        string p = Sf2TestFiles.Write(dir, "three.sf2", Sf2TestFiles.ThreePresets());
        Assert.Equal(3, Sf2Header.Read(p).Presets.Count);
    }

    [Fact]
    public void PreservesLatin1AccentedNames()
    {
        var h = Read(Sf2TestFiles.Build([new("Café", 0, 0)]));
        Assert.Equal("Café", Assert.Single(h.Presets).Name);
    }
}
