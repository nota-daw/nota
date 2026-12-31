// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The built-in audio effects' pages (specs/114, redrawn in specs/163). Each draws what the device
// does with the values it has, over what Nota measures in it (its scope telemetry): a spectrum, a
// level going by, an LFO's place. With silence a picture stands still. What the graph cannot show
// is a column of bars beside it.

using Nota.Application.Controllers;

namespace Nota.Application.Displays;

public static partial class DeviceDisplays
{
    // Where the graph ends when a column of bars stands beside it, and where that column begins.
    private const int GraphEnd = 86, SideAt = 94;

    // ---- equalizers ----------------------------------------------------------------------------

    // EqFilterBank::Shape's numbers.
    private enum EqKind { LowCut, LowShelf, Bell, Notch, HighShelf, HighCut, BandPass, Tilt, FlatTilt, AllPass }
    private static readonly int[] EqSlopes = [12, 24, 48, 6, 18, 36, 72, 96, 120];

    private readonly record struct Band(EqKind Kind, double Hz, double Gain, double Q, bool On, int Slope)
    {
        public bool HasGain => Kind is EqKind.LowShelf or EqKind.Bell or EqKind.HighShelf or EqKind.Tilt or EqKind.FlatTilt;
    }

    private static double BandDb(Band b, double hz) => b.Kind switch
    {
        EqKind.LowCut => FilterDb(Widgets.FilterType.HighPass, hz, b.Hz, (b.Q - 0.6) / 11, b.Slope),
        EqKind.HighCut => FilterDb(Widgets.FilterType.LowPass, hz, b.Hz, (b.Q - 0.6) / 11, b.Slope),
        EqKind.LowShelf => Db(Widgets.FilterMag(Widgets.FilterType.LowShelf, hz, b.Hz, b.Q, 2, b.Gain)),
        EqKind.HighShelf => Db(Widgets.FilterMag(Widgets.FilterType.HighShelf, hz, b.Hz, b.Q, 2, b.Gain)),
        EqKind.Notch => Db(Widgets.FilterMag(Widgets.FilterType.Notch, hz, b.Hz, b.Q)),
        EqKind.BandPass => Db(Widgets.FilterMag(Widgets.FilterType.BandPass, hz, b.Hz, b.Q)),
        EqKind.Tilt or EqKind.FlatTilt => Db(Widgets.FilterMag(Widgets.FilterType.HighShelf, hz, b.Hz, b.Q, 2, b.Gain)) - b.Gain / 2,
        EqKind.AllPass => 0,
        _ => Db(Widgets.FilterMag(Widgets.FilterType.Peak, hz, b.Hz, b.Q, 2, b.Gain)),
    };

    private const double EqRange = 18;
    // The scopes' spectra: 256 points from 20 Hz to 20 kHz in dBFS (Eq.h, DynamicEq.h, Eq3.h), after the filters.
    private const int SpectrumPoints = 256, EqPost = 272, DynamicEqPost = 288, Eq3Spectrum = 16;

    private static void ScopeSpectrum(DisplayContext c, LedFrame f, int at, int x1 = LedFrame.W - 1)
    {
        int n = c.Scope(out var s);
        if (n < at + SpectrumPoints) return;
        var bands = new double[SpectrumPoints];
        for (int i = 0; i < bands.Length; i++) bands[i] = s[at + i];
        Widgets.SpectrumBars(f, bands, null, Widgets.Live, 0, x1);
    }

    private static double EqY(double db) => Widgets.YOfDb(Math.Clamp(db, -EqRange - 2, EqRange + 2), EqRange, -EqRange);

    /// <summary>The sum of all bands over the spectrum. The page's own bands carry their numbers, the
    /// turned one on a lit ground; the others are single dots.</summary>
    private static PageDraw Eq(int first, int last, bool dynamic = false, bool widths = false) => (c, f) =>
    {
        var bands = new Band[8];
        for (int b = 0; b < 8; b++)
        {
            string p = Int(b + 1) + " ";
            bands[b] = new((EqKind)Math.Clamp((int)Math.Round(c.P.Raw(p + "Type", 2)), 0, 9), c.P.Hz(p + "Freq"), c.P.Db(p + "Gain"),
                Math.Max(0.1, c.P.Raw(p + "Q", 0.7)), !c.P.Has(p + "On") || c.P.On(p + "On"),
                EqSlopes[Math.Clamp((int)Math.Round(c.P.Raw(p + "Slope")), 0, EqSlopes.Length - 1)]);
        }
        ScopeSpectrum(c, f, dynamic ? DynamicEqPost : EqPost);
        int zero = (int)Math.Round(EqY(0));
        f.HLine(0, LedFrame.W - 1, zero, Widgets.Dim, dotted: true);
        double Total(double hz) => bands.Where(b => b.On).Sum(b => BandDb(b, hz));
        for (int x = 0; x < LedFrame.W; x++) f.VLine(x, Math.Clamp(EqY(Total(Widgets.HzOfX(x))), L, B), zero, Widgets.Fill);
        f.Curve(x => Math.Clamp(EqY(Total(Widgets.HzOfX(x))), L, B), 0, LedFrame.W - 1, c.TurningName is null ? Widgets.Hot : Widgets.Mark);

        int live = c.Scope(out var scope);
        for (int pass = 0; pass < 2; pass++)
            for (int b = 0; b < 8; b++)
            {
                bool own = b >= first && b <= last;
                if (own != (pass == 1)) continue;
                var band = bands[b];
                string p = Int(b + 1) + " ";
                bool turned = c.TurningName?.StartsWith(p, StringComparison.Ordinal) == true;
                double x = Widgets.XOfHz(band.Hz), y = EqY(band.HasGain ? band.Gain : 0);
                if (!own) { if (band.On) f.Rect(x, y, 2, 2, Widgets.Mid); continue; }
                int level = turned ? Widgets.Hot : band.On ? Widgets.Mark : Widgets.Dim;
                if (widths)
                {
                    double half = 1 / (2 * band.Q), a = Widgets.XOfHz(band.Hz / Math.Pow(2, half)), z = Widgets.XOfHz(band.Hz * Math.Pow(2, half));
                    int row = b % 2 == 0 ? B : B - 4;
                    f.HLine(a, z, row, level);
                    f.VLine(a, row - 2, row, level);
                    f.VLine(z, row - 2, row, level);
                }
                if (dynamic)
                {
                    // The threshold on the spectrum's own scale, and how far the band may move, with where it is now.
                    double range = c.P.Db(p + "Rng"), threshold = L + Math.Clamp(-c.P.Db(p + "Thr"), 0, 90) / 90 * (B - L);
                    f.HLine(x - 5, x + 5, threshold, c.IsTurning(p + "Thr") ? Widgets.Hot : Widgets.Mid, dotted: !c.IsTurning(p + "Thr"));
                    f.VLine(x + 4, Math.Clamp(y, L, B), Math.Clamp(EqY(band.Gain + range), L, B), c.IsTurning(p + "Rng") ? Widgets.Hot : Widgets.Mid);
                    if (live > b && band.On && Math.Abs(scope[b]) > 0.1) f.Rect(x + 3, EqY(band.Gain + scope[b]) - 1, 3, 2, Widgets.Hot);
                }
                int tx = (int)Math.Clamp(Math.Round(x) - 1, 1, LedFrame.W - 4), ty = (int)Math.Clamp(Math.Round(y) - 2, L + 1, B - 5);
                for (int j = ty - 1; j < ty + 6; j++) for (int i = tx - 1; i < tx + 4; i++) f.Put(i, j, turned ? Widgets.Hot : 0);
                f.Text(Int(b + 1), tx, ty, turned ? 0 : level, overwrite: true);
            }
    };

    private static string EqReadout(DisplayContext c)
    {
        if (c.TurningName is not { Length: > 2 } t || !char.IsDigit(t[0])) return "";
        string p = t[..2];
        return HzShort(c.P.Hz(p + "Freq")) + " " + DbShort(c.P.Db(p + "Gain"));
    }

    /// <summary>A response over part of the display, ±<paramref name="range"/> dB, from a sum in dB.</summary>
    private static void Response(LedFrame f, Func<double, double> db, int x0, int x1, int level, double range = 18, int top = L, int bottom = B)
    {
        double Y(double v) => Widgets.YOfDb(Math.Clamp(v, -range, range), range, -range, top, bottom);
        f.HLine(x0, x1, Math.Round(Y(0)), Widgets.Dim, dotted: true);
        f.Curve(x => Y(db(Widgets.HzOfX(x, x0, x1))), x0, x1, level, Widgets.Fill, bottom);
    }

    /// <summary>A low and a high cut.</summary>
    private static Func<double, double> Cuts(double lo, double hi, double q = 0.7) => hz
        => Db(Widgets.FilterMag(Widgets.FilterType.HighPass, hz, lo, q)) + Db(Widgets.FilterMag(Widgets.FilterType.LowPass, hz, hi, q));

