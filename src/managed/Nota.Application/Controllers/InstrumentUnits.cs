// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The built-in instruments' parameters in the units their device cards show (specs/163 FR-003).
// The engine takes them as 0..1 and has no text for them; the maps here are the ones the DSP and
// the cards use. A parameter that is not listed is a plain percentage.

using Nota.Application.Instruments;
using Nota.Engine;
using static Nota.Application.Controllers.Units;

namespace Nota.Application.Controllers;

public static class InstrumentUnits
{
    private static readonly string[] LfoDiv = { "free", "1 bar", "1/2", "1/4", "1/8", "1/16", "1/32", "1/64" };
    private static readonly string[] VintageDiv = { "8 bar", "4 bar", "2 bar", "1 bar", "1/2", "1/4.", "1/4", "1/8.", "1/4T", "1/8", "1/8T", "1/16", "1/16T", "1/32" };
    private static readonly string[] SawFirst = { "saw", "square", "tri", "sine" };
    private static readonly string[] SineFirst = { "sine", "tri", "saw", "square" };
    private static readonly string[] SlowShapes = { "sine", "tri", "square", "S&H" };
    private static readonly string[] Slopes = { "12", "24" };

    /// <summary>A parameter's reading, or null when it has no unit of its own.</summary>
    public static Reading? Read(int kind, string id, double v, Func<string, double> get) => kind switch
    {
        0 => Synth(id, v),
        1 => Sampler(id, v, get),
        2 => Physical(id, v),
        5 => Aurora(id, v, get),
        6 => Volt(id, v, get),
        7 => Bass(id, v),
        8 => Pendulum(id, v),
        9 => Operator(id, v),
        10 => Grain(id, v),
        11 => Flux(id, v, get),
        12 => Rhythm(id, v),
        13 => Monolith(id, v),
        14 => Pentad(id, v, get),
        15 => Consort(id, v, get),
        16 => Keys(id, v, get),
        17 => Mosaic(id, v),
        18 => Twin(id, v, get),
        _ => null,
    };

    /// <summary>The reading of an instrument parameter of <paramref name="track"/>.</summary>
    public static Reading? Read(Track track, int paramIndex, double v)
    {
        var d = track.Devices;
        return Read(d.InstrumentKind, d.GetPluginParameterId(-1, paramIndex), v, id =>
        {
            int n = d.GetPluginParameterCount(-1);
            for (int i = 0; i < n; i++) if (d.GetPluginParameterId(-1, i) == id) return d.GetPluginParameter(-1, i);
            return 0;
        });
    }

    public static string? Text(Track track, int paramIndex, double norm) => Read(track, paramIndex, norm)?.Text;

    /// <summary>For a rack pad's instrument, whose other parameters are not needed: they count as 0.</summary>
    public static string? Text(int kind, string id, double norm) => Read(kind, id, norm, _ => 0)?.Text;

    // The parameters most of the synths share, with their own ranges.
    private static Reading? Env(string stage, double v, double a0, double a1, double d0, double d1, double r0, double r1) => stage switch
    {
        "attack" or "a" => Sec(Exp(v, a0, a1)),
        "decay" or "d" => Sec(Exp(v, d0, d1)),
        "release" or "r" => Sec(Exp(v, r0, r1)),
        _ => null,
    };

    // "fattack" → "attack": the filter envelope's stages where they share the amp's ranges.
    private static string Stage(string id) => id.StartsWith("env2", StringComparison.Ordinal) ? id[4..]
        : id is "fattack" or "fdecay" or "frelease" or "aattack" or "adecay" or "arelease" ? id[1..] : id;

    private static Reading Offset(double v, double range, string unit = "st") =>
        unit == "ct" ? Ct((v - 0.5) * range) : St(Math.Round((v - 0.5) * range));

    private static Reading Synth(string id, double v) => id switch
    {
        "cutoff" => Hz(Exp(v, 20, 18000)),
        "resonance" => Num(v, "0.00"),
        "sustain" or "gain" => Gain(v),
        "glide" => v <= 1e-4 ? new(0, UnitKind.Seconds, "0 ms") : Sec(v * v * 2),
        "detune" => Offset(v, 100, "ct"),
        "octave" => SignedNum(Math.Round((v - 0.5) * 4), "0", "oct"),
        "pulsewidth" => Pct(0.05 + 0.9 * v),
        "filenv" => Bi(v),
        "pan" => PanOf(v),
        "wave" => Pick(v, SawFirst),
        "filtype" => Pick(v, SamplerModel.FilterNames),
        _ => Env(id, v, 0.001, 2, 0.002, 2, 0.002, 3) ?? Pct(v),
    };

