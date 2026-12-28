// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Diagnostics;
using System.Globalization;
using Nota.Infrastructure;

namespace Nota.SmokeTest;

internal static class LiltTests
{
    internal static void Run(string kit, string runtime, Action<bool, string> check)
    {
        using var model = new LiltGenerator(runtime, Path.Combine(kit, "models"));
        var timer = Stopwatch.StartNew();
        for (int i = 0; i < 5; i++)
        {
            int seed = 42 + 100 * i;
            var take = model.Generate(6, 69, .5f, new(), new(seed, 100 + i, 200 + i, seed + 50000));
            var expected = File.ReadLines(Path.Combine(kit, "reference", $"retake_{i + 1}.csv")).Skip(1)
                .Select(row => double.Parse(row.Split(',')[1], CultureInfo.InvariantCulture)).ToArray();
            var errors = expected.Select((x, j) => Math.Abs(x - take.Vibrato[j] - take.Attack[j]
                - take.Release[j] - take.Drift[j])).ToArray();
            check(expected.Length == take.Vibrato.Length && errors.Max() < .05,
                $"LILT {i + 1} max {errors.Max():G5}, RMS {Math.Sqrt(errors.Average(x => x * x)):G5} cents");
        }
        Console.WriteLine($"Five 6s takes including CSV reads: {timer.Elapsed.TotalMilliseconds:F1} ms");
        var seeds = new LiltSeeds(42, 100, 200, 50042);
        var a = model.Generate(3, 69, .5f, new(), seeds);
        var b = model.Generate(8, 69, .5f, new(), seeds);
        check(a.Vibrato.Take(500).SequenceEqual(b.Vibrato.Take(500)), "LILT extension preserves early motion");
        var c = model.Generate(3, 69, .5f, new(), seeds with { Attack = 101 });
        check(!a.Attack.SequenceEqual(c.Attack) && a.Vibrato.SequenceEqual(c.Vibrato) &&
            a.Release.SequenceEqual(c.Release) && a.Drift.SequenceEqual(c.Drift), "LILT attack isolation");
        var silent = model.Generate(.01, 69, .5f, new(Depth: 0), seeds);
        check(silent.Vibrato.Length == 2 && silent.Vibrato.All(x => x == 0), "LILT short zero-depth note");
    }
}
