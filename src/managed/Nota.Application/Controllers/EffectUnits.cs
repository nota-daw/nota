// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The built-in audio and MIDI effects' parameters in the units their device cards show (specs/163
// FR-003). Some effects report real units (−60..0, 20..20000), others 0..1; a map gets the
// normalized value either way, and <c>raw</c> is the value in the engine's own range.

using Nota.Engine;
using static Nota.Application.Controllers.Units;

namespace Nota.Application.Controllers;

public static class EffectUnits
{
    /// <summary>An audio effect parameter's reading, or null when it has no unit of its own.</summary>
    public static Reading? Read(DeviceChain devices, int device, int param, double norm)
    {
        float lo = devices.GetAudioEffectParameterMin(device, param), hi = devices.GetAudioEffectParameterMax(device, param);
        double At(string name)
        {
            int n = devices.GetAudioEffectParameterCount(device);
            for (int i = 0; i < n; i++)
                if (devices.GetAudioEffectParameterName(device, i) == name)
                {
                    float a = devices.GetAudioEffectParameterMin(device, i), b = devices.GetAudioEffectParameterMax(device, i);
                    return b > a ? (devices.GetAudioEffectParameter(device, i) - a) / (b - a) : 0;
                }
            return 0;
        }
        return Audio(devices.GetAudioEffectBuiltinKind(device), devices.GetAudioEffectParameterName(device, param), norm, lo + norm * (hi - lo), At);
    }

    /// <summary>A MIDI effect parameter's reading, or null.</summary>
    public static Reading? ReadMidi(DeviceChain devices, int device, int param, double norm)
    {
        float lo = devices.GetMidiEffectParameterMin(device, param), hi = devices.GetMidiEffectParameterMax(device, param);
        return Midi(devices.GetMidiEffectKind(device), devices.GetMidiEffectParameterName(device, param), lo + norm * (hi - lo));
    }

    public static Reading? Audio(int kind, string name, double v, double raw, Func<string, double> get) => kind switch
    {
        0 or 13 => Eq(name, raw),
        1 => Compressor(name, raw),
        2 => Reverb(name, v),
        3 => Delay(name, v, get),
        4 => Utility(name, raw),
        6 => Valve(name, v, raw),
        7 => AutoFilter(name, v, get),
        8 => Vintage(name, v, get),
        9 => Orbit(name, v, get),
        10 => AutoShift(name, v),
        11 => BeatRepeat(name, v),
        12 => Crush(name, v),
        14 => Ceiling(name, raw),
        15 => Strata(name, raw),
        16 => Eq3(name, v, get),
        17 => Forge(name, v, get),
        18 => Leveler(name, v),
        19 => Shutter(name, v, get),
        20 => Chamber(name, v, get),
        21 => Prism(name, v),
        22 => Lens(name, v),
        23 => Flanger(name, v, get),
        24 => Phaser(name, v, get),
        25 => Chorus(name, v, get),
        26 => Vocoder(name, v),
        27 => Color(name, v),
        29 => Fusion(name, v),
        30 => Shifter(name, v),
        31 => Transient(name, raw),
        _ => null,
    };

    // Off at the bottom (or top) of a cut's travel.
    private static Reading Cut(double hz, bool off) => off ? new(hz, UnitKind.Hz, "off") : Hz(hz);
    private static Reading DryLevel(double v) => Gain(2 * v * v);

    // ---- raw ranges --------------------------------------------------------------------------------

    public static readonly string[] EqTypes = { "HP", "LS", "bell", "notch", "HS", "LP", "BP", "tilt", "flat tilt", "AP" };

    // "3 Freq", "3 Gain": the band number is the first word.
    private static Reading? Eq(string name, double raw) => name[(name.IndexOf(' ') + 1)..] switch
    {
        "Freq" => Hz(raw),
        "Gain" or "Rng" => Level(raw, signed: true),
        "Thr" or "Knee" => Level(raw),
        "Q" => Num(raw, "0.00"),
        "Atk" or "Rel" => Sec(raw / 1000),
        _ => name == "Output" ? Level(raw, signed: true) : null,
    };

