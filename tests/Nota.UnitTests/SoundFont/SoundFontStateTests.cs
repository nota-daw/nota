// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Buffers.Binary;
using Nota.Application;
using Nota.Application.SoundFont;
using Xunit;

namespace Nota.UnitTests.SoundFont;

public class SoundFontStateTests
{
    [Fact]
    public void RoundTripsPathPresetAndParams()
    {
        var p = (float[])SoundFontModel.Defaults.Clone();
        p[SoundFontModel.Release] = 0.8f;
        var s = new SoundFontState("C:/Sounds/Piano – Grand.sf2", 0, 5, p);
        var back = SoundFontState.Decode(s.Encode());
        Assert.NotNull(back);
        Assert.Equal(s.Path, back.Path);
        Assert.Equal((0, 5), (back.Bank, back.Program));
        Assert.Equal(p, back.Params);
    }

    [Fact]
    public void MatchesTheEngineLayout()
    {
        byte[] b = SoundFontState.ForFile("a.sf2").Encode();
        Assert.Equal("NSF1"u8.ToArray(), b[..4]);
        Assert.Equal(2u, BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(4)));
        Assert.Equal(8u, BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(8)));
        Assert.Equal(5u, BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(12 + 32)));
        Assert.Equal(-1, BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(b.Length - 12)));
        Assert.Equal(-1, BinaryPrimitives.ReadInt32LittleEndian(b.AsSpan(b.Length - 8)));
        Assert.Equal(1u, BinaryPrimitives.ReadUInt32LittleEndian(b.AsSpan(b.Length - 4))); // envelope from the file
        Assert.Equal(12 + 32 + 4 + 5 + 12, b.Length);
    }

    [Fact]
    public void ShorterBlobsKeepDefaultsAndLongerOnesDropTheExtra()
    {
        var shorter = SoundFontState.Decode(new SoundFontState("x.sf2", -1, -1, [0.25f]).Encode());
        Assert.NotNull(shorter);
        Assert.Equal(0.25f, shorter.Params[SoundFontModel.Volume]);
        Assert.Equal(SoundFontModel.Defaults[SoundFontModel.Release], shorter.Params[SoundFontModel.Release]);

        var longer = SoundFontState.Decode(new SoundFontState("x.sf2", -1, -1, [.. SoundFontModel.Defaults, 0.9f]).Encode());
        Assert.NotNull(longer);
        Assert.Equal(SoundFontModel.ParamCount, longer.Params.Length);
    }

    [Fact]
    public void RefusesWhatIsNotABlob()
    {
        Assert.Null(SoundFontState.Decode([]));
        Assert.Null(SoundFontState.Decode("NOPE0000000000000000"u8));
        var good = SoundFontState.ForFile("a.sf2").Encode();
        Assert.Null(SoundFontState.Decode(good.AsSpan(0, good.Length - 3)));
    }

    [Theory]
    [InlineData(0f, "0.0 ms")]
    [InlineData(1f, "3.00 s")]
    public void TimesRunFromZeroToThreeSeconds(float v, string text) =>
        Assert.Equal(text, SoundFontModel.FormatTime(v));

    [Theory]
    [InlineData(0.0)]
    [InlineData(0.001)]
    [InlineData(0.1)]
    [InlineData(2.5)]
    public void TimeValueInvertsTimeSeconds(double seconds) =>
        Assert.Equal(seconds, SoundFontModel.TimeSeconds(SoundFontModel.TimeValue(seconds)), 5);

    [Fact]
    public void ForFileTakesTheEnvelopeFromTheFile()
    {
        var s = SoundFontState.ForFile("a.sf2");
        Assert.True(s.EnvelopeFromFile);
        Assert.True(SoundFontState.Decode(s.Encode())!.EnvelopeFromFile);
        Assert.False(SoundFontState.Decode((s with { EnvelopeFromFile = false }).Encode())!.EnvelopeFromFile);
    }

    [Fact]
    public void TransposeMapsWholeSemitones()
    {
        Assert.Equal(0, SoundFontModel.TransposeSemis(0.5f));
        Assert.Equal(-12, SoundFontModel.TransposeSemis(SoundFontModel.TransposeValue(-12)));
        Assert.Equal(24, SoundFontModel.TransposeSemis(1f));
    }

    [Fact]
    public void StaysOutOfRacks() // FR-008: an Instrument Rack chain or a Drum Rack pad refuses it
        => Assert.NotNull(Nota.Application.Instruments.RackChainRules.WhyNot(SoundFontModel.Kind));
}
