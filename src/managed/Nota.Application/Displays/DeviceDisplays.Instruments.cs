// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The built-in instruments' pages (specs/114, redrawn in specs/163). A synth's first page is its
// filter with the measured spectrum and what the envelope does to it, beside the envelope; the
// other pages draw what their knobs set, with a column of bars for the rest. Nothing moves that
// Nota did not measure: envelopes follow the notes, grains and pendulum balls their telemetry.

using Nota.Application.Controllers;

namespace Nota.Application.Displays;

public static partial class DeviceDisplays
{
    // ---- waves and LFOs ------------------------------------------------------------------------

    /// <summary>The wave a choice's name stands for ("saw", "tri", "S&amp;H").</summary>
    private static Widgets.Wave ShapeOf(string name) => name.ToLowerInvariant() switch
    {
        var s when s.Contains("saw") => Widgets.Wave.Saw,
        var s when s.Contains("ramp") => Widgets.Wave.Ramp,
        var s when s.Contains("sq") => Widgets.Wave.Square,
        var s when s.Contains("pul") => Widgets.Wave.Pulse,
        var s when s.Contains("tri") => Widgets.Wave.Triangle,
        var s when s.Contains("s&h") || s.Contains("rand") || s.Contains("noise") || s.Contains("hold") || s == "sh" => Widgets.Wave.Noise,
        _ => Widgets.Wave.Sine,
    };

    private static void Wave(LedFrame f, Func<double, double> wave, double cycles, double amp, int level, int x0, int x1, int top = L, int bottom = B)
        => Widgets.Waveform(f, wave, cycles, level, 0, amp, x0, x1, top, bottom);

    /// <summary>The length of a note value ("1/8", "1/4T", "1/8.", "2 bars") in beats; 0 when it is none.</summary>
    public static double DivisionBeats(string name)
    {
        string s = name.Trim().ToLowerInvariant();
        double k = s.EndsWith('t') ? 2.0 / 3 : s.EndsWith('.') || s.EndsWith('d') ? 1.5 : 1;
        if (s.Contains("bar")) return DisplayParams.ParseUnit(s, out double bars, out _) ? bars * 4 : 4;
        int slash = s.IndexOf('/');
        if (slash <= 0) return 0;
        static double Digits(string t) => double.TryParse(new string(t.Where(char.IsDigit).ToArray()), out double v) ? v : 0;
        double over = Digits(s[(slash + 1)..]);
        return over > 0 ? Digits(s[..slash]) * 4 / over * k : 0;
    }

    /// <summary>An LFO's rate in Hz, from its own Hz or from the note value it follows.</summary>
    private static double RateHz(DisplayContext c, string name)
    {
        var r = c.P.Reading(name);
        if (r is { Kind: UnitKind.Hz } hz) return hz.Value;
        double beats = DivisionBeats(r?.Text ?? c.P.Txt(name));
        return beats > 0 ? c.Transport.Bpm / 60 / beats : 0.05 * Math.Pow(400, c.P.N(name));
    }

    /// <summary>Two seconds of an LFO: its shape and rate across, its depth up and down.</summary>
    private static void LfoPane(LedFrame f, Widgets.Wave shape, double hz, double depth, int x0, int x1, int top, int bottom, int level)
    {
        double cycles = Math.Min(hz * 2, (x1 - x0) / 3.0);
        double steps = shape == Widgets.Wave.Noise ? 1.0 / 16 : 1;   // one random step a cycle
        Wave(f, ph => Widgets.WaveAt(shape, ph * steps), cycles, 0.06 + 0.94 * depth, level, x0, x1, top, bottom);
    }

    // ---- small parts -----------------------------------------------------------------------------

    /// <summary>A few levels as upright bars with a letter or two under each.</summary>
    private static void Levels(DisplayContext c, LedFrame f, int x0, int x1, params (string Label, string Param)[] rows)
    {
        double cell = (x1 - x0 + 1) / (double)rows.Length;
        for (int i = 0; i < rows.Length; i++)
        {
            var (label, name) = rows[i];
            int x = (int)Math.Round(x0 + i * cell), w = Math.Max(3, (int)cell - 2), level = c.IsTurning(name) ? Widgets.Hot : Widgets.Mark;
            Widgets.Meter(f, x, L, w, B - L - 6, c.P.N(name), level);
            f.Text(label, x + (w - LedFrame.TextWidth(label)) / 2, B - 4, c.IsTurning(name) ? Widgets.Hot : Widgets.Mid);
        }
    }

    private static PageDraw Envs(string first, string second, string letter1, string letter2) => (c, f) =>
    {
        f.Text(letter1, 0, L, Widgets.Mid);
        EnvPane(c, f, 6, 60, first + "Attack", first + "Decay", first + "Sustain", first + "Release");
        f.VLine(63, L, B, Widgets.Grid);
        f.Text(letter2, 67, L, Widgets.Mid);
        EnvPane(c, f, 73, 127, second + "Attack", second + "Decay", second + "Sustain", second + "Release");
    };

    // ---- the instruments -------------------------------------------------------------------------

