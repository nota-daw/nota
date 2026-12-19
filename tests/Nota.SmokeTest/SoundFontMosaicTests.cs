// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// SoundFonts in Nota Mosaic (specs/138), end to end with generated .sf2 files: an SF2 preset
// imported into a Mosaic track plays its samples straight out of the file. Run with
// `--soundfont` (alongside SoundFontTests).

using Nota.Application;
using Nota.Application.Mosaic;
using Nota.Application.Samples;
using Nota.Engine;
using Nota.Infrastructure;
using Nota.Infrastructure.SoundFonts;
using Nota.Presentation;
using Nota.Tests.SoundFont;

namespace Nota.SmokeTest;

internal static partial class SoundFontMosaicTests
{
    private const int Sr = 48000;

    private static float[] Render(Nota.Engine.Engine e, int frames, int block = 512)
    {
        var all = new float[frames * 2];
        var b = new float[block * 2];
        for (int done = 0; done < frames;)
        {
            int m = Math.Min(block, frames - done);
            e.RenderOffline(b, m, Sr);
            Array.Copy(b, 0, all, done * 2, m * 2);
            done += m;
        }
        return all;
    }

    private static double Rms(float[] st, int from, int to)
    {
        double s = 0;
        for (int i = from; i < to; i++) s += st[i * 2] * (double)st[i * 2];
        return Math.Sqrt(s / Math.Max(1, to - from));
    }

    private static double Frequency(float[] st, int from, int to)
    {
        int n = 0, first = 0, last = 0;
        for (int i = from + 1; i < to; i++)
            if (st[(i - 1) * 2] < 0 && st[i * 2] >= 0) { if (n == 0) first = i; last = i; n++; }
        return n > 1 ? (n - 1) * (double)Sr / (last - first) : 0;
    }