    private static Reading Volt(string id, double v, Func<string, double> get) => id switch
    {
        "fil1freq" or "fil2freq" => Hz(Exp(v, 20, 18000)),
        "fil1reso" or "fil2reso" => Num(v, "0.00"),
        "fil1type" or "fil2type" => Pick(v, FilterTypes),
        "fil1slope" or "fil2slope" => Pick(v, Slopes),
        "fil1env" or "fil2env" or "fil1lfo" or "fil2lfo" or "fil1key" or "fil2key" => Bi(v),
        "osc1wave" or "osc2wave" => Pick(v, SawFirst),
        "osc1octave" or "osc2octave" => SignedNum(Math.Round((v - 0.5) * 6), "0", "oct"),
        "osc1semi" or "osc2semi" => Offset(v, 24),
        "osc1detune" or "osc2detune" => Offset(v, 100, "ct"),
        "osc1pw" or "osc2pw" => Pct(0.05 + 0.9 * v),
        "osc1phase" or "osc2phase" => v <= 0.001 ? Word("free") : Deg(v * 360),
        "glide" => SecOrOff(v, Exp(v, 0.005, 0.6)),
        "lfo1rate" => SyncedRate(v, get("lfo1sync"), LfoDiv, 0.05, 20),
        "lfo2rate" => SyncedRate(v, get("lfo2sync"), LfoDiv, 0.05, 20),
        "lfo1sync" or "lfo2sync" => Pick(v, LfoDiv),
        "lfo1shape" or "lfo2shape" => Pick(v, SlowShapes),
        "lfo1fade" or "lfo2fade" => SecOrOff(v, Exp(v, 0.01, 5)),
        "vibrate" => Hz(Exp(v, 0.1, 12)),
        "vibamt" => new(v * 50, UnitKind.Cents, Str(v * 50, "0") + " ct"),
        "outpan" or "amp1pan" or "amp2pan" => PanOf(v),
        _ => Env(Stage(id), v, 0.001, 2, 0.002, 4, 0.002, 5) ?? Pct(v),
    };

    private static readonly string[] FilterTypes = { "LP", "HP", "BP", "notch" };

    // Sync there is a division with "free" first; the free rate counts only then.
    private static Reading SyncedRate(double v, double sync, string[] names, double lo, double hi)
        => Index(sync, names.Length) > 0 ? Pick(sync, names) : Hz(Exp(v, lo, hi));

    private static Reading Bass(string id, double v) => id switch
    {
        "filfreq" => Hz(Exp(v, 30, 18000)),
        "filenv" or "fillfo" => Bi(v),
        "filtype" => Pick(v, FilterTypes),
        "filslope" => Pick(v, Slopes),
        "lforate" => Hz(Exp(v, 0.05, 30)),
        "lfopitch" => St((v - 0.5) * 24, "0.0"),
        "glide" => SecOrOff(v, Exp(v, 0.005, 0.6)),
        "oscpw" => Pct(0.05 + 0.9 * v),
        "oscoctave" or "suboctave" => SignedNum(Math.Round((v - 0.5) * 4), "0", "oct"),
        "oscsemi" => Offset(v, 24),
        "outpan" => PanOf(v),
        _ => Env(Stage(id), v, 0.001, 2, 0.002, 4, 0.002, 5) ?? Pct(v),
    };

    private static readonly string[] AuroraFilters = { "LP", "HP", "BP", "notch", "morph" };