    /// <summary>The voices of Synth's Unison: 1, 2, 4 or 7.</summary>
    internal static int UnisonVoices(double norm) => (int)Math.Round(Math.Clamp(norm, 0, 1) * 3, MidpointRounding.AwayFromZero) switch { 0 => 1, 1 => 2, 2 => 4, _ => 7 };

    private static void AddInstruments(Dictionary<string, PageDisplay[]> d)
    {
        d["builtin:inst:synth"] =
        [
            TonePage("Main", new("Cutoff", "Resonance", "Attack", "Decay", "Sustain", "Release")
            {
                Type = "Filter Type", DefaultSlope = 12, Amount = "Env →Cutoff", Reach = p => p.Bi("Env →Cutoff") * 4, More = [("GLD", "Glide")],
            }),
            Page("Osc", (c, f) =>
            {
                var shape = ShapeOf(c.P.Txt("Wave"));
                double pw = c.P.Num("Pulse Width", 0.5), cycles = 2 * Math.Pow(2, Math.Clamp(c.P.Num("Octave"), -2, 2)), amp = c.P.N("Gain");
                if (shape == Widgets.Wave.Square) shape = Widgets.Wave.Pulse;
                int voices = UnisonVoices(c.P.N("Unison"));
                for (int v = 1; v < voices; v++) Wave(f, ph => Widgets.WaveAt(shape, ph + v * 0.07, pw), cycles, amp, Widgets.Dim - 1, 0, 86);
                Wave(f, ph => Widgets.WaveAt(shape, ph, pw), cycles, amp, Lit(c, "Wave", "Octave", "Unison", "Gain", "Pulse Width"), 0, 86);
                Side(c, f, 94, ("PULSE W", "Pulse Width"), ("DETUNE", "Detune"), ("SPREAD", "Spread"), ("PAN", "Pan"));
            }, c => c.P.Txt("Wave")),
        ];

        d["builtin:inst:sampler"] =
        [
            TonePage("Main", new("Filter Cutoff", "Filter Resonance", "Env Attack", "Env Decay", "Env Sustain", "Env Release")
            {
                Type = "Filter Type", Slope = "Filter Slope", DefaultSlope = 12, Drive = "Filter Drive", Amount = "Filter Env Amount",
                Reach = p => p.Num("Filter Env Amount"), More = [("PIT", "Pitch Transpose")],
            }),
            Page("Sample", Sample, c => c.P.Txt("Pitch Detune")),
            Page("Mod", (c, f) =>
            {
                LfoPane(f, ShapeOf(c.P.Txt("LFO Shape")), RateHz(c, "LFO Rate"), 0.8, 0, 34, L, B, Lit(c, "LFO Rate"));
                Levels(c, f, 39, 64, ("P", "LFO Pitch"), ("C", "LFO Cutoff"), ("V", "LFO Volume"));
                f.VLine(65, L, B, Widgets.Grid);
                // The pitch envelope falls back to the note from the amount it starts at.
                double amount = c.P.Bi("Pitch Env Amount"), fall = Seconds(c.P.Sec("Pitch Env Decay")) / 30 * 21;
                f.HLine(68, 89, 26, Widgets.Grid, dotted: true);
                f.Line(68, 26 - amount * 16, 68 + fall, 26, Lit(c, "Pitch Env Decay", "Pitch Env Amount"));
                f.HLine(68 + fall, 89, 26, Lit(c, "Pitch Env Decay", "Pitch Env Amount"));
                Side(c, f, 95, ("DRIVE", "Filter Drive"), ("SPREAD", "Stereo Spread"));
            }, c => c.P.Txt("LFO Rate")),
        ];

        d["builtin:inst:mosaic"] =
        [
            TonePage("Main", new("Filter Cutoff", "Filter Resonance", "Env Attack", "Env Decay", "Env Sustain", "Env Release")
            {
                Type = "Filter Type", DefaultSlope = 12, Amount = "Filter Env Amount", Reach = p => p.Num("Filter Env Amount"), More = [("PIT", "Pitch Transpose")],
            }),
            Page("Voice", ValueGrid("DETUNE", "GLIDE", "VOLUME", "PAN", "REL VOL", "REL LEN", "VELOC", "KEYTRK")),
        ];

        d["builtin:inst:physical"] =
        [
            Page("Main", (c, f) =>
            {
                Partials(c, f, 0, Lit(c, "Res1 Decay", "Res1 Material", "Res1 Bright", "Res1 Inharm"));
                Side(c, f, 94, ("HARD", "Mallet Stiffness"), ("COLOUR", "Mallet Color"), ("RES MIX", "Res Mix"), ("VOLUME", "Volume"));
            }, c => SecShort(c.P.Sec("Res1 Decay"))),
            Page("Noise", (c, f) =>
            {
                FilterPane(c, f, 0, 44, c.P.Hz("Noise Freq"), c.P.N("Noise Reso"), Widgets.FilterTypeFromName(c.P.Txt("Noise Type")),
                    level: Lit(c, "Noise Freq", "Noise Reso"), spectrum: false);
                f.VLine(47, L, B, Widgets.Grid);
                EnvPane(c, f, 50, 88, "Noise Attack", "Noise Decay", "Noise Sustain", "Noise Release");
                Side(c, f, 94, ("VOLUME", "Noise Volume"), ("MALLET", "Mallet Noise"));
            }, HzOf("Noise Freq")),
            Page("Res 2", (c, f) =>
            {
                Partials(c, f, 1, c.P.On("Res2 On") ? Lit(c, "Res2 Decay", "Res2 Material", "Res2 Bright", "Res2 Inharm", "Res2 Ratio") : Widgets.Mid);
                Side(c, f, 94, ("RES TUNE", "Res2 Tune"), ("TUNE", "Tune"), ("FINE", "Fine"));
            }, c => c.P.On("Res2 On") ? SecShort(c.P.Sec("Res2 Decay")) : "OFF"),
        ];

        d["builtin:inst:aurora"] =
        [
            TonePage("Main", new("Cutoff", "Resonance", "Attack", "Decay", "Sustain", "Release")
            {
                Type = "Filter 1 Type", Slope = "Filter 1 Slope", DefaultSlope = 12, Drive = "Drive", Amount = "Filter 1 Env",
                Reach = p => p.Bi("Filter 1 Env") * 4, More = [("PO1", "Osc1 Position"), ("PO2", "Osc2 Position")],
            }),
            Page("Osc", ValueGrid("WARP 1", "WARP 2", "LEVEL 1", "LEVEL 2", "SUB", "UNISON", "DETUNE", "GAIN")),
            Page("Mod", (c, f) =>
            {
                EnvPane(c, f, 0, 58, "Env2 Attack", "Env2 Decay", "Env2 Sustain", "Env2 Release");
                f.VLine(61, L, B, Widgets.Grid);
                TwoLfos(c, f, 65, 127);
            }),
            Page("Tone", ValueGrid("DRIVE", "CHORUS", "CH RATE", "REVERB", "FLT ENV", "FLT LFO", "FLT KEY", "MOD WHL")),
        ];

        d["builtin:inst:volt"] =
        [
            TonePage("Main", new("Filter 1 Freq", "Filter 1 Reso", "Attack", "Decay", "Sustain", "Release")
            {
                Type = "Filter 1 Type", Slope = "Filter 1 Slope", DefaultSlope = 12, Drive = "Drive", Amount = "Filter 1 Env", Reach = p => p.Bi("Filter 1 Env") * 4,
            }),
            Page("Osc", (c, f) =>
            {
                Wave(f, ph => Widgets.WaveAt(ShapeOf(c.P.Txt("Osc1 Wave")), ph), 3, c.P.N("Osc1 Level"), Lit(c, "Osc1 Wave", "Osc1 Level"), 0, 86, L, 25);
                Wave(f, ph => Widgets.WaveAt(ShapeOf(c.P.Txt("Osc2 Wave")), ph), 3, c.P.N("Osc2 Level"), Lit(c, "Osc2 Wave", "Osc2 Level"), 0, 86, 27, B);
                Side(c, f, 94, ("DETUNE", "Osc2 Detune"), ("NOISE", "Noise"), ("UNISON", "Unison"), ("GLIDE", "Glide"));
            }, c => c.P.Txt("Osc1 Wave") + "+" + c.P.Txt("Osc2 Wave")),
            Page("Filter", (c, f) =>
            {
                EnvPane(c, f, 0, 42, "Filter Attack", "Filter Decay", "Filter Sustain", "Filter Release");
                f.VLine(45, L, B, Widgets.Grid);
                FilterPane(c, f, 48, 88, c.P.Hz("Filter 2 Freq"), c.P.N("Filter 2 Reso"), Widgets.FilterTypeFromName(c.P.Txt("Filter 2 Type")),
                    SlopeOf(c, "Filter 2 Slope", 12), level: Lit(c, "Filter 2 Freq", "Filter 2 Reso"), spectrum: false);
                Side(c, f, 94, ("VEL FLT", "Vel→Filter"), ("VEL AMP", "Vel→Amp"));
            }, c => "F2 " + HzShort(c.P.Hz("Filter 2 Freq"))),
            Page("LFO", (c, f) =>
            {
                TwoLfos(c, f, 0, 86);
                Side(c, f, 94, ("VIB HZ", "Vibrato Rate"), ("VIBRATO", "Vibrato"), ("FLT LFO", "Filter 1 LFO"), ("VOLUME", "Volume"));
            }, c => c.P.Txt("LFO1 Rate")),
        ];

        d["builtin:inst:bass"] =
        [
            TonePage("Main", new("Filter Freq", "Filter Reso", "Attack", "Decay", "Sustain", "Release")
            {
                Type = "Filter Type", Slope = "Filter Slope", Drive = "Filter Drive", Amount = "Filter Env", Reach = p => p.Bi("Filter Env") * 4,
            }),
            Page("Tone", (c, f) =>
            {
                double pw = c.P.Num("Pulse Width", 0.5), shape = c.P.N("Osc Shape");
                Wave(f, ph => Widgets.WaveAt(Widgets.Wave.Saw, ph) * (1 - shape) + Widgets.WaveAt(Widgets.Wave.Pulse, ph, pw) * shape,
                    4, c.P.N("Osc Level"), Lit(c, "Osc Shape", "Pulse Width", "Osc Level"), 0, 60, L, 27);
                Wave(f, ph => Widgets.WaveAt(ShapeOf(c.P.Txt("Sub Wave")), ph), 2, c.P.N("Sub Level"), Lit(c, "Sub Level"), 0, 60, 30, B);
                f.VLine(63, L, B, Widgets.Grid);
                EnvPane(c, f, 67, 127, "Filter Attack", "Filter Decay", "Filter Sustain", "Filter Release", [("GLIDE", "Glide")]);
            }),
        ];

        d["builtin:inst:pendulum"] =
        [
            Page("Main", Pendulum, c => c.P.Txt("Balls Count") + " BALLS"),
            Page("Voice", (c, f) =>
            {
                f.Text(LedFrame.Fit(c.P.Txt("Voice Wave"), 40), 0, L, Lit(c, "Voice Wave"));
                // A note: it opens over the attack, stays for its length and closes over the release.
                double a = Seconds(c.P.Sec("Voice Attack")), n = Seconds(c.P.Sec("Voice Length")), r = Seconds(c.P.Sec("Voice Release"));
                const int top = L + 8;
                f.Line(0, B, a, top, Lit(c, "Voice Attack"));
                f.HLine(a, a + n, top, Lit(c, "Voice Length"));
                f.Line(a + n, top, a + n + r, B, Lit(c, "Voice Release"));
                f.HLine(0, 88, B, Widgets.Grid, dotted: true);
                Side(c, f, 94, ("DETUNE", "Spread Detune"), ("PAN", "Spread Pan"), ("HUMAN", "Spread Humanize"), ("CURVE", "Motion Curve"));
            }, c => c.P.Txt("Voice Length")),
        ];

        d["builtin:inst:operator"] =
        [
            Page("Main", (c, f) =>
            {
                Algorithm(c, f, (int)c.P.Num("Algorithm", 1) - 1);
                f.VLine(48, L, B, Widgets.Grid);
                FilterPane(c, f, 51, 88, c.P.Hz("Filter Freq"), c.P.N("Filter Reso"), Widgets.FilterTypeFromName(c.P.Txt("Filter Type")),
                    level: Lit(c, "Filter Freq", "Filter Reso"));
                Side(c, f, 94, ("GLIDE", "Glide"), ("VEL FM", "Vel to FM"), ("VOLUME", "Volume"));
            }, c => "ALG " + c.P.Txt("Algorithm")),
            Page("Operators", ValueGrid("A LEVEL", "B LEVEL", "C LEVEL", "D LEVEL", "A RATIO", "B RATIO", "C RATIO", "D RATIO")),
            Page("Env A · B", Envs("A ", "B ", "A", "B")),
            Page("Env C · D", Envs("C ", "D ", "C", "D")),
        ];

        d["builtin:inst:grain"] =
        [
            Page("Main", Grain, c => PctShort(c.P.N("Position"))),
            Page("Pitch · Env", (c, f) =>
            {
                EnvPane(c, f, 0, 86, "Attack", "Decay", "Sustain", "Release");
                Side(c, f, 94, ("COARSE", "Coarse"), ("FINE", "Fine"), ("SPREAD", "Spread"), ("POS RND", "Pos Rand"));
            }, c => c.P.Txt("Coarse")),
        ];

        d["builtin:inst:flux"] =
        [
            Page("Main", (c, f) =>
            {
                double x = c.P.N("Vector X"), y = c.P.N("Vector Y"), r = 1 + c.P.N("Motion") * 10;
                Widgets.Xy(f, x, y, 0, L, 35, Lit(c, "Vector X", "Vector Y"));
                Ring(f, 1 + x * 32, B - 1 - y * 32, r, 1, 33, Lit(c, "Motion"));
                // Where the motion has carried it now.
                if (c.Scope(out var s) > 6 && s[6] > 0) f.Rect(1 + Math.Clamp(s[4], 0, 1) * 32, B - 1 - Math.Clamp(s[5], 0, 1) * 32, 2, 2, Widgets.Hot);
                Side(c, f, 42, 80, ("MOTION", "Motion"), ("RATE", "Motion Rate"), ("FILTER", "Filter"));
                Side(c, f, 88, ("ENV", "Env"), ("SPACE", "Space"), ("GAIN", "Gain"));
            }, c => c.P.Txt("Motion Rate")),
            Page("More", ValueGrid("LISTEN", "TARGET", "AGE", "GLIDE", "TUNE")),
        ];

        d["builtin:inst:rhythm"] =
        [
            Page("Levels", Drums),
            Page("Tune", Drums),
            Page("Decay", (c, f) =>
            {
                for (int i = 0; i < 8 && i < c.Knobs.Count; i++)
                {
                    int x = i % 4 * 32 + 1, y = i < 4 ? L : L + 18;
                    double v = c.Values[i] ?? 0;
                    f.Curve(k => y + 16 - 9 * Math.Exp(-(k - x) / (1 + v * 26)), x, x + 28, i == c.Turning ? Widgets.Hot : Widgets.Mark, Widgets.Fill, y + 16);
                }
                DrumNames(c, f, 18);
            }),
            Page("Perform", (c, f) =>
            {
                // A bar of sixteenths: swing moves the off-beats, accent lifts the beats, humanize blurs each.
                double swing = c.P.N("Perform Swing"), accent = c.P.N("Perform Accent"), human = c.P.N("Perform Humanize");
                int step = c.Playing ? (int)Math.Floor(c.Beats * 4) & 15 : -1;
                for (int i = 0; i < 16; i++)
                {
                    double x = i * 5.1 + 1 + (i % 2 == 1 ? swing * 2.5 : 0), h = i % 4 == 0 ? 17 + 17 * accent : 17;
                    if (human > 0.01) f.Rect(x - 1, B - human * 14, 4, human * 14 + 1, Widgets.Live);
                    f.Rect(x, B - h, 2, h + 1, i == step ? Widgets.Hot : Lit(c, "Perform Swing", "Perform Accent", "Perform Humanize") - 4);
                }
                Side(c, f, 89, ("VOLUME", "Master Volume"), ("KICK PUN", "Kick Punch"), ("SNARE PUN", "Snare Punch"), ("KICK DRV", "Kick Drive"), ("SNARE DRV", "Snare Drive"));
            }),
        ];

        d["builtin:inst:monolith"] =
        [
            TonePage("Main", new("Filter Cutoff", "Filter Emphasis", "Filter-Env Attack", "Filter-Env Decay", "Filter-Env Sustain", null)
            {
                Amount = "Filter Contour", Reach = p => p.N("Filter Contour") * 6, More = [("GLD", "Glide Time"), ("VOL", "Output Volume")],
            }),
            Page("Mixer", (c, f) =>
            {
                Levels(c, f, 0, 43, ("1", "Mixer Osc1 Level"), ("2", "Mixer Osc2 Level"), ("3", "Mixer Osc3 Level"), ("N", "Mixer Noise Level"));
                Side(c, f, 48, 78, ("TUNE 2", "Osc2 Tune"), ("TUNE 3", "Osc3 Tune"));
                f.VLine(82, L, B, Widgets.Grid);
                EnvPane(c, f, 86, 127, "Amp-Env Attack", "Amp-Env Decay", "Amp-Env Sustain", null);
            }),
        ];

        d["builtin:inst:pentad"] =
        [
            TonePage("Main", new("Filter Cutoff", "Filter Resonance", "Amp-Env Attack", "Amp-Env Decay", "Amp-Env Sustain", "Amp-Env Release")
            {
                Amount = "Filter Env-Amount", Reach = p => p.N("Filter Env-Amount") * 9, More = [("GLD", "Glide Time")],
            }),
            Page("Filter", (c, f) =>
            {
                EnvPane(c, f, 0, 72, "Filter-Env Attack", "Filter-Env Decay", "Filter-Env Sustain", "Filter-Env Release");
                f.VLine(76, L, B, Widgets.Grid);
                Levels(c, f, 80, 127, ("A", "Mixer Osc-A Level"), ("B", "Mixer Osc-B Level"), ("NS", "Mixer Noise Level"), ("LFO", "LFO Rate"));
            }, c => "LFO " + c.P.Txt("LFO Rate")),
        ];

        d["builtin:inst:consort"] =
        [
            TonePage("Main", new("Filter Cutoff", "Filter Resonance", "Amp-Env Attack", "Amp-Env Decay", "Amp-Env Sustain", "Amp-Env Release")
            {
                Drive = "Mixer Drive", Amount = "Filter Env-Amount", Reach = p => p.Bi("Filter Env-Amount") * 7,
            }),
            Page("Mixer", (c, f) =>
            {
                Levels(c, f, 0, 50, ("1", "Mixer Osc-1"), ("2", "Mixer Osc-2"), ("3", "Mixer Osc-3"), ("4", "Mixer Osc-4"));
                f.VLine(53, L, B, Widgets.Grid);
                EnvPane(c, f, 57, 127, "Filter-Env Attack", "Filter-Env Decay", "Filter-Env Sustain", "Filter-Env Release");
            }),
            Page("Effects", (c, f) =>
            {
                LfoPane(f, ShapeOf(c.P.Txt("LFO Wave")), RateHz(c, "LFO Rate"), c.P.N("LFO Cutoff"), 0, 40, L, B, Lit(c, "LFO Rate", "LFO Cutoff"));
                f.VLine(43, L, B, Widgets.Grid);
                // Two seconds of echoes.
                double gap = c.P.Sec("Delay Time") / 2 * 41, a = 0.1 + 0.9 * c.P.N("Delay Mix"), fb = Math.Min(0.95, c.P.N("Delay Feedback"));
                f.VLine(47, L, B, Widgets.Mid);
                for (double x = 47 + gap; x <= 88 && a > 0.03; x += Math.Max(1, gap), a *= fb)
                    f.VLine(x, B - a * (B - L), B, Lit(c, "Delay Time", "Delay Feedback", "Delay Mix"));
                Side(c, f, 94, ("VOLUME", "Output Volume"), ("GLIDE", "Voice Glide-Time"), ("DRIFT", "Voice Drift"));
            }, c => c.P.Txt("Delay Time")),
        ];

        // External MIDI (specs/115): no knobs to picture — its destination, as a cable to a port.
        d["builtin:inst:external-midi"] =
        [
            Page("External", (c, f) =>
            {
                var dest = c.Track.GetExternalMidi();
                string port = dest is null || dest.Value.OutputUid.Length == 0 ? "NO OUTPUT"
                    : dest.Value.OutputName.Length > 0 ? dest.Value.OutputName : dest.Value.OutputUid;
                string ch = dest is { Channel: 0 } ? "MPE" : $"CH {dest?.Channel ?? 1}";
                const int mid = 20;
                f.Box(4, mid - 8, 16, 16, Widgets.Hot);                 // the track
                f.Line(20, mid, 100, mid, Widgets.Dim);                  // the cable
                f.Box(100, mid - 8, 27, 16, c.Track.ExternalMidiStatus == 1 ? Widgets.Hot : Widgets.Dim);   // the port
                f.Text(LedFrame.Fit(ch, 23), 103, mid - 2, Widgets.Hot);
                f.Text(LedFrame.Fit(port, 120), 4, B - 6, Widgets.Hot);
            }),
        ];

        // A custom instrument (specs/127 step 6): its parameters are whatever its script declares.
        d["builtin:inst:custom"] = [Page("Main", Bars)];

        d["builtin:inst:keys"] =
        [
            Page("Main", (c, f) =>
            {
                // How long a note rings, with its high partials dotted under it, and the tremolo below.
                double ring = 4 + 70 * c.P.N("Resonator Decay"), bright = c.P.N("Resonator Bright");
                f.Curve(x => 28 - 18 * Math.Exp(-x / ring), 0, 86, Lit(c, "Resonator Decay"), Widgets.Fill, 28);
                for (int x = 0; x <= 86; x += 2) f.Dot(x, 28 - 18 * bright * Math.Exp(-x / ring * 3), Lit(c, "Resonator Bright"));
                bool on = c.P.On("Tremolo On");
                LfoPane(f, Widgets.Wave.Sine, RateHz(c, "Tremolo Rate"), c.P.N("Tremolo Depth"), 0, 86, 31, B, on ? Lit(c, "Tremolo Rate", "Tremolo Depth") : Widgets.Dim);
                Side(c, f, 94, ("HAMMER", "Hammer Hardness"), ("PICKUP", "Pickup Distance"), ("DRIVE", "Preamp Drive"), ("VOLUME", "Output Volume"));
            }, c => c.P.On("Tremolo On") ? c.P.Txt("Tremolo Rate") : ""),
            Page("Tone", (c, f) =>
            {
                double bass = c.P.Db("Preamp Bass"), treble = c.P.Db("Preamp Treble");
                f.HLine(0, 50, 17, Widgets.Dim, dotted: true);
                f.Curve(x => 17 - (Db(Widgets.FilterMag(Widgets.FilterType.LowShelf, Widgets.HzOfX(x, 0, 50), 200, 0.7, 2, bass))
                    + Db(Widgets.FilterMag(Widgets.FilterType.HighShelf, Widgets.HzOfX(x, 0, 50), 2500, 0.7, 2, treble))) * 0.6, 0, 50, Lit(c, "Preamp Bass", "Preamp Treble"));
                LfoPane(f, Widgets.Wave.Sine, RateHz(c, "Phaser Rate"), c.P.N("Phaser Depth"), 0, 50, 28, B,
                    c.P.On("Phaser On") ? Lit(c, "Phaser Rate", "Phaser Depth") : Widgets.Dim);
                Side(c, f, 57, 88, ("CHORUS", "Chorus Mix"), ("DAMPER", "Damper Amount"));
                Side(c, f, 95, ("AGE", "Play Age"), ("NOISE", "Hammer Noise"));
            }),
        ];

        AddTwin(d);
    }

