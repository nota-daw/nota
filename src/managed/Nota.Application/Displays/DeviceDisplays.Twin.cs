// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Nota Twin's pages (specs/163 FR-021), in the order of its card's tabs. Side A of the lower part is
// what the knobs turn; Morph fades to side B.

namespace Nota.Application.Displays;

public static partial class DeviceDisplays
{
    private const string TwinA = "Lower A · ", TwinB = "Lower B · ", TwinLower = "Lower · ";

    private static void AddTwin(Dictionary<string, PageDisplay[]> d) => d["builtin:inst:twin"] =
    [
        Page("Play", TwinPlay, c => PctShort(c.P.N(TwinLower + "Morph"))),
        Page("Macros", ValueGrid("MACRO 1", "MACRO 2", "MACRO 3", "MACRO 4", "MACRO 5", "MACRO 6", "MACRO 7", "MACRO 8")),
        Page("Osc", (c, f) =>
        {
            // The second oscillator turns faster or slower by its interval to the first.
            double interval = Math.Pow(2, (c.P.Num(TwinA + "Osc2 Coarse") + c.P.Num(TwinA + "Osc2 Fine") / 100) / 12);
            // One turned all the way down keeps its shape, small and dim.
            void Osc(string osc, double cycles, int top, int bottom, params string[] own)
            {
                double loud = c.P.N(TwinA + osc + " Level");
                Wave(f, ph => TwinWave(c.P.N(TwinA + osc + " Wave"), ph), cycles, Math.Max(0.35, loud),
                    loud < 0.01 ? Widgets.Dim : Lit(c, [TwinA + osc + " Wave", TwinA + osc + " Level", .. own]), 0, 86, top, bottom);
            }
            Osc("Osc1", 3, L, 25);
            Osc("Osc2", 3 * interval, 27, B, TwinA + "Osc2 Coarse", TwinA + "Osc2 Fine");
            Side(c, f, 94, ("FINE 2", TwinA + "Osc2 Fine"), ("NOISE", TwinA + "Noise Level"), ("GLIDE", TwinLower + "Voice Glide"));
        }, c => "2: " + c.P.Txt(TwinA + "Osc2 Coarse")),
        Page("Filter", TwinFilter, c => HzShort(c.P.Hz(TwinA + (Turns(c, TwinA + "Ladder Cutoff") ? "Ladder Cutoff" : "Multimode Cutoff")))),
        Page("Env", Envs(TwinA + "AmpEnv ", TwinA + "FilterEnv ", "A", "F")),
        Page("LFO", (c, f) =>
        {
            for (int n = 1; n <= 3; n++)
            {
                string lfo = TwinA + "LFO" + Int(n);
                int top = L + (n - 1) * 12, level = Lit(c, lfo + " Rate", lfo + " Division", lfo + " Amount", lfo + " Shape");
                f.Text(Int(n), 0, top + 3, level);
                LfoPane(f, ShapeOf(c.P.Txt(lfo + " Shape")), RateHz(c, lfo + " Rate"), c.P.N(lfo + " Amount"), 7, 86, top, top + 10, level);
            }
            f.Text("SHAPE 1", 94, L, c.IsTurning(TwinA + "LFO1 Shape") ? Widgets.Hot : Widgets.Mid);
            f.Text(LedFrame.Fit(c.P.Txt(TwinA + "LFO1 Shape"), 34), 94, L + 7, Lit(c, TwinA + "LFO1 Shape"));
            f.VLine(91, L, B, Widgets.Grid);
            f.Text("VIBRATO", 94, L + 18, c.IsTurning(TwinA + "Perform Vibrato") ? Widgets.Hot : Widgets.Mid);
            Bar(f, 94, L + 24, 34, 2, c.P.N(TwinA + "Perform Vibrato"), Lit(c, TwinA + "Perform Vibrato"), false);
        }, c => c.P.Txt(TwinA + "LFO1 Rate")),
        Page("FX", (c, f) =>
        {
            Block(c, f, 0, "MOD", "ModFX", ("RATE", "Rate"), ("DEPTH", "Depth"), ("MIX", "Mix"));
            Block(c, f, 44, "DELAY", "Delay", ("TIME", "Time"), ("FEEDBK", "Feedback"), ("MIX", "Mix"));
            Block(c, f, 88, "REVERB", "Reverb", ("SIZE", "Size"), ("MIX", "Mix"));
        }, c => c.P.Txt(TwinA + "Delay Time")),
        Page("Seq", ValueGrid("PATTERN", "RATE", "SWING", "ARP", "OCTAVES", "GATE", "OCTAVE", "VOLUME"), c => c.P.On("Sequencer On") ? "ON" : "OFF"),
    ];