    private static Reading? Compressor(string name, double raw) => name switch
    {
        "Thresh" or "Knee" or "Range" => Level(raw),
        "Makeup" or "SC Gain" => Level(raw, signed: true),
        "Ratio" => Num(raw, "0.0", ":1"),
        "Attack" or "Release" or "Hold" or "Lookahead" => Sec(raw / 1000),
        "Mix" => Pct(raw / 100),
        "SC HP" or "SC LP" => Hz(raw),
        "SC Q" => Num(raw, "0.00"),
        _ => null,
    };

    private static readonly string[] MonoSlopes = { "6 dB", "12 dB", "24 dB" };

    private static Reading? Utility(string name, double raw) => name switch
    {
        "Gain" => Level(raw, signed: true),
        "Balance" => PanOf((raw + 1) / 2),
        "Width" => Pct(raw / 100),
        "Mono Freq" => Hz(raw),
        "Mono Slope" => Pick(raw / 2, MonoSlopes),
        "TP Ceiling" => Level(raw),
        _ => null,
    };

    private static Reading? Ceiling(string name, double raw) => name switch
    {
        "Ceiling" => Level(raw),
        "Gain" => Level(raw, signed: true),
        "Release" or "Lookahead" => Sec(raw / 1000),
        "SC HP" => Hz(raw),
        "StereoLink" => Pct(raw / 100),
        _ => null,
    };

    private static Reading? Strata(string name, double raw) => name switch
    {
        "Feedback" => Pct(raw / 100),
        "InputGain" => Level(raw, signed: true),
        "Speed" => Num(raw, "0.00", "×"),
        _ => null,
    };

    private static Reading? Transient(string name, double raw) => name switch
    {
        "Attack" or "Sustain" => new(raw / 100, UnitKind.Percent, Signed(raw, "0", "%")),
        "Speed" or "Release" or "Rise" => Sec(raw / 1000),
        "Split" or "Key HP" => Hz(raw),
        "Gain" => Level(raw, signed: true),
        "Dry/Wet" => Pct(raw / 100),
        _ => null,
    };

    // ---- 0..1 ----------------------------------------------------------------------------------------

    private static readonly string[] ReverbAlgos = { "hall", "room", "plate", "chamber" };

    private static Reading? Reverb(string name, double v) => name switch
    {
        "Decay" => Sec(Exp(v, 0.2, 12)),
        "Pre-Delay" => Sec(v * 0.2),
        "Low Cut" => Cut(Exp(v, 20, 1000), v <= 0.001),
        "High Cut" => Cut(Exp(v, 1000, 20000), v >= 0.999),
        "Mod Rate" => Hz(Exp(v, 0.05, 5)),
        "Width" => Pct(2 * v),
        "Dry Level" => DryLevel(v),
        "Output" => Gain(2 * v),
        "Algorithm" => Pick(v, ReverbAlgos),
        _ => null,
    };

    public static readonly string[] DelayDivisions = { "1/16", "1/8T", "1/8", "1/8.", "1/4T", "1/4", "1/4.", "1/2" };

    /// <summary>The Delay's free time.</summary>
    public static double DelaySeconds(double v) => Math.Max(0.001, 2 * v);

    private static Reading? Delay(string name, double v, Func<string, double> get)
    {
        bool sync = get("Sync") >= 0.5;
        return name switch
        {
            "Time L" => sync ? Pick(get("Div L"), DelayDivisions) : Sec(DelaySeconds(v)),
            "Time R" => sync ? Pick(get("Div R"), DelayDivisions) : Sec(DelaySeconds(v)),
            "Div L" => sync ? Pick(v, DelayDivisions) : Sec(DelaySeconds(get("Time L"))),
            "Div R" => sync ? Pick(v, DelayDivisions) : Sec(DelaySeconds(get("Time R"))),
            "Low Cut" => Cut(Exp(v, 20, 2000), v <= 0.001),
            "High Cut" => Cut(Exp(v, 200, 20000), v >= 0.999),
            "Wow Rate" => Hz(Exp(v, 0.05, 8)),
            "Spread" => Sec(v * 0.05),
            "Width" => Pct(2 * v),
            "Dry Level" => DryLevel(v),
            "Output" => Gain(2 * v),
            _ => null,
        };
    }

    private static readonly string[] ValveModels = { "clean", "boost", "blues", "rock", "lead", "heavy", "bass" };

