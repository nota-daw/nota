// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Finding a moved SoundFont by name (specs/134, research R12): before the first scan has
// finished, and from a path saved on another system. Scan requests in a burst share one scan.

using Nota.Application;
using Nota.Application.SoundFont;
using Nota.Infrastructure.SoundFonts;

namespace Nota.SmokeTest;

internal static partial class SoundFontTests
{
    private static IEnumerable<(bool, string)> Relink(string dir, string fonts, string single)
    {
        string name = Path.GetFileName(single);

        // A project opened at start, while the first scan is still running: the folders are searched.
        var fresh = new SoundFontLibrary([fonts], Path.Combine(dir, "index-relink.json"));
        yield return (fresh.FindByName(name)?.Path == single, "a file is found by name before the first scan finishes");

        // A project saved on Windows names its file with backslashes, read on any system.
        var saved = SoundFontState.ForFile(@"C:\Old Machine\Banks\" + name).Encode();
        var warnings = new List<string>();
        var resolved = SoundFontState.Decode(SoundFontRelink.Resolve(saved, fresh, warnings.Add));
        yield return (resolved?.Path == single && warnings.Count == 1, "a Windows path relinks by its file name");
        yield return (SoundFontRelink.FileName("/a/b/c.sf2") == "c.sf2" && SoundFontRelink.FileName(@"D:\x\y.sf2") == "y.sf2"
                      && SoundFontRelink.FileName("plain.sf2") == "plain.sf2", "the file name of either kind of path");

        // A burst of scan requests (Settings saved repeatedly) costs at most one more scan.
        var burst = Enumerable.Range(0, 8).Select(_ => fresh.ScanAsync()).ToList();
        Task.WaitAll(burst.ToArray());
        yield return (burst.Distinct().Count() <= 2, $"a burst of scan requests shares scans ({burst.Distinct().Count()} ran)");
        yield return (fresh.FindByName(name)?.Path == single, "after the scan the file is found from the index");
    }
}
