// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The layouts device pages share (specs/163): a grid of named values in the places of the knobs, a
// column of small bars for the knobs a graph cannot show, a filter with what its envelope does to
// it, an envelope that follows the notes, and a sample's real wave. Each lights what belongs to the
// turning knob brightest.

namespace Nota.Application.Displays;

public static partial class DeviceDisplays
{
    private const int L = LedFrame.Top, B = LedFrame.Bottom;

    // The level of something that belongs to the named parameters: brightest while one of them turns,
    // or while nothing on the page does.
    private static int Lit(DisplayContext c, params string?[] names)
        => c.TurningName is null || names.Any(n => n is not null && c.IsTurning(n)) ? Widgets.Hot : Widgets.Mark;

    private static bool Turns(DisplayContext c, params string?[] names) => names.Any(n => n is not null && c.IsTurning(n));

    // ---- values ------------------------------------------------------------------------------

    /// <summary>The page's knobs as named values, four to a row as the knobs lie. A choice prints its
    /// name; everything else is a bar, from the middle when it turns both ways.</summary>
    private static PageDraw ValueGrid(params string[] labels) => (c, f) => Values(c, f, labels);

    /// <summary>The fallback for plug-ins, racks and pages without a picture: the knobs as named values.</summary>
    public static void Bars(DisplayContext c, LedFrame f) => Values(c, f, []);

    private static void Values(DisplayContext c, LedFrame f, string[] labels)
    {
        var auto = labels.Length > 0 ? labels : ShortNames(c.Knobs, 7);
        for (int k = 0; k < 8 && k < c.Knobs.Count; k++)
        {
            if (c.Knobs[k] is not { Length: > 0 } name || c.Values[k] is not { } v) continue;
            int x = k % 4 * 32 + 1, y = k < 4 ? L : L + 20;
            bool hot = k == c.Turning;
            f.Text(LedFrame.Fit(k < auto.Length ? auto[k] : name, 30), x, y, hot ? Widgets.Hot : Widgets.Mid);
            if (c.P.Reading(name) is { Kind: Controllers.UnitKind.Word } word) f.Text(LedFrame.Fit(word.Text, 30), x, y + 8, hot ? Widgets.Hot : Widgets.Mark);
            else Bar(f, x, y + 7, 29, 8, v, hot ? Widgets.Hot : Widgets.Mark, c.P.IsBipolar(name));
        }
    }

    private static void Bar(LedFrame f, double x, double y, int w, int h, double v, int level, bool bipolar)
    {
        f.Rect(x, y, w, h, Widgets.Grid);
        v = Math.Clamp(v, 0, 1);
        if (!bipolar) { f.Rect(x, y, Math.Round(v * w), h, level); return; }
        double mid = x + w / 2, end = x + Math.Round(v * (w - 1));
        f.Rect(Math.Min(mid, end), y, Math.Abs(end - mid) + 1, h, level);
    }

    /// <summary>Names cut to <paramref name="max"/> letters, no two of them the same (SC-003).</summary>
    public static string[] ShortNames(IReadOnlyList<string?> names, int max)
    {
        var cut = names.Select(n => LedFrame.Normalize(n ?? "").Trim()).ToArray();
        var full = (string[])cut.Clone();
        for (int i = 0; i < cut.Length; i++) if (cut[i].Length > max) cut[i] = cut[i][..max].TrimEnd();
        for (int i = 0; i < cut.Length; i++)
        {
            if (cut[i].Length == 0 || cut.Count(s => s == cut[i]) < 2) continue;
            // The words that differ are mostly the last ones: keep the start and the end.
            string same = cut[i];
            for (int k = 0; k < cut.Length; k++)
                if (cut[k] == same && full[k].Length > max) cut[k] = full[k][..(max - 3)].TrimEnd() + full[k][^3..].Trim();
        }
        var seen = new HashSet<string>();
        for (int i = 0; i < cut.Length; i++)
            for (int n = 2; cut[i].Length > 0 && !seen.Add(cut[i]); n++)
                cut[i] = LedFrame.Normalize(full[i])[..Math.Min(full[i].Length, max - 2)].TrimEnd() + " " + n.ToString(System.Globalization.CultureInfo.InvariantCulture);
        return cut;
    }

