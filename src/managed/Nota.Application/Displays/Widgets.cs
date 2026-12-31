// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The pictures device pages are built from (specs/114): each draws one kind of view the desktop
// cards show — a filter response, an envelope, an oscillator, an LFO, an EQ curve, a dynamics
// transfer curve, a waveshaper, a reverb tail, delay taps, a phaser's notches, a keyboard, bars,
// meters — simplified to a 128 × 48 dot matrix. Brightness carries the hierarchy, as ink weight
// does on the cards: 15 for the set value (the line you change), 6–10 for secondary lines and
// markers, 2–4 for fills, grids and live data under the line. Everything draws inside the graph
// area (LedFrame.Top..Bottom) unless a rectangle is given.

namespace Nota.Application.Displays;

public static class Widgets
{
    public const int Grid = 1, Fill = 2, Live = 3, Dim = 5, Mid = 8, Mark = 10, Hot = 15;
    public const double FMin = 20, FMax = 20000;

    // ---- axes -------------------------------------------------------------------------------

    public static double XOfHz(double hz, int x0 = 0, int x1 = LedFrame.W - 1)
        => x0 + Math.Log(Math.Clamp(hz, FMin, FMax) / FMin) / Math.Log(FMax / FMin) * (x1 - x0);

    public static double HzOfX(double x, int x0 = 0, int x1 = LedFrame.W - 1)
        => FMin * Math.Pow(FMax / FMin, (x - x0) / Math.Max(1.0, x1 - x0));

    /// <summary>dB mapped into the rows <paramref name="top"/>..<paramref name="bottom"/> (hi at top).</summary>
    public static double YOfDb(double db, double hi, double lo, int top = LedFrame.Top, int bottom = LedFrame.Bottom)
        => top + (hi - db) / (hi - lo) * (bottom - top);

    // ---- filters ------------------------------------------------------------------------------

    public enum FilterType { LowPass, HighPass, BandPass, Notch, Peak, LowShelf, HighShelf, AllPass, Off }

    /// <summary>The magnitude (linear) of a 2-pole filter at <paramref name="hz"/>; <paramref name="poles"/>
    /// 4 squares it (24 dB/oct). <paramref name="q"/> ≥ 0.3.</summary>
    public static double FilterMag(FilterType t, double hz, double fc, double q, int poles = 2, double gainDb = 0)
    {
        double r = hz / Math.Max(1, fc);
        q = Math.Max(0.3, q);
        double den = Math.Sqrt((1 - r * r) * (1 - r * r) + (r / q) * (r / q));
        double m = t switch
        {
            FilterType.LowPass => 1 / den,
            FilterType.HighPass => r * r / den,
            FilterType.BandPass => r / q / den,
            FilterType.Notch => Math.Abs(1 - r * r) / den,
            FilterType.AllPass => 1,
            FilterType.Peak => PeakMag(r, q, gainDb),
            FilterType.LowShelf => ShelfMag(1 / r, gainDb),
            FilterType.HighShelf => ShelfMag(r, gainDb),
            _ => 1,
        };
        if (poles >= 4 && t is FilterType.LowPass or FilterType.HighPass or FilterType.BandPass) m *= m;
        return m;
    }

    private static double PeakMag(double r, double q, double gainDb)
    {
        // A bell: gain at r = 1, falling off with bandwidth 1/q on a log axis.
        double oct = Math.Log2(Math.Max(1e-6, r));
        double bw = 1.0 / Math.Max(0.1, q);
        double k = Math.Exp(-(oct * oct) / (2 * bw * bw * 0.36));
        return Math.Pow(10, gainDb * k / 20);
    }

    private static double ShelfMag(double r, double gainDb)
    {
        double k = 1 / (1 + Math.Pow(Math.Max(1e-6, r), -2.2));   // 0 below the corner, 1 above
        return Math.Pow(10, gainDb * k / 20);
    }

    public static FilterType FilterTypeFromName(string text) => text.ToLowerInvariant() switch
    {
        var s when s.Contains("notch") || s.Contains("band reject") || s.Contains("br") && s.Length <= 3 => FilterType.Notch,
        var s when s.StartsWith("hp") || s.Contains("high") && s.Contains("pass") || s.Contains("highpass") => FilterType.HighPass,
        var s when s.StartsWith("bp") || s.Contains("band") => FilterType.BandPass,
        "off" => FilterType.Off,
        _ => FilterType.LowPass,
    };

    /// <summary>A spectrum as dim bars from the bottom, every other column, optionally shaped by a
    /// response (so it sits under a filter curve). Bands are dB, −90..0 maps to the graph height.</summary>
    public static void SpectrumBars(LedFrame f, double[] bands, Func<double, double>? shape = null, int level = Live,
        int x0 = 0, int x1 = LedFrame.W - 1, int top = LedFrame.Top, int bottom = LedFrame.Bottom)
    {
        if (bands.Length == 0) return;
        for (int x = x0; x <= x1; x += 2)
        {
            int b = Math.Clamp((int)((x - x0) / (double)(x1 - x0 + 1) * bands.Length), 0, bands.Length - 1);
            double db = bands[b];
            if (shape is not null) db += 20 * Math.Log10(Math.Max(1e-5, shape(HzOfX(x, x0, x1))));
            if (db <= -89) continue;
            double y = top + (0 - Math.Clamp(db, -90, 0)) / 90 * (bottom - top);
            f.VLine(x, y, bottom, level);
        }
    }