    /// <summary>The device's isolator as it is set: three levels joined at the two crossovers.</summary>
    private static void Isolator(DisplayContext c, LedFrame f)
    {
        const double range = 26;
        ScopeSpectrum(c, f, Eq3Spectrum);
        double a = Widgets.XOfHz(c.P.Hz("Low Freq")), b = Math.Max(a + 8, Widgets.XOfHz(c.P.Hz("High Freq"))), gain = c.P.Db("Gain");
        double[] edge = [0, a, b, LedFrame.W - 1];
        string[] names = ["Low", "Mid", "High"];
        double Y(int i) => c.P.On(names[i] + " Kill") ? B : Widgets.YOfDb(Math.Clamp(c.P.Db(names[i]) + gain, -range, range), range, -range);
        f.HLine(0, LedFrame.W - 1, Math.Round(Widgets.YOfDb(0, range, -range)), Widgets.Dim, dotted: true);
        f.VLine(a, L, B, c.IsTurning("Low Freq") ? Widgets.Hot : Widgets.Live, dotted: true);
        f.VLine(b, L, B, c.IsTurning("High Freq") ? Widgets.Hot : Widgets.Live, dotted: true);
        for (int i = 0; i < 3; i++)
        {
            int level = c.TurningName is null || c.IsTurning(names[i]) || c.IsTurning("Gain") ? Widgets.Hot : Widgets.Mark;
            f.HLine(edge[i] + (i > 0 ? 3 : 0), edge[i + 1] - (i < 2 ? 3 : 0), Y(i), level);
            if (i < 2) f.Line(edge[i + 1] - 3, Y(i), edge[i + 1] + 3, Y(i + 1), Widgets.Mark);
            Tag(f, names[i][..1], (edge[i] + edge[i + 1]) / 2 - 1, Y(i) > 34 ? 12 : 37, c.IsTurning(names[i]) ? Widgets.Hot : Widgets.Mid);
        }
    }

    // ---- dynamics ------------------------------------------------------------------------------

    /// <summary>In against out in dB inside a 36 × 35 square at <paramref name="x0"/>, with the level now.</summary>
    private static void TransferBox(LedFrame f, int x0, Func<double, double> curve, double floor, double inputDb, int level)
    {
        const int size = 34;
        double X(double db) => x0 + (db - floor) / -floor * size;
        double Y(double db) => B - Math.Clamp((db - floor) / -floor, 0, 1.0) * size;
        f.Box(x0, L, size + 2, size + 1, Widgets.Grid);
        f.Line(x0, B, x0 + size, L, Widgets.Grid, dotted: true);
        f.Curve(x => Y(curve(floor + (x - x0) / (double)size * -floor)), x0, x0 + size, level);
        if (inputDb > floor) f.Rect(X(Math.Min(0, inputDb)) - 1, Y(curve(Math.Min(0, inputDb))) - 1, 3, 3, Widgets.Hot);
    }

    // Compressor.h: 14 heads, then the input level and the gain reduction, one point per ms.
    private const int CompHeads = 14, CompPoints = 2048;

    private static void Compressor(DisplayContext c, LedFrame f)
    {
        const int x0 = 41, width = LedFrame.W - x0;
        double threshold = c.P.Db("Thresh"), makeup = c.P.Db("Makeup"), mix = c.P.Num("Mix", 1), range = c.P.Db("Range", 48);
        var comp = Widgets.CompCurve(threshold, c.P.Num("Ratio", 1), Math.Max(0, c.P.Db("Knee")));
        double Reduction(double db) => Math.Min(range, Math.Max(0, db - comp(db)));
        double Out(double db) => db + Db(mix * Math.Pow(10, (makeup - Reduction(db)) / 20) + 1 - mix);
        int n = c.Scope(out var s);
        bool sound = n >= CompHeads + 2 * CompPoints && s.AsSpan(CompHeads, CompPoints).ContainsAnyInRange(-70f, 24f);
        TransferBox(f, 0, Out, -60, sound ? s[CompHeads + CompPoints - 1] : -99, Lit(c, "Thresh", "Ratio", "Knee", "Makeup", "Mix", "Range"));
        f.VLine((threshold + 60) / 60 * 34, L, B, c.IsTurning("Thresh") ? Widgets.Hot : Widgets.Dim, dotted: true);

        // Beside it the gain going down and coming back: measured while sound passes, else one loud hit.
        double Y(double gr) => L + Math.Min(24, gr) * 1.4;
        int level = Lit(c, "Attack", "Release");
        if (sound)
        {
            f.HLine(x0, LedFrame.W - 1, B - (threshold + 60) / 60 * 26, Widgets.Dim, dotted: true);
            double before = L;
            for (int x = 0; x < width; x++)
            {
                int from = CompPoints * x / width, to = Math.Max(from + 1, CompPoints * (x + 1) / width);
                double peak = -120, gr = 0;
                for (int i = from; i < to; i++) { peak = Math.Max(peak, s[CompHeads + i]); gr = Math.Max(gr, Math.Abs(s[CompHeads + CompPoints + i])); }
                if (peak > -60) f.VLine(x0 + x, B - Math.Min(1, (peak + 60) / 60) * 26, B, Widgets.Live);
                f.Line(x0 + Math.Max(0, x - 1), before, x0 + x, Y(gr), Widgets.Hot);
                before = Y(gr);
            }
            return;
        }
        double deep = Y(Math.Max(3, Reduction(0))), down = Seconds(c.P.Sec("Attack")) * 1.1, up = Seconds(c.P.Sec("Release")) * 1.2;
        f.HLine(x0, x0 + 6, L, Widgets.Mid);
        f.Line(x0 + 6, L, x0 + 6 + down, deep, level);
        f.HLine(x0 + 6 + down, x0 + 16 + down, deep, Widgets.Mid);
        f.Line(x0 + 16 + down, deep, x0 + 16 + down + up, L, level);
        f.HLine(x0 + 16 + down + up, LedFrame.W - 1, L, Widgets.Mid);
    }

    // Shutter.h: its levels, then the input, the gate's gain and the key, 128 points each.
    private const int ShutterHeads = 24, ShutterPoints = 128;

    private static void Gate(DisplayContext c, LedFrame f)
    {
        const int room = 28;
        double threshold = c.P.Db("Threshold"), back = threshold - c.P.Db("Return"), floor = Math.Max(-70, c.P.Db("Floor"));
        double Y(double db) => B - Math.Clamp((db + 70) / 70, 0, 1) * room;
        int n = c.Scope(out var s);
        bool sound = n >= ShutterHeads + 2 * ShutterPoints && s.AsSpan(ShutterHeads, ShutterPoints).ContainsAnyInRange(-69f, 24f);
        if (sound)
            for (int x = 0; x < LedFrame.W; x++)
            {
                double level = s[ShutterHeads + x], gain = Math.Clamp(s[ShutterHeads + ShutterPoints + x], 0, 1);
                f.VLine(x, Y(level), B, Widgets.Fill);
                f.VLine(x, B - (B - Y(level)) * gain, B, gain > 0.5 ? Widgets.Mark : Widgets.Dim);
                f.Dot(x, L + (1 - gain) * 4, Widgets.Hot);
            }
        else
        {
            // Silent: how the gate opens and closes on one sound, and how often the pattern moves it.
            double open = Seconds(c.P.Sec("Attack")), hold = Seconds(c.P.Sec("Hold")), close = Seconds(c.P.Sec("Release")), low = Y(floor);
            f.HLine(0, 8, low, Widgets.Mid);
            f.Line(8, low, 8 + open, B - room, Lit(c, "Attack"));
            f.HLine(8 + open, 8 + open + hold, B - room, Lit(c, "Hold"));
            f.Line(8 + open + hold, B - room, 8 + open + hold + close, low, Lit(c, "Release"));
            f.HLine(8 + open + hold + close, LedFrame.W - 1, low, Lit(c, "Floor"));
        }
        double depth = c.P.N("Pattern Depth"), cycles = 2 + 6 * (1 - c.P.N("Pattern Rate"));
        if (!sound)
            for (int x = 0; x < LedFrame.W; x++)
                f.Dot(x, L + ((int)(x / (LedFrame.W / cycles / 2)) % 2 == 0 ? 0 : 4 * depth), Lit(c, "Pattern Depth", "Pattern Rate") - 2);
        f.HLine(0, LedFrame.W - 1, Y(threshold), c.IsTurning("Threshold") ? Widgets.Hot : Widgets.Mid);
        f.HLine(0, LedFrame.W - 1, Y(back), c.IsTurning("Return") ? Widgets.Hot : Widgets.Mid, dotted: true);
    }

    // ---- time ----------------------------------------------------------------------------------

    // Reverb.h S_*: the times in effect; its level history after kScope.
    private const int RvRt60 = 6, RvPreMs = 7, RvFrozen = 9, RvScope = 11, RvPoints = 1536;
    private static readonly double[] EarlyGains = [1.0, 0.78, 0.86, 0.62, 0.66, 0.5, 0.42, 0.34];

    /// <summary>Early reflections: later and further apart in a larger room.</summary>
    private static void Early(LedFrame f, double x0, double amount, double size, double blur, int level)
    {
        for (int i = 0; i < EarlyGains.Length; i++)
            f.VLine(x0 + 2 + i * (1.5 + 2.5 * size + blur * i * 0.2), L + 2, L + 2 + EarlyGains[i] * amount * 12, level);
    }

    private static void Reverb(DisplayContext c, LedFrame f)
    {
        int n = c.Scope(out var s);
        double decay = c.P.Sec("Decay"), pre = c.P.Sec("Pre-Delay");
        bool measured = n >= RvScope + 2 * RvPoints;
        var input = measured ? s.AsSpan(RvScope, RvPoints) : default;
        var tail = measured ? s.AsSpan(RvScope + RvPoints, RvPoints) : default;
        double early = Widgets.Tail(f, decay, pre, decay * (1 - 0.75 * c.P.N("HF Damp")), c.P.On("Freeze"), input, tail, x1: GraphEnd,
            level: Lit(c, "Decay", "Pre-Delay"), highLevel: c.IsTurning("HF Damp") ? Widgets.Hot : Widgets.Mid);
        Early(f, early, c.P.N("Early Refl", 1), c.P.N("Size"), 0, Lit(c, "Size"));
        Side(c, f, SideAt, ("LO CUT", "Low Cut"), ("HI CUT", "High Cut"), ("WIDTH", "Width"), ("DRY WET", "Dry/Wet"));
    }