    /// <summary>Up to five knobs the graph beside them cannot show, as a label over a thin bar each.</summary>
    private static void Side(DisplayContext c, LedFrame f, int x0, params (string Label, string Param)[] rows) => Side(c, f, x0, LedFrame.W - 1, rows);

    private static void Side(DisplayContext c, LedFrame f, int x0, int x1, params (string Label, string Param)[] rows)
    {
        bool tight = rows.Length > 4;
        int pitch = tight ? 7 : rows.Length == 4 ? 9 : 35 / rows.Length, w = x1 - x0 + 1;
        if (x0 > 3) f.VLine(x0 - 3, L, B, Widgets.Grid);
        for (int i = 0; i < rows.Length; i++)
        {
            var (label, name) = rows[i];
            if (!c.P.Has(name)) continue;
            int y = L + i * pitch, level = c.IsTurning(name) ? Widgets.Hot : Widgets.Mark;
            f.Text(LedFrame.Fit(label, w), x0, y, c.IsTurning(name) ? Widgets.Hot : Widgets.Mid);
            Bar(f, x0, y + 6, w, tight ? 1 : 2, c.P.N(name), level, c.P.IsBipolar(name));
        }
    }

    // ---- filters -----------------------------------------------------------------------------

    private const double FilterHi = 18, FilterLo = -36;

    /// <summary>A resonant filter's response in dB at the slope it is set to.</summary>
    private static double FilterDb(Widgets.FilterType t, double hz, double fc, double reso, int slope)
    {
        double q = slope <= 6 ? 0.5 : 0.6 + Math.Clamp(reso, 0, 1) * 11;
        double db = Db(Widgets.FilterMag(t, hz, fc, q));
        if (slope <= 6) return db / 2;
        if (slope > 12 && t is Widgets.FilterType.LowPass or Widgets.FilterType.HighPass or Widgets.FilterType.BandPass)
            db += Db(Widgets.FilterMag(t, hz, fc, 0.7)) * (slope / 12.0 - 1);
        return db;
    }

    private static double Db(double linear) => 20 * Math.Log10(Math.Max(1e-5, linear));

    private static int SlopeOf(DisplayContext c, string? name, int fallback)
        => name is not null && DisplayParams.ParseUnit(c.P.Txt(name), out double v, out _) && v >= 6 ? (int)Math.Round(v) : fallback;

    /// <summary>A filter as its device sets it, over the measured spectrum. <paramref name="reach"/> is how
    /// far the envelope moves the cutoff, in octaves: a dotted curve stands there.</summary>
    private static void FilterPane(DisplayContext c, LedFrame f, int x0, int x1, double fc, double reso, Widgets.FilterType type = Widgets.FilterType.LowPass,
        int slope = 12, double drive = 0, double reach = 0, int level = Widgets.Hot, int reachLevel = Widgets.Dim, bool spectrum = true)
    {
        // Switched off, it passes everything, and its drive and envelope do nothing.
        if (type == Widgets.FilterType.Off) { drive = reach = 0; level = Math.Min(level, Widgets.Mid); }
        // Drive makes everything louder and flattens the top.
        double top = FilterHi - 12 * drive;
        double Y(double db) => Widgets.YOfDb(Math.Min(db + 4 * drive, top), FilterHi, FilterLo);
        if (spectrum) Widgets.SpectrumBars(f, c.Spectrum(), null, Widgets.Live, x0, x1);
        f.HLine(x0, x1, Math.Round(Widgets.YOfDb(0, FilterHi, FilterLo)), Widgets.Grid, dotted: true);
        if (Math.Abs(reach) > 0.05)
        {
            double at = Math.Clamp(fc * Math.Pow(2, reach), Widgets.FMin, Widgets.FMax);
            for (int x = x0; x <= x1; x += 2) f.Dot(x, Math.Min(Y(FilterDb(type, Widgets.HzOfX(x, x0, x1), at, reso, slope)), B + 1), reachLevel);
        }
        f.Curve(x => Math.Min(Y(FilterDb(type, Widgets.HzOfX(x, x0, x1), fc, reso, slope)), B + 1), x0, x1, level, Widgets.Fill);
        for (int x = x0; x <= x1; x++) if (B + 1 < LedFrame.H) f.Put(x, B + 1, 0);
    }

