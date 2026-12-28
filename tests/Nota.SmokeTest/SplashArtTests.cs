// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The splash's per-release art (specs/150): the composer is deterministic and matches the
// agreed mockup, neighbouring versions differ, the holiday pictures keep to their dates, no
// line crosses the text, the text stays readable over the gradient in every theme, composing
// is cheap, and odd version strings never throw. Plus the review sheet (`--splash-sheet`):
// many versions as SVGs on one HTML page, resolved against a theme file, so the art can be
// judged without building each release.

using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Nota.App;

namespace Nota.SmokeTest;

internal static class SplashArtTests
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static readonly DateTime Summer = new(2027, 7, 1), Holiday = new(2026, 12, 24);
    private static readonly string[] Range = Enumerable.Range(60, 20)
        .SelectMany(minor => Enumerable.Range(0, 10).Select(p => $"0.{minor}.{p}")).ToArray();

    public static IEnumerable<(bool Ok, string Label)> Run()
    {
        var usual = Range.Select(v => SplashArtComposer.Compose(v, Summer)).ToArray();
        var holiday = Range.Select(v => SplashArtComposer.Compose(v, Holiday)).ToArray();
        return Mockup().Concat(Variety(usual, holiday)).Concat(Season()).Concat(Placement(usual.Concat(holiday).ToArray()))
            .Concat(Readability(usual.Concat(holiday).ToArray())).Concat(Robustness());
    }

    private static (bool, string) Report(IReadOnlyCollection<string> issues, string ok, string bad) =>
        (issues.Count == 0, issues.Count == 0 ? ok : $"{bad}: {string.Join(", ", issues.Take(6))}");

    /// <summary>One number per scene that moves with every point, in order.</summary>
    private static (double X, double Y) Digest(SplashScene s)
    {
        double x = 0, y = 0;
        int n = 0;
        foreach (var p in s.Lines.SelectMany(l => l.Points)) { n++; x += p.X * (n % 7 + 1); y += p.Y * (n % 5 + 1); }
        return (x, y);
    }

    /// <summary>Every kind against numbers taken from specs/150-splash-line-art/mockup.html.</summary>
    private static IEnumerable<(bool, string)> Mockup()
    {
        var rng = new SplashRandom("0.58.1");
        yield return (SplashRandom.Hash("0.58.1") == 3467694582u && SplashRandom.Hash("") == 535972289u
                      && Math.Abs(rng.Next() - 0.03265987150371075) < 1e-12 && Math.Abs(rng.Next() - 0.4006672299001366) < 1e-12,
            "splash seed and random stream match the mockup");
        (string Version, SplashKind Kind, double X, double Y)[] expected =
        {
            ("0.60.4", SplashKind.Ribbon, 3410401.374, 1153994.775),
            ("0.61.2", SplashKind.String, 4263420.000, 1476405.734),
            ("0.60.2", SplashKind.Orbit, 4740895.664, 1743024.123),
            ("0.61.0", SplashKind.Filter, 7947659.379, 4245549.952),
            ("0.60.0", SplashKind.Weave, 3961879.385, 1610263.239),
            ("0.60.3", SplashKind.Ripple, 5477171.683, 2160017.390),
            ("0.61.1", SplashKind.Envelope, 6078623.160, 2535436.839),
            ("0.60.1", SplashKind.Phase, 7250772.008, 2819100.000),
            ("0.60.2", SplashKind.Fir, 6138282.531, 2167945.466),
            ("0.60.1", SplashKind.Baubles, 6400530.096, 2431702.482),
            ("0.60.0", SplashKind.Snowflake, 6589010.855, 2237976.413),
            ("0.60.3", SplashKind.Garland, 7467438.289, 2392491.412),
        };
        yield return Report(expected.Where(e =>
        {
            var s = SplashArtComposer.Compose(e.Version, e.Kind >= SplashKind.Fir ? Holiday : Summer);
            var (x, y) = Digest(s);
            return s.Kind != e.Kind || Math.Abs(x - e.X) > 1 || Math.Abs(y - e.Y) > 1;
        }).Select(e => $"{e.Version} {e.Kind}").ToArray(), "all twelve kinds draw what the mockup draws", "differs from the mockup");
    }

    private static IEnumerable<(bool, string)> Variety(SplashScene[] usual, SplashScene[] holiday)
    {
        // SC-001: the same version on the same day always gives the same scene.
        yield return Report(usual.Where(s => !s.Equals(SplashArtComposer.Compose(s.Version, Summer)))
                .Concat(holiday.Where(s => !s.Equals(SplashArtComposer.Compose(s.Version, Holiday)))).Select(s => s.Version).ToArray(),
            $"same version → same scene ({usual.Length} versions, usual and holiday)", "scene differs between two composes");

        // SC-002: consecutive patches change kind, and so does the next minor version up to patch 4.
        var same = new List<string>();
        for (int i = 0; i < usual.Length; i++)
        {
            int patch = i % 10, nextMinor = i - patch + 10;
            foreach (var set in new[] { usual, holiday })
            {
                if (patch < 9 && set[i].Kind == set[i + 1].Kind) same.Add($"{set[i].Version} → {set[i + 1].Version}");
            }
            if (patch <= 4 && nextMinor < usual.Length && usual[i].Kind == usual[nextMinor].Kind) same.Add($"{usual[i].Version} → {usual[nextMinor].Version}");
        }
        yield return Report(same, "neighbouring versions change the kind of line (0.60.0–0.79.9)", "same kind in a row");
        int distinct = usual.Select(s => s.Lines).Distinct().Count(), kinds = usual.Select(s => s.Kind).Distinct().Count();
        yield return (distinct == usual.Length && kinds == 8, $"{distinct}/{usual.Length} scenes distinct, {kinds}/8 kinds");
        // Holiday subjects may recur between releases: the fir beside the text has a fixed shape.
        int subjects = holiday.Select(s => s.Kind).Distinct().Count();
        yield return (subjects == 4, $"{subjects}/4 holiday pictures occur");
    }

    private static IEnumerable<(bool, string)> Season()
    {
        (DateTime Day, bool On)[] days =
        {
            (new(2026, 12, 14, 23, 59, 59), false), (new(2026, 12, 15), true), (new(2026, 12, 31, 23, 59, 59), true),
            (new(2027, 1, 1), true), (new(2027, 1, 10, 23, 59, 59), true), (new(2027, 1, 11), false), (new(2027, 7, 1), false),
        };
        yield return Report(days.Where(d => SplashArtComposer.Compose("0.64.1", d.Day).IsHoliday != d.On)
            .Select(d => d.Day.ToString("yyyy-MM-dd HH:mm", Inv)).ToArray(), "holiday splash from 15 December to 10 January only", "wrong season on");
        var first = SplashArtComposer.Compose("0.64.1", Holiday).Kind;
        yield return (first == SplashKind.Baubles, $"0.64.1 shows baubles in the holidays ({first})");
    }

    private static IEnumerable<(bool, string)> Placement(SplashScene[] scenes)
    {
        yield return Report(scenes.Where(s => s.Lines.SelectMany(l => l.Points).Any(p =>
                !double.IsFinite(p.X) || !double.IsFinite(p.Y) || s.TextRect.Contains(p)
                || p.X < -20 || p.X > SplashScene.Width + 20 || p.Y < -20 || p.Y > SplashScene.Height + 20))
            .Select(s => $"{s.Version} {s.Kind}").ToArray(), "no line crosses the text or leaves the card", "lines out of place");
        yield return Report(scenes.Where(s => s.Lines.Any(l => l.Ink.From is < 0 or > 8 || l.Ink.To is < 0 or > 8 || l.Ink.Mix is < 0 or > 1)
                || s.Fades.Any(f => f.Track is < 0 or > 8 || f.Strength is <= 0 or > 1))
            .Select(s => s.Version).ToArray(), "every colour is a track colour", "colours out of range");
    }

    /// <summary>SC-004: name and version keep 4.5:1 over the gradient, in every theme.</summary>
    private static IEnumerable<(bool, string)> Readability(SplashScene[] scenes)
    {
        if (RepoRoot() is not { } root) { yield return (false, "repo root not found"); yield break; }
        foreach (var file in Directory.GetFiles(Path.Combine(root, "src/managed/Nota.App/Theme/Themes"), "*.json").Order())
        {
            var theme = new ThemeColours(file);
            double worst = double.MaxValue;
            foreach (var s in scenes)
                foreach (var p in TextPoints(s))
                {
                    var ground = theme.Ground(s, p);
                    worst = Math.Min(worst, Math.Min(Contrast(theme["TextHeading"], ground), Contrast(theme["TextMuted"], ground)));
                }
            yield return (worst >= 4.5, $"splash text on its gradient in {Path.GetFileNameWithoutExtension(file)}: {worst.ToString("0.0", Inv)}:1 (≥ 4.5)");
        }
    }

    /// <summary>A grid over the brand block of the text region.</summary>
    private static IEnumerable<SPoint> TextPoints(SplashScene s)
    {
        bool row = s.Layout == SplashLayout.TextBottom;
        double x = s.TextRect.X + 22 + (row ? 58 : 0), y = row ? 222 : 142;
        for (int i = 0; i <= 4; i++)
            for (int j = 0; j <= 2; j++)
                yield return new SPoint(x + i * 24, y + j * 23);
    }

    private static double Contrast(double[] a, double[] b)
    {
        static double Luminance(double[] c)
        {
            static double Linear(double v) => (v /= 255) <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
            return 0.2126 * Linear(c[0]) + 0.7152 * Linear(c[1]) + 0.0722 * Linear(c[2]);
        }
        double x = Luminance(a), y = Luminance(b);
        return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
    }

    private static IEnumerable<(bool, string)> Robustness()
    {
        var broken = new List<string>();
        foreach (var v in new[] { "", "0.0.0", "abc", "0.71.0-beta.1", "1.2.3+deadbeef", "  0.58.1  ", "99999999999.1.2", "4294967295.4294967295.4294967295" })
            foreach (var day in new[] { Summer, Holiday })
            {
                try { if (SplashArtComposer.Compose(v, day).Lines.Count == 0) broken.Add($"'{v}' empty"); }
                catch (Exception e) { broken.Add($"'{v}' threw {e.GetType().Name}"); }
            }
        yield return Report(broken, "odd version strings give valid scenes", "odd versions");
        yield return (SplashArtComposer.Compose("0.71.0-beta.1").Kind == SplashArtComposer.Compose("0.71.0").Kind, "a pre-release keeps its release's kind of line");

        // Cheap enough to compose synchronously before the first paint.
        for (int i = 0; i < 5; i++) SplashArtComposer.Compose($"0.1.{i}");   // JIT warm-up
        var times = Range.Take(20).Select(v =>
        {
            var sw = Stopwatch.StartNew();
            SplashArtComposer.Compose(v);
            return sw.Elapsed.TotalMilliseconds;
        }).Order().ToArray();
        double median = times[times.Length / 2];
        yield return (median < 10, $"compose median {median.ToString("0.00", Inv)} ms (< 10 ms)");
    }

    // ---- review sheet -------------------------------------------------------------------

    /// <summary>Writes an HTML page of the art for <paramref name="count"/> versions starting
    /// at <paramref name="from"/> (the next 4 patches, then successive minors), resolved
    /// against Theme/Themes/<paramref name="themeId"/>.json. Returns an error or null.</summary>
    public static string? WriteSheet(string outPath, string themeId, string? from, int count, bool holiday)
    {
        if (RepoRoot() is not { } root) return "repo root not found";
        var themeFile = Path.Combine(root, "src/managed/Nota.App/Theme/Themes", themeId + ".json");
        if (!File.Exists(themeFile)) return $"no theme '{themeId}' in Theme/Themes";
        from ??= File.ReadAllText(Path.Combine(root, "VERSION")).Trim();

        var versions = new List<string> { from };
        var m = System.Text.RegularExpressions.Regex.Match(from, @"^(\d+)\.(\d+)\.(\d+)");
        if (m.Success)
        {
            int major = int.Parse(m.Groups[1].Value), minor = int.Parse(m.Groups[2].Value), patch = int.Parse(m.Groups[3].Value);
            for (int i = 1; i <= 4 && versions.Count < count; i++) versions.Add($"{major}.{minor}.{patch + i}");
            for (int i = 1; versions.Count < count; i++) versions.Add($"{major}.{minor + i}.0");
        }

        var theme = new ThemeColours(themeFile);
        var page = new StringBuilder("<!doctype html><meta charset=\"utf-8\"><title>Nota splash art — " + themeId + "</title>"
            + "<style>body{margin:0;padding:24px;background:#111214;font:12px sans-serif;color:#92969D}"
            + ".g{display:grid;grid-template-columns:repeat(4,420px);gap:18px}svg{display:block}</style><div class=\"g\">");
        foreach (var (v, i) in versions.Select((v, i) => (v, i)))
        {
            var s = SplashArtComposer.Compose(v, holiday ? Holiday : Summer);
            page.Append($"<div>{Svg(s, theme, "s" + i)}<div>{v} · {s.Kind} · {s.Layout}</div></div>");
        }
        try { File.WriteAllText(outPath, page.Append("</div>").ToString()); }
        catch (Exception e) { return $"cannot write {outPath}: {e.Message}"; }
        return null;
    }

    private static string Svg(SplashScene s, ThemeColours theme, string id)
    {
        static string N(double v) => v.ToString("0.###", Inv);
        static string Css(double[] c) => $"rgb({string.Join(",", c.Select(v => Math.Round(v)))})";
        var body = new StringBuilder();
        foreach (var (f, i) in s.Fades.Select((f, i) => (f, i)))
        {
            var stops = string.Concat(SplashFade.FallOff.Select(x =>
                $"<stop offset=\"{N(x.Offset)}\" stop-color=\"{Css(theme.Track(f.Track))}\" stop-opacity=\"{N(f.Alpha(x.Level))}\"/>"));
            body.Append(f.IsRadial
                ? $"<radialGradient id=\"{id}f{i}\" gradientUnits=\"userSpaceOnUse\" cx=\"{N(f.Start.X)}\" cy=\"{N(f.Start.Y)}\" r=\"{N(f.Radius)}\">{stops}</radialGradient>"
                : $"<linearGradient id=\"{id}f{i}\" gradientUnits=\"userSpaceOnUse\" x1=\"{N(f.Start.X)}\" y1=\"{N(f.Start.Y)}\" x2=\"{N(f.End.X)}\" y2=\"{N(f.End.Y)}\">{stops}</linearGradient>");
            body.Append($"<rect width=\"420\" height=\"300\" fill=\"url(#{id}f{i})\"/>");
        }
        foreach (var l in s.Lines)
            body.Append($"<polyline points=\"{string.Join(" ", l.Points.Select(p => $"{N(p.X)},{N(p.Y)}"))}\" fill=\"none\" stroke=\"{Css(theme.Ink(l.Ink))}\" stroke-width=\"{N(SplashScene.LineWidth)}\"/>");
        return $"<svg width=\"420\" height=\"300\" viewBox=\"0 0 420 300\" xmlns=\"http://www.w3.org/2000/svg\"><rect width=\"420\" height=\"300\" fill=\"{Css(theme["Panel"])}\"/>{body}</svg>";
    }

    /// <summary>A theme file's colours as RGB, and what the splash makes of them.</summary>
    private sealed class ThemeColours(string file)
    {
        private readonly Dictionary<string, double[]> _colours = JsonDocument.Parse(File.ReadAllText(file)).RootElement.GetProperty("colors")
            .EnumerateObject().ToDictionary(p => p.Name, p => Rgb(p.Value.GetString()!));

        public double[] this[string token] => _colours[token];
        public double[] Track(int i) => _colours["Track" + (i + 1)];
        public double[] Ink(SplashInk ink) => Mix(Track(ink.From), Track(ink.To), ink.Mix);

        /// <summary>The panel under the scene's fades at one point.</summary>
        public double[] Ground(SplashScene s, SPoint p) => s.Fades.Aggregate(this["Panel"], (c, f) => Mix(c, Track(f.Track), f.Alpha(Level(f, p))));

        private static double Level(SplashFade f, SPoint p)
        {
            double dx = p.X - f.Start.X, dy = p.Y - f.Start.Y, ex = f.End.X - f.Start.X, ey = f.End.Y - f.Start.Y;
            double at = Math.Clamp(f.IsRadial ? Math.Sqrt(dx * dx + dy * dy) / f.Radius : (dx * ex + dy * ey) / (ex * ex + ey * ey), 0, 1);
            int i = Array.FindIndex(SplashFade.FallOff, 1, x => at <= x.Offset);
            var (a, b) = (SplashFade.FallOff[i - 1], SplashFade.FallOff[i]);
            return a.Level + (b.Level - a.Level) * (at - a.Offset) / (b.Offset - a.Offset);
        }

        private static double[] Mix(double[] a, double[] b, double t) => a.Zip(b, (x, y) => x + (y - x) * t).ToArray();
        private static double[] Rgb(string hex) => new[] { 6, 4, 2 }.Select(back => (double)Convert.ToByte(hex.Substring(hex.Length - back, 2), 16)).ToArray();
    }

    private static string? RepoRoot()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "Nota.sln"))) d = d.Parent;
        return d?.FullName;
    }
}
