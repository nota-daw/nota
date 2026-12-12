// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.UnitTests;

// Explicit names keep selection stable across refactors and require no desktop startup.
var cases = new SortedDictionary<string, Action>(StringComparer.Ordinal)
{
    { "PianoRowMap.FoldKeepsUsedPitch", PianoRowMapTests.FoldKeepsUsedPitch },
    { "PianoRowMap.TiePrefersHigherPitch", PianoRowMapTests.TiePrefersHigherPitch },
};

if (args is ["--list"])
{
    foreach (var name in cases.Keys) Console.WriteLine(name);
    return cases.Count == 0 ? 2 : 0;
}

if (args is not ([] or ["--case", _]))
{
    Console.Error.WriteLine("Usage: Nota.UnitTests [--list | --case NAME]");
    return 2;
}

int passed = 0, failed = 0;
foreach (var (name, run) in cases)
{
    if (args.Length == 2 && name != args[1]) continue;
    try
    {
        run();
        Console.WriteLine($"[PASS] {name}");
        passed++;
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine($"[FAIL] {name}: {ex}");
        failed++;
    }
}

Console.WriteLine($"{passed} passed, {failed} failed");
if (passed + failed == 0)
{
    Console.Error.WriteLine("No cases selected. Use --list to see available names.");
    return 2;
}
return failed == 0 ? 0 : 1;
