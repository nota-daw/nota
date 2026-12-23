// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The SoundFonts in the browser's sample folders (specs/134, 138), end to end with generated .sf2 files: the library finds
// the files in a folder tree, lists each one's presets, keeps its index, follows the folder list,
// and finds a moved file by name. Run with `--soundfont` (alongside SoundFontMosaicTests).

using Nota.Infrastructure.SoundFonts;
using Nota.Tests.SoundFont;

namespace Nota.SmokeTest;

internal static class SoundFontLibraryTests
{
    public static IEnumerable<(bool, string)> Run()
    {
        string dir = Path.Combine(Path.GetTempPath(), "nota-soundfont-library-" + Environment.ProcessId);
        try { Directory.Delete(dir, true); } catch { }
        string fonts = Path.Combine(dir, "fonts");
        string single = Sf2TestFiles.Write(fonts, "Sine Lead.sf2", Sf2TestFiles.Single());
        Sf2TestFiles.Write(Path.Combine(fonts, "GM"), "Three.sf2", Sf2TestFiles.ThreePresets());
        Sf2TestFiles.Write(fonts, "Broken.sf2", Sf2TestFiles.WrongMagic());

        var lib = new SoundFontLibrary([fonts], Path.Combine(dir, "index.json"));
        lib.ScanAsync().GetAwaiter().GetResult();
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

        // A project opened at start, while the first scan is still running: the folders are searched.
        string name = Path.GetFileName(single);
        var fresh = new SoundFontLibrary([fonts], Path.Combine(dir, "index-relink.json"));
        yield return (fresh.FindByName(name)?.Path == single, "a file is found by name before the first scan finishes");
        yield return (SoundFontRelink.FileName("/a/b/c.sf2") == "c.sf2" && SoundFontRelink.FileName(@"D:\x\y.sf2") == "y.sf2"
                      && SoundFontRelink.FileName("plain.sf2") == "plain.sf2", "the file name of a saved path, Windows or not");

        // A burst of scan requests (Settings saved repeatedly) costs at most one more scan.
        var burst = Enumerable.Range(0, 8).Select(_ => fresh.ScanAsync()).ToList();
        Task.WaitAll(burst.ToArray());
        yield return (burst.Distinct().Count() <= 2, $"a burst of scan requests shares scans ({burst.Distinct().Count()} ran)");
        yield return (fresh.FindByName(name)?.Path == single, "after the scan the file is found from the index");
        string movedDir = Path.Combine(fonts, "moved");
        Directory.CreateDirectory(movedDir);
        string movedPath = Path.Combine(movedDir, name);
        File.Move(single, movedPath);
        yield return (fresh.FindByName(name)?.Path == movedPath, "a SoundFont moved inside a sample folder after the scan is still found by name");
        File.Move(movedPath, single);
        foreach (var r in ScanSpeed(dir)) yield return r;

        try { Directory.Delete(dir, true); } catch { }
    }

    // Discovery (SC-002): 100 files list well within 5 s; the index makes the next scan quick.
    private static IEnumerable<(bool, string)> ScanSpeed(string dir)
    {
        string many = Path.Combine(dir, "many");
        byte[] bytes = Sf2TestFiles.ThreePresets();
        for (int i = 0; i < 100; i++) Sf2TestFiles.Write(Path.Combine(many, $"group {i / 10}"), $"Bank {i:000}.sf2", bytes);
        string index = Path.Combine(dir, "many-index.json");
        var first = System.Diagnostics.Stopwatch.StartNew();
        var lib = new SoundFontLibrary([many], index);
        lib.ScanAsync().GetAwaiter().GetResult();
        first.Stop();
        var second = System.Diagnostics.Stopwatch.StartNew();
        var again = new SoundFontLibrary([many], index);
        again.ScanAsync().GetAwaiter().GetResult();
        second.Stop();
        var (ok, label) = TimingBudget.Check(lib.Entries.Count == 100 && again.Entries.Count == 100,
            first.Elapsed.TotalSeconds < 5 && second.Elapsed.TotalMilliseconds <= Math.Max(250, first.Elapsed.TotalMilliseconds),
            $"100 SoundFonts are found in {first.Elapsed.TotalMilliseconds:0} ms, {second.Elapsed.TotalMilliseconds:0} ms with the index ({lib.Entries.Count} listed)");
        yield return (ok, label);
    }
}