    /// <summary>The delay's times in seconds as they apply: the note values while it follows the tempo.</summary>
    private static (double Left, double Right) DelayTimes(DisplayContext c)
    {
        bool sync = c.P.On("Sync");
        double Of(string side) => sync ? DivisionBeats(c.P.Txt("Div " + side)) * 60 / Math.Max(1, c.Transport.Bpm) : c.P.Sec("Time " + side);
        double left = Of("L");
        return (left, c.P.On("Link L/R") ? left : Of("R"));
    }

    private static void Delay(DisplayContext c, LedFrame f)
    {
        // Two seconds of echoes, left up and right down, over the beats.
        const int mid = 22, reach = 12;
        const double perSecond = 62;
        var (left, right) = DelayTimes(c);
        double feedback = Math.Min(0.98, c.P.N("Feedback")), wet = c.P.N("Dry/Wet"), wow = c.P.N("Wow Depth"), width = c.P.N("Width");
        f.HLine(0, LedFrame.W - 1, mid, Widgets.Grid, dotted: true);
        double beat = 60 / Math.Max(1, c.Transport.Bpm) * perSecond;
        for (double x = 3; x < LedFrame.W; x += beat) f.VLine(x, mid - 1, mid + 1, Widgets.Live);
        f.Rect(2, mid - reach * Math.Max(0.1, 1 - 0.7 * wet), 2, 2 * reach * Math.Max(0.1, 1 - 0.7 * wet) + 1, Lit(c, "Dry/Wet"));
        void Taps(double seconds, bool up, int level)
        {
            double a = 0.35 + 0.65 * wet, step = Math.Max(1.2, seconds * perSecond);
            for (int n = 1; n < 100 && a > 0.05; n++, a *= feedback)
            {
                double x = 3 + step * n + Math.Sin(n * 1.9) * wow * 3, h = a * reach * (up ? 1 : 0.3 + 0.7 * width);
                if (x > LedFrame.W - 1) break;
                if (up) f.Rect(x, mid - h, 2, h, level); else f.Rect(x, mid + 1, 2, h, level);
            }
        }
        Taps(left, true, Lit(c, "Time L", "Div L", "Feedback", "Wow Depth"));
        Taps(right, false, Lit(c, "Time R", "Div R", "Feedback", "Wow Depth", "Width"));
        double lo = Widgets.XOfHz(c.P.Hz("Low Cut")), hi = Math.Max(lo, Widgets.XOfHz(c.P.Hz("High Cut")));
        f.Line(lo - 5, B, lo, 38, Lit(c, "Low Cut"));
        f.HLine(lo, hi, 38, Widgets.Mid);
        f.Line(hi, 38, hi + 5, B, Lit(c, "High Cut"));
    }

    // ---- modulation ----------------------------------------------------------------------------

    /// <summary>What a modulated delay does to its time over two seconds: left solid, right dotted, with
    /// where each stands now.</summary>
    private static void DelaySweep(DisplayContext c, LedFrame f, string shape, double center, double depth, double phase, double nowL, double nowR, int level)
    {
        double cycles = Math.Min(RateHz(c, "Rate") * 2, 24), h = depth * 15, mid = Math.Clamp(26 - (center - 0.5) * 30, L + 1, B - 1);
        var wave = ShapeOf(shape);
        double Y(double at) => Math.Clamp(mid - h * Widgets.WaveAt(wave, at), L, B);
        f.HLine(0, GraphEnd, mid, Widgets.Grid, dotted: true);
        for (int x = 0; x <= GraphEnd; x += 2) f.Dot(x, Y(x / (double)GraphEnd * cycles + phase), Widgets.Mid);
        f.Curve(x => Y(x / (double)GraphEnd * cycles), 0, GraphEnd, level);
        if (double.IsFinite(nowL)) f.Rect(GraphEnd - 1, Math.Clamp(mid - h * nowL, L, B - 1) - 1, 3, 3, Widgets.Hot);
        if (double.IsFinite(nowR)) f.Rect(GraphEnd - 1, Math.Clamp(mid - h * nowR, L, B - 1), 3, 1, Widgets.Mark);
    }

    /// <summary>Where a measured time stands in its sweep, −1..1; not a number while nothing plays.</summary>
    private static double InSweep(DisplayContext c, int at, int min, int max, int signal)
        => c.Scope(out var s) > signal && s[signal] > 0.5 && s[max] > s[min] ? (s[at] - s[min]) / (s[max] - s[min]) * 2 - 1 : double.NaN;

    private static readonly string[] SineTriSquare = ["sine", "tri", "square"];

    // Orbit's five waves; Shape sharpens the smooth ones toward a square (AutoPan.h).
    private static readonly string[] OrbitWaves = ["sine", "tri", "saw", "square", "s&h"];

    private static void Orbit(DisplayContext c, LedFrame f)
    {
        var wave = ShapeOf(OrbitWaves[c.P.Step("Waveform", 5)]);
        double shape = c.P.N("Shape"), depth = c.P.N("Amount") * c.P.N("Mix", 1), cycles = Math.Min(RateHz(c, "Rate") * 2, 24), phase = c.P.N("Phase");
        double At(double p)
        {
            double v = Widgets.WaveAt(wave, wave == Widgets.Wave.Noise ? Math.Floor(p) / 16 : p), k = 1 + shape * 12;
            return shape > 0.001 && wave != Widgets.Wave.Noise ? Math.Tanh(v * k) / Math.Tanh(k) : v;
        }
        double Y(double p) => L + 1 + depth * (0.5 - 0.5 * At(p)) * (B - L - 2);
        for (int x = 0; x < 118; x += 2) f.Dot(x, Y(x / 118.0 * cycles + phase), c.IsTurning("Phase") ? Widgets.Hot : Widgets.Mark);
        f.Curve(x => Y(x / 118.0 * cycles), 0, 117, c.IsTurning("Phase") ? Widgets.Mark : Widgets.Hot);
        // How loud the left and the right are now.
        bool live = c.Scope(out var s) > 4 && s[0] > -70;
        Widgets.Meter(f, 121, L, 3, B - L + 1, live ? s[3] : 0);
        Widgets.Meter(f, 125, L, 3, B - L + 1, live ? s[4] : 0);
    }

    private static void Phaser(DisplayContext c, LedFrame f)
    {
        double center = c.P.Hz("Center"), octaves = c.P.Num("Depth"), feedback = Math.Abs(c.P.Num("Feedback")), mix = c.P.N("Mix");
        int notches = Math.Max(1, (int)c.P.Num("Stages", 4) / 2);
        bool live = c.Scope(out var s) > 22 && s[22] > 0.5;
        double fc = live ? s[3] : center;
        const double hi = 6, lo = -30;
        f.HLine(0, GraphEnd, Math.Round(Widgets.YOfDb(0, hi, lo, L, 37)), Widgets.Grid, dotted: true);
        f.Curve(x =>
        {
            double hz = Widgets.HzOfX(x, 0, GraphEnd), wet = 1;
            for (int i = 0; i < notches; i++)
                wet *= Widgets.FilterMag(Widgets.FilterType.Notch, hz, fc * Math.Pow(2.6, i - (notches - 1) / 2.0), 0.7 + feedback * 4);
            double m = 1 - 2 * Math.Min(mix, 1 - mix) * (1 - wet);
            return Math.Min(37, Widgets.YOfDb(Db(Math.Max(0.02, m)), hi, lo, L, 37));
        }, 0, GraphEnd, Lit(c, "Center", "Feedback", "Mix", "Stages"), Widgets.Fill, 37);
        // The way the notches travel, and where they are.
        f.HLine(Widgets.XOfHz(center * Math.Pow(2, -octaves), 0, GraphEnd), Widgets.XOfHz(center * Math.Pow(2, octaves), 0, GraphEnd), 41, Lit(c, "Depth"));
        f.Rect(Widgets.XOfHz(fc, 0, GraphEnd) - 1, 40, 3, 3, Widgets.Hot);
        Side(c, f, SideAt, ("RATE", c.Knobs.Contains("Division") ? "Division" : "Rate"), ("FEEDBK", "Feedback"), ("STEREO", "Stereo"));
    }

    // ---- pitch, colour and the rest -------------------------------------------------------------

    // AutoShift.h: heads, the twelve pitch classes, then what it heard, gave and aimed at, 384 points each.
    private const int ShiftHistory = 44, ShiftPoints = 384;

    private static void PitchTrace(DisplayContext c, LedFrame f)
    {
        const int width = 47;
        int n = c.Scope(out var s);
        double low = double.MaxValue, high = double.MinValue;
        for (int i = 0; n >= ShiftHistory + 2 * ShiftPoints && i < 2 * ShiftPoints; i++)
            if (s[ShiftHistory + i] > 0) { low = Math.Min(low, s[ShiftHistory + i]); high = Math.Max(high, s[ShiftHistory + i]); }
        if (high < low)
        {
            Centred(f, "NO PITCH", 24, Widgets.Dim, 0, width - 1);
        }
        else
        {
            // The semitones as lines around what is sung, only the Cs when it spans more than an octave.
            double from = Math.Floor(low) - 1, to = Math.Max(Math.Ceiling(high) + 1, from + 5);
            double Y(double midi) => B - (midi - from) / (to - from) * (B - L);
            for (double k = from; k <= to; k++) if (to - from <= 13 || k % 12 == 0) f.HLine(0, width - 1, Y(k), Widgets.Grid, dotted: true);
            for (int part = 0; part < 2; part++)
            {
                double before = double.NaN;
                for (int x = 0; x < width; x++)
                {
                    float midi = s[ShiftHistory + part * ShiftPoints + ShiftPoints * x / width];
                    if (midi <= 0) { before = double.NaN; continue; }
                    double y = Y(midi);
                    if (part == 1 && !double.IsNaN(before)) f.Line(x - 1, before, x, y, Widgets.Hot); else f.Dot(x, y, part == 1 ? Widgets.Hot : Widgets.Mid);
                    before = y;
                }
            }
        }
        Side(c, f, 51, 85, ("AMOUNT", "Amount"), ("SPEED", "Speed"), ("SHIFT", "Shift"), ("FINE", "Fine"));
        Side(c, f, 93, ("MIX", "Mix"), ("HUMAN", "Human"), ("FORMANT", "Formant"), ("FM SHIFT", "Formant Shift"));
    }