    private static Reading? Valve(string name, double v, double raw) => name switch
    {
        "Gain" or "Bass" or "Middle" or "Treble" or "Presence" => Num(raw, "0.0"),
        "Output" => Level((raw - 5) / 5 * 12, signed: true),
        "Gate" => v <= 0.001 ? new(-120, UnitKind.Db, "off") : new(-(75 - v * 55), UnitKind.Db, Str(-(75 - v * 55), "0") + " dB"),
        "Mid Freq" => Hz(Exp(v, 200, 2000)),
        "Mic Distance" => Num(Exp(v, 1, 30), "0.#", " cm"),
        "Mic Position" => Word(v >= 0.5 ? "edge" : "cap", v >= 0.5 ? 1 : 0),
        "Low Cut" => Cut(Exp(v, 20, 300), v <= 0.005),
        "High Cut" => Cut(Exp(v, 2000, 20000), v >= 0.995),
        "Model" => Pick(v, ValveModels),
        _ => null,
    };

    private static readonly string[] SlowDiv = { "2/1", "1/1", "1/2", "1/4", "1/8", "1/16", "1/32", "1/64" };

    private static Reading? AutoFilter(string name, double v, Func<string, double> get) => name switch
    {
        "Freq" => Hz(Exp(v, 30, 18000)),
        "Env Amt" => Bi(v),
        "Env Attack" => Sec(Exp(v, 0.0001, 0.5)),
        "Env Release" => Sec(Exp(v, 0.001, 2)),
        "LFO Rate" => get("LFO Sync") >= 0.5 ? Pick(v, SlowDiv) : Hz(Exp(v, 0.01, 40)),
        "LFO Offset" => Deg(v * 360),
        "Mod Smooth" => SecOrOff(v, 0.12 * v * v),
        "Drive" when v <= 0.001 => new(0, UnitKind.Percent, "off"),
        "Gain" => Level((v - 0.5) * 48, signed: true),
        _ => null,
    };

    private static readonly string[] WowDiv = { "4 bars", "2 bars", "1 bar", "1/2", "1/4", "1/8" };
    private static readonly string[] VintageModes = { "vinyl", "cassette", "reel", "VHS", "tube", "analog" };

    private static Reading? Vintage(string name, double v, Func<string, double> get) => name switch
    {
        "Tone" => SignedNum((v - 0.5) * 10, "0.0"),
        "Tone Low" or "Tone High" or "Output" => Level((v - 0.5) * 24, signed: true),
        "Wow Rate" => get("Wow Sync") >= 0.5 ? Pick(v, WowDiv) : Hz(Exp(v, 0.1, 4)),
        "Flutter Rate" => Hz(Exp(v, 2, 20)),
        "Mode" => Pick(v, VintageModes),
        _ => null,
    };

    private static readonly string[] OrbitDiv = { "4/1", "2/1", "1/1", "1/2D", "1/2", "1/2T", "1/4D", "1/4", "1/4T", "1/8D", "1/8", "1/8T", "1/16D", "1/16", "1/16T", "1/32" };

    private static Reading? Orbit(string name, double v, Func<string, double> get) => name switch
    {
        "Rate" => get("Sync") >= 0.5 ? Pick(get("Division"), OrbitDiv) : Hz(Exp(v, 0.01, 40)),
        "Division" => get("Sync") >= 0.5 ? Pick(v, OrbitDiv) : Hz(Exp(get("Rate"), 0.01, 40)),
        "Phase" => Deg(v * 360),
        _ => null,
    };

    private static Reading? AutoShift(string name, double v) => name switch
    {
        "Speed" => Sec(Exp(v, 0.002, 0.3)),
        "Shift" => St(Math.Round((v - 0.5) * 24)),
        "Fine" => Ct((v - 0.5) * 200),
        "Formant" => OnOff(v),
        "Formant Shift" => Bi(v),
        _ => null,
    };

    private static readonly string[] Intervals = { "1/8", "1/4", "1/2", "1 bar", "2 bars", "4 bars" };
    private static readonly string[] Grids = { "1/4", "1/8", "1/16", "1/32", "1/8T", "1/16T" };