    private static Reading Aurora(string id, double v, Func<string, double> get) => id switch
    {
        "cutoff" or "fil2freq" => Hz(Exp(v, 20, 18000)),
        "resonance" or "fil2reso" => Num(v, "0.00"),
        "fil1type" or "fil2type" => Pick(v, AuroraFilters),
        "fil1slope" or "fil2slope" => Pick(v, Slopes),
        "fil1env" or "fil2env" or "fil1lfo" or "fil2lfo" or "fil1key" or "fil2key" => Bi(v),
        "position" or "osc2position" => new(v, UnitKind.Percent, Str(1 + Math.Round(15 * v), "0") + "/16"),
        "osc1oct" or "osc2oct" => SignedNum(Math.Round((v - 0.5) * 6), "0", "oct"),
        "osc1semi" or "osc2semi" => Offset(v, 24),
        "osc1detune" or "osc2detune" => Offset(v, 100, "ct"),
        "suboct" => SignedNum(Math.Round((v - 0.5) * 4) - 1, "0", "oct"),
        "unison" => Num(1 + Math.Round(6 * v)),
        "unidetune" => new(v * 50, UnitKind.Cents, Str(v * 50, "0") + " ct"),
        "lfo1rate" => SyncedRate(v, get("lfo1sync"), LfoDiv, 0.05, 20),
        "lfo2rate" => SyncedRate(v, get("lfo2sync"), LfoDiv, 0.05, 20),
        "lfo1sync" or "lfo2sync" => Pick(v, LfoDiv),
        "lfo1shape" or "lfo2shape" => Pick(v, SlowShapes),
        "fxchorusrate" => Hz(Exp(v, 0.1, 6)),
        "outpan" => PanOf(v),
        _ => Env(Stage(id), v, 0.001, 2, 0.002, 3, 0.002, 4) ?? Pct(v),
    };

    private static readonly double[] Ratios = { 0.5, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 16 };

    private static Reading Operator(string id, double v)
    {
        switch (id)
        {
            case "filfreq": return Hz(Exp(v, 60, 18000));
            case "filreso": return Num(v, "0.00");
            case "filtype": return Pick(v, FilterTypes[..3]);
            case "glide": return SecOrOff(v, Exp(v, 0.005, 1.2));
            case "fmdepth": return Pct(v * 2);
            case "volume": return Gain(v);
            case "algo": return Num(1 + Index(v, OperatorAlgorithms));
        }
        // An operator's own: "acoarse", "bdec"…
        if (id.Length < 4 || id[0] is < 'a' or > 'd') return Pct(v);
        return id[1..] switch
        {
            "coarse" => new(Ratios[Index(v, 16)], UnitKind.Number, "×" + Str(Ratios[Index(v, 16)], "0.#")),
            "fine" => Offset(v, 96, "ct"),
            "semi" => Offset(v, 24),
            "level" or "sus" => Gain(v),
            "wave" => Pick(v, SineFirst),
            "atk" => Sec(Exp(v, 0.001, 4)),
            "dec" => Sec(Exp(v, 0.002, 6)),
            "rel" => Sec(Exp(v, 0.002, 8)),
            _ => Pct(v),
        };
    }

    /// <summary>How many algorithms Nota Operator has.</summary>
    public const int OperatorAlgorithms = 11;

    private static readonly string[] ScanModes = { "scan", "freeze", "key" };

    private static Reading Grain(string id, double v) => id switch
    {
        "grainsize" => Sec(Exp(v, 0.004, 0.4)),
        "density" => Num(1 + 7 * v, "0.0", "×"),
        "scan" => new((v - 0.5) * 8, UnitKind.Number, Signed((v - 0.5) * 8, "0.0", "") + "×"),
        "coarse" => St((v - 0.5) * 48, "0.0"),
        "fine" => Offset(v, 200, "ct"),
        "pitchrand" => new(v * 12, UnitKind.Semitones, v < 0.0005 ? "0 st" : "±" + Str(v * 12, "0.0") + " st"),
        "filfreq" => Hz(Exp(v, 60, 18000)),
        "filtype" => Pick(v, FilterTypes[..3]),
        "scanmode" => Pick(v, ScanModes),
        "pan" => PanOf(v),
        _ => Env(id, v, 0.001, 3, 0.002, 4, 0.003, 6) ?? Pct(v),
    };

    private static readonly string[] FluxRates = { "1/1", "1/2", "1/4", "1/8", "1/8T", "1/16" };
    private static readonly string[] FluxTargets = { "filter", "pitch", "space", "vector" };

    /// <summary>Nota Flux's cutoff: the four worlds' own, blended by the vector pad, moved by Filter.</summary>
    public static double FluxCutoffHz(double filter, double x, double y)
    {
        double a = (1 - x) * (1 - y), b = x * (1 - y), c = (1 - x) * y, d = x * y;
        double cut = 0.42 * a + 0.88 * b + 0.38 * c + 0.55 * d, bright = 0.20 * a + 0.95 * b + 0.10 * c + 0.55 * d;
        double n = Math.Clamp(cut * 0.55 + (filter - 0.5) * 0.9 + bright * 0.18, 0.02, 0.99);
        return Math.Clamp(50 * Math.Pow(360, n), 40, 20000);
    }