    /// <summary>One effect: its name, dim while it is off, over its knobs.</summary>
    private static void Block(DisplayContext c, LedFrame f, int x, string title, string effect, params (string Label, string Param)[] rows)
    {
        bool on = c.P.On(TwinA + effect + " On");
        f.Text(title, x, L, on ? Widgets.Hot : Widgets.Dim);
        if (!on) f.Text("OFF", x + 28, L, Widgets.Dim);
        for (int i = 0; i < rows.Length; i++)
        {
            string name = TwinA + effect + " " + rows[i].Param;
            if (name.EndsWith("Delay Time", StringComparison.Ordinal) && !c.Knobs.Contains(name)) name = TwinA + "Delay Division";
            int y = L + 8 + i * 9;
            f.Text(rows[i].Label, x, y, c.IsTurning(name) ? Widgets.Hot : Widgets.Mid);
            Bar(f, x, y + 6, 39, 2, c.P.N(name), c.IsTurning(name) ? Widgets.Hot : on ? Widgets.Mark : Widgets.Dim, false);
        }
    }

    /// <summary>An oscillator of Twin: triangle, over saw, to square.</summary>
    private static double TwinWave(double w, double phase)
        => Math.Max(0, 1 - 2 * w) * Widgets.WaveAt(Widgets.Wave.Triangle, phase) + (1 - Math.Abs(2 * w - 1)) * Widgets.WaveAt(Widgets.Wave.Saw, phase)
           + 0.6 * Math.Max(0, 2 * w - 1) * Widgets.WaveAt(Widgets.Wave.Square, phase);

    /// <summary>The pad with its pressure as a ring, the first oscillator between side A and side B, and
    /// the first four macros.</summary>
    private static void TwinPlay(DisplayContext c, LedFrame f)
    {
        double x = c.P.N("Pad X"), y = c.P.N("Pad Y"), z = c.P.N("Pad Z"), morph = c.P.N(TwinLower + "Morph");
        Widgets.Xy(f, x, y, 0, L, 35, Lit(c, "Pad X", "Pad Y"));
        Ring(f, 1 + x * 32, B - 1 - y * 32, 1 + z * 8, 2, 32, Lit(c, "Pad Z"));

        int level = Lit(c, TwinLower + "Morph");
        double a = c.P.N(TwinA + "Osc1 Wave"), b = c.P.N(TwinB + "Osc1 Wave");
        Wave(f, ph => TwinWave(a, ph) * (1 - morph) + TwinWave(b, ph) * morph, 2, 1, level, 41, 86, L, 31);
        f.Text("A", 40, 36, morph < 0.5 ? level : Widgets.Dim);
        f.Text("B", 85, 36, morph > 0.5 ? level : Widgets.Dim);
        f.HLine(46, 82, 38, Widgets.Live);
        f.Rect(46 + morph * 34, 35, 3, 7, level);

        for (int i = 0; i < 4; i++)
        {
            string macro = TwinLower + "Macros Macro" + Int(i + 1);
            Widgets.Meter(f, 94 + i * 9, L, 6, 26, c.P.N(macro), c.IsTurning(macro) ? Widgets.Hot : Widgets.Mark);
            f.Text(Int(i + 1), 95 + i * 9, 38, c.IsTurning(macro) ? Widgets.Hot : Widgets.Mid);
        }
    }