    private static string FilterName(Widgets.FilterType t) => t switch
    {
        Widgets.FilterType.HighPass => "HP", Widgets.FilterType.BandPass => "BP", Widgets.FilterType.Notch => "NT",
        Widgets.FilterType.AllPass => "AP", Widgets.FilterType.Peak => "PK", _ => "LP",
    };

    /// <summary>A synth's main page: the filter with what the envelope does to it, and an envelope.</summary>
    private sealed record Tone(string Freq, string Reso, string A, string D, string S, string? R)
    {
        public string? Type { get; init; }
        public string? Slope { get; init; }
        public int DefaultSlope { get; init; } = 24;
        public string? Drive { get; init; }
        public string? Amount { get; init; }
        /// <summary>The octaves the envelope moves the cutoff, from the amount's own value.</summary>
        public Func<DisplayParams, double>? Reach { get; init; }
        /// <summary>Knobs drawn as bars above the envelope.</summary>
        public (string Label, string Param)[] More { get; init; } = [];
    }

    private static PageDisplay TonePage(string name, Tone t) => Page(name, (c, f) =>
    {
        var type = t.Type is null ? Widgets.FilterType.LowPass : Widgets.FilterTypeFromName(c.P.Txt(t.Type));
        FilterPane(c, f, 0, 78, c.P.Hz(t.Freq), c.P.N(t.Reso), type, SlopeOf(c, t.Slope, t.DefaultSlope), t.Drive is null ? 0 : c.P.N(t.Drive),
            t.Reach?.Invoke(c.P) ?? 0, Lit(c, t.Freq, t.Reso, t.Drive), Turns(c, t.Amount) ? Widgets.Hot : Widgets.Dim);
        f.VLine(82, L, B, Widgets.Grid);
        EnvPane(c, f, 86, 127, t.A, t.D, t.S, t.R, t.More);
    }, c =>
    {
        var type = t.Type is null ? Widgets.FilterType.LowPass : Widgets.FilterTypeFromName(c.P.Txt(t.Type));
        return type == Widgets.FilterType.Off ? "FLT OFF" : FilterName(type) + SlopeOf(c, t.Slope, t.DefaultSlope).ToString(System.Globalization.CultureInfo.InvariantCulture) + " " + HzShort(c.P.Hz(t.Freq));
    });

    private static Func<DisplayContext, string> HzOf(string name) => c => HzShort(c.P.Hz(name));

    // ---- envelopes ---------------------------------------------------------------------------

