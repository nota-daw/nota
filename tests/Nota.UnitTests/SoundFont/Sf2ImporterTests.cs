// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// SF2 → Nota Mosaic (specs/138): the program text's SF2 additions, the zone mapping (the SF2
// inheritance rules ported from PR #1307's engine tests), the envelope and the import report.

using Nota.Application;
using Nota.Application.Mosaic;
using Nota.Tests.SoundFont;
using Xunit;
using TestZone = Nota.Tests.SoundFont.Sf2Zone;

namespace Nota.UnitTests.SoundFont;

public class Sf2ImporterTests
{
    private static readonly string Dir = Path.Combine(Path.GetTempPath(), "nota-sf2-import");

    private static SfzResult Import(byte[] bytes, string name, int bank = -1, int program = -1) =>
        Sf2Importer.Import(Sf2TestFiles.Write(Dir, name, bytes), bank, program);

    private static SfzResult One(TestZone zone, string name, IReadOnlyList<(int, int)>? presetGens = null,
        IReadOnlyList<(int, int)>? global = null) =>
        Import(Sf2TestFiles.Build([new("Sine", 0, 0, [zone], presetGens, global)]), name);

    // ---- program text --------------------------------------------------------------------------

    [Fact]
    public void AnAudioOnlyProgramWritesAsBefore()
    {
        var p = MosaicProgram.Single("samples:Piano/C4.wav", 60, "Piano");
        string text = p.Serialize();
        Assert.DoesNotContain("sf2=", text);
        Assert.Equal(text, MosaicProgram.Parse(text).Serialize());
    }

    [Fact]
    public void Sf2FilesAndThePresetRoundTrip()
    {
        var p = new MosaicProgram { Name = "Bank", SourceKind = "sf2", SourceRef = "C:/SF/My Bank.sf2", SourcePreset = (128, 7) };
        p.AddFile("C:/SF/My Bank.sf2", 12);
        p.AddFile("samples:x.wav");
        p.Groups.Add(new MosaicGroup { Name = "G" });
        p.Zones.Add(new MosaicZone { File = 0 });
        p.Zones.Add(new MosaicZone { File = 1 });
        string text = p.Serialize();
        Assert.Contains("file C:/SF/My%20Bank.sf2 sf2=12\n", text);
        Assert.Contains("source sf2 C:/SF/My%20Bank.sf2 128:7\n", text);
        var back = MosaicProgram.Parse(text);
        Assert.Equal((128, 7), back.SourcePreset);
        Assert.Equal(12, back.SampleOf(0));
        Assert.Equal(-1, back.SampleOf(1));
        Assert.Equal(text, back.Serialize());
        Assert.Equal(12, back.Clone().SampleOf(0));
    }

    // ---- mapping --------------------------------------------------------------------------------

    [Fact]
    public void APresetBecomesZonesReadingTheFilesSamples()
    {
        var r = Import(Sf2TestFiles.Single(), "single.sf2");
        var p = r.Program;
        Assert.Equal("sf2", p.SourceKind);
        Assert.Equal((0, 0), p.SourcePreset);
        Assert.Equal("single", p.Name);
        var z = Assert.Single(p.Zones);
        Assert.Equal(0, p.SampleOf(z.File));
        Assert.Equal(Sf2TestFiles.RootKey, z.Root);
        Assert.Equal(1, z.LoopMode);
        Assert.Equal(Sf2TestFiles.LoopStart, z.LoopStart);
        Assert.Equal(Sf2TestFiles.LoopEnd, z.LoopEnd);
        Assert.Equal(-1, z.End);
        Assert.Equal(1, r.Report.Imported);
    }

    [Fact]
    public void PicksTheNamedPresetElseTheFirst()
    {
        var bytes = Sf2TestFiles.ThreePresets();
        Assert.Equal((0, 0), Import(bytes, "three.sf2").Program.SourcePreset);
        Assert.Equal((128, 0), Import(bytes, "three.sf2", 128, 0).Program.SourcePreset);
        Assert.Throws<InvalidDataException>(() => Import(bytes, "three.sf2", 5, 5));
    }