    /// <summary>LFO 1 above LFO 2.</summary>
    private static void TwoLfos(DisplayContext c, LedFrame f, int x0, int x1)
    {
        for (int n = 1; n <= 2; n++)
        {
            string lfo = "LFO" + Int(n);
            LfoPane(f, ShapeOf(c.P.Txt(lfo + " Shape")), RateHz(c, lfo + " Rate"), c.P.N(lfo + " Depth"), x0, x1, n == 1 ? L : 27, n == 1 ? 25 : B,
                Lit(c, lfo + " Rate", lfo + " Sync", lfo + " Depth"));
        }
    }

    /// <summary>The loaded sample with its region, its loop and where it plays.</summary>
    private static void Sample(DisplayContext c, LedFrame f)
    {
        const int mid = 24, half = 13;
        if (!c.Track.TryGetSamplerInfo(out var info) || c.Wave(info.SampleId) is not { } wave) { Centred(f, "NO SAMPLE", 24, Widgets.Mark); }
        else
        {
            double start = c.P.N("Sample Start"), end = Math.Max(start, c.P.N("Sample End", 1)), at = c.Track.SamplerPlayPosition;
            double gain = Math.Pow(10, Math.Clamp(c.P.Db("Sample Gain"), -40, 24) / 20) * c.P.N("Out Volume", 1);
            f.HLine(0, 127, mid, Widgets.Grid, dotted: true);
            SampleWave(f, wave, 0, 127, mid, half, u => (u < start || u > end ? Widgets.Grid : at >= 0 && u <= at ? Widgets.Hot : Widgets.Mid, gain));
            if (at >= 0) f.VLine(at * 127, L, 37, Widgets.Hot);
        }
        foreach (string edge in new[] { "Sample Start", "Sample End" }) f.VLine(c.P.N(edge) * 127, L, 37, c.IsTurning(edge) ? Widgets.Hot : Widgets.Mark);
        // The loop lies under the wave; the crossfade slopes its end.
        bool loops = c.P.N("Loop Mode") > 0.01;
        double from = c.P.N("Loop Start") * 127, to = Math.Max(from, c.P.N("Loop End", 1) * 127), fade = c.P.N("Loop Crossfade") * 24;
        int level = Turns(c, "Loop Start", "Loop End", "Loop Crossfade") ? Widgets.Hot : loops ? Widgets.Mark : Widgets.Dim - 1;
        f.VLine(from, 39, B, level);
        f.HLine(from, to, B, level);
        f.Line(to, B, to - fade, 39, level);
        if (Turns(c, "Out Volume", "Sample Gain", "Pitch Detune")) f.HLine(c.P.N("Pitch Detune") * 127, 63.5, 38, c.IsTurning("Pitch Detune") ? Widgets.Hot : Widgets.Dim);
    }