    /// <summary>An envelope by its parameters' names, with <paramref name="more"/> knobs as bars above it.
    /// The turning knob's part is brightest. While notes sound, a point follows the newest one.</summary>
    private static void EnvPane(DisplayContext c, LedFrame f, int x0, int x1, string a, string d, string? s, string? r,
        (string Label, string Param)[]? more = null, int level = Widgets.Hot, bool follow = true)
    {
        int top = L;
        foreach (var (label, name) in more ?? [])
        {
            bool hot = c.IsTurning(name);
            int tw = LedFrame.TextWidth(label) + 3;
            f.Text(label, x0, top, hot ? Widgets.Hot : Widgets.Mid);
            Bar(f, x0 + tw, top + 1, x1 - x0 + 1 - tw, 3, c.P.N(name), hot ? Widgets.Hot : Widgets.Mark, c.P.IsBipolar(name));
            top += 7;
        }
        double at = c.P.Sec(a), dt = c.P.Sec(d), sus = s is null ? 0 : c.P.N(s), rt = r is null ? 0 : c.P.Sec(r);
        bool any = Turns(c, a, d, s, r);
        int Of(string? name) => !any ? c.TurningName is null ? level : Math.Min(level, Widgets.Mark) : name is not null && c.IsTurning(name) ? Widgets.Hot : Widgets.Mid;

        double wa = Seconds(at), wd = Seconds(dt), wr = r is null ? 0 : Seconds(rt), width = x1 - x0;
        double hold = s is null ? 0 : Math.Max(6, width - wa - wd - wr), k = width / Math.Max(1, wa + wd + hold + wr);
        double xa = x0 + wa * k, xd = xa + wd * k, xs = xd + hold * k;
        double Y(double v) => B - v * (B - top - 1);
        double At(double x) => x <= xa ? Y((x - x0) / Math.Max(0.01, xa - x0)) : x <= xd ? Y(1 - (1 - sus) * (x - xa) / Math.Max(0.01, xd - xa))
            : x <= xs ? Y(sus) : Y(sus * (1 - (x - xs) / Math.Max(0.01, x1 - xs)));
        for (int x = x0; x <= x1; x++) f.VLine(x, At(x) + 1, B, Widgets.Fill);
        f.Line(x0, Y(0), xa, Y(1), Of(a));
        f.Line(xa, Y(1), xd, Y(sus), Of(d));
        if (s is not null) f.Line(xd, Y(sus), xs, Y(sus), Of(s));
        f.VLine(xd, B - 2, B, Of(d) == Widgets.Hot ? Widgets.Mark : Widgets.Dim);
        if (r is not null)
        {
            f.Line(xs, Y(sus), x1, Y(0), Of(r));
            f.VLine(xs, B - 2, B, Widgets.Dim);
        }

        if (!follow) return;
        var (on, off) = c.Note();
        double px = on >= 0 ? on < at ? x0 + (xa - x0) * on / at : on < at + dt ? xa + (xd - xa) * (on - at) / dt
                : s is null ? -1 : xd + (xs - xd) * 0.9 * (1 - Math.Exp(-(on - at - dt) / 2))
            : off >= 0 && r is not null && off < rt ? xs + (x1 - xs) * off / rt : -1;
        if (px < 0) return;
        f.VLine(px, top, B, Widgets.Dim);
        f.Rect(px - 1, At(px) - 1, 3, 3, Widgets.Hot);
    }

    /// <summary>A time's share of an envelope's width, so that 2 ms and 4 s both read.</summary>
    private static double Seconds(double s) => 2 + 28 * Math.Clamp(Math.Log10(1 + Math.Max(0, s) * 1000) / 4, 0, 1);

    // ---- waves -------------------------------------------------------------------------------

    /// <summary>A sample's wave across <paramref name="x0"/>..<paramref name="x1"/>; <paramref name="look"/>
    /// gives the brightness and the gain at a place in it (0..1).</summary>
    private static void SampleWave(LedFrame f, float[] peaks, int x0, int x1, int mid, int half, Func<double, (int Level, double Gain)> look)
    {
        int n = peaks.Length / 2;
        for (int x = x0; x <= x1; x++)
        {
            double u = (x - x0) / (double)(x1 - x0);
            int from = Math.Clamp((int)(u * n), 0, n - 1), to = Math.Clamp((int)((u + 1.0 / (x1 - x0 + 1)) * n), from + 1, n);
            double lo = 0, hi = 0;
            for (int i = from; i < to; i++) { lo = Math.Min(lo, peaks[i * 2]); hi = Math.Max(hi, peaks[i * 2 + 1]); }
            var (level, gain) = look(u);
            f.VLine(x, mid - Math.Clamp(hi * gain, 0, 1) * half, mid - Math.Clamp(lo * gain, -1, 0) * half, level);
        }
    }

    private static void Centred(LedFrame f, string text, int y, int level, int x0 = 0, int x1 = LedFrame.W - 1)
        => f.Text(text, x0 + (x1 - x0 + 1 - LedFrame.TextWidth(text)) / 2, y, level);
}