    private static bool WaitReady(Nota.Engine.Engine e, Track t, int ms = 5000)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < ms)
        {
            Render(e, 256);
            if (t.TryGetMosaicStatus(out var s) && s.State == 2) { Render(e, 256); return true; }
            Thread.Sleep(5);
        }
        return false;
    }

    private static Track First(Nota.Engine.Engine e, int kind)
    {
        for (int i = 0; i < e.Tracks.Count; i++)
            if (e.Tracks.TryGetSnapshot(i, out var ti) && e.Tracks.FindById(ti.Id) is { } t && t.Devices.InstrumentKind == kind) return t;
        throw new InvalidOperationException($"no track of kind {kind}");
    }

    private static Track AddMosaic(Nota.Engine.Engine e) => e.Tracks.AddInstrument((InstrumentKind)MosaicModel.Kind);

    public static IEnumerable<(bool, string)> Run()
    {
        string dir = Path.Combine(Path.GetTempPath(), "nota-sf2-mosaic-smoke-" + Environment.ProcessId);
        try { Directory.Delete(dir, true); } catch { }
        string fonts = Path.Combine(dir, "fonts");
        string single = Sf2TestFiles.Write(fonts, "Sine Lead.sf2", Sf2TestFiles.Single());

        foreach (var r in Plays(single)) yield return r;
        foreach (var r in Rows(dir, fonts)) yield return r;
        foreach (var r in BrowserFiles(dir, fonts)) yield return r;
        foreach (var r in Switch(fonts)) yield return r;
        foreach (var r in Saved(dir, fonts)) yield return r;
        foreach (var r in Mcp(dir, fonts)) yield return r;
        foreach (var r in Memory(dir)) yield return r;

        try { Directory.Delete(dir, true); } catch { }
    }

    // US1: an imported SF2 preset plays in Mosaic, in tune, from the file's own samples.
    private static IEnumerable<(bool, string)> Plays(string single)
    {
        var res = Sf2Importer.Import(single);
        yield return (res.Program.Zones.Count == 1 && res.Program.SampleOf(0) == 0 && res.Program.SourceKind == "sf2",
            $"the SF2 preset imports as one zone reading sample 0 of the file (got {res.Program.Zones.Count} zones)");
        using var e = new Nota.Engine.Engine();
        var t = AddMosaic(e);
        yield return (t.SetMosaicProgram(res.Program.Serialize()), "Mosaic accepts the SF2 program");
        bool ready = WaitReady(e, t);
        t.TryGetMosaicStatus(out var st);
        yield return (ready && st.Missing == 0 && st.FilesDone == 1,
            $"Mosaic reads the sample out of the .sf2 (state {st.State}, {st.FilesDone}/{st.FilesTotal}, {st.Missing} missing)");
        e.Midi.NoteOn(t, Sf2TestFiles.RootKey, 1f);
        var b = Render(e, Sr / 2);
        double hz = Frequency(b, Sr / 10, Sr / 2);
        yield return (Math.Abs(hz - 1000) < 5, $"the root key plays the 44.1 kHz sample in tune at 48 kHz (1000 Hz, got {hz:0.0})");
        yield return (Rms(b, Sr / 10, Sr / 2) > 0.05, "and it is audible");
        e.Midi.NoteOff(t, Sf2TestFiles.RootKey);
        Render(e, Sr);
        e.Midi.NoteOn(t, Sf2TestFiles.RootKey - 12, 1f);
        double low = Frequency(Render(e, Sr / 2), Sr / 10, Sr / 2);
        yield return (Math.Abs(low - 500) < 3, $"an octave down plays 500 Hz (got {low:0.0})");
    }

    // A mono 16-bit sine .wav, for an .sfz to point at.
    private static void Wav(string path, double hz, double seconds, int rate = 44100)
    {
        int n = (int)(rate * seconds);
        using var w = new BinaryWriter(File.Create(path));
        w.Write("RIFF"u8); w.Write(36 + n * 2); w.Write("WAVEfmt "u8); w.Write(16);
        w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
        w.Write("data"u8); w.Write(n * 2);
        for (int i = 0; i < n; i++) w.Write((short)(Math.Sin(2 * Math.PI * hz * i / rate) * 16000));
    }

    // US2: every .sf2 and .sfz in the browser's sample folders is a top-level row that inserts a Nota Mosaic
    // with the file loaded — as a new track, as an Instrument Rack chain.
    private static IEnumerable<(bool, string)> Rows(string dir, string fonts)
    {
        string sfzDir = Path.Combine(fonts, "Tone Kit");
        Directory.CreateDirectory(sfzDir);
        Wav(Path.Combine(sfzDir, "tone.wav"), 1000, 1);
        File.WriteAllText(Path.Combine(sfzDir, "Tone Kit.sfz"), "<region> sample=tone.wav pitch_keycenter=" + Sf2TestFiles.RootKey + "\n");
        File.WriteAllText(Path.Combine(fonts, "Empty.sfz"), "");
        File.WriteAllText(Path.Combine(sfzDir, "Tone Kit.sfz"), "#include \"regions.sfz\"\n");
        File.WriteAllText(Path.Combine(sfzDir, "regions.sfz"), "<region> sample=tone.wav pitch_keycenter=" + Sf2TestFiles.RootKey + "\n");

        var lib = new SoundFontLibrary([fonts], Path.Combine(dir, "mosaic-index.json"));
        lib.ScanAsync().GetAwaiter().GetResult();
        yield return (lib.Entries.Any(x => x.DisplayName == "Tone Kit" && x.IsSfz), "the scan finds .sfz files beside the .sf2 ones");
        yield return (!lib.Entries.Any(x => x.DisplayName == "regions"), "an .sfz another one includes isn't listed on its own");

        var factory = new FactoryPresetCatalog();
        var vm = new BrowserViewModel(new EmptyPluginCatalog(), new EmptyPresetLibrary(), factory, soundFonts: lib);
        var rows = vm.InstrumentTree.Where(r => r.IsSoundFont).ToList();
        yield return (rows.Select(r => r.Name).OrderBy(x => x).SequenceEqual(["Sine Lead", "Tone Kit"]),
            $"each playable .sf2 / .sfz is a row of its own; an empty one isn't ({string.Join(", ", rows.Select(r => r.Name))})");
        yield return (rows.All(r => r.Kind == BrowserItemKind.BuiltinInstrument && r.BuiltinKind == MosaicModel.Kind && r.Depth == 0),
            "SoundFont rows are top-level and open Nota Mosaic");
        yield return (!vm.InstrumentTree.Any(r => r.BuiltinKind == 21) && !Enum.IsDefined(typeof(InstrumentKind), 21),
            "there is no separate SoundFont instrument (kind 21) any more");
        yield return (rows.Single(r => r.Name == "Tone Kit").Sub == "SFZ" && rows.Single(r => r.Name == "Sine Lead").Sub == "SF2",
            "a row says which format it is");
        vm.FilterTree(0, "tone");
        yield return (vm.Instruments.Any(r => r.Name == "Tone Kit"), "search finds an SFZ by name");
        vm.FilterTree(0, "");

        using var e = new Nota.Engine.Engine();
        var svc = new DeviceInsertService(e.Tracks, e.Mixer, e.History, factory, null, null);
        foreach (var row in rows)
        {
            int id = svc.CreateInstrumentTrack(row, 0);
            var t = e.Tracks.FindById(id);
            bool ready = t is not null && WaitReady(e, t);
            var prog = t is null ? null : MosaicProgram.Parse(t.GetMosaicProgram());
            yield return (t is not null && t.Devices.InstrumentKind == MosaicModel.Kind && ready && prog is { Zones.Count: > 0 },
                $"inserting '{row.Name}' makes a Nota Mosaic track with the file loaded ({prog?.Zones.Count ?? 0} zones)");
            if (t is null) continue;
            e.Midi.NoteOn(t, Sf2TestFiles.RootKey, 1f);
            double hz = Frequency(Render(e, Sr / 2), Sr / 10, Sr / 2);
            e.Midi.NoteOff(t, Sf2TestFiles.RootKey);
            Render(e, Sr);
            yield return (Math.Abs(hz - 1000) < 5, $"'{row.Name}' plays in tune (1000 Hz, got {hz:0.0})");
        }

        // Onto an Instrument Rack: a new chain holding a Mosaic with the file.
        var rackTrack = e.Tracks.AddInstrument((InstrumentKind)3);
        var sine = rows.Single(r => r.Name == "Sine Lead");
        var res = svc.DropOnSession(sine, rackTrack.Id);
        int chain = rackTrack.Rack.ChainCount - 1;
        string text = chain >= 0 ? rackTrack.Rack.GetChainInstrumentTarget(chain)?.Instrument?.GetMosaicProgram() ?? "" : "";
        yield return (res.Ok && chain >= 0 && rackTrack.Rack.GetChainInstrumentKind(chain) == MosaicModel.Kind && MosaicProgram.Parse(text).Zones.Count == 1,
            $"dropped on an Instrument Rack, a SoundFont becomes a Mosaic chain with the file loaded ({res.Status})");

        // A file that won't load changes nothing: the track keeps its instrument and the status says why.
        string broken = Path.Combine(dir, "Broken.sf2");
        File.WriteAllBytes(broken, Sf2TestFiles.WrongMagic());
        var bad = new BrowserItem { Name = "Broken", Kind = BrowserItemKind.BuiltinInstrument, BuiltinKind = MosaicModel.Kind, SoundFontPath = broken };
        var synthTrack = e.Tracks.AddInstrument(InstrumentKind.Synth);
        int tracksBefore = e.Tracks.Count;
        var failed = svc.DropOnArrangement(bad, synthTrack.Id, 0);
        yield return (!failed.Ok && synthTrack.Devices.InstrumentKind == (int)InstrumentKind.Synth && e.Tracks.Count == tracksBefore && failed.Status.Contains("Broken"),
            $"a SoundFont that won't load leaves the track's instrument and adds no track ({failed.Status})");

        // The import report goes with the insert, for the card to show.
        SfzImportReport? report = null;
        svc.SoundFonts.Imported += (_, r) => report = r;
        svc.CreateInstrumentTrack(sine, 0);
        yield return (report is { Imported: > 0 }, "inserting a SoundFont hands its import report to the card");
    }

    // Rework: the SoundFont library and the Files tab read the browser's own sample folders (no
    // separate SoundFont folder list); a listed .sf2 is a Files-tab row that inserts a Nota Mosaic.
    private static IEnumerable<(bool, string)> BrowserFiles(string dir, string fonts)
    {
        var settings = new SettingsService(Path.Combine(dir, "browser-settings.json"));
        settings.AddSampleFolder(fonts);
        Directory.CreateDirectory(fonts);
        Wav(Path.Combine(fonts, "tone.wav"), 1000, 1);
        string slow = Path.Combine(fonts, "Slow.sfz");
        File.WriteAllText(slow, "<region> sample=tone.wav pitch_keycenter=" + Sf2TestFiles.RootKey + " ampeg_attack=0.5 ampeg_release=0.5 cutoff=800\n");
        var lib = new SoundFontLibrary(settings, Path.Combine(dir, "browser-index.json"));
        lib.ScanAsync().GetAwaiter().GetResult();
        yield return (lib.Entries.Any(e => e.DisplayName == "Sine Lead" && e.Path == Path.Combine(fonts, "Sine Lead.sf2")),
            "the SoundFont library scans the browser's sample folders, with no folders of its own");
        var factory = new FactoryPresetCatalog();
        var vm = new BrowserViewModel(new EmptyPluginCatalog(), new EmptyPresetLibrary(), factory, settings: settings, soundFonts: lib);
        vm.RebuildSamplesAsync().GetAwaiter().GetResult();
        foreach (var root in vm.Samples.Where(r => r.Kind == BrowserItemKind.Folder && r.Path == fonts).ToList())
            vm.ToggleExpand(root);
        var row = vm.Samples.FirstOrDefault(r => r.IsSoundFont && r.Path.EndsWith("Sine Lead.sf2", StringComparison.OrdinalIgnoreCase));
        yield return (row is { Kind: BrowserItemKind.BuiltinInstrument, BuiltinKind: MosaicModel.Kind } && row.Size is null,
            "a SoundFont in a sample folder is a Files-tab row that opens Nota Mosaic");
        if (vm.Samples.FirstOrDefault(r => r.Kind == BrowserItemKind.Folder && r.Name == "Tone Kit") is { } kit)
            vm.ToggleExpand(kit);
        yield return (vm.Samples.Any(r => r.IsSoundFont && r.Path.EndsWith(Path.DirectorySeparatorChar + "Tone Kit.sfz", StringComparison.OrdinalIgnoreCase)),
            "an .sfz in a sample folder is a Files-tab SoundFont row too");
        vm.BrowseTo(fonts);
        yield return (vm.BrowseItems.Any(r => r.IsSoundFont && r.Path.EndsWith("Sine Lead.sf2", StringComparison.OrdinalIgnoreCase) && r.Size is not null),
            "the disk browse list offers the SoundFont as a Nota Mosaic row too");
        string late = Sf2TestFiles.Write(fonts, "Late.sf2", Sf2TestFiles.Single());
        vm.RebuildSamplesAsync().GetAwaiter().GetResult();
        yield return (lib.Entries.Any(x => x.DisplayName == "Late") && vm.InstrumentTree.Any(r => r.IsSoundFont && r.Name == "Late"),
            "rebuilding the Files tree rescans the SoundFont rows (a new file appears without restart)");
        File.Delete(late);
        vm.RebuildSamplesAsync().GetAwaiter().GetResult();
        yield return (!lib.Entries.Any(x => x.DisplayName == "Late") && !vm.InstrumentTree.Any(r => r.IsSoundFont && r.Name == "Late"),
            "a deleted SoundFont leaves the instruments list on the next refresh");
        if (row is null) yield break;
        using var e = new Nota.Engine.Engine();
        var svc = new DeviceInsertService(e.Tracks, e.Mixer, e.History, factory, null, null);
        int id = svc.CreateInstrumentTrack(row, 0);
        var t = e.Tracks.FindById(id);
        var prog = t is null ? null : MosaicProgram.Parse(t.GetMosaicProgram());
        yield return (t is not null && t.Devices.InstrumentKind == MosaicModel.Kind && prog is { SourceKind: "sf2", Zones.Count: > 0 },
            "dragging the Files-tab SoundFont to a new track makes a Nota Mosaic with it loaded");
        var audition = new PresetAudition(factory);
        var subject = new AuditionSubject(AuditionSubjectKind.SoundFont, MosaicModel.Kind, Path.Combine(fonts, "Sine Lead.sf2"), "Sine Lead");
        var plan = audition.Plan(subject, AuditionTrackIds.Auto, null, out string why);
        yield return (plan is not null && plan.Key.StartsWith("soundfont:", StringComparison.Ordinal) && plan.Device == "Nota Mosaic",
            $"a SoundFont row previews its own file in Nota Mosaic ({why})");
        if (plan is not null)
        {
            using var rig = e.Preview.CreateAuditionRig();
            yield return (plan.Build(rig) && rig.Render(plan.Notes.Span, plan.Bpm, plan.PhraseBeats, plan.TailSeconds, plan.Rolling) > 0,
                "the SoundFont preview renders the file's preset offline");
        }
        var (slowDoc, slowError) = SoundFontAudition.Load(slow, "Slow");
        yield return (slowDoc?.NamedParams is { } named && named.ContainsKey("attack") && named.ContainsKey("release")
                      && named.ContainsKey("filtertype") && named.ContainsKey("cutoff"),
            $"a SoundFont preview keeps the file's envelope and filter settings ({slowError})");
        var slowPlan = audition.Plan(new AuditionSubject(AuditionSubjectKind.SoundFont, MosaicModel.Kind, slow, "Slow"),
            AuditionTrackIds.Auto, null, out string slowWhy);
        if (slowPlan is not null)
        {
            using var rig = e.Preview.CreateAuditionRig();
            yield return (slowPlan.Build(rig) && rig.Render(slowPlan.Notes.Span, slowPlan.Bpm, slowPlan.PhraseBeats, slowPlan.TailSeconds, slowPlan.Rolling) > 0,
                $"the SoundFont preview with an envelope renders offline ({slowWhy})");
        }
    }

    // US3: another preset of the file, picked while a note is held, leaves that note sounding.
    private static IEnumerable<(bool, string)> Switch(string fonts)
    {
        string three = Sf2TestFiles.Write(fonts, "Three.sf2", Sf2TestFiles.ThreePresets());
        using var e = new Nota.Engine.Engine();
        var t = AddMosaic(e);
        t.SetMosaicProgram(Sf2Importer.Import(three).Program.Serialize());
        bool ready = WaitReady(e, t);
        e.Midi.NoteOn(t, Sf2TestFiles.RootKey, 1f);
        double before = Rms(Render(e, Sr / 10), 0, Sr / 10);
        var next = Sf2Importer.Import(three, 0, 1).Program;
        // As the card's preset picker does: in place, one undo step.
        bool switched = MosaicModel.StateWithProgram(t.Devices.GetPluginState(-1), next.Serialize()) is { } state
                        && t.SetInstrumentStateUndoable(state);
        var after = Render(e, Sr / 5);
        double worst = double.MaxValue;
        for (int w = 0; w + 480 <= Sr / 5; w += 480) worst = Math.Min(worst, Rms(after, w, w + 480));
        yield return (ready && switched && before > 0.05 && worst > before * 0.25,
            $"switching preset under a held note leaves it sounding (quietest 10 ms {worst:0.000}, before {before:0.000})");
        var back = MosaicProgram.Parse(t.GetMosaicProgram());
        yield return (back.SourceKind == "sf2" && back.SourcePreset == (0, 1) && t.GetMosaicProgram().Contains(" 0:1\n"),
            "the program names the preset it plays (source sf2 … 0:1)");
        e.History.Undo();
        yield return (MosaicProgram.Parse(t.GetMosaicProgram()).SourcePreset == (0, 0), "one undo brings the first preset back");
    }

    // US4: a project with SF2 Mosaics (a track and an Instrument Rack chain) reopens with the
    // same preset; a duplicate keeps it; a file moved into a Browser sample folder is found by name.
    private static IEnumerable<(bool, string)> Saved(string dir, string fonts)
    {
        string bundle = Path.Combine(dir, "mosaic-sf2.nota");
        string old = Sf2TestFiles.Write(Path.Combine(dir, "old place"), "Moving Bank.sf2", Sf2TestFiles.ThreePresets());
        string text = Sf2Importer.Import(old, 0, 1).Program.Serialize();
        using (var e0 = new Nota.Engine.Engine())
        {
            var t = AddMosaic(e0);
            t.SetMosaicProgram(text);
            var rack = e0.Tracks.AddInstrument((InstrumentKind)3);
            int c = rack.Rack.AddChain(MosaicModel.Kind);
            rack.Rack.GetChainInstrumentTarget(c)?.Instrument?.SetMosaicProgram(text);
            // A Drum Rack in an Instrument Rack chain (racks nest one level), its pad an SF2 Mosaic.
            var inner = rack.Rack.GetNestedDrumRack(rack.Rack.AddChain(4));
            int innerPad = inner?.AddChain(MosaicModel.Kind) ?? -1;
            inner?.GetChainInstrumentTarget(innerPad)?.Instrument?.SetMosaicProgram(text);
            var drums = e0.Tracks.AddInstrument((InstrumentKind)4);
            int pad = drums.Rack.AddChain(MosaicModel.Kind);
            drums.Rack.SetChainTriggerNote(pad, 36);
            Nota.Presentation.SoundFontInsert.IntoChain(drums, pad, old);
            yield return (MosaicProgram.Parse(drums.Rack.GetChainInstrumentTarget(pad)?.Instrument?.GetMosaicProgram() ?? "").SourceKind == "sf2",
                "an SF2 goes on a Drum Rack pad as a Mosaic");
            var preset = PresetService.Capture(t, e0.Audio, new SampleProvenance(e0.Tracks), -1, "My SF2");
            if (preset is not null) PresetService.Save(preset, Path.Combine(dir, "presets"));
            var rackPreset = PresetService.Capture(rack, e0.Audio, new SampleProvenance(e0.Tracks), -1, "My SF2 Rack");
            if (rackPreset is not null) PresetService.Save(rackPreset, Path.Combine(dir, "presets"));
            var copy = e0.Tracks.Duplicate(t);
            yield return (copy is not null && copy.GetMosaicProgram() == text, "a duplicated SF2 Mosaic keeps its file and preset");
            var doc = ProjectService.Capture(e0.Project(), new TransportState(120.0, 1.0, false, false), new List<string>());
            ProjectService.Save(doc, bundle, e0.Audio);
        }

        using (var e1 = new Nota.Engine.Engine())
        {
            var warnings = ProjectService.Apply(ProjectService.Load(bundle), e1.Project(), bundle);
            var t = First(e1, MosaicModel.Kind);
            yield return (t.GetMosaicProgram() == text && WaitReady(e1, t) && t.TryGetMosaicStatus(out var s) && s.Missing == 0 && warnings.Count == 0,
                "an SF2 Mosaic reopens with its file and preset");
        }

        string moved = Path.Combine(fonts, "Moving Bank.sf2");
        File.Move(old, moved, true);
        using (var e2 = new Nota.Engine.Engine())
        {
            var warnings = ProjectService.Apply(ProjectService.Load(bundle), e2.Project(), bundle);
            var t = First(e2, MosaicModel.Kind);
            yield return (MosaicProgram.Parse(t.GetMosaicProgram()).SourceRef == old && WaitReady(e2, t)
                          && t.TryGetMosaicStatus(out var s) && s.Missing > 0 && warnings.Count == 0,
                "a moved SF2 with nowhere to look reopens missing, its program kept");
        }

        var lib = new SoundFontLibrary([fonts], Path.Combine(dir, "index-saved.json"));
        using (var e3 = new Nota.Engine.Engine())
        {
            var warnings = ProjectService.Apply(ProjectService.Load(bundle), e3.Project() with { SoundFonts = lib }, bundle);
            var t = First(e3, MosaicModel.Kind);
            var p = MosaicProgram.Parse(t.GetMosaicProgram());
            yield return (p.SourceRef == moved && p.Files.All(f => f == moved) && p.SourcePreset == (0, 1)
                          && WaitReady(e3, t) && t.TryGetMosaicStatus(out var s) && s.Missing == 0,
                "a moved SF2 is found by name in the browser's sample folders and plays the same preset");
            var rack = First(e3, 3);
            var chain = rack.Rack.GetChainInstrumentTarget(0)?.Instrument;
            yield return (chain is not null && MosaicProgram.Parse(chain.GetMosaicProgram()).SourceRef == moved && warnings.Count == 5,
                $"its rack chain, drum pad and nested drum pad are relinked too, each with a warning ({warnings.Count})");
            var nested = MosaicProgram.Parse(rack.Rack.GetNestedDrumRack(1)?.GetChainInstrumentTarget(0)?.Instrument?.GetMosaicProgram() ?? "");
            yield return (nested.SourceRef == moved, "a Drum Rack pad inside an Instrument Rack chain reopens reading the moved file");
            var pads = First(e3, 4);
            var padProg = MosaicProgram.Parse(pads.Rack.GetChainInstrumentTarget(0)?.Instrument?.GetMosaicProgram() ?? "");
            yield return (padProg.SourceRef == moved, "the Drum Rack pad reopens reading the moved file");

            // A user preset saved before the move loads from the browser sample folders after it.
            var saved = PresetService.List(Path.Combine(dir, "presets")).FirstOrDefault(x => x.Doc.DisplayName == "My SF2").Doc;
            var before = PresetService.SoundFonts;
            PresetService.SoundFonts = lib;
            string err = saved is null ? "no preset saved" : PresetService.Apply(saved, e3.Tracks, e3.History, new SampleProvenance(e3.Tracks));
            PresetService.SoundFonts = before;
            var fromPreset = MosaicProgram.Parse(e3.Tracks.TryGetSnapshot(e3.Tracks.Count - 1, out var last) ? e3.Tracks.FindById(last.Id)?.GetMosaicProgram() ?? "" : "");
            yield return (err.Length == 0 && fromPreset.SourceRef == moved && fromPreset.SourcePreset == (0, 1),
                $"a user preset of an SF2 Mosaic keeps its preset and finds the moved file ({err})");

            // A rack preset saved before the move: its chains read the moved file too.
            var savedRack = PresetService.List(Path.Combine(dir, "presets")).FirstOrDefault(x => x.Doc.DisplayName == "My SF2 Rack").Doc;
            PresetService.SoundFonts = lib;
            string rackErr = savedRack is null ? "no rack preset saved" : PresetService.Apply(savedRack, e3.Tracks, e3.History, new SampleProvenance(e3.Tracks));
            PresetService.SoundFonts = before;
            var rackFromPreset = e3.Tracks.TryGetSnapshot(e3.Tracks.Count - 1, out var lastRack) ? e3.Tracks.FindById(lastRack.Id) : null;
            var presetChain = MosaicProgram.Parse(rackFromPreset?.Rack.GetChainInstrumentTarget(0)?.Instrument?.GetMosaicProgram() ?? "");
            yield return (rackErr.Length == 0 && presetChain.SourceRef == moved, $"a rack preset of SF2 Mosaics finds the moved file ({rackErr})");
        }
    }

    // MCP (FR-015): import_sf2 picks a preset by bank:program or name; read_mosaic says which.
    private static IEnumerable<(bool, string)> Mcp(string dir, string fonts)
    {
        string three = Path.Combine(fonts, "Three.sf2");
        if (!File.Exists(three)) Sf2TestFiles.Write(fonts, "Three.sf2", Sf2TestFiles.ThreePresets());
        using var e = new Nota.Engine.Engine();
        var samples = new SampleProvenance(e.Tracks);
        var mcp = new Nota.Mcp.Tools.MosaicTools(e.Tracks, e.Mixer, e.History, samples, new SyncDispatch(), new NoRefresh(),
            new Nota.Infrastructure.Mosaic.MosaicPackLibrary(Path.Combine(dir, "packs")), new FactoryPresetCatalog(),
            new PresetStore(e.Tracks, e.History, samples, e.Audio));
        var byNumber = mcp.ImportSf2(three, -1, "0:1").Result;
        var reading = byNumber.TrackId > 0 ? mcp.ReadMosaic(byNumber.TrackId).Result : null;
        yield return (byNumber.TrackId > 0 && byNumber.Preset == "000:001 One" && byNumber.Presets.Length == 3 && reading is { Source: "sf2", Preset: "000:001 One" },
            $"import_sf2 loads a preset by bank:program and read_mosaic names it ({byNumber.Summary}; {reading?.Preset})");
        var byName = mcp.ImportSf2(three, byNumber.TrackId, "drums").Result;
        yield return (byName.TrackId == byNumber.TrackId && byName.Preset == "128:000 Drums", $"import_sf2 finds a preset by name, onto the same track ({byName.Preset})");
        var none = mcp.ImportSf2(three, -1, "9:9").Result;
        yield return (none.TrackId < 0 && none.Summary.StartsWith("error"), $"an unknown preset is an error ({none.Summary})");
    }

    // SC-005: ten Mosaic tracks on one .sf2 play one copy of its sample. SC-002: a ≈30 MB bank
    // is ready to play within 3 s of being inserted.
    private static IEnumerable<(bool, string)> Memory(string dir)
    {
        string single = Sf2TestFiles.Write(Path.Combine(dir, "shared"), "Shared.sf2", Sf2TestFiles.Single());
        string text = Sf2Importer.Import(single).Program.Serialize();
        using (var e = new Nota.Engine.Engine())
        {
            var ids = new List<long>();
            for (int i = 0; i < 10; i++)
            {
                var t = AddMosaic(e);
                t.SetMosaicProgram(text);
                if (WaitReady(e, t)) ids.Add(t.GetMosaicZoneSampleId(0));
            }
            yield return (ids.Count == 10 && ids.All(id => id != 0 && id == ids[0]), $"ten tracks on one .sf2 share one copy of its sample ({ids.Distinct().Count()} distinct)");
        }

        const int frames = 15_000_000; // 16-bit: ≈30 MB of sample data
        string big = Sf2TestFiles.Write(Path.Combine(dir, "big"), "Big.sf2", Sf2TestFiles.Build([new("Big", 0, 0)], frames: frames));
        using (var e = new Nota.Engine.Engine())
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var t = AddMosaic(e);
            t.SetMosaicProgram(Sf2Importer.Import(big).Program.Serialize());
            bool ready = WaitReady(e, t, 10000);
            clock.Stop();
            var (ok, label) = TimingBudget.Check(ready && t.TryGetMosaicStatus(out var s) && s.Missing == 0, clock.Elapsed.TotalSeconds < 3,
                $"a {new FileInfo(big).Length / 1048576.0:0} MB SoundFont is ready in {clock.Elapsed.TotalMilliseconds:0} ms");
            yield return (ok, label);
        }
    }
}