    /// <summary>A resonator's partials as the engine rings them: low ones at the bottom, each as long as
    /// it sounds and as bright as it is struck.</summary>
    private static void Partials(DisplayContext c, LedFrame f, int bank, int level)
    {
        int n = c.Scope(out var data);
        var partials = PhysicalModel.Bank(data.AsSpan(0, n), bank);
        double loudest = partials.Length > 0 ? Math.Max(1e-9, partials.Max(p => p.Amp)) : 1;
        foreach (var (ratio, amp, tau) in partials)
        {
            double db = Db(amp / loudest);
            if (db < -48 || ratio <= 0) continue;
            double y = B - Math.Log2(Math.Max(1, ratio)) / 5 * (B - L);
            if (y >= L) f.HLine(0, 4 + 82 * Math.Clamp(Math.Log10(1 + tau * 100) / 3.3, 0, 1), y, Math.Max(2, (int)Math.Round(level * (1 + db / 56))));
        }
    }

    private static void Pendulum(DisplayContext c, LedFrame f)
    {
        c.State.Pendulum ??= new PendulumModel.Snapshot();
        int n = c.Scope(out var data);
        PendulumModel.Parse(data.AsSpan(0, n), c.State.Pendulum);
        int balls = Math.Clamp((int)c.P.Num("Balls Count", 4), 1, PendulumModel.MaxBalls);
        double pitch = Math.Min(8, (B - L + 1) / (double)balls), rate = c.P.Num("Motion Rate"), spread = c.P.N("Spread Rate");
        f.VLine(0, L, B, Widgets.Dim);
        f.VLine(86, L, B, Widgets.Dim);
        for (int i = 0; i < balls; i++)
        {
            var ball = c.State.Pendulum.BallState[i];
            double x = 2 + Math.Clamp(ball.Pos, 0, 1) * 82, y = L + 1 + (i + 0.5) * pitch;
            // Its tail is as long as it is fast: the rate, and the share the spread gives it.
            double tail = Math.Min(40, 3 + Math.Abs(rate) * 8 * (1 + spread * i / balls));
            // At rest it lies ahead: how far the ball will come.
            int back = c.State.Pendulum.Playing && ball.Dir != 0 ? Math.Sign(ball.Dir) : -1;
            f.Line(x, y, Math.Clamp(x - back * tail, 1, 85), y, Lit(c, "Motion Rate", "Spread Rate") / 2);
            f.Rect(x - 1, y - 1, 2, Math.Min(3, pitch - 1), ball.Since is >= 0 and < 0.15 && c.State.Pendulum.Playing ? Widgets.Hot : Lit(c, "Balls Count"));
        }
        Side(c, f, 92, ("TONE", "Voice Tone"), ("BRIGHT", "Voice Bright"), ("FM", "Voice FM"), ("DECAY", "Voice Decay"), ("VOLUME", "Volume"));
    }