    [Fact]
    public void RangesIntersectAndPresetLevelValuesAdd()
    {
        var r = One(new TestZone(KeyLo: 40, KeyHi: 90, AttenuationCb: 100, Extra: [(51, 2), (52, 10)]), "add.sf2",
            presetGens: [(43, 50 | (100 << 8)), (51, 1), (48, 50)]);
        var z = Assert.Single(r.Program.Zones);
        Assert.Equal((50, 90), (z.KeyLo, z.KeyHi));
        Assert.Equal(310, z.Tune, 3);          // (2 + 1) × 100 + 10 cents
        Assert.Equal(-150 * 0.04, z.GainDb, 6); // 100 + 50 cB
    }

    [Fact]
    public void GlobalZoneValuesAreInheritedAndRootCanBeOverridden()
    {
        var r = One(new TestZone(Extra: [(58, 60)]), "global.sf2", global: [(52, -20), (57, 3)]);
        var z = Assert.Single(r.Program.Zones);
        Assert.Equal(60, z.Root);
        Assert.Equal(-20, z.Tune, 3);
        Assert.Equal(0, z.Excl); // exclusive class sits on the zone itself, which sets 0
    }

    [Fact]
    public void ExclusiveClassChokesItsOwnClass()
    {
        var z = Assert.Single(One(new TestZone(ExclusiveClass: 7), "excl.sf2").Program.Zones);
        Assert.Equal((7, 7), (z.Excl, z.OffBy));
    }

    [Fact]
    public void PanAndStereoSides()
    {
        var z = Assert.Single(One(new TestZone(Pan: 250), "pan.sf2").Program.Zones);
        Assert.Equal(0.5, z.Pan, 6);
        var st = Import(Sf2TestFiles.Build([new("St", 0, 0, [new TestZone(Sample: 0), new TestZone(Sample: 1)])], stereo: true), "st.sf2");
        Assert.Equal(2, st.Program.Zones.Count);
        Assert.Equal(2, st.Program.Files.Count);
        Assert.Equal([0, 1], st.Program.Zones.Select(x => st.Program.SampleOf(x.File)));
    }

    [Fact]
    public void LoopOffsetsMoveTheLoopAndJunkLoopsTurnOff()
    {
        var z = Assert.Single(One(new TestZone(Extra: [(2, 100), (3, -100)]), "loop.sf2").Program.Zones);
        Assert.Equal(Sf2TestFiles.LoopStart + 100, z.LoopStart);
        Assert.Equal(Sf2TestFiles.LoopEnd - 100, z.LoopEnd);
        var junk = Assert.Single(One(new TestZone(Extra: [(50, 2)]), "junk.sf2").Program.Zones); // 65536 frames past the end
        Assert.Equal(0, junk.LoopMode);
        var none = Assert.Single(One(new TestZone(LoopMode: 0), "noloop.sf2").Program.Zones);
        Assert.Equal((0, -1.0), (none.LoopMode, none.LoopStart));
    }

    [Fact]
    public void ZonesWithoutAUsableSampleAreSkippedAndCounted()
    {
        var r = One(new TestZone(Extra: [(12, -2)]), "short.sf2"); // end moved 65536 frames back, before the start
        Assert.Empty(r.Program.Zones);
        Assert.Equal(1, r.Report.Missing);
    }

    [Fact]
    public void RefusesFilesThatAreNotSf2()
    {
        Assert.Throws<InvalidDataException>(() => Import(Sf2TestFiles.WrongMagic(), "bad.sf2"));
        Assert.Throws<InvalidDataException>(() => Import(Sf2TestFiles.Sf3(), "sf3.sf2"));
    }

