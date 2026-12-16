// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// SoundFont instruments (specs/134), end to end with generated .sf2 files: the engine plays a
// kind-21 track pointed at a file, the library finds files in a folder tree and keeps its
// index, and the browser lists each playable file as an instrument of its own that inserts
// as a SoundFont track. Run alone with `--soundfont`.

using Nota.Application;
using Nota.Application.SoundFont;
using Nota.Engine;
using Nota.Infrastructure;
using Nota.Infrastructure.SoundFonts;
using Nota.Presentation;
using Nota.Tests.SoundFont;

namespace Nota.SmokeTest;

internal static partial class SoundFontTests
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

    private static double Rms(float[] st, int ch, int from, int to)
    {
        double s = 0;
        for (int i = from; i < to; i++) s += st[i * 2 + ch] * (double)st[i * 2 + ch];
        return Math.Sqrt(s / Math.Max(1, to - from));
    }

    private static double Frequency(float[] st, int from, int to)
    {
        int n = 0, first = 0, last = 0;
        for (int i = from + 1; i < to; i++)
            if (st[(i - 1) * 2] < 0 && st[i * 2] >= 0) { if (n == 0) first = i; last = i; n++; }
        return n > 1 ? (n - 1) * (double)Sr / (last - first) : 0;
    }

    private static int Status(Track t)
    {
        var sc = new float[SoundFontModel.ScopeLength];
        t.ReadInstrumentScope(sc);
        return (int)sc[SoundFontModel.ScStatus];
    }

    private static int Settle(Nota.Engine.Engine e, Track t, int ms = 5000)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < ms)
        {
            Render(e, 256);
            int s = Status(t);
            if (s != (int)SoundFontModel.Status.Loading) return s;
            Thread.Sleep(5);
        }
        return (int)SoundFontModel.Status.Loading;
    }

    public static IEnumerable<(bool, string)> Run()
    {
        string dir = Path.Combine(Path.GetTempPath(), "nota-soundfont-smoke-" + Environment.ProcessId);
        try { Directory.Delete(dir, true); } catch { }
        string fonts = Path.Combine(dir, "fonts");
        string single = Sf2TestFiles.Write(fonts, "Sine Lead.sf2", Sf2TestFiles.Single());
        Sf2TestFiles.Write(Path.Combine(fonts, "GM"), "Three.sf2", Sf2TestFiles.ThreePresets());
        Sf2TestFiles.Write(fonts, "Broken.sf2", Sf2TestFiles.WrongMagic());

        // ---- the engine ------------------------------------------------------------------
        using (var e = new Nota.Engine.Engine())
        {
            var t = e.Tracks.AddInstrument(InstrumentKind.SoundFont);
            yield return (t.Id > 0 && t.Devices.InstrumentKind == SoundFontModel.Kind && t.Devices.GetPluginParameterCount(-1) == SoundFontModel.ParamCount,
                $"AddInstrument(SoundFont) adds kind 21 with 8 controls (got {t.Devices.InstrumentKind}, {t.Devices.GetPluginParameterCount(-1)})");
            for (int i = 0; i < SoundFontModel.ParamCount; i++)
                if (t.Devices.GetPluginParameterId(-1, i) != SoundFontModel.ParamIds[i])
                    yield return (false, $"control {i} is '{t.Devices.GetPluginParameterId(-1, i)}', the model says '{SoundFontModel.ParamIds[i]}'");

            e.Midi.NoteOn(t, Sf2TestFiles.RootKey, 1f);
            yield return (Rms(Render(e, 4096), 0, 0, 4096) == 0, "a SoundFont track with no file is silent");
            e.Midi.NoteOff(t, Sf2TestFiles.RootKey);

            t.Devices.SetPluginState(-1, SoundFontState.ForFile(single).Encode());
            yield return (Settle(e, t) == (int)SoundFontModel.Status.Ready, "the file named in the state loads");
            yield return (t.Devices.GetAudioEffectName(-1) == "Sine Lead", $"the device is named after the file (got '{t.Devices.GetAudioEffectName(-1)}')");
            e.Midi.NoteOn(t, Sf2TestFiles.RootKey, 1f);
            var b = Render(e, Sr / 2);
            double hz = Frequency(b, Sr / 10, Sr / 2);
            yield return (Math.Abs(hz - 1000) < 5, $"the root key plays the 44.1 kHz sample in tune at 48 kHz (1000 Hz, got {hz:0.0})");
            e.Midi.NoteOff(t, Sf2TestFiles.RootKey);
            Render(e, Sr / 2);

            var saved = SoundFontState.Decode(t.Devices.GetPluginState(-1));
            yield return (saved is { Bank: -1, Program: -1 } && saved.Path == single, "the state reads back the file and 'first preset'");

            var bad = e.Tracks.AddInstrument(InstrumentKind.SoundFont);
            bad.Devices.SetPluginState(-1, SoundFontState.ForFile(Path.Combine(fonts, "Broken.sf2")).Encode());
            yield return (Settle(e, bad) == (int)SoundFontModel.Status.Unplayable, "a broken file ends unplayable, without a crash");
            var gone = e.Tracks.AddInstrument(InstrumentKind.SoundFont);
            gone.Devices.SetPluginState(-1, SoundFontState.ForFile(Path.Combine(fonts, "nothing.sf2")).Encode());
            yield return (Settle(e, gone) == (int)SoundFontModel.Status.Missing, "a missing file is reported missing");
        }

        // ---- the library -------------------------------------------------------------------
        var lib = new SoundFontLibrary([fonts], Path.Combine(dir, "index.json"));
        lib.ScanAsync().GetAwaiter().GetResult();
        foreach (var r in Controls(single)) yield return r;
        foreach (var r in Persistence(dir, single, lib)) yield return r;
        foreach (var r in Presets(dir)) yield return r;
        foreach (var r in Speed(single)) yield return r;
        foreach (var r in ScanSpeed(dir)) yield return r;
        foreach (var r in Automation(dir, single).Concat(Relink(dir, fonts, single))) yield return r;
        yield return (lib.Entries.Select(x => x.DisplayName).SequenceEqual(["Broken", "Sine Lead", "Three"]),
            $"the scan finds every .sf2, subfolders too ({string.Join(", ", lib.Entries.Select(x => x.DisplayName))})");
        yield return (lib.Entries.Single(x => x.DisplayName == "Three").Presets.Count == 3, "a file's presets are listed");
        yield return (File.Exists(Path.Combine(dir, "index.json")), "the scan writes its index");

        // Folders added and removed (Preferences): a rescan follows the list; a missing folder is skipped.
        string more = Path.Combine(dir, "more");
        Sf2TestFiles.Write(more, "Extra A.sf2", Sf2TestFiles.Single());
        Sf2TestFiles.Write(more, "Extra B.sf2", Sf2TestFiles.Single());
        var folders = new List<string> { fonts };
        var edited = new SoundFontLibrary(folders, Path.Combine(dir, "index2.json"));
        int changes = 0;
        edited.Changed += () => changes++;
        edited.ScanAsync().GetAwaiter().GetResult();
        folders.Add(more);
        folders.Add(Path.Combine(dir, "not there"));
        bool threw = false;
        try { edited.ScanAsync().GetAwaiter().GetResult(); } catch (Exception) { threw = true; }
        yield return (!threw && edited.Entries.Count(x => x.DisplayName.StartsWith("Extra")) == 2 && changes == 2,
            "adding a folder and rescanning lists its files; a missing folder is skipped");
        folders.Remove(more);
        edited.ScanAsync().GetAwaiter().GetResult();
        yield return (!edited.Entries.Any(x => x.DisplayName.StartsWith("Extra")) && changes == 3,
            "removing the folder and rescanning drops its files");

        // ---- the browser -----------------------------------------------------------------------
        var vm = new BrowserViewModel(new EmptyPluginCatalog(), new EmptyPresetLibrary(), new FactoryPresetCatalog(), soundFonts: lib);
        var rows = vm.InstrumentTree.Where(r => r.IsSoundFont).ToList();
        yield return (rows.Select(r => r.Name).SequenceEqual(["Sine Lead", "Three"]),
            $"each playable file is its own instrument row, broken ones aren't ({string.Join(", ", rows.Select(r => r.Name))})");
        yield return (rows.All(r => r.Kind == BrowserItemKind.BuiltinInstrument && r.BuiltinKind == SoundFontModel.Kind && r.Depth == 0
                                    && r.DeviceCategory == "Samplers" && r.LibraryKey.StartsWith("sf:", StringComparison.Ordinal)),
            "SoundFont rows are top-level built-in instruments under Samplers, keyed by file name");
        vm.FilterTree(0, "sine");
        yield return (vm.Instruments.Any(r => r.Name == "Sine Lead"), "search finds a SoundFont by name");
        vm.FilterTree(0, "");

        try { Directory.Delete(dir, true); } catch { }
    }

    private static float[] Scope(Track t)
    {
        var sc = new float[SoundFontModel.ScopeLength];
        t.ReadInstrumentScope(sc);
        return sc;
    }

    private static Track Loaded(Nota.Engine.Engine e, string file, Action<DeviceChain>? set = null)
    {
        var t = e.Tracks.AddInstrument(InstrumentKind.SoundFont);
        t.Devices.SetPluginState(-1, SoundFontState.ForFile(file).Encode());
        Settle(e, t);
        Render(e, 256); // the render that sees it loaded sets the envelope from the file
        set?.Invoke(t.Devices);
        return t;
    }

    // A held note then its tail, from a fresh engine: (held RMS, ms from key-up to −40 dB).
    private static (double held, double tailMs) HoldAndRelease(string file, Action<DeviceChain>? set = null)
    {
        using var e = new Nota.Engine.Engine();
        var t = Loaded(e, file, set);
        e.Midi.NoteOn(t, Sf2TestFiles.RootKey, 1f);
        var held = Render(e, Sr / 2);
        double level = Rms(held, 0, Sr / 4, Sr / 2);
        e.Midi.NoteOff(t, Sf2TestFiles.RootKey);
        var tail = Render(e, Sr * 4);
        int win = Sr / 200, end = 0;
        for (int i = 0; i + win <= Sr * 4; i += win)
            if (Rms(tail, 0, i, i + win) > level * 0.01) end = i + win;
        return (level, end * 1000.0 / Sr);
    }

    // The card's controls (US2): neutral is the file as made; each control does what it says.
    private static IEnumerable<(bool, string)> Controls(string single)
    {
        using (var e = new Nota.Engine.Engine())
        {
            var sc = Scope(Loaded(e, single));
            static bool Near(float a, float b) => Math.Abs(a - b) <= 1e-3 * Math.Max(1e-3, Math.Abs(b));
            yield return (Near(sc[SoundFontModel.ScEnvRelease], sc[SoundFontModel.ScFileRelease])
                          && Near(sc[SoundFontModel.ScEnvSustain], sc[SoundFontModel.ScFileSustain])
                          && Near(sc[SoundFontModel.ScEnvAttack], sc[SoundFontModel.ScFileAttack])
                          && Near(sc[SoundFontModel.ScEnvDecay], sc[SoundFontModel.ScFileDecay]) && sc[SoundFontModel.ScFileRelease] > 0,
                $"the envelope controls start at the file's own values (release {sc[SoundFontModel.ScEnvRelease] * 1000:0} ms, file {sc[SoundFontModel.ScFileRelease] * 1000:0} ms)");
        }

        var neutral = HoldAndRelease(single);
        var longer = HoldAndRelease(single, d => d.SetPluginParameter(-1, SoundFontModel.Release, SoundFontModel.TimeValue(1.6)));
        double ratio = longer.tailMs / Math.Max(1, neutral.tailMs);
        yield return (ratio is > 12 and < 20, $"Release set to 1.6 s rings ×16 longer than the file's 0.1 s ({neutral.tailMs:0} → {longer.tailMs:0} ms, ×{ratio:0.0})");

        // Decay is the time to reach the sustain level, whatever that level is (−6 dB here).
        using (var e = new Nota.Engine.Engine())
        {
            var t = Loaded(e, single, d =>
            {
                d.SetPluginParameter(-1, SoundFontModel.Sustain, 0.5f);
                d.SetPluginParameter(-1, SoundFontModel.Decay, SoundFontModel.TimeValue(0.5));
            });
            e.Midi.NoteOn(t, Sf2TestFiles.RootKey, 1f);
            var held = Render(e, Sr);
            int win = Sr / 100;
            double hold = Rms(held, 0, Sr * 3 / 4, Sr), reached = -1;
            for (int i = 0; i + win <= Sr && reached < 0; i += win / 4)
                if (Rms(held, 0, i, i + win) <= hold * 1.02) reached = (i + win / 2.0) / Sr;
            double settled = Rms(held, 0, Sr * 3 / 4, Sr) / Rms(held, 0, 0, win);
            yield return (Math.Abs(reached - 0.5) < 0.04 && Math.Abs(settled - 0.5) < 0.04,
                $"Decay 500 ms reaches a −6 dB sustain at 500 ms (got {reached * 1000:0} ms, holding at ×{settled:0.00})");
        }

        var quieter = HoldAndRelease(single, d => d.SetPluginParameter(-1, SoundFontModel.Volume, 0.5f));
        double gain = quieter.held / Math.Max(1e-9, neutral.held);
        yield return (Math.Abs(gain - 0.5) < 0.03, $"Volume at 0.5 plays at half the level, −6 dB (×{gain:0.000})");

        using (var e = new Nota.Engine.Engine())
        {
            var t = Loaded(e, single, d => d.SetPluginParameter(-1, SoundFontModel.Transpose, SoundFontModel.TransposeValue(12)));
            e.Midi.NoteOn(t, Sf2TestFiles.RootKey, 1f);
            double hz = Frequency(Render(e, Sr / 2), Sr / 10, Sr / 2);
            yield return (Math.Abs(hz - 2000) < 10, $"Transpose +12 plays an octave up (2000 Hz, got {hz:0.0})");
        }
    }

    private static bool SameControls(Track a, Track b)
    {
        for (int i = 0; i < SoundFontModel.ParamCount; i++)
            if (Math.Abs(a.Devices.GetPluginParameter(-1, i) - b.Devices.GetPluginParameter(-1, i)) > 1e-6) return false;
        return true;
    }

    private static void Shape(DeviceChain d)
    {
        d.SetPluginParameter(-1, SoundFontModel.Release, 0.8f);
        d.SetPluginParameter(-1, SoundFontModel.Volume, 0.6f);
        d.SetPluginParameter(-1, SoundFontModel.Pan, 0.3f);
    }

    private static string? PathOf(Track t) => SoundFontState.Decode(t.Devices.GetPluginState(-1))?.Path;

    // Saved and reopened, duplicated, kept as a preset; a moved file is found again by name.
    private static IEnumerable<(bool, string)> Persistence(string dir, string single, SoundFontLibrary lib)
    {
        string bundle = Path.Combine(dir, "song.nota");
        string moved = Path.Combine(dir, "old place", "Sine Lead.sf2");
        Directory.CreateDirectory(Path.GetDirectoryName(moved)!);
        File.Copy(single, moved, true);

        using var e = new Nota.Engine.Engine();
        var t = Loaded(e, single, Shape);
        var copy = e.Tracks.Duplicate(t);
        yield return (copy is not null && copy.Devices.InstrumentKind == SoundFontModel.Kind && SameControls(t, copy) && PathOf(copy) == single,
            "a duplicated SoundFont track keeps its file and every control");

        // Saved from an engine of its own, gone before the project reopens: a loaded bank is
        // shared in the process, so a file still held by a live track would keep playing.
        using (var e0 = new Nota.Engine.Engine())
        {
            Loaded(e0, single, Shape);
            Loaded(e0, moved, Shape);
            var doc = ProjectService.Capture(e0.Project(), new TransportState(120.0, 1.0, false, false), new List<string>());
            ProjectService.Save(doc, bundle, e0.Audio);
        }
        File.Delete(moved);

        using (var e2 = new Nota.Engine.Engine())
        {
            var warnings = ProjectService.Apply(ProjectService.Load(bundle), e2.Project(), bundle);
            var back = SoundFontTracks(e2);
            yield return (back.Count == 2 && SameControls(t, back[0]) && PathOf(back[0]) == single
                          && Settle(e2, back[0]) == (int)SoundFontModel.Status.Ready,
                "a SoundFont track reopens with its file and every control");
            yield return (back.Count == 2 && PathOf(back[1]) == moved && Settle(e2, back[1]) == (int)SoundFontModel.Status.Missing
                          && SameControls(t, back[1]) && warnings.Count == 0,
                "a moved file with nowhere to look reopens missing, its controls kept");
        }

        using (var e3 = new Nota.Engine.Engine())
        {
            var warnings = ProjectService.Apply(ProjectService.Load(bundle), e3.Project() with { SoundFonts = lib }, bundle);
            var back = SoundFontTracks(e3);
            yield return (back.Count == 2 && PathOf(back[1]) == single && Settle(e3, back[1]) == (int)SoundFontModel.Status.Ready
                          && SameControls(t, back[1]) && warnings.Count == 1,
                $"a moved file is found by name in the SoundFont folders, with a warning ({string.Join(" | ", warnings)})");
        }

        var samples = new Nota.Application.Samples.SampleProvenance(e.Tracks);
        var preset = PresetService.Capture(t, e.Audio, samples, -1, "Mine")!;
        string json = System.Text.Json.JsonSerializer.Serialize(preset);
        var read = System.Text.Json.JsonSerializer.Deserialize<PresetDocument>(json)!;
        var target = e.Tracks.AddInstrument(InstrumentKind.SoundFont);
        PresetService.ApplyInPlace(read, target, e.History, samples, -1);
        yield return (SameControls(t, target) && PathOf(target) == single,
            "a user preset brings back the file as well as the controls");
    }

    private static double MaxStep(float[] st, int from, int to)
    {
        double m = 0;
        for (int i = Math.Max(1, from); i < to; i++)
            for (int ch = 0; ch < 2; ch++) m = Math.Max(m, Math.Abs(st[i * 2 + ch] - st[(i - 1) * 2 + ch]));
        return m;
    }

    // Picking a preset (US3): the first by default, a switch without a click, kept when saved, and
    // a saved preset the file no longer has falls back to the first.
    private static IEnumerable<(bool, string)> Presets(string dir)
    {
        // Two presets that differ only in pan: "Left" plays in the left channel alone.
        string file = Sf2TestFiles.Write(Path.Combine(dir, "presets"), "Pans.sf2", Sf2TestFiles.Build(
            [new("Center", 0, 0), new("Left", 0, 1, [new Sf2Zone(Pan: -500)]), new("Drums", 128, 0)]));
        string bundle = Path.Combine(dir, "presets.nota");

        using (var e = new Nota.Engine.Engine())
        {
            var t = Loaded(e, file);
            var sc = Scope(t);
            yield return (sc[SoundFontModel.ScBank] == 0 && sc[SoundFontModel.ScProgram] == 0 && sc[SoundFontModel.ScPresetFound] == 1,
                $"a new instrument plays the first preset, lowest bank then program (got {sc[SoundFontModel.ScBank]}:{sc[SoundFontModel.ScProgram]})");

            e.Midi.NoteOn(t, Sf2TestFiles.RootKey, 1f);
            var before = Render(e, Sr / 4);
            double steady = MaxStep(before, Sr / 10, Sr / 4);
            var left = SoundFontState.Decode(t.Devices.GetPluginState(-1))!.WithPreset(0, 1);
            t.Devices.SetPluginState(-1, left.Encode());
            var across = Render(e, Sr / 4);
            double jump = Math.Max(MaxStep(across, 0, Sr / 4), Math.Abs(across[0] - before[^2]));
            yield return (jump <= steady * 1.5, $"switching preset under a held note makes no click (largest step {jump:0.000}, steady {steady:0.000})");
            e.Midi.NoteOff(t, Sf2TestFiles.RootKey);
            Render(e, Sr / 2);

            sc = Scope(t);
            e.Midi.NoteOn(t, Sf2TestFiles.RootKey + 1, 1f);
            var played = Render(e, Sr / 4);
            double l = Rms(played, 0, Sr / 10, Sr / 4), r = Rms(played, 1, Sr / 10, Sr / 4);
            yield return (sc[SoundFontModel.ScProgram] == 1 && l > 0.01 && r < l * 0.01,
                $"the next note plays the picked preset (program {sc[SoundFontModel.ScProgram]}, left {l:0.000}, right {r:0.0000})");
            e.Midi.NoteOff(t, Sf2TestFiles.RootKey + 1);

            var doc = ProjectService.Capture(e.Project(), new TransportState(120.0, 1.0, false, false), new List<string>());
            ProjectService.Save(doc, bundle, e.Audio);
        }

        using (var e2 = new Nota.Engine.Engine())
        {
            ProjectService.Apply(ProjectService.Load(bundle), e2.Project(), bundle);
            var back = SoundFontTracks(e2).Single();
            Settle(e2, back);
            Render(e2, 256);
            var sc = Scope(back);
            yield return (sc[SoundFontModel.ScBank] == 0 && sc[SoundFontModel.ScProgram] == 1 && sc[SoundFontModel.ScPresetFound] == 1,
                $"the picked preset is still playing after save and reopen ({sc[SoundFontModel.ScBank]}:{sc[SoundFontModel.ScProgram]})");
        }

        using (var e3 = new Nota.Engine.Engine())
        {
            var t = e3.Tracks.AddInstrument(InstrumentKind.SoundFont);
            t.Devices.SetPluginState(-1, SoundFontState.ForFile(file).WithPreset(5, 5).Encode());
            Settle(e3, t);
            Render(e3, 256);
            var sc = Scope(t);
            yield return (sc[SoundFontModel.ScPresetFound] == 0 && sc[SoundFontModel.ScBank] == 0 && sc[SoundFontModel.ScProgram] == 0
                          && SoundFontState.Decode(t.Devices.GetPluginState(-1)) is { Bank: 5, Program: 5 },
                "a saved preset the file lacks falls back to the first, keeping the saved choice");
        }
    }

    private static List<Track> SoundFontTracks(Nota.Engine.Engine e)
    {
        var list = new List<Track>();
        for (int i = 0; i < e.Tracks.Count; i++)
            if (e.Tracks.TryGetSnapshot(i, out var ti) && e.Tracks.FindById(ti.Id) is { } tr
                && tr.Devices.InstrumentKind == SoundFontModel.Kind) list.Add(tr);
        return list;
    }
}