    private static Reading? BeatRepeat(string name, double v) => name switch
    {
        "Interval" => Pick(v, Intervals),
        "Grid" => Pick(v, Grids),
        "Offset" => Num(Math.Round(v * 16) % 16, "0", "/16"),
        "Gate" => Num(Math.Round(v * 16), "0", "/16"),
        "Variation" => Math.Round(v * 6) < 1 ? Word("off") : Num(Math.Round(v * 6)),
        "Pitch" => St((v - 0.5) * 24, "0.#"),
        "Pitch Decay" => new(-v * 6, UnitKind.Semitones, Signed(-v * 6, "0.0", "st")),
        "Volume" => Level((v - 0.5) * 24, signed: true),
        "Filter Freq" => Hz(Exp(v, 50, 18000)),
        "Filter Width" => new(0.5 + 3 * v, UnitKind.Octaves, Str(0.5 + 3 * v, "0.0") + " oct"),
        _ => null,
    };

    private static Reading? Crush(string name, double v) => name switch
    {
        "Bits" => Num(1 + 23 * v, "0.0"),
        "Rate" => Hz(500 * Math.Pow(48000 * 0.48 / 500, v)),
        "Drive" => Level(-12 + v * 36, signed: true),
        "Post Filter" => Hz(200 * Math.Pow(100, v)),
        "Output" => Level((v - 0.5) * 24, signed: true),
        _ => null,
    };

    /// <summary>EQ-3's band gain: Isolator (−24..+6) or the ±15 dB shelf range.</summary>
    public static double Eq3Db(double v, bool isolator) => isolator ? -24 + 30 * v : (v - 0.5) * 30;

    private static Reading? Eq3(string name, double v, Func<string, double> get) => name switch
    {
        "Low" or "Mid" or "High" => get(name + " Kill") >= 0.5 ? new(-120, UnitKind.Db, "kill") : Level(Eq3Db(v, get("Range") >= 0.5), signed: true),
        "Low Freq" => Hz(Exp(v, 50, 2000)),
        "High Freq" => Hz(Exp(v, 500, 18000)),
        "Gain" => Level((v - 0.5) * 48, signed: true),
        _ => null,
    };

    private static Reading? Forge(string name, double v, Func<string, double> get) => name switch
    {
        "Amount" => Level(v * 30, signed: true),
        "Tone" or "S1 Out" or "S2 Out" or "S3 Out" => Level((v - 0.5) * 24, signed: true),
        "Output" => Level((v - 0.5) * 48, signed: true),
        "Bias" => Bi(v),
        "Width" => Pct(2 * v),
        "LFO Rate" => get("LFO Sync") >= 0.5 ? Pick(v, SlowDiv) : Hz(Exp(v, 0.05, 20)),
        _ => null,
    };

    private static Reading? Leveler(string name, double v) => name switch
    {
        "Target" => new(-36 + 36 * v, UnitKind.Db, Str(-36 + 36 * v, "0.0") + " LUFS"),
        "Trim" => Level((v - 0.5) * 24, signed: true),
        "Max Gain" => new(24 * v, UnitKind.Db, Str(24 * v, "0") + " dB"),
        "Ceiling" => Level(-6 + 6 * v),
        "Window" => Sec(Exp(v, 0.4, 10)),
        _ => null,
    };

    private static readonly string[] PatternBars = { "1/4", "1/2", "1 bar", "2 bars", "4 bars" };
    private static readonly double[] PatternHz = { 4, 2, 1, 0.5, 0.25 };
    private static readonly double[] LookaheadMs = { 0, 1, 5 };

    private static Reading? Shutter(string name, double v, Func<string, double> get) => name switch
    {
        "Threshold" => Level(-70 + 70 * v),
        "Return" => Level(24 * v),
        "Attack" => Sec(Exp(v, 0.00001, 0.1)),
        "Hold" => Sec(Exp(v, 0.0001, 0.5)),
        "Release" => Sec(Exp(v, 0.001, 2)),
        "Floor" => v <= 0.001 ? Level(double.NegativeInfinity) : Level(-70 + 70 * v),
        "Lookahead" => Sec(LookaheadMs[Index(v, 3)] / 1000),
        "Det HP" => Hz(Exp(v, 20, 2000)),
        "Det LP" => Hz(Exp(v, 200, 20000)),
        "Pattern Rate" => get("Pattern Sync") >= 0.5 ? Pick(v, PatternBars) : Hz(PatternHz[Index(v, 5)]),
        "Pattern Swing" => Pct(0.75 * v),
        _ => null,
    };