    [Fact]
    public void EndOffsetsPastTheSampleReadTheFramesAfterIt()
    {
        // A zone may end past its sample header, in the data after it: the buffer takes those frames.
        var p = One(new TestZone(Extra: [(1, 20)]), "post.sf2").Program;
        var z = Assert.Single(p.Zones);
        Assert.Equal((0L, 20L), p.ExtentOf(z.File));
        Assert.Equal(-1, z.End);
        string text = p.Serialize();
        Assert.Contains(" sf2=0 pre=0 post=20\n", text);
        Assert.Equal((0L, 20L), MosaicProgram.Parse(text).ExtentOf(z.File));
        var plain = One(new TestZone(), "plain.sf2").Program;
        Assert.Equal((0L, 0L), plain.ExtentOf(Assert.Single(plain.Zones).File));
        Assert.DoesNotContain("post=", plain.Serialize());
    }

    // ---- envelope and report ------------------------------------------------------------------

    [Fact]
    public void TheZoneAtMiddleCOffersTheEnvelopeAndCutoff()
    {
        // attack 1 s (0 tc); SF2 decay time 2 s for a 100 dB fall with −50 dB sustain (500 cB → 1 s to reach it);
        // release 0.5 s; cutoff ≈1.48 kHz.
        var r = One(new TestZone(ReleaseTc: -1200, Extra: [(34, 0), (36, 1200), (37, 500), (8, 9000)]), "env.sf2");
        Assert.Equal(1.0, r.Report.Attack!.Value, 3);
        // Mosaic's straight decay runs 1 → sustain at 1/decaySec: scale SF2's 100 dB fall by both levels.
        double sus = Math.Pow(10, -2.5);
        Assert.Equal(2.0 * 0.5 / (1 - sus), r.Report.Decay!.Value, 6);
        Assert.Equal(sus, r.Report.Sustain!.Value, 6);
        Assert.Equal(0.5, r.Report.Release!.Value, 3);
        Assert.Equal(8.176 * Math.Pow(2, 9000 / 1200.0), r.Report.CutoffHz!.Value, 3);
        Assert.DoesNotContain("delay / hold", r.Report.Ignored.Keys);
        var d = SfzImporter.ParamsFrom(r.Report);
        Assert.Contains("attack", d.Keys);
        Assert.Contains("cutoff", d.Keys);
    }

    [Fact]
    public void DecayReachesSustainAtTheSf2Time()
    {
        // 2 s for a 100 dB fall, sustaining at −6 dB: SF2 reaches sustain in 120 ms.
        var r = One(new TestZone(Extra: [(36, 1200), (37, 60)]), "decay.sf2");
        double sus = Math.Pow(10, -60 / 200.0);
        Assert.Equal(2.0 * 0.06 / (1 - sus), r.Report.Decay!.Value, 6);
        var d = SfzImporter.ParamsFrom(r.Report);
        Assert.Equal(0.12, MosaicModel.DecaySec(d["decay"]) * (1 - d["sustain"]), 3);
    }

    [Fact]
    public void DelayAndHoldStagesAreReported()
    {
        var one = One(new TestZone(Extra: [(33, 0), (35, 0)]), "delay.sf2");
        Assert.Equal(1, one.Report.Ignored["delay / hold"]);
        var two = Import(Sf2TestFiles.Build([new("Two", 0, 0,
            [new TestZone(KeyLo: 0, KeyHi: 63), new TestZone(KeyLo: 64, KeyHi: 127, Extra: [(33, 0)])])]), "two-delay.sf2");
        Assert.Equal(1, two.Report.Ignored["otherEnvelope"]);
        Assert.Equal(1, two.Report.Ignored["delay / hold"]);
    }

    [Fact]
    public void APresetWithoutAFilterTurnsTheFilterOff()
    {
        // An SF2 preset always says what its filter is; an SFZ that names none keeps the current one.
        var r = One(new TestZone(), "nofilter.sf2");
        Assert.Null(r.Report.CutoffHz);
        Assert.Equal(0f, SfzImporter.ParamsFrom(r.Report)["filtertype"]);
        Assert.DoesNotContain("filtertype", SfzImporter.ParamsFrom(new SfzImportReport()).Keys);
    }