    private static void BeatRepeat(DisplayContext c, LedFrame f)
    {
        // One interval: the slice caught at the offset and its repeats while the gate is open.
        double interval = Math.Max(0.25, DivisionBeats(c.P.Txt("Interval"))), slice = DivisionBeats(c.P.Txt("Grid"));
        if (c.P.On("Triplet") && !c.P.Txt("Grid").EndsWith('T')) slice *= 2.0 / 3;
        double offset = c.P.Num("Offset") / 16, gate = Math.Max(1, c.P.Num("Gate")) / 16, step = Math.Max(1.5, slice / interval * GraphEnd);
        double fade = 1 - 0.55 * c.P.N("Decay"), a = 1, mix = c.P.N("Mix", 1);
        for (int i = 0; i <= 16; i++) f.VLine(i / 16.0 * GraphEnd, i % 4 == 0 ? B - 3 : B - 1, B, Widgets.Dim);
        double x0 = offset * GraphEnd, x1 = Math.Min(GraphEnd, x0 + gate * GraphEnd);
        f.HLine(x0, x1, L, Lit(c, "Offset", "Gate"));
        int n = 0;
        for (double x = x0; x < x1 - 0.5; x += step, n++)
        {
            double h = (n == 0 ? 1 : a * (0.2 + 0.8 * mix)) * 26;
            f.Rect(x, B - 4 - h, Math.Max(1, Math.Min(step, x1 - x) - 1), h, n == 0 ? Widgets.Mid : Lit(c, "Interval", "Grid", "Decay", "Mix"));
            a *= fade;
        }
        if (c.Playing && c.Scope(out var s) > 6) f.VLine(Math.Clamp(s[6], 0, 1) * GraphEnd, L, B, Widgets.Hot);
        Side(c, f, SideAt, ("VARIATN", "Variation"), ("CHANCE", "Chance"), ("MIX", "Mix"));
    }

    private static void RepeatPitch(DisplayContext c, LedFrame f)
    {
        double pitch = c.P.Num("Pitch"), fall = c.P.Num("Pitch Decay"), level = 1 + 2 * c.P.N("Volume");
        f.HLine(0, 42, 26, Widgets.Dim, dotted: true);
        for (int i = 0; i < 8; i++) f.Rect(i * 5.4, Math.Clamp(26 - (pitch + fall * i) * 1.3, L, B - 2) - level / 2, 4, level, Lit(c, "Pitch", "Pitch Decay", "Volume"));
        f.VLine(45, L, B, Widgets.Grid);
        double hz = c.P.Hz("Filter Freq"), half = c.P.Num("Filter Width", 1) / 2;
        bool on = c.P.On("Filter On");
        f.Curve(x => B - 30 / (1 + Math.Pow(Math.Abs(Math.Log2(Widgets.HzOfX(x, 48, GraphEnd) / hz)) / half, 4)), 48, GraphEnd,
            on || Turns(c, "Filter Freq", "Filter Width") ? Lit(c, "Filter Freq", "Filter Width") : Widgets.Dim, on ? Widgets.Fill : 0);
        Side(c, f, SideAt, ("VOLUME", "Volume"));
    }

    private static void Crush(DisplayContext c, LedFrame f)
    {
        const int mid = 26, half = 16;
        double steps = Math.Pow(2, c.P.Num("Bits", 24) - 1), hold = 1 + (1 - c.P.N("Rate")) * 14, drive = Math.Pow(10, c.P.Db("Drive") / 20);
        f.HLine(0, GraphEnd, mid, Widgets.Grid, dotted: true);
        double Sine(double x) => Math.Clamp(Math.Sin(x / GraphEnd * 4 * Math.PI) * 0.7 * drive, -1, 1);
        for (int x = 0; x <= GraphEnd; x += 2) f.Dot(x, mid - 0.7 * half * Math.Sin(x / (double)GraphEnd * 4 * Math.PI), Widgets.Mid);
        f.Curve(x => mid - half * Math.Clamp(Math.Round(Sine(Math.Floor(x / hold) * hold) * steps) / steps, -1, 1), 0, GraphEnd, Lit(c, "Bits", "Rate", "Drive"));
        Side(c, f, SideAt, ("JITTER", "Jitter"), ("FILTER", "Post Filter"), ("NOISE", "Noise Floor"), ("MIX", "Dry/Wet"), ("OUTPUT", "Output"));
    }

    // Forge.h: 32 values, 8 harmonics of 4 sets, then transfer curves of 129 points: the chain first.
    private const int ForgeCurve = 32 + 8 * 4, ForgePoints = 129;

    private static void Forge(DisplayContext c, LedFrame f)
    {
        f.Box(0, L, 35, 35, Widgets.Grid);
        f.Line(0, B, 34, L, Widgets.Grid, dotted: true);
        int n = c.Scope(out var s);
        double drive = Math.Pow(10, c.P.Db("Amount") / 20);
        // The curve the device computed; before it has run, where Amount alone puts it.
        double Out(double v) => n >= ForgeCurve + ForgePoints && s.AsSpan(ForgeCurve, ForgePoints).ContainsAnyExcept(0f)
            ? s[ForgeCurve + (int)Math.Round((v + 1) / 2 * (ForgePoints - 1))] : Math.Clamp(v * drive, -1, 1);
        f.Curve(x => 26 - 17 * Math.Clamp(Out(x / 17.0 - 1), -1, 1), 0, 34, Lit(c, "Amount"));
        if (n > 12 && s[12] > 0.01) f.Rect(17 + Math.Min(1, s[12]) * 17 - 1, 26 - 17 * Math.Clamp(Out(Math.Min(1, s[12])), -1, 1) - 1, 3, 3, Widgets.Hot);
        LfoPane(f, Widgets.Wave.Sine, RateHz(c, "LFO Rate"), c.P.N("LFO Drive"), 40, GraphEnd, L, B, Lit(c, "LFO Drive", "LFO Rate"));
        Side(c, f, SideAt, ("TONE", "Tone"), ("BIAS", "Bias"), ("WIDTH", "Width"), ("MIX", "Wet"), ("OUTPUT", "Output"));
    }

    private static readonly string[] PrismBands = ["Low", "Mid", "High"];

    private static void Prism(DisplayContext c, LedFrame f)
    {
        double a = Widgets.XOfHz(c.P.Hz("Crossover Low"), 0, GraphEnd), b = Math.Max(a + 2, Widgets.XOfHz(c.P.Hz("Crossover High"), 0, GraphEnd));
        double[] edge = [0, a, b, GraphEnd];
        int n = c.Scope(out var s);
        f.HLine(0, GraphEnd, 26, Widgets.Dim, dotted: true);
        for (int i = 0; i < 3; i++)
        {
            string gain = PrismBands[i] + " Gain";
            double y = 26 - c.P.Db(gain) / 24 * 16;
            f.HLine(edge[i] + 1, edge[i + 1] - 1, y, Lit(c, gain));
            if (i > 0) f.VLine(edge[i], L, B, Lit(c, i == 1 ? "Crossover Low" : "Crossover High") - 3, dotted: true);
            // What the band's compressor takes away and adds now.
            if (n > 5 && s[i] > 0.2) f.Rect(edge[i] + 2, y, Math.Max(1, edge[i + 1] - edge[i] - 4), Math.Min(s[i], 20) * 0.7, Widgets.Dim);
            if (n > 5 && s[i + 3] > 0.2) f.Rect(edge[i] + 2, y - Math.Min(s[i + 3], 20) * 0.7, Math.Max(1, edge[i + 1] - edge[i] - 4), Math.Min(s[i + 3], 20) * 0.7, Widgets.Dim);
        }
        Side(c, f, SideAt, ("AMOUNT", "Amount"), ("MIX", "Mix"), ("OUTPUT", "Output"));
    }

    private static void PrismCurves(DisplayContext c, LedFrame f)
    {
        int n = c.Scope(out var s);
        for (int i = 0; i < 3; i++)
        {
            string p = PrismBands[i] + " ";
            double above = c.P.Db(p + "Above Thresh"), slope = 1 - c.P.N(p + "Above Ratio"), below = c.P.Db(p + "Below Thresh");
            bool lifts = c.P.On(p + "Below On");
            int x0 = 1 + i * 45;
            double Out(double db) => db > above ? above + (db - above) * slope : lifts && db < below ? below + (db - below) * Math.Pow(4, 1 - 2 * c.P.N(p + "Below Ratio")) : db;
            TransferBox(f, x0, Out, -80, n > 8 ? s[6 + i] : -99, Lit(c, p + "Above Thresh", p + "Above Ratio", p + "Below Thresh"));
            f.VLine(x0 + (above + 80) / 80 * 34, L + 1, B - 1, c.IsTurning(p + "Above Thresh") ? Widgets.Hot : Widgets.Dim, dotted: true);
            f.VLine(x0 + (below + 80) / 80 * 34, 34, B - 1, c.IsTurning(p + "Below Thresh") ? Widgets.Hot : lifts ? Widgets.Mid : Widgets.Live);
            f.Text(p[..1], x0 + 3, L + 2, Widgets.Mid);
        }
    }

    // Lens.h: layer 0 the spectrum, layer 2 the trace, 512 points each.
    private const int LensPoints = 512;