    private static readonly string[] PreDiv = { "1/64", "1/32T", "1/32", "1/16T", "1/16", "1/8T", "1/16.", "1/8", "1/4T", "1/8.", "1/4", "1/4.", "1/2" };

    private static Reading? Chamber(string name, double v, Func<string, double> get) => name switch
    {
        "Blend" => new(v, UnitKind.Percent, Str((1 - v) * 100, "0") + ":" + Str(v * 100, "0")),
        "Algo Decay" => Sec(Exp(v, 0.2, 20)),
        "Algo Size" => Pct(Exp(v, 0.4, 2.5)),
        "IR Size" => Pct(Exp(v, 0.5, 2)),
        "Algo Predelay" => get("Algo Sync") >= 0.5 ? Pick(v, PreDiv) : Sec(0.5 * v * v),
        "Conv Predelay" => get("Conv Sync") >= 0.5 ? Pick(v, PreDiv) : Sec(0.5 * v * v),
        "Mod Rate" => Hz(Exp(v, 0.05, 8)),
        "EQ Low Cut" => Cut(Exp(v, 20, 2000), v <= 0.001),
        "EQ High Cut" => Cut(Exp(v, 1000, 20000), v >= 0.999),
        "Duck Amount" => Level(24 * v),
        "Width" => Pct(2 * v),
        _ => null,
    };

    /// <summary>Prism's ratio above the threshold: 1:1 … ∞:1.</summary>
    private static string PrismRatio(double v) => v >= 0.999 ? "∞:1" : Str(1 / (1 - v), v < 0.9 ? "0.0" : "0") + ":1";

    private static Reading? Prism(string name, double v) => name switch
    {
        "Crossover Low" or "Crossover High" => Hz(20 * Math.Pow(1000, v)),
        "Output" or "Low Gain" or "Mid Gain" or "High Gain" => Level((v - 0.5) * 48, signed: true),
        _ when name.EndsWith("Above Thresh", StringComparison.Ordinal) => Level(-60 + 60 * v),
        _ when name.EndsWith("Below Thresh", StringComparison.Ordinal) => Level(-80 + 80 * v),
        _ when name.EndsWith("Above Ratio", StringComparison.Ordinal) => new(v, UnitKind.Percent, PrismRatio(v)),
        _ => null,
    };

    private static readonly string[] WaterfallSpeed = { "4 s", "12 s", "60 s" };

    private static Reading? Lens(string name, double v) => name switch
    {
        "Spectrum Tilt" => Level(9 * v),
        "Scale Top" => new(24 - 60 * v, UnitKind.Db, Str(24 - 60 * v, "0") + " dB"),
        "Scale Range" => new(30 + 90 * v, UnitKind.Db, Str(30 + 90 * v, "0") + " dB"),
        "Scope Time/Div" => Sec(Exp(v, 0.00002, 0.02)),
        "Scope Volt/Div" => Num(Exp(v, 0.02, 2), "0.00"),
        "Waterfall Gain" => Level(-24 + 48 * v, signed: true),
        "Waterfall Speed" => Pick(v, WaterfallSpeed),
        _ => null,
    };

    private static readonly string[] FlangerDiv = { "2/1", "1/1", "1/2", "1/4D", "1/4", "1/4T", "1/8", "1/8T", "1/16" };
    private static readonly string[] PhaserDiv = { "4/1", "2/1", "1/1", "1/2", "1/4D", "1/4", "1/4T", "1/8", "1/16" };
    private static readonly string[] ChorusDiv = { "4/1", "2/1", "1/1", "1/2", "1/4", "1/4T", "1/8", "1/8T", "1/16" };
    private static readonly int[] PhaserStages = { 2, 4, 6, 8, 12 };

    /// <summary>How many stages the Phaser runs.</summary>
    public static int PhaserStagesOf(double v) => PhaserStages[Index(v, PhaserStages.Length)];

    private static Reading ModRate(double v, Func<string, double> get, string[] div)
        => get("Sync") >= 0.5 ? Pick(get("Division"), div) : Hz(0.02 * Math.Pow(400, v));

    private static Reading ModDivision(double v, Func<string, double> get, string[] div)
        => get("Sync") >= 0.5 ? Pick(v, div) : Hz(0.02 * Math.Pow(400, get("Rate")));