    [Fact]
    public void ZonesWithAnotherEnvelopeAreReported()
    {
        var r = Import(Sf2TestFiles.Build([new("Two", 0, 0,
            [new TestZone(KeyLo: 0, KeyHi: 63), new TestZone(KeyLo: 64, KeyHi: 127, ReleaseTc: 1200)])]), "two.sf2");
        Assert.Equal(1, r.Report.Ignored["otherEnvelope"]);
        // The zone covering key 60 (the first) sets the envelope.
        Assert.Equal(Sf2Importer.Seconds(-3986), r.Report.Release!.Value, 6);
    }

    [Fact]
    public void WhatMosaicDoesNotPlayIsCounted()
    {
        var r = One(new TestZone(Extra: [(22, 100), (26, 100), (15, 200), (56, 50)]), "ignored.sf2");
        Assert.Equal(1, r.Report.Ignored["vibLfo"]);
        Assert.Equal(1, r.Report.Ignored["modEnv / modLfo"]);
        Assert.Equal(1, r.Report.Ignored["effects"]);
        Assert.Equal(1, r.Report.Ignored["scaleTuning"]);
        Assert.Contains("ignored", r.Report.Summary());
    }

    [Fact]
    public void RelinkRewritesTheSourceAndEverySampleOfTheMovedFile()
    {
        var p = new MosaicProgram { SourceKind = "sf2", SourceRef = "C:/Old/Bank.sf2", SourcePreset = (0, 4) };
        p.AddFile("C:/Old/Bank.sf2", 0);
        p.AddFile("C:/Old/Bank.sf2", 3);
        p.AddFile("C:/Other/kick.wav");
        var moved = Sf2Importer.Relink(p, "D:/Fonts/Bank.sf2");
        Assert.Equal("D:/Fonts/Bank.sf2", moved.SourceRef);
        Assert.Equal(["D:/Fonts/Bank.sf2", "D:/Fonts/Bank.sf2", "C:/Other/kick.wav"], moved.Files);
        Assert.Equal([0, 3, -1], [moved.SampleOf(0), moved.SampleOf(1), moved.SampleOf(2)]);
        Assert.Equal((0, 4), moved.SourcePreset);
        Assert.Equal("C:/Old/Bank.sf2", p.SourceRef); // the original is left alone
    }

    [Fact]
    public void ImportReportRoundTripsThroughMosaicProgram()
    {
        var r = One(new TestZone(Extra: [(22, 100), (15, 200)]), "persist-report.sf2");
        string text = r.Program.Serialize();
        Assert.Contains("report file=", text);
        var back = MosaicProgram.Parse(text);
        Assert.NotNull(back.ImportReport);
        Assert.Equal(r.Report.Regions, back.ImportReport!.Regions);
        Assert.Equal(r.Report.Imported, back.ImportReport.Imported);
        Assert.Equal(r.Report.Groups, back.ImportReport.Groups);
        Assert.Equal(r.Report.Ignored["vibLfo"], back.ImportReport.Ignored["vibLfo"]);
        Assert.Equal(r.Report.Ignored["effects"], back.ImportReport.Ignored["effects"]);
    }

    [Fact]
    public void DuplicateBankProgramPresetsKeepDistinctIndex()
    {
        var bytes = Sf2TestFiles.Build([new("First", 0, 0, [new TestZone(KeyLo: 0, KeyHi: 60)]), new("Second", 0, 0, [new TestZone(KeyLo: 61, KeyHi: 127)])]);
        var path = Sf2TestFiles.Write(Dir, "dup.sf2", bytes);
        var presets = Sf2Importer.Presets(path);
        Assert.Equal(2, presets.Count);
        Assert.NotEqual(presets[0].Index, presets[1].Index);
        var second = Sf2Importer.Import(path, presets[1].Bank, presets[1].Program, presetIndex: presets[1].Index);
        Assert.Equal(61, Assert.Single(second.Program.Zones).KeyLo);
        Assert.Equal(presets[1].Index, second.Program.SourcePresetIndex);
        Assert.Equal(presets[1].Index, MosaicProgram.Parse(second.Program.Serialize()).SourcePresetIndex);
    }
}