    // ---- envelopes ----------------------------------------------------------------------------

    // ---- oscillators and LFOs ------------------------------------------------------------------

    public enum Wave { Saw, Square, Triangle, Sine, Noise, Pulse, Ramp }

    public static double WaveAt(Wave w, double phase, double pw = 0.5)
    {
        double p = phase - Math.Floor(phase);
        return w switch
        {
            Wave.Saw => 2 * p - 1,
            Wave.Ramp => 1 - 2 * p,
            Wave.Square => p < 0.5 ? 1 : -1,
            Wave.Pulse => p < Math.Clamp(pw, 0.02, 0.98) ? 1 : -1,
            Wave.Triangle => 1 - 4 * Math.Abs(p - 0.5),
            Wave.Sine => Math.Sin(2 * Math.PI * p),
            _ => Hash(Math.Floor(phase * 16)) * 2 - 1,
        };
    }

    /// <summary>A waveform: <paramref name="wave"/> (phase → −1..1) over <paramref name="cycles"/>
    /// cycles about the middle of the area, drifting slowly with <paramref name="time"/>.</summary>
    public static void Waveform(LedFrame f, Func<double, double> wave, double cycles = 2, int level = Hot, double time = 0,
        double amp = 1, int x0 = 0, int x1 = LedFrame.W - 1, int top = LedFrame.Top, int bottom = LedFrame.Bottom, bool zero = true)
    {
        double mid = (top + bottom) / 2.0, h = (bottom - top) / 2.0 - 1;
        if (zero) f.HLine(x0, x1, Math.Round(mid), Grid, dotted: true);
        f.Curve(x => mid - h * Math.Clamp(amp, 0, 1.2) * Math.Clamp(wave((x - x0) / (double)(x1 - x0 + 1) * cycles + time * 0.1), -1.1, 1.1), x0, x1, level);
    }

    // ---- EQ ------------------------------------------------------------------------------------

    // ---- dynamics and shapers -------------------------------------------------------------------

    /// <summary>A compressor's static curve: threshold, ratio (∞ above 30), knee width, makeup.</summary>
    public static Func<double, double> CompCurve(double thresh, double ratio, double kneeDb = 0, double makeup = 0, bool below = false) => x =>
    {
        ratio = Math.Max(1, ratio);
        double slope = ratio >= 30 ? 0 : 1 / ratio;
        double over = x - thresh, k = Math.Max(0, kneeDb);
        double y;
        if (below)
        {
            // An expander / gate: below the threshold the level falls faster.
            y = over >= 0 ? x : thresh + over * ratio;
        }
        else if (k > 0 && Math.Abs(over) <= k / 2)
            y = x + (slope - 1) * (over + k / 2) * (over + k / 2) / (2 * k);
        else
            y = over > 0 ? thresh + over * slope : x;
        return y + makeup;
    };

    // ---- time-based effects ---------------------------------------------------------------------

    /// <summary>A reverb's decay in dB over time: the line from the pre-delay at 0 dB to −60 dB at RT60, a
    /// dotted one for the highs, and the measured hit (dB, one point per <paramref name="pointSec"/>)
    /// under it. Returns the x where the pre-delay ends.</summary>
    public static double Tail(LedFrame f, double rt60, double preSec, double rtHigh, bool frozen = false,
        ReadOnlySpan<float> inputDb = default, ReadOnlySpan<float> tailDb = default, double pointSec = 0.004, int x1 = LedFrame.W - 1, int level = Hot, int highLevel = Mid)
    {
        rt60 = Math.Clamp(rt60, 0.05, 60);
        // The window doubles with the decay, so a longer tail always reaches further inside one window.
        double win = 1;
        while (win < preSec + rt60 * 1.1) win *= 2;
        double X(double s) => s / win * x1;
        double Y(double db) => YOfDb(Math.Max(db, -72), 0, -72);
        foreach (double db in new[] { -24.0, -48 }) f.HLine(0, x1, Math.Round(Y(db)), Grid, dotted: true);
        for (int i = 1; i < 8; i++) f.VLine(x1 * i / 8.0, LedFrame.Bottom - 1, LedFrame.Bottom, Live);

        if (inputDb.Length > 0 && tailDb.Length == inputDb.Length && LatestHit(inputDb) is int hit and >= 0)
        {
            for (int k = hit; k < inputDb.Length; k++)
            {
                double x = X((k - hit) * pointSec);
                if (x > x1) break;
                if (inputDb[k] > -72) f.VLine(x, Y(inputDb[k] - inputDb[hit]), LedFrame.Bottom, Fill);
                if (tailDb[k] > -100) f.Dot(x, Y(tailDb[k] - Peak(tailDb, hit)), Dim);
            }
        }
        double x0 = X(preSec);
        if (frozen)
        {
            f.HLine(x0, x1, LedFrame.Top, Hot);
            f.VLine(x0, LedFrame.Top, LedFrame.Bottom, Hot);
            return x0;
        }
        double Line(double x, double rt) => Y(-60 * (x / x1 * win - preSec) / rt);
        f.Curve(x => x < x0 ? double.NaN : Line(x, rt60), (int)Math.Ceiling(x0), x1, level, Fill);
        for (int x = (int)Math.Ceiling(x0); x <= x1; x += 2) f.Dot(x, Line(x, Math.Max(0.05, rtHigh)), highLevel);
        f.VLine(x0, LedFrame.Top, LedFrame.Bottom, Mid);
        return x0;
    }