    private static void Lens(DisplayContext c, LedFrame f)
    {
        const int width = 42, second = 47;
        double top = c.P.Db("Scale Top"), range = Math.Max(1, c.P.Db("Scale Range")), tilt = c.P.Db("Spectrum Tilt");
        double Y(double db) => L + Math.Clamp((top - db) / range, 0, 1) * (B - L);
        for (double db = 0; db > top - range; db -= 24) if (db < top) f.HLine(0, width, Y(db), Widgets.Dim, dotted: true);
        // The slope that reads as flat.
        f.Line(0, Math.Clamp(26 - tilt * 1.5, L, B), width, Math.Clamp(26 + tilt * 1.5, L, B), c.IsTurning("Spectrum Tilt") ? Widgets.Hot : Widgets.Live);
        var data = new float[LensPoints];
        bool sound = c.TrackLevelDb() > -80;
        int n = sound ? c.Track.Devices.ReadAudioEffectLayerWave(c.Address.Index, 0, data, data.Length) : 0;
        if (n > 1) f.Curve(x => Y(data[Math.Min(n - 1, x * n / (width + 1))]), 0, width, Widgets.Hot, Widgets.Fill);
        f.VLine(width + 2, L, B, Widgets.Grid);
        f.HLine(second, GraphEnd, 24, Widgets.Dim, dotted: true);
        n = sound ? c.Track.Devices.ReadAudioEffectLayerWave(c.Address.Index, 2, data, data.Length) : 0;
        double volts = Math.Max(0.001, c.P.Num("Scope Volt/Div", 1));
        if (n > 1) f.Curve(x => Math.Clamp(24 - data[Math.Min(n - 1, (x - second) * n / (GraphEnd - second + 1))] / volts * 4, L, B), second, GraphEnd, Widgets.Hot);
        Tag(f, LedFrame.Fit(c.P.Txt("Scope Time/Div").Replace(" ", ""), 23), second, 38, Lit(c, "Scope Time/Div") - 2);
        Tag(f, LedFrame.Fit(c.P.Txt("Scope Volt/Div"), 16), GraphEnd - 14, 38, Lit(c, "Scope Volt/Div") - 2);
        Side(c, f, SideAt, ("SMOOTH", "Spectrum Smooth"), ("WF GAIN", "Waterfall Gain"), ("WF SPEED", "Waterfall Speed"));
    }

    // Vocoder.h: [3] bands running, their levels from 4, their centres from 68.
    private const int VocCount = 3, VocLevels = 4, VocCentres = 68, VocBands = 32;

    private static void Vocoder(DisplayContext c, LedFrame f, int x1)
    {
        int bands = (int)c.P.Num("Bands", 16), n = c.Scope(out var s);
        double lo = c.P.Hz("Low"), hi = c.P.Hz("High"), formant = c.P.Num("Formant"), tilt = c.P.Num("Tilt"), wide = 1 / c.P.Num("Q", 4);
        bool live = n >= VocCentres + VocBands && (int)s[VocCount] == bands;
        for (int b = 0; b < bands; b++)
        {
            double at = bands > 1 ? b / (bands - 1.0) : 0, hz = lo * Math.Pow(hi / lo, at), x = Widgets.XOfHz(hz * Math.Pow(2, formant / 12), 0, x1);
            // Silent, each band stands where it is tuned, as high as the tilt lets it speak.
            double rest = 10 + tilt * (at - 0.5) * 0.8;
            f.VLine(x, B - Math.Max(1, rest), B, Lit(c, "Bands", "Low", "High", "Formant", "Tilt", "Q") - 5);
            if (wide > 0.25) f.HLine(x - wide * 3, x + wide * 3, B, Widgets.Mark);
            if (live && s[VocLevels + b] > 0.001) f.Rect(x, B - Height(s[VocLevels + b]) * (B - L), Math.Max(1, (double)x1 / bands - 1), Height(s[VocLevels + b]) * (B - L) + 1, Widgets.Mark);
        }
    }

    private static readonly string[] ColorNotes = { "C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B" };
    // Color.cpp noteMask(): four presets rotated to the root; Scale step 4 = the note switches.
    private static readonly int[] ColorScaleMasks = { 0xab5, 0x5ad, 0x295, 0x4a9 };

    /// <summary>The pitch classes Nota Color tunes to, as the engine picks them (bit k = pitch class k).</summary>
    private static int ColorNoteMask(DisplayContext c)
    {
        int scale = (int)Math.Round(c.P.Raw("Scale") * 4);
        if (scale >= 4)
        {
            int custom = 0;
            for (int k = 0; k < 12; k++) if (c.P.On(ColorNotes[k])) custom |= 1 << k;
            return custom;
        }
        int m = ColorScaleMasks[Math.Clamp(scale, 0, 3)], root = (int)Math.Round(c.P.Raw("Root") * 11);
        return ((m << root) | (m >> (12 - root))) & 0xfff;
    }

    /// <summary>The notes Nota Color tunes to inside its band, as high as Amount and Resonance ring them
    /// and as wide as a short Decay leaves them.</summary>
    private static PageDraw Color(bool spectral) => (c, f) =>
    {
        double lo = c.P.Hz("Low"), hi = Math.Max(2 * lo, c.P.Hz("High"));
        double x0 = Widgets.XOfHz(lo, 0, GraphEnd), x1 = Widgets.XOfHz(hi, 0, GraphEnd);
        f.VLine(x0, L, B, Lit(c, "Low") - 5, dotted: true);
        f.VLine(x1, L, B, Lit(c, "High") - 5, dotted: true);
        int mask = ColorNoteMask(c);
        double amount = c.P.N("Amount"), ring = c.P.N("Resonance"), wide = (1 - c.P.N("Decay")) * 1.6;
        double shift = spectral ? (c.P.On("Pre enabled") ? c.P.Num("Pre") : 0) + c.P.Num("Post") : 0;
        double h = 5 + 28 * amount * (0.35 + 0.65 * ring);
        for (int midi = 16; midi < 136; midi++)
        {
            double hz = 440 * Math.Pow(2, (midi - 69) / 12.0);
            if ((mask >> midi % 12 & 1) == 0 || hz < lo || hz > hi) continue;
            double x = Widgets.XOfHz(hz * Math.Pow(2, shift * 4 / 1200), 0, GraphEnd);
            f.VLine(x, B - h, B, Lit(c, "Amount", "Resonance", "Decay", "Pre", "Post"));
            if (wide >= 0.5) { f.VLine(x - 1, B - h * 0.5, B, Widgets.Dim); f.VLine(x + 1, B - h * 0.5, B, Widgets.Dim); }
        }
        if (!spectral)
        {
            Side(c, f, SideAt, ("OUTPUT", "Output"), ("MIX", "Mix"));
            return;
        }
        f.HLine(0, GraphEnd, Widgets.YOfDb(c.P.Db("Gate threshold"), 0, -80), Lit(c, "Gate threshold") - 3, dotted: true);
        // What lies outside the band: heard, unless muted.
        if (!c.P.On("Mute low")) f.HLine(0, x0 - 2, B, Lit(c, "Mute low"));
        if (!c.P.On("Mute high")) f.HLine(x1 + 2, GraphEnd, B, Lit(c, "Mute high"));
        foreach (var (name, on) in new[] { ("Mute low", c.P.On("Mute low")), ("Mute high", c.P.On("Mute high")) })
            if (on) f.Text("X", name == "Mute low" ? (int)Math.Max(0, x0 / 2 - 1) : (int)((x1 + GraphEnd) / 2) - 1, B - 5, Lit(c, name));
        Side(c, f, SideAt, ("PRE", "Pre"), ("POST", "Post"), ("MORPH", "Morph"));
    };

    /// <summary>A hit going in, dotted, and as it comes out.</summary>
    private static void Transient(DisplayContext c, LedFrame f)
    {
        double attack = c.P.Num("Attack"), sustain = c.P.Num("Sustain"), hand = 1.5 + 10 * c.P.N("Speed"), ring = 8 + 24 * c.P.N("Release"), mix = c.P.N("Dry/Wet", 1);
        const int x0 = 5;
        double In(double x) => 0.5 * Math.Exp(-x / 16);
        double Out(double x)
        {
            double onset = Math.Exp(-x / hand), gain = Math.Pow(2, 1.4 * (attack * onset + sustain * (1 - onset) * Math.Exp(-x / ring / 3)));
            return Math.Min(1, In(x) * (1 - mix + mix * gain) * Math.Pow(10, c.P.Db("Gain") / 20));
        }
        double Y(double v) => B - v * (B - L);
        f.Line(x0, B, x0, Y(Out(0)), Lit(c, "Attack"));
        for (int x = x0; x <= GraphEnd; x += 2) f.Dot(x, Y(In(x - x0)), Widgets.Mid);
        f.Curve(x => Y(Out(x - x0)), x0, GraphEnd, Lit(c, "Attack", "Sustain", "Speed", "Release", "Gain", "Dry/Wet"), Widgets.Fill);
        Side(c, f, SideAt, ("GAIN", "Gain"), ("MIX", "Dry/Wet"), ("SPLIT", "Split"), ("KEY HP", "Key HP"));
    }

    private static void ShifterPartials(DisplayContext c, LedFrame f)
    {
        // Harmonics of a low note, dim, and where the shift puts them: apart by a ratio, or by the same Hz.
        const double note = 110;
        double st = c.P.Num("Coarse") + c.P.Num("Fine") / 100, hz = c.P.Num("Frequency") + c.P.Num("Fine Hz");
        int mode = (int)c.P.Num("Mode");
        for (int k = 1; k <= 8; k++)
        {
            double h = 30.0 / Math.Sqrt(k), from = note * k;
            f.VLine(Widgets.XOfHz(from, 0, 46), B - h, B, Widgets.Live);
            double[] to = mode switch { 0 => [from * Math.Pow(2, st / 12)], 1 => [from + hz], _ => [from + hz, Math.Abs(from - hz)] };
            foreach (double at in to) if (Math.Abs(at) is > 20 and < 20000) f.VLine(Widgets.XOfHz(Math.Abs(at), 0, 46), B - h, B, Lit(c, "Coarse", "Fine", "Frequency", "Fine Hz", "Mode"));
        }
        Side(c, f, 53, 86, ("COARSE", "Coarse"), ("FINE", "Fine"), ("FREQ", "Frequency"), ("FINE HZ", "Fine Hz"));
        Side(c, f, SideAt, ("WIDE", "Wide"), ("WINDOW", "Window"), ("MIX", "Dry/Wet"));
    }