    private static Reading Flux(string id, double v, Func<string, double> get) => id switch
    {
        "filter" => Hz(FluxCutoffHz(v, get("vecx"), get("vecy"))),
        "motrate" => Pick(v, FluxRates),
        "target" => Pick(v, FluxTargets),
        "glide" => SecOrOff(v, Exp(v, 0.005, 0.6)),
        "tune" => Offset(v, 100, "ct"),
        "age" => new(v, UnitKind.Percent, v < 0.12 ? "clean" : v < 0.45 ? "vintage" : v < 0.78 ? "worn" : "broken"),
        "env" => new(v, UnitKind.Percent, v < 0.4 ? "pad" : v < 0.6 ? "pad>pluck" : "pluck"),
        _ => Pct(v),
    };

    private static Reading Rhythm(string id, double v) => id switch
    {
        RhythmModel.BankId => Pick(v, RhythmModel.BankNames),
        _ when id.EndsWith("_pan", StringComparison.Ordinal) => PanOf(v),
        _ => Pct(v),
    };

    private static readonly string[] MonolithFeet = { "LO", "32'", "16'", "8'", "4'", "2'" };

    private static Reading Monolith(string id, double v) => id switch
    {
        "cutoff" => Hz(16 * Math.Pow(1250, v)),
        "emph" or "mix1lvl" or "mix2lvl" or "mix3lvl" or "noiselvl" or "extlvl" => Num(v * 10, "0.0"),
        "fattack" or "aattack" => Sec(Exp(v, 0.001, 10)),
        "fdecay" or "adecay" => Sec(Exp(v, 0.004, 20)),
        "glide" => SecOrOff(v, Exp(v, 0.002, 10)),
        "tune" => St((v - 0.5) * 5, "0.0"),
        "o2tune" or "o3tune" => St((v - 0.5) * 14, "0.00"),
        "o1range" or "o2range" or "o3range" => Pick(v, MonolithFeet),
        "unison" => Num(1 + Math.Round(6 * v)),
        "unidetune" => new(v * 50, UnitKind.Cents, Str(v * 50, "0") + " ct"),
        "volume" => Gain(v),
        _ => Pct(v),
    };

    private static Reading Pentad(string id, double v, Func<string, double> get) => id switch
    {
        "cutoff" => Hz(20 * Math.Pow(1000, v)),
        "reso" or "fenvamt" or "mixa" or "mixb" or "mixnoise" => Num(v * 10, "0.0"),
        "fattack" or "aattack" => Sec(Exp(v, 0.0005, 10)),
        "fdecay" or "adecay" or "frelease" or "arelease" => Sec(Exp(v, 0.002, 15)),
        "glide" => SecOrOff(v, Exp(v, 0.005, 10)),
        "lforate" => get("lfosync") >= 0.5 ? Pick(v, VintageDiv) : Hz(Exp(v, 0.05, 20)),
        "volume" => Gain(2 * v * v),
        "unidetune" => new(v * 50, UnitKind.Cents, Str(v * 50, "0") + " ct"),
        "oapw" or "obpw" => Pct(0.05 + 0.9 * v),
        _ => Pct(v),
    };

    private static readonly string[] ConsortFeet = { "32'", "16'", "8'", "4'", "2'" };

    private static Reading Consort(string id, double v, Func<string, double> get) => id switch
    {
        "cutoff" => Hz(20 * Math.Pow(1000, v)),
        "reso" or "mix1" or "mix2" or "mix3" or "mix4" or "mixnoise" or "mixext" => Num(v * 10, "0.0"),
        "spacing" => Oct((v - 0.5) * 6),
        "fenvamt" => SignedNum((v - 0.5) * 20, "0.0"),
        "fattack" or "aattack" => Sec(Exp(v, 0.001, 10)),
        "fdecay" or "adecay" or "frelease" or "arelease" => Sec(Exp(v, 0.003, 15)),
        "lforate" => get("lfosync") >= 0.5 ? Pick(v, VintageDiv) : Hz(Exp(v, 0.05, 30)),
        "dlytime" => Sec(Exp(v, 0.02, 1.5)),
        "dlyspacing" => new((v - 0.5), UnitKind.Seconds, Signed((v - 0.5) * 1000, "0", "ms")),
        "glide" => SecOrOff(v, Exp(v, 0.005, 5)),
        "volume" => Gain(2 * v * v),
        "tune" => St((v - 0.5) * 4, "0.0"),
        "o2freq" or "o3freq" or "o4freq" => St((v - 0.5) * 14, "0.00"),
        "o1oct" or "o2oct" or "o3oct" or "o4oct" => Pick(v, ConsortFeet),
        "seqswing" => Pct(0.5 + 0.25 * v),
        _ => Pct(v),
    };