    // Where each operator of an algorithm goes: another operator, or 4 for the output (Operator.h).
    private static readonly int[][] AlgorithmTargets =
    [
        [1, 2, 3, 4], [2, 2, 3, 4], [1, 3, 3, 4], [1, 3, 4, 4], [3, 3, 3, 4], [1, 4, 3, 4], [3, 4, 4, 4], [1, 2, 4, 4], [4, 3, 4, 4], [2, 4, 4, 4], [4, 4, 4, 4],
    ];

    /// <summary>Operator's four operators as the algorithm wires them: what sounds at the bottom, what
    /// modulates above it, with the FM depth as a bar beside it; the hook on A is its feedback.</summary>
    private static void Algorithm(DisplayContext c, LedFrame f, int algorithm)
    {
        var target = AlgorithmTargets[Math.Clamp(algorithm, 0, AlgorithmTargets.Length - 1)];
        var place = new (int Col, int Row)[4];
        var taken = new HashSet<(int, int)>();
        for (int op = 3; op >= 0; op--)
        {
            int row = target[op] < 4 ? place[target[op]].Row + 1 : 0, col = target[op] < 4 ? place[target[op]].Col : 0;
            while (!taken.Add((col, row))) col++;
            place[op] = (col, row);
        }
        (int X, int Y) At(int op) => (3 + place[op].Col * 11, B - 7 - place[op].Row * 9);
        double fm = c.P.N("FM Depth"), feedback = c.P.N("Feedback");
        int box = Lit(c, "Algorithm");
        for (int op = 0; op < 4; op++)
        {
            var (x, y) = At(op);
            f.Box(x, y, 8, 8, target[op] == 4 ? box : Widgets.Mid);
            f.Text(((char)('A' + op)).ToString(), x + 3, y + 1, box, overwrite: true);
            if (target[op] >= 4) continue;
            var (tx, ty) = At(target[op]);
            f.Line(x + 3, y + 8, tx + 3, ty - 1, Widgets.Mid);
            f.VLine(x + 9, y, y + 7, Widgets.Grid);
            if (fm > 0.01) f.VLine(x + 9, y + 7 - fm * 7, y + 7, Lit(c, "FM Depth"));
        }
        var (ax, ay) = At(0);
        if (feedback > 0.01) f.Box(ax - 3, ay + 1, 4, 1 + (int)Math.Round(feedback * 6), Lit(c, "Feedback"));
    }