    private static readonly int[] ShutterSteps = [8, 16, 32];

    private static Func<double, double> Saturate(double drive) => v => Math.Tanh(v * drive) / Math.Tanh(drive);

    // ---- the effects -----------------------------------------------------------------------------

    private static void AddEffects(Dictionary<string, PageDisplay[]> d)
    {
        d["builtin:fx:eq-8"] = [Page("Bands 1–4", Eq(0, 3), EqReadout), Page("Bands 5–8", Eq(4, 7), EqReadout), Page("Q", Eq(0, 7, widths: true), EqReadout)];

        d["builtin:fx:dynamic-eq-8"] =
        [
            Page("Bands 1–2", Eq(0, 1, dynamic: true), EqReadout), Page("Bands 3–4", Eq(2, 3, dynamic: true), EqReadout),
            Page("Bands 5–6", Eq(4, 5, dynamic: true), EqReadout), Page("Bands 7–8", Eq(6, 7, dynamic: true), EqReadout),
        ];

        d["builtin:fx:eq-3"] = [Page("Main", Isolator, c => c.P.Txt("Low Freq") + " " + c.P.Txt("High Freq"))];

        d["builtin:fx:compressor"] =
        [
            Page("Main", Compressor, c => "GR " + c.GainReduction().ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)),
            Page("Sidechain", (c, f) =>
            {
                double gain = c.P.Db("SC Gain");
                var cuts = Cuts(c.P.Hz("SC HP"), c.P.Hz("SC LP"), c.P.Num("SC Q", 0.7));
                Response(f, hz => cuts(hz) + gain, 0, GraphEnd, Lit(c, "SC HP", "SC LP", "SC Gain", "SC Q"), 26);
                Side(c, f, SideAt, ("GAIN", "SC Gain"), ("Q", "SC Q"), ("HOLD", "Hold"), ("LOOKAHD", "Lookahead"));
            }),
        ];

        d["builtin:fx:reverb"] =
        [
            Page("Main", Reverb, c => c.P.On("Freeze") ? "FREEZE" : "RT " + SecShort(c.P.Sec("Decay"))),
            Page("More", (c, f) =>
            {
                double blur = c.P.N("Diffusion");
                for (int i = 0; i < EarlyGains.Length; i++)
                {
                    double x = 2 + i * 5, h = EarlyGains[i] * c.P.N("Early Refl") * 30;
                    f.Rect(x - blur * 2, B - h * 0.5, 1 + blur * 4, h * 0.5, Widgets.Dim);
                    f.VLine(x, B - h, B, Lit(c, "Early Refl", "Diffusion"));
                }
                f.VLine(43, L, B, Widgets.Grid);
                LfoPane(f, Widgets.Wave.Sine, RateHz(c, "Mod Rate"), c.P.N("Mod Depth"), 46, GraphEnd, L, B, Lit(c, "Mod Rate", "Mod Depth"));
                Side(c, f, SideAt, ("DRY", "Dry Level"), ("OUTPUT", "Output"));
            }),
        ];

        d["builtin:fx:chamber"] =
        [
            Page("Main", (c, f) =>
            {
                double decay = c.P.Sec("Algo Decay"), pre = c.P.Reading("Algo Predelay") is { Kind: UnitKind.Seconds } s
                    ? s.Value : DivisionBeats(c.P.Txt("Algo Predelay")) * 60 / Math.Max(1, c.Transport.Bpm);
                double early = Widgets.Tail(f, decay, pre, decay * (1 - 0.75 * c.P.N("Algo Damping")), c.P.On("Freeze"), x1: GraphEnd,
                    level: Lit(c, "Algo Decay", "Algo Predelay"), highLevel: c.IsTurning("Algo Damping") ? Widgets.Hot : Widgets.Mid);
                Early(f, early, 1, c.P.N("Algo Size"), 0, Lit(c, "Algo Size"));
                Side(c, f, SideAt, ("BLEND", "Blend"), ("SHIMMER", "Shimmer Amount"), ("WIDTH", "Width"), ("DRY WET", "Dry/Wet"));
            }, c => "RT " + SecShort(c.P.Sec("Algo Decay"))),
            Page("More", (c, f) =>
            {
                // The impulse response: after its pre-delay, as long as Size and Decay leave it.
                double pre = c.P.N("Conv Predelay") * 12, length = 6 + 24 * c.P.N("IR Size") * (0.2 + 0.8 * c.P.N("IR Decay"));
                f.HLine(0, pre, B, Lit(c, "Conv Predelay"));
                f.Curve(x => x < pre ? double.NaN : B - 32 * Math.Exp(-(x - pre) / length * 3), 0, 42, Lit(c, "IR Decay", "IR Size", "Conv Predelay"), Widgets.Fill);
                f.VLine(45, L, B, Widgets.Grid);
                Response(f, Cuts(c.P.Hz("EQ Low Cut"), c.P.Hz("EQ High Cut")), 48, GraphEnd, Lit(c, "EQ Low Cut", "EQ High Cut"), 18, L, 26);
                LfoPane(f, Widgets.Wave.Sine, RateHz(c, "Mod Rate"), c.P.N("Mod Depth"), 48, GraphEnd, 29, B, Lit(c, "Mod Rate", "Mod Depth"));
                Side(c, f, SideAt, ("DUCK", "Duck Amount"));
            }),
        ];

        d["builtin:fx:delay"] =
        [
            Page("Main", Delay, c => { var (l, r) = DelayTimes(c); return c.P.On("Sync") ? c.P.Txt("Div L") + " " + c.P.Txt("Div R") : SecShort(l) + " " + SecShort(r); }),
            Page("Time", ValueGrid("SYNC", "LINK", "LEFT", "RIGHT", "SPREAD", "PINGPNG", "FREEZE", "TAPE")),
            Page("More", (c, f) =>
            {
                LfoPane(f, Widgets.Wave.Sine, RateHz(c, "Wow Rate"), c.P.N("Wow Depth"), 0, GraphEnd, L, B, Lit(c, "Wow Rate", "Wow Depth"));
                Side(c, f, SideAt, ("DIFFUSE", "Diffuse"), ("DRY", "Dry Level"), ("OUTPUT", "Output"));
            }, c => "WOW " + c.P.Txt("Wow Rate")),
        ];

        d["builtin:fx:utility"] =
        [
            Page("Main", (c, f) =>
            {
                // The image from left to right, and under it what is played in mono.
                double center = 43 + c.P.Bi("Balance") * 38, half = Math.Min(43, c.P.Num("Width", 1) * 11);
                f.Text("L", 0, 17, Widgets.Dim);
                f.Text("R", GraphEnd - 2, 17, Widgets.Dim);
                f.Rect(Math.Max(5, center - half), L + 1, Math.Max(1, Math.Min(GraphEnd - 5, center + half) - Math.Max(5, center - half)), 20,
                    (int)Math.Round(Widgets.Live + 5 * c.TrackLevel()));
                f.VLine(center, L, 32, Lit(c, "Balance", "Width"));
                f.HLine(0, Widgets.XOfHz(c.P.Hz("Mono Freq"), 0, GraphEnd), 38, c.IsTurning("Mono Freq") ? Widgets.Hot : c.P.On("Mono Below") ? Widgets.Mark : Widgets.Dim);
                f.Line(Widgets.XOfHz(c.P.Hz("Mono Freq"), 0, GraphEnd), 38, Widgets.XOfHz(c.P.Hz("Mono Freq"), 0, GraphEnd) + 10 - 4 * c.P.Step("Mono Slope", 3), B,
                    Lit(c, "Mono Slope") - 5);
                Side(c, f, SideAt, ("GAIN", "Gain"), ("SLOPE", "Mono Slope"), ("CEILING", "TP Ceiling"));
            }, c => c.P.Txt("Gain")),
        ];

        d["builtin:fx:valve"] =
        [
            Page("Main", (c, f) =>
            {
                const int mid = 26;
                double drive = 1 + c.P.N("Gain") * 12, mix = c.P.N("Mix", 1), output = 0.3 + c.P.N("Output"), gate = c.P.N("Gate") * 14;
                double In(int x) => Math.Sin(x / 41.0 * 4 * Math.PI);
                f.HLine(0, 40, mid, Widgets.Grid, dotted: true);
                f.Curve(x => mid - 12 * In(x), 0, 40, Widgets.Live);
                f.Curve(x => mid - 15 * Math.Clamp((mix * Saturate(drive)(In(x)) + (1 - mix) * In(x) * 0.8) * output, -1.1, 1.1), 0, 40, Lit(c, "Gain", "Mix", "Output"));
                if (gate > 0.5) for (int side = -1; side <= 1; side += 2) f.HLine(0, 40, mid + side * gate, Lit(c, "Gate") - 5, dotted: true);
                f.VLine(44, L, B, Widgets.Grid);
                double Tone(string name) => (c.P.N(name) - 0.5) * 24;
                Response(f, hz => Db(Widgets.FilterMag(Widgets.FilterType.LowShelf, hz, 150, 0.7, 2, Tone("Bass"))) + Db(Widgets.FilterMag(Widgets.FilterType.Peak, hz, c.P.Hz("Mid Freq", 650), 0.9, 2, Tone("Middle")))
                    + Db(Widgets.FilterMag(Widgets.FilterType.HighShelf, hz, 2200, 0.7, 2, Tone("Treble"))) + Db(Widgets.FilterMag(Widgets.FilterType.Peak, hz, 4500, 1.4, 2, Tone("Presence") * 0.7)),
                    48, LedFrame.W - 1, Lit(c, "Bass", "Middle", "Treble", "Presence"));
                foreach (var (letter, x, name) in new[] { ("B", 54, "Bass"), ("M", 80, "Middle"), ("T", 100, "Treble"), ("P", 118, "Presence") })
                    Tag(f, letter, x, 38, c.IsTurning(name) ? Widgets.Hot : Widgets.Mid);
            }, c => c.P.Txt("Model")),
            Page("Cabinet", (c, f) =>
            {
                Response(f, Cuts(c.P.Hz("Low Cut"), c.P.Hz("High Cut")), 0, GraphEnd, Lit(c, "Low Cut", "High Cut"), 24);
                Side(c, f, SideAt, ("MID FREQ", "Mid Freq"), ("MIC DIST", "Mic Distance"), ("MIC POS", "Mic Position"));
            }, c => c.P.Txt("Mic Distance")),
        ];