    private static Reading FeedbackOf(double v, double max) => new((v - 0.5) * 2 * max, UnitKind.Percent, Signed((v - 0.5) * 200 * max, "0", "%"));

    private static Reading? Flanger(string name, double v, Func<string, double> get) => name switch
    {
        "Rate" => ModRate(v, get, FlangerDiv),
        "Division" => ModDivision(v, get, FlangerDiv),
        "Delay" => Sec(0.0001 * Math.Pow(80, v)),
        "Feedback" => FeedbackOf(v, 0.95),
        "Stereo" => Deg(v * 180),
        _ => null,
    };

    private static Reading? Phaser(string name, double v, Func<string, double> get) => name switch
    {
        "Rate" => ModRate(v, get, PhaserDiv),
        "Division" => ModDivision(v, get, PhaserDiv),
        "Center" => Hz(50 * Math.Pow(100, v)),
        "Depth" => new(3 * v, UnitKind.Octaves, "±" + Str(3 * v, "0.0") + " oct"),
        "Feedback" => FeedbackOf(v, 0.95),
        "Stereo" => Deg(v * 180),
        "Stages" => Num(PhaserStagesOf(v)),
        _ => null,
    };

    private static Reading? Chorus(string name, double v, Func<string, double> get) => name switch
    {
        "Rate" => ModRate(v, get, ChorusDiv),
        "Division" => ModDivision(v, get, ChorusDiv),
        "Offset" => Deg(v * 180),
        "HPF" => Cut(20 * Math.Pow(100, v), v < 0.01),
        "Feedback" => FeedbackOf(v, 0.9),
        "Width" => Pct(2 * v),
        _ => null,
    };

    private static readonly string[] Carriers = { "saw", "noise", "track" };

    private static Reading? Vocoder(string name, double v) => name switch
    {
        "Bands" => Num(8 + Math.Round(24 * v)),
        "Low" => Hz(Exp(v, 20, 1000)),
        "High" => Hz(Exp(v, 2000, 20000)),
        "Q" => Num(1 + 9 * v, "0.0"),
        "Formant" => St(Math.Round((v - 0.5) * 24)),
        "Attack" => Sec(Exp(v, 0.0005, 0.1)),
        "Release" => Sec(Exp(v, 0.005, 1)),
        "Mod gain" or "Gain" => Level((v - 0.5) * 48, signed: true),
        "Tilt" => Level((v - 0.5) * 24, signed: true),
        "Pitch" => new(12 + Math.Round(v * 84), UnitKind.Word, Note(12 + (int)Math.Round(v * 84))),
        "Carrier" => Pick(v, Carriers),
        _ => null,
    };

    private static Reading? Color(string name, double v) => name switch
    {
        "Decay" => Sec(0.02 * Math.Pow(50, v)),
        "Low" => Hz(Exp(v, 40, 2000)),
        "High" => Hz(Exp(v, 1000, 20000)),
        "Output" => Level(v * 36 - 24, signed: true),
        "Gate threshold" => Level(v * 80 - 80),
        "Pre" or "Post" => Ct((v - 0.5) * 200),
        "Mute low" or "Mute high" => OnOff(v),
        _ => null,
    };

    private static Reading FusionLevel(double v) => v <= 0.001 ? Level(double.NegativeInfinity) : Level(v * 72 - 60);

    private static Reading? Fusion(string name, double v) => name switch
    {
        "A gain" or "AUX gain" or "Output" => Level((v - 0.5) * 48, signed: true),
        "Formant shift" => St((v - 0.5) * 48, "0.0"),
        "Bleed release" => Sec(Exp(v, 0.01, 1)),
        "Transient length" => Sec(Exp(v, 0.002, 0.08)),
        "Transient amount" => Pct(2 * v),
        "Morph level" or "Input A level" or "AUX level" => FusionLevel(v),
        "Limiter" => OnOff(v),
        _ when name.EndsWith("low cut", StringComparison.Ordinal) => Cut(Exp(v, 20, 2000), v <= 0.005),
        _ when name.EndsWith("high cut", StringComparison.Ordinal) => Cut(Exp(v, 200, 20000), v >= 0.995),
        _ => null,
    };

    private static readonly string[] ShifterModes = { "pitch", "freq", "ring" };
    private static readonly string[] ShifterDiv = { "1/32", "1/16T", "1/16", "1/8T", "3/32", "1/8", "1/4", "3/8", "1/2", "5/8", "3/4", "7/8", "1/1" };