    private static double Peak(ReadOnlySpan<float> s, int from)
    {
        double p = -120;
        for (int i = from; i < Math.Min(s.Length, from + 64); i++) p = Math.Max(p, s[i]);
        return p;
    }

    /// <summary>The latest hit in an input-level history (dB): a 9 dB jump within 12 ms above −50 dB,
    /// walked back to the start of its rise (as the Reverb card finds it); −1 for none.</summary>
    public static int LatestHit(ReadOnlySpan<float> s)
    {
        for (int k = s.Length - 1; k >= 3; k--)
        {
            float v = s[k];
            if (v > -50 && v - s[k - 3] > 9 && v >= s[k - 1])
            {
                while (k > 3 && s[k - 1] - s[k - 4] > 9) k--;
                return k;
            }
        }
        return -1;
    }

    // ---- notes ------------------------------------------------------------------------------

    private static readonly bool[] Black = { false, true, false, true, false, false, true, false, true, false, true, false };

    /// <summary>A keyboard of <paramref name="octaves"/> octaves from <paramref name="lowNote"/>
    /// (a C), with <paramref name="lit"/> notes bright and <paramref name="dim"/> notes faint.</summary>
    public static void Keyboard(LedFrame f, int lowNote, int octaves, ISet<int>? lit, ISet<int>? dim = null,
        int x0 = 0, int x1 = LedFrame.W - 1, int top = LedFrame.Top + 18, int bottom = LedFrame.Bottom)
    {
        int whites = octaves * 7;
        double ww = (x1 - x0 + 1) / (double)whites;
        int wi = 0;
        for (int n = lowNote; n < lowNote + octaves * 12; n++)
        {
            int pc = ((n % 12) + 12) % 12;
            if (Black[pc]) continue;
            double x = x0 + wi * ww;
            int lv = lit?.Contains(n) == true ? Hot : dim?.Contains(n) == true ? Dim : Grid + 1;
            f.Rect(x, top, Math.Max(1, ww - 1), bottom - top + 1, lv);
            wi++;
        }
        wi = 0;
        for (int n = lowNote; n < lowNote + octaves * 12; n++)
        {
            int pc = ((n % 12) + 12) % 12;
            if (!Black[pc]) { wi++; continue; }
            double x = x0 + wi * ww - ww * 0.3;
            int lv = lit?.Contains(n) == true ? Hot : dim?.Contains(n) == true ? Mid : 0;
            for (int j = top; j < top + (bottom - top) * 0.6; j++)
                for (int i = (int)Math.Round(x); i < (int)Math.Round(x + ww * 0.6); i++) f.Put(i, j, lv);
        }
    }

    public static string NoteName(int note)
    {
        if (note < 0) return "-";
        string[] n = { "C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B" };
        return n[note % 12] + (note / 12 - 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    // ---- values -------------------------------------------------------------------------------

    /// <summary>A meter bar filled to <paramref name="v"/> (0..1), from the bottom (or the top).</summary>
    public static void Meter(LedFrame f, int x, int y, int w, int h, double v, int level = Mark, bool fromTop = false)
    {
        f.Rect(x, y, w, h, Grid);
        int fh = (int)Math.Round(Math.Clamp(v, 0, 1) * h);
        if (fh <= 0) return;
        if (fromTop) f.Rect(x, y, w, fh, level);
        else f.Rect(x, y + h - fh, w, fh, level);
    }

    /// <summary>An XY pad: a frame, crosshair rules and the point.</summary>
    public static void Xy(LedFrame f, double x01, double y01, int x0, int top, int size, int level = Hot)
    {
        f.Box(x0, top, size, size, Mid);
        double px = x0 + 1 + Math.Clamp(x01, 0, 1) * (size - 3), py = top + size - 2 - Math.Clamp(y01, 0, 1) * (size - 3);
        f.VLine(px, top + 1, top + size - 2, Grid, dotted: true);
        f.HLine(x0 + 1, x0 + size - 2, py, Grid, dotted: true);
        f.Rect(px - 1, py - 1, 3, 3, level);
    }

    internal static double Hash(double v)
    {
        double s = Math.Sin(v * 12.9898 + 78.233) * 43758.5453;
        return s - Math.Floor(s);
    }
}