        d["builtin:fx:auto-filter"] =
        [
            Page("Main", (c, f) =>
            {
                // AutoFilter.h: four types; the envelope reaches six octaves at full depth.
                Widgets.FilterType[] types = [Widgets.FilterType.LowPass, Widgets.FilterType.BandPass, Widgets.FilterType.HighPass, Widgets.FilterType.Notch];
                double reach = c.P.On("Env On") ? c.P.Bi("Env Amt") * 6 : 0;
                FilterPane(c, f, 0, GraphEnd, c.P.Hz("Freq"), c.P.N("Res"), types[c.P.Step("Type", 4)], c.P.On("Slope") ? 24 : 12, c.P.N("Drive"), reach,
                    Lit(c, "Freq", "Res", "Drive"), c.IsTurning("Env Amt") ? Widgets.Hot : Widgets.Dim, spectrum: false);
                // Where the cutoff is now, moved by the envelope and the LFO.
                if (c.Scope(out var s) > 6 && s[6] > 0.001) f.VLine(Widgets.XOfHz(30 * Math.Pow(600, Math.Clamp(s[0], 0, 1)), 0, GraphEnd), L, B, Widgets.Mark, dotted: true);
                Side(c, f, SideAt, ("MORPH", "Morph"), ("LFO AMT", "LFO Amt"), ("LFO RATE", "LFO Rate"), ("DRY WET", "Dry/Wet"));
            }, HzOf("Freq")),
            Page("Mod", (c, f) =>
            {
                double up = Seconds(c.P.Sec("Env Attack")), down = Seconds(c.P.Sec("Env Release"));
                f.Line(0, B, up, L, Lit(c, "Env Attack"));
                f.Line(up, L, up + down * 0.8, B, Lit(c, "Env Release"));
                f.VLine(57, L, B, Widgets.Grid);
                double offset = c.P.N("LFO Offset");
                Wave(f, ph => Widgets.WaveAt(Widgets.Wave.Sine, ph + offset), 1, 1, Lit(c, "LFO Offset"), 60, GraphEnd);
                Side(c, f, SideAt, ("SMOOTH", "Mod Smooth"), ("GAIN", "Gain"));
            }),
        ];

        d["builtin:fx:vintage"] =
        [
            Page("Main", (c, f) =>
            {
                var shape = Saturate(1 + c.P.N("Drive") * 8);
                f.Box(0, L, 35, 35, Widgets.Grid);
                f.Line(0, B, 34, L, Widgets.Grid, dotted: true);
                f.Curve(x => 26 - 17 * shape(x / 17.0 - 1), 0, 34, Lit(c, "Drive"));
                // The pitch wandering: slow by Wow, fast by Flutter.
                f.HLine(40, GraphEnd, 26, Widgets.Dim, dotted: true);
                double wow = c.P.N("Wow"), flutter = c.P.N("Flutter");
                f.Curve(x => 26 - 10 * wow * Math.Sin((x - 40) / 47.0 * 2 * Math.PI) - 6 * flutter * Math.Sin((x - 40) / 47.0 * 18 * Math.PI), 40, GraphEnd, Lit(c, "Wow", "Flutter"));
                Side(c, f, SideAt, ("TONE", "Tone"), ("NOISE", "Noise"), ("CRACKLE", "Crackle"), ("WEAR", "Wear"), ("MIX", "Mix"));
            }, c => c.P.Txt("Mode")),
            Page("More", (c, f) =>
            {
                LfoPane(f, Widgets.Wave.Sine, RateHz(c, "Wow Rate"), 0.8, 0, 42, L, 25, Lit(c, "Wow Rate"));
                LfoPane(f, Widgets.Wave.Sine, RateHz(c, "Flutter Rate") / 2, 0.8, 0, 42, 28, B, Lit(c, "Flutter Rate"));
                f.VLine(45, L, B, Widgets.Grid);
                Response(f, hz => Db(Widgets.FilterMag(Widgets.FilterType.LowShelf, hz, 200, 0.7, 2, c.P.Db("Tone Low"))) + Db(Widgets.FilterMag(Widgets.FilterType.HighShelf, hz, 3000, 0.7, 2, c.P.Db("Tone High"))),
                    48, GraphEnd, Lit(c, "Tone Low", "Tone High"), 14);
                Side(c, f, SideAt, ("DRIFT", "Stereo Drift"), ("OUTPUT", "Output"));
            }),
        ];

        d["builtin:fx:orbit"] = [Page("Main", Orbit, c => c.P.Txt("Rate"))];
        d["builtin:fx:auto-shift"] = [Page("Main", PitchTrace, c => c.P.Txt("Shift"))];
        d["builtin:fx:beat-repeat"] =
        [
            Page("Main", BeatRepeat, c => c.P.Txt("Interval") + " " + c.P.Txt("Grid")),
            Page("Pitch · Filter", RepeatPitch, c => c.P.Txt("Pitch")),
        ];
        d["builtin:fx:crush"] = [Page("Main", Crush, c => c.P.Txt("Bits") + " BIT")];