    /// <summary>Both filters over the spectrum: the multimode solid, the ladder dotted, with how far the
    /// envelope moves each as an arrow.</summary>
    private static void TwinFilter(DisplayContext c, LedFrame f)
    {
        double mm = c.P.Hz(TwinA + "Multimode Cutoff"), ld = c.P.Hz(TwinA + "Ladder Cutoff"), mode = c.P.N(TwinA + "Multimode Mode");
        double drive = c.P.N(TwinA + "Filters Drive"), brute = c.P.N(TwinA + "Filters Brute");
        bool ladder = Turns(c, TwinA + "Ladder Cutoff", TwinA + "Ladder Resonance", TwinA + "Ladder Env");
        Widgets.SpectrumBars(f, c.Spectrum());
        double Y(double db) => Math.Min(B + 1, Widgets.YOfDb(Math.Min(db + 4 * drive, FilterHi - 12 * drive), FilterHi, FilterLo));
        double Multi(double hz)
        {
            // The mode fades low-pass to band-pass to high-pass to notch.
            Widgets.FilterType[] types = [Widgets.FilterType.LowPass, Widgets.FilterType.BandPass, Widgets.FilterType.HighPass, Widgets.FilterType.Notch];
            double at = mode * 3, part = at - Math.Floor(at), reso = c.P.N(TwinA + "Multimode Resonance") + brute * 0.3;
            int i = Math.Min(3, (int)at);
            double one = FilterDb(types[i], hz, mm, reso, 12);
            return part < 0.01 || i == 3 ? one : one * (1 - part) + FilterDb(types[i + 1], hz, mm, reso, 12) * part;
        }
        double Ladder(double hz) => FilterDb(Widgets.FilterType.LowPass, hz, ld, c.P.N(TwinA + "Ladder Resonance") + brute * 0.3, SlopeOf(c, TwinA + "Ladder Slope", 24));
        for (int x = 0; x < LedFrame.W; x += ladder ? 1 : 2) f.Dot(x, Y(Ladder(Widgets.HzOfX(x))), ladder ? Widgets.Hot : Widgets.Mark);
        f.Curve(x => Y(Multi(Widgets.HzOfX(x))), 0, LedFrame.W - 1, ladder ? Widgets.Mark : Widgets.Hot, Widgets.Fill);
        for (int x = 0; x < LedFrame.W; x++) f.Put(x, B + 1, 0);

        Arrow(f, mm, c.P.Num(TwinA + "Multimode Env"), L, Turns(c, TwinA + "Multimode Env") ? Widgets.Hot : Widgets.Mark);
        Arrow(f, ld, c.P.Num(TwinA + "Ladder Env"), L + 4, Turns(c, TwinA + "Ladder Env") ? Widgets.Hot : Widgets.Mark);
        Tag(f, "MM", Widgets.XOfHz(mm) - 9, 34, ladder ? Widgets.Mid : Widgets.Hot);
        Tag(f, "LD", Widgets.XOfHz(ld) + 2, 34, ladder ? Widgets.Hot : Widgets.Mid);
        if (Turns(c, TwinA + "Filters Brute")) Bar(f, 88, L, 40, 3, brute, Widgets.Hot, false);
    }

    private static void Arrow(LedFrame f, double hz, double octaves, int y, int level)
    {
        double from = Widgets.XOfHz(hz), to = Widgets.XOfHz(hz * Math.Pow(2, octaves));
        if (Math.Abs(to - from) < 2) return;
        f.HLine(from, to, y + 1, level);
        f.VLine(to, y, y + 2, level);
    }

    /// <summary>A word on a dark ground, kept on the display.</summary>
    private static void Tag(LedFrame f, string text, double x, int y, int level)
    {
        int w = LedFrame.TextWidth(text), at = (int)Math.Round(Math.Clamp(x, 1, LedFrame.W - w - 1));
        for (int j = y - 1; j < y + 6; j++) for (int i = at - 1; i <= at + w; i++) f.Put(i, j, 0);
        f.Text(text, at, y, level);
    }
}