    private static void Grain(DisplayContext c, LedFrame f)
    {
        const int right = 86, mid = 22, half = 12;
        double at = c.P.N("Position"), spray = c.P.N("Spray"), size = c.P.N("Grain Size");
        if (c.Track.TryGetGrainInfo(out var info) && c.Wave(info.SampleId) is { } wave)
        {
            double mix = c.P.N("Dry/Wet", 1);
            f.HLine(0, right, mid, Widgets.Grid, dotted: true);
            SampleWave(f, wave, 0, right, mid, half, u => (Math.Abs(u - at) <= spray / 2 + 0.01 ? Widgets.Mid : Widgets.Live, 0.25 + 0.75 * mix));
        }
        else Centred(f, "NO SAMPLE", mid - 2, Widgets.Mark, 0, right);
        f.VLine(at * right, L, 35, Lit(c, "Position"));
        // Below: how far the grains scatter, and how long one is.
        f.HLine(Math.Max(0, (at - spray / 2) * right), Math.Min(right, (at + spray / 2) * right), 38, Lit(c, "Spray"));
        f.Rect(0, 41, 2 + size * (right - 2), 3, Lit(c, "Grain Size"));
        int n = c.Scope(out var s);
        for (int i = 0, count = n > 1 ? (int)s[1] : 0; i < count && 4 + i * 3 < n; i++)
        {
            double level = Math.Clamp(s[4 + i * 3], 0, 1);
            if (level > 0.01) f.VLine(Math.Clamp(s[2 + i * 3], 0, 1) * right, mid - 2 - level * 9, mid + 2 + level * 9, Widgets.Mark + (int)Math.Round(level * 5));
        }
        Side(c, f, 94, ("DENSITY", "Density"), ("SCAN", "Scan"), ("FILTER", "Filter Freq"), ("RESO", "Filter Reso"), ("MIX", "Dry/Wet"));
    }

    private static readonly string[] DrumLabels = ["KICK", "SNARE", "CLAP", "RIM", "CLOSED", "OPEN", "TOM", "PERC"];

    /// <summary>One value per drum; a drum's name lights while it sounds.</summary>
    private static void Drums(DisplayContext c, LedFrame f)
    {
        Values(c, f, DrumLabels);
        DrumNames(c, f, 20);
    }

    private static void DrumNames(DisplayContext c, LedFrame f, int rowPitch)
    {
        c.Track.ReadSoundingNotes(out ulong low, out _);
        for (int i = 0; i < DrumLabels.Length; i++)
            f.Text(DrumLabels[i], i % 4 * 32 + 1, i < 4 ? L : L + rowPitch, (low >> RhythmModel.MidiNotes[i] & 1) != 0 || i == c.Turning ? Widgets.Hot : Widgets.Mid);
    }

    private static void Ring(LedFrame f, double cx, double cy, double r, double x0, double x1, int level)
    {
        for (int a = 0; a < 44; a++)
        {
            double x = cx + Math.Cos(a / 7.0) * r, y = cy + Math.Sin(a / 7.0) * r;
            if (x >= x0 && x <= x1 && y > L && y < B) f.Dot(x, y, level);
        }
    }
}