        d["builtin:fx:ceiling"] =
        [
            Page("Main", (c, f) =>
            {
                double ceiling = c.P.Db("Ceiling"), gain = c.P.Db("Gain");
                int n = c.Scope(out var s);
                bool live = n > 2 && s[0] > -60;
                TransferBox(f, 0, db => Math.Min(ceiling, db + gain), -36, live ? s[0] - gain : -99, Lit(c, "Ceiling", "Gain"));
                foreach (var (label, x, v, down) in new[] { ("IN", 44, live ? (s[0] + 48) / 48 : 0, false), ("OU", 58, live ? (s[1] + 48) / 48 : 0, false), ("GR", 72, live ? s[2] / 18 : 0, true) })
                {
                    Widgets.Meter(f, x, L, 9, 28, v, Widgets.Mark, down);
                    f.Text(label, x + 1, B - 4, Widgets.Mid);
                }
                f.HLine(58, 66, L + 28 * -ceiling / 48, Widgets.Hot);
                Side(c, f, SideAt, ("RELEASE", "Release"), ("LOOKAHD", "Lookahead"), ("SC HP", "SC HP"));
            }, c => "GR " + c.GainReduction().ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)),
        ];

        d["builtin:fx:strata"] =
        [
            Page("Main", (c, f) =>
            {
                const int mid = 26;
                int n = c.Scope(out var s);
                f.HLine(0, GraphEnd, mid, Widgets.Grid, dotted: true);
                if (n > 3 && s[3] >= 1)
                {
                    var wave = new float[GraphEnd + 1];
                    int points = c.Track.Devices.ReadAudioEffectLayerWave(c.Address.Index, 0, wave, wave.Length);
                    double at = Math.Clamp(s[2], 0, 1) * GraphEnd;
                    for (int x = 0; x < points; x++) f.VLine(x, mid - Math.Min(1, Math.Abs(wave[x])) * 15, mid + Math.Min(1, Math.Abs(wave[x])) * 15, x <= at ? Widgets.Mark : Widgets.Dim);
                    f.VLine(at, L, B, Widgets.Hot);
                }
                else Centred(f, "NO LOOP YET", mid - 2, Widgets.Mark, 0, GraphEnd);
                Side(c, f, SideAt, ("FEEDBK", "Feedback"), ("INPUT", "InputGain"), ("SPEED", "Speed"));
            }, c => c.Scope(out var s) > 3 && s[3] >= 1 ? Int((int)s[3]) + " LAYERS" : ""),
        ];

        d["builtin:fx:forge"] =
        [
            Page("Main", Forge, c => c.P.Txt("Amount")),
            Page("Stages", ValueGrid("1 DRIVE", "2 DRIVE", "3 DRIVE", "1 OUT", "2 OUT", "3 OUT", "ENV TON")),
        ];

        d["builtin:fx:level"] =
        [
            Page("Main", (c, f) =>
            {
                // From −48 dB to 0: the sound now, the loudness aimed at with the gain allowed around it, the ceiling.
                static double X(double db) => Math.Clamp((db + 48) / 48, 0, 1) * GraphEnd;
                double target = c.P.Db("Target"), reach = c.P.Db("Max Gain");
                f.Rect(0, 15, GraphEnd + 1, 9, Widgets.Grid);
                f.Rect(0, 15, X(c.TrackLevelDb()), 9, Widgets.Mark);
                f.HLine(X(target - reach), X(target + reach), 28, Lit(c, "Max Gain"));
                f.VLine(X(target), L, 30, Lit(c, "Target"));
                f.VLine(X(c.P.Db("Ceiling")), 13, 25, Lit(c, "Ceiling"));
                for (int db = -48; db <= 0; db += 12) f.VLine(X(db), 34, 35, Widgets.Dim);
                Side(c, f, SideAt, ("TRIM", "Trim"), ("MAX GAIN", "Max Gain"));
            }, c => c.P.Txt("Target")),
        ];

        d["builtin:fx:shutter"] =
        [
            Page("Main", Gate, c => c.P.Txt("Threshold")),
            Page("Pattern", (c, f) =>
            {
                int steps = ShutterSteps[c.P.Step("Pattern Steps", ShutterSteps.Length)];
                double w = (GraphEnd + 1.0) / steps, swing = c.P.N("Pattern Swing"), smooth = c.P.N("Pattern Smooth");
                for (int i = 0; i < steps; i++)
                {
                    double v = c.P.N("Step " + Int(i + 1)), x = i * w + (i % 2 == 1 ? swing * w * 0.4 : 0), h = v * 21;
                    f.Rect(x, 31 - h, Math.Max(1, w - 1 - (i % 2 == 1 ? swing * w * 0.4 : 0)), h + 1, Lit(c, "Pattern Swing", "Pattern Smooth") - 4);
                    if (smooth > 0.02 && h > 1) f.HLine(x, x + w * 0.5 * smooth, 31 - h, Widgets.Hot);
                }
                // What the detector listens to.
                double lo = Widgets.XOfHz(c.P.Hz("Det HP"), 0, GraphEnd), hi = Math.Max(lo, Widgets.XOfHz(c.P.Hz("Det LP"), 0, GraphEnd));
                f.Line(lo - 5, B, lo, 36, Lit(c, "Det HP"));
                f.HLine(lo, hi, 36, Widgets.Mid);
                f.Line(hi, 36, hi + 5, B, Lit(c, "Det LP"));
                Side(c, f, SideAt, ("SMOOTH", "Pattern Smooth"), ("SWING", "Pattern Swing"), ("COMPLEX", "Pattern Complexity"), ("LOOKAHD", "Lookahead"));
            }, c => c.P.Txt("Pattern Rate")),
        ];

        d["builtin:fx:prism"] =
        [
            Page("Main", Prism, c => HzShort(c.P.Hz("Crossover Low")) + " " + HzShort(c.P.Hz("Crossover High"))),
            Page("Thresholds", PrismCurves),
        ];

        d["builtin:fx:lens"] = [Page("Display", Lens, c => DbShort(Math.Round(c.TrackLevelDb())))];

        d["builtin:fx:flanger"] =
        [
            Page("Main", (c, f) =>
            {
                DelaySweep(c, f, SineTriSquare[c.P.Step("Waveform", 3)], c.P.N("Delay"), c.P.N("Depth"), c.P.N("Stereo") / 2,
                    InSweep(c, 3, 12, 13, 22), InSweep(c, 4, 12, 13, 22), Lit(c, "Rate", "Division", "Delay", "Depth", "Stereo"));
                Side(c, f, SideAt, ("FEEDBK", "Feedback"), ("STEREO", "Stereo"), ("MIX", "Mix"));
            }, c => c.P.Txt("Rate")),
        ];
        d["builtin:fx:chorus"] =
        [
            Page("Main", (c, f) =>
            {
                DelaySweep(c, f, "sine", 0.5, c.P.N("Amount"), c.P.N("Offset") / 2,
                    InSweep(c, 3, 16, 17, 26), InSweep(c, 4, 16, 17, 26), Lit(c, "Rate", "Division", "Amount", "Offset"));
                Side(c, f, SideAt, ("FEEDBK", "Feedback"), ("WIDTH", "Width"), ("WARMTH", "Warmth"), ("HPF", "HPF"), ("MIX", "Mix"));
            }, c => c.P.Txt("Rate")),
        ];
        d["builtin:fx:phaser"] = [Page("Main", Phaser, c => c.P.Txt("Rate"))];

        d["builtin:fx:color"] =
        [
            Page("Main", Color(false), c => HzShort(c.P.Hz("Low")) + "-" + HzShort(c.P.Hz("High"))),
            Page("Spectral", Color(true), c => "MORPH " + PctShort(c.P.N("Morph"))),
        ];

        d["builtin:fx:vocoder"] =
        [
            Page("Main", (c, f) =>
            {
                Vocoder(c, f, 46);
                Side(c, f, 53, 86, ("FORMANT", "Formant"), ("Q", "Q"), ("ATTACK", "Attack"), ("RELEASE", "Release"));
                Side(c, f, SideAt, ("TILT", "Tilt"), ("PITCH", "Pitch"), ("UNVOICED", "Unvoiced"), ("MIX", "Mix"));
            }, c => c.P.Txt("Pitch")),
            Page("Bands", (c, f) =>
            {
                Vocoder(c, f, GraphEnd);
                Side(c, f, SideAt, ("MOD GAIN", "Mod gain"), ("GAIN", "Gain"));
            }, c => c.P.Txt("Bands") + " BANDS"),
        ];

        d["builtin:fx:shifter"] =
        [
            Page("Main", ShifterPartials, c => c.P.Txt("Mode")),
            Page("Delay", (c, f) =>
            {
                double seconds = c.P.On("Delay sync") ? DivisionBeats(c.P.Txt("Division")) * 60 / Math.Max(1, c.Transport.Bpm) : c.P.Sec("Time");
                int level = c.P.On("Delay") ? Lit(c, "Delay", "Delay sync", "Time", "Division", "Feedback") : c.IsTurning("Delay") ? Widgets.Hot : Widgets.Dim;
                double a = 1, step = Math.Max(1.5, seconds * 43);
                for (double x = 0; x <= GraphEnd && a > 0.03; x += step, a *= c.P.N("Feedback")) f.Rect(x, B - a * (B - L), 2, a * (B - L) + 1, level);
                Side(c, f, SideAt, ("TIME", "Time"), ("TONE", "Tone"), ("DRIVE", "Drive"), ("GAIN", "Gain"));
            }, c => c.P.Txt(c.P.On("Delay sync") ? "Division" : "Time")),
            Page("LFO", (c, f) =>
            {
                double hz = c.P.On("Sync") ? c.Transport.Bpm / 60 / Math.Max(0.05, DivisionBeats(c.P.Txt("Beat"))) : c.P.Hz("Rate"), at = c.P.N("Offset");
                string[] names = ["sine", "tri", "saw", "square", "s&h"];
                var wave = ShapeOf(names[c.P.Step("Waveform", names.Length)]);
                double duty = 0.5 + c.P.Bi("Duty") * 0.4;
                double Bend(double p) { p -= Math.Floor(p); return p < duty ? p / duty / 2 : 0.5 + (p - duty) / (1 - duty) / 2; }
                Wave(f, ph => Widgets.WaveAt(wave, wave == Widgets.Wave.Noise ? Math.Floor(ph) / 16 : Bend(ph + at)), Math.Min(hz * 2, 24), 0.06 + 0.94 * Math.Max(c.P.N("LFO amount"), c.P.N("LFO Hz")),
                    Lit(c, "Waveform", "Sync", "Rate", "Beat", "Duty", "Offset"), 0, GraphEnd);
                Side(c, f, SideAt, ("AMOUNT", "LFO amount"), ("AMT HZ", "LFO Hz"), ("DUTY", "Duty"));
            }, c => c.P.Txt(c.P.On("Sync") ? "Beat" : "Rate")),
            Page("Stereo", ValueGrid("PHASE", "SPIN ON", "SPIN", "WIDTH", "MIDI", "GLIDE", "BEND")),
            Page("Envelope", (c, f) =>
            {
                double up = Seconds(c.P.Sec("Attack")), down = Seconds(c.P.Sec("Release"));
                int on = c.P.On("Envelope") ? Widgets.Hot : Widgets.Mid;
                f.Line(0, B, up * 1.4, L, Math.Min(on, Lit(c, "Attack", "Envelope")));
                f.Line(up * 1.4, L, (up + down) * 1.4, B, Math.Min(on, Lit(c, "Release", "Envelope")));
                f.HLine(0, GraphEnd, B, Widgets.Dim, dotted: true);
                Side(c, f, SideAt, ("AMOUNT", "Env amount"), ("AMT HZ", "Env Hz"));
            }, c => c.P.On("Envelope") ? "ON" : "OFF"),
        ];

        d["builtin:fx:transient"] = [Page("Main", Transient, c => "A " + SignedPct(c.P.Num("Attack")) + " S " + SignedPct(c.P.Num("Sustain")))];

        d["builtin:fx:fusion"] =
        [
            Page("Main", (c, f) =>
            {
                // From A on the left to AUX on the right; X-fade sets how much is a plain fade.
                Widgets.Xy(f, c.P.N("Morph"), c.P.N("X-fade"), 0, L, 35, Lit(c, "Morph", "X-fade"));
                f.Text("A", 3, B - 7, Widgets.Mid);
                f.Text("X", 29, B - 7, Widgets.Mid);
                Side(c, f, 42, 80, ("DETAIL", "Detail"), ("GAMMA", "Gamma"), ("FORMANT", "Formant shift"));
                Side(c, f, 88, ("TRANSNT", "Transient amount"), ("OUTPUT", "Output"), ("DRY WET", "Dry/wet"));
            }, c => "MORPH " + PctShort(c.P.N("Morph"))),
            Page("Shape", ValueGrid("CREST", "BLEED", "BLD REL", "RING", "TR LEN", "TR SENS", "A GAIN", "AUX GN")),
            Page("Mix", ValueGrid("MORPH", "INPUT A", "AUX", "MRPH LC", "MRPH HC", "A LOCUT", "X LOCUT", "LIMITER")),
        ];

        // A custom effect (specs/127): its parameters are whatever its script declares.
        d["builtin:fx:custom"] = [Page("Main", Bars)];
    }
}