    private static Reading Physical(string id, double v)
    {
        float f = (float)v;
        return id switch
        {
            "noisefreq" => Hz(PhysicalModel.NoiseFreqHz(f)),
            "noisea" => Sec(PhysicalModel.NoiseAttack(f)),
            "noised" => Sec(PhysicalModel.NoiseDecay(f)),
            "noiser" => Sec(PhysicalModel.NoiseRelease(f)),
            "noiseenv" => Bi(v),
            "noisetype" => Pick(v, PhysicalModel.NoiseTypes),
            "r1type" or "r2type" => Pick(v, PhysicalModel.TypeNames),
            "r1decay" or "r2decay" => Sec(PhysicalModel.DecaySeconds(f)),
            "r1ratio" or "r2ratio" => Num(PhysicalModel.RatioExponent(f), "0.00"),
            "r1tune" or "r2tune" => St(PhysicalModel.BankSemis(f), "0.0"),
            "tune" => St(PhysicalModel.TuneSemis(f)),
            "fine" => Ct(PhysicalModel.FineCents(f)),
            "resmix" => new(v, UnitKind.Percent, Str((1 - v) * 100, "0") + ":" + Str(v * 100, "0")),
            "pan" => PanOf(v),
            _ => Pct(v),
        };
    }

    private static Reading Pendulum(string id, double v)
    {
        float f = (float)v;
        return id switch
        {
            "balls" => Num(PendulumModel.BallCount(f)),
            "rate" => new(PendulumModel.RateSigned(f), UnitKind.Percent, Signed(PendulumModel.RateSigned(f), "0.00", "") + "×"),
            "freerate" => Sec(PendulumModel.FreeSeconds(f)),
            "notelen" => Sec(PendulumModel.NoteSeconds(f)),
            "attack" => Sec(PendulumModel.AttackSeconds(f)),
            "decay" => Sec(PendulumModel.DecaySeconds(f)),
            "release" => Sec(PendulumModel.ReleaseSeconds(f)),
            "tone" => new(v, UnitKind.Percent, PendulumModel.ToneWord(f)),
            "detune" => new(PendulumModel.DetuneCents(f), UnitKind.Cents, Str(PendulumModel.DetuneCents(f), "0.0") + " ct"),
            "division" => Pick(v, PendulumModel.DivNames),
            "motion" => Pick(v, PendulumModel.MotionNames),
            "wave" => Pick(v, PendulumModel.WaveNames),
            "root" => Pick(v, PendulumModel.RootNames),
            "scalemode" => Pick(v, PendulumModel.ModeNames),
            "volume" => Gain(v),
            _ => Pct(v),
        };
    }

    private static Reading Keys(string id, double v, Func<string, double> get)
    {
        float f = (float)v;
        return id switch
        {
            "model" => Pick(v, KeysModel.ModelNames),
            "noise" or "relnoise" => KeysModel.NoiseDb(f) is { } db ? Level(db) : new(-120, UnitKind.Db, "off"),
            "decay" => new(KeysModel.DecayPct(f) / 100, UnitKind.Percent, Percent(KeysModel.DecayPct(f) / 100)),
            "keybright" => Bi(v),
            "bass" or "treble" => Level(KeysModel.ShelfDb(f), signed: true),
            "tune" => Ct(KeysModel.TuneCents(f)),
            "tremrate" => get("tremsync") >= 0.5 ? Pick(v, KeysModel.TremDivisions) : Hz(KeysModel.TremHz(f)),
            "phaserrate" => Hz(KeysModel.PhaserHz(f)),
            "cab" => Pick(v, KeysModel.CabNames),
            "volume" => Level(KeysModel.VolumeDb(f) ?? double.NegativeInfinity),
            "pan" => PanOf(v),
            _ => Pct(v),
        };
    }