    private static Reading SignedHz(double hz) => new(hz, UnitKind.Hz, (hz > 0.005 ? "+" : hz < -0.005 ? Minus : "") + Hertz(Math.Abs(hz)));

    private static Reading? Shifter(string name, double v)
    {
        double s = 2 * v - 1;
        return name switch
        {
            "Mode" => Pick(v, ShifterModes),
            "Coarse" => St(Math.Round(24 * s)),
            "Fine" => Ct(100 * s),
            "Frequency" or "Env Hz" => SignedHz(10000 * s * Math.Abs(s)),
            "Fine Hz" => SignedHz(10 * s),
            "Wide" or "Delay" or "Delay sync" or "Drive" or "Sync" or "MIDI" or "Envelope" or "Spin mode" => OnOff(v),
            "Window" => Sec((10 + 100 * v) / 1000),
            "Time" => Sec(Math.Pow(2000, v) / 1000),
            "Division" or "Beat" => Pick(v, ShifterDiv),
            "Feedback" => Pct(0.98 * v),
            "Tone" => Hz(100 * Math.Pow(220, v)),
            "Rate" => Hz(0.01 * Math.Pow(4000, v)),
            "LFO amount" => new(24 * v, UnitKind.Semitones, Str(24 * v, "0.#") + " st"),
            "LFO Hz" => Hz(10000 * v * v),
            "Duty" => Bi(v),
            "Phase" or "Offset" => Deg(v * 360),
            "Spin" => Pct(0.5 * v),
            "Attack" => Sec(0.0001 * Math.Pow(10000, v)),
            "Release" => Sec(0.001 * Math.Pow(10000, v)),
            "Env amount" => St(24 * s, "0.#"),
            "Gain" => Level(30 * v),
            "Glide" => Sec(2 * v * v),
            "PB" => Num(Math.Round(24 * v), "0", " st"),
            _ => null,
        };
    }

    // ---- MIDI effects ----------------------------------------------------------------------------------

    private static readonly string[] ArpRates = { "1/1", "1/2", "1/4", "1/8", "1/8T", "1/16", "1/16T", "1/32" };
    private static readonly string[] Keys = { "C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B" };
    private static readonly string[] Scales = { "major", "minor", "harm min", "dorian", "phryg", "lydian", "mixolyd", "penta", "penta min", "chromatic", "custom" };
    private static readonly string[] Spreads = { "gauss", "even", "walk" };

    private static Reading At(double raw, string[] names) => Word(names[Math.Clamp((int)Math.Round(raw), 0, names.Length - 1)], Math.Round(raw));

    public static Reading? Midi(int kind, string name, double raw) => (kind, name) switch
    {
        (0, "Rate") => At(raw, ArpRates),
        (0, "FreeRate") => Hz(raw),
        (0, "Swing") => Pct(raw / 2),
        (0, "Octaves") => Num(Math.Round(raw)),
        (0 or 2, "Transpose") => St(Math.Round(raw)),
        (1, "Strum") => Sec(raw / 1000),
        (1, "Spread") => Pct(raw / 100),
        (1, _) when name.StartsWith("Voice", StringComparison.Ordinal) => St(Math.Round(raw)),
        (2, "Root") => At(raw, Keys),
        (2, "Scale") => At(raw, Scales),
        (2, "Range Low" or "Range High") => new(Math.Round(raw), UnitKind.Word, Note((int)Math.Round(raw))),
        (3, "Ms") => Sec(raw / 1000),
        (3, "Percent") => Pct(raw / 100),
        (3, "Vel to Len" or "Key to Len") => new(raw, UnitKind.Percent, Signed(raw * 100, "0", "%")),
        (0 or 3, "Gate") => Pct(raw),
        (4, "Drive") => Num(raw, "0.00", "×"),
        (4, "Fixed" or "Out Low" or "Out High") => Num(Math.Round(raw * 127)),
        (5, "Note Range") => new(raw, UnitKind.Semitones, "±" + Str(Math.Round(raw), "0") + " st"),
        (5, "Dist") => At(raw, Spreads),
        (5, "Rate") => Word(raw >= 0.5 ? "per bar" : "per note", raw >= 0.5 ? 1 : 0),
        _ => null,
    };
}