    private static Reading Mosaic(string id, double v)
    {
        float f = (float)v;
        return id switch
        {
            "cutoff" => Hz(MosaicModel.CutoffHz(f)),
            "attack" => Sec(MosaicModel.AttackSec(f)),
            "decay" => Sec(MosaicModel.DecaySec(f)),
            "release" => Sec(MosaicModel.ReleaseSec(f)),
            "sustain" => Gain(v),
            "volume" => Gain(v),
            "envamount" => Oct(MosaicModel.EnvOctaves(f)),
            "transpose" => St(MosaicModel.TransposeSt(f)),
            "detune" => Ct(MosaicModel.DetuneCents(f)),
            "glide" => SecOrOff(v, MosaicModel.GlideSec(f)),
            "relvol" => Level(MosaicModel.RelVolDb(f), signed: true),
            "rellen" => new(MosaicModel.RelLenDb(f), UnitKind.Db, Str(MosaicModel.RelLenDb(f), "0.0") + " dB/s"),
            "filtertype" => Pick(v, MosaicModel.FilterNames),
            "bendrange" => Num(MosaicModel.BendSemis(f), "0", " st"),
            "pan" => PanOf(v),
            _ => Pct(v),
        };
    }

    private static Reading Sampler(string id, double v, Func<string, double> get)
    {
        float f = (float)v;
        return id switch
        {
            "cutoff" => Hz(SamplerModel.CutoffHz(f)),
            "attack" or "fattack" or "penvatt" => Sec(SamplerModel.AttackSec(f)),
            "decay" or "fdecay" or "penvdec" => Sec(SamplerModel.DecaySec(f)),
            "release" or "frelease" => Sec(SamplerModel.ReleaseSec(f)),
            "sustain" or "fsustain" or "volume" => Gain(v),
            "envamount" => Oct(SamplerModel.EnvOctaves(f)),
            "transpose" => St(Math.Round(SamplerModel.TransposeSt(f))),
            "detune" => Ct(SamplerModel.DetuneCents(f)),
            "gain" => Level(SamplerModel.GainDb(f), signed: true),
            "loopxfade" => Sec(SamplerModel.CrossfadeSec(f)),
            "glide" => SecOrOff(v, SamplerModel.GlideSec(f)),
            "lforate" => get("lfosync") >= 0.5 ? Pick(v, SamplerModel.LfoDivNames) : Hz(SamplerModel.LfoRateHz(f)),
            "lfoshape" => Pick(v, SamplerModel.LfoShapeNames),
            "lfopitch" => St(SamplerModel.LfoPitchSt(f), "0.0"),
            "lfocutoff" => Oct(SamplerModel.LfoOctaves(f)),
            "penvamt" => St(SamplerModel.PitchEnvSt(f), "0.0"),
            "filterdrive" => Level(SamplerModel.FilterDriveDb(f)),
            "filtertype" => get("filternotch") >= 0.5 ? Word("notch", 4) : Pick(v, SamplerModel.FilterNames),
            "filterslope" => Pick(v, Slopes),
            "bendrange" => Num(SamplerModel.BendSemis(f), "0", " st"),
            "pan" => PanOf(v),
            _ => Pct(v),
        };
    }

    // ---- Nota Twin -----------------------------------------------------------------------------

    private static readonly string[] TwinModFx = { "chorus", "flanger", "phaser", "ensemble" };
    private static readonly string[] TwinVoiceModes = { "poly", "mono", "legato", "unison" };
    private static readonly string[] TwinLfo = { "sine", "tri", "saw", "square", "S&H", "smooth" };
    private static readonly string[] TwinArp = { "up", "down", "up/down", "random", "as played", "chord" };
    private static readonly string[] TwinSeqRates = { "1/4", "1/8", "1/8T", "1/16", "1/16T", "1/32" };
    private static readonly string[] DelayDiv = { "1/16", "1/8T", "1/8", "1/8.", "1/4T", "1/4", "1/4.", "1/2" };
    private static readonly string[] TwinModes = { "single", "layer", "split" };

    /// <summary>The multimode filter's morph position as a word.</summary>
    public static string TwinFilterMode(double v) => v < 0.17 ? "LP" : v < 0.5 ? "BP" : v < 0.83 ? "HP" : "notch";

    private static Reading? Twin(string id, double v, Func<string, double> get)
    {
        switch (id)
        {
            case "mode": return Pick(v, TwinModes);
            case "splitkey": return new(Math.Round(v * 127), UnitKind.Word, Note((int)Math.Round(v * 127)));
            case "voices": return Num(4 + Math.Round(8 * v));
            case "seq.rate": return Pick(v, TwinSeqRates);
            case "seq.pattern": return Num(1 + Index(v, 8));
            case "arp.mode": return Pick(v, TwinArp);
            case "arp.oct": return Num(1 + Index(v, 4));
            case "seq.on" or "seq.latch" or "arp.hold": return OnOff(v);
            case "padx" or "pady": return Bi(v);
        }
        int dot = id.LastIndexOf('.');
        if (dot < 0) return Pct(v);
        string own = id[(dot + 1)..], prefix = id[..(dot + 1)];
        // Routing sources and destinations are words the engine knows.
        if (own is "src" or "dst") return null;
        if (own.EndsWith("curve", StringComparison.Ordinal) && own != "lfo3curve") return Bi(v);
        switch (own)
        {
            case "ldcut" or "mmcut": return Hz(20 * Math.Pow(1000, v));
            case "mmenv" or "ldenv": return Oct((v - 0.5) * 16);
            case "mmmode": return new(v, UnitKind.Percent, TwinFilterMode(v));
            case "ldslope": return Pick(v, Slopes);
            case "route": return new(v, UnitKind.Percent, v <= 0.005 ? "series" : v >= 0.995 ? "parallel" : Percent(v));
            case "o1wave" or "o2wave":
                return new(v, UnitKind.Percent, v <= 0.02 ? "tri" : v < 0.48 ? "tri-saw" : v <= 0.52 ? "saw" : v < 0.98 ? "saw-sqr" : "square");
            case "o1pw" or "o2pw": return Pct(0.05 + 0.9 * v);
            case "o1coarse" or "o2coarse": return St(Math.Round(48 * v) - 24);
            case "o1fine" or "o2fine": return Offset(v, 100, "ct");
            case "o1bal" or "o2bal" or "noisebal": return new(v, UnitKind.Percent, Str((1 - v) * 100, "0") + ":" + Str(v * 100, "0"));
            case "noisecolor": return new(v, UnitKind.Percent, v < 0.2 ? "white" : v < 0.6 ? "pink" : "red");
            case "octave": return SignedNum(Index(v, 5) - 2, "0", "oct");
            case "voicemode": return Pick(v, TwinVoiceModes);
            case "glide": return SecOrOff(v, Exp(v, 0.005, 5));
            case "pan": return PanOf(v);
            case "vol": return Pct(v);
            case "unidetune": return new(v * 50, UnitKind.Cents, "±" + Str(v * 50, "0") + " ct");
            case "vibamt": return new(v, UnitKind.Semitones, Str(v, "0.00") + " st");
            case "modfxtype": return Pick(v, TwinModFx);
            case "dlytime": return get(prefix + "dlysync") >= 0.5 ? Pick(get(prefix + "dlydiv"), DelayDiv) : Sec(Math.Max(0.001, 2 * v));
            case "dlydiv": return get(prefix + "dlysync") >= 0.5 ? Pick(v, DelayDiv) : Sec(Math.Max(0.001, 2 * get(prefix + "dlytime")));
            case "sync" or "o2lo" or "modfxon" or "dlyon" or "revon" or "dlysync" or "dlypingpong" or "fxon": return OnOff(v);
        }
        if (own.StartsWith("lfo", StringComparison.Ordinal) && own.Length > 4)
        {
            string lfo = prefix + own[..4];
            return own[4..] switch
            {
                "rate" => get(lfo + "sync") >= 0.5 ? Pick(get(lfo + "div"), VintageDiv) : Hz(Exp(v, 0.02, 40)),
                "div" => get(lfo + "sync") >= 0.5 ? Pick(v, VintageDiv) : Hz(Exp(get(lfo + "rate"), 0.02, 40)),
                "shape" => Pick(v, TwinLfo),
                "fade" => SecOrOff(v, Exp(v, 0.01, 10)),
                "sync" or "retrig" => OnOff(v),
                "sym" or "curve" => Bi(v),
                _ => Pct(v),
            };
        }
        if (own.Length == 5 && own.AsSpan(1).StartsWith("env"))
            return own[4] switch
            {
                'a' => Sec(Exp(v, 0.0005, 10)),
                'd' or 'r' => Sec(Exp(v, 0.003, 15)),
                _ => Pct(v),
            };
        if (own == "menvdly") return SecOrOff(v, Exp(v, 0.001, 5));
        return Pct(v);
    }
}
