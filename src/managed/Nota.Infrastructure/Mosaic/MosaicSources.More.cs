// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The rest of Nota Mosaic's factory multisamples (specs/160-factory-presets): the acoustic and
// worn sources modern electronic records sample — a tack piano, a harmonium, strings, a choir,
// a flute, a cello, an upright bass, a kalimba, a steel string, gamelan, a marimba, taped tines
// — and the ones they invent: a minor-ninth chord stab, a hoover, an 808, a vocal chop and a
// prepared piano. Recipes as in MosaicSources.cs: nothing here is a recording.

using System;
using System.Collections.Generic;
using Nota.Infrastructure.Kits;

namespace Nota.Infrastructure.Mosaic;

public static partial class MosaicSources
{
    private static readonly string[] SoftHard = { "p", "f" }, OneLayer = { "mf" };

    private static IEnumerable<MosaicSource> More()
    {
        yield return new("tack-piano", "Tack Piano", Steps(33, 93, 5), SoftHard, 1, false, 1,
            "an out-of-tune upright with tacks on the hammers") { Render = TackPiano };
        yield return new("prepared-piano", "Prepared Piano", Steps(36, 84, 6), OneLayer, 2, false, 1,
            "bolts and rubber between the strings: every other strike rattles differently") { Render = PreparedPiano };
        yield return new("tape-tines", "Tape Tines", Steps(36, 90, 6), SoftHard, 1, false, 1,
            "an electric piano recorded to a worn cassette") { Render = TapeTines };
        yield return new("harmonium", "Harmonium", Steps(36, 84, 6), OneLayer, 1, false, 1,
            "a hand-pumped reed organ, two ranks beating slowly") { Render = Harmonium, Loop = (1.0, 3.0) };
        yield return new("string-section", "String Section", Steps(36, 90, 6), OneLayer, 1, false, 1,
            "a small string section, every player with a vibrato of their own") { Render = Strings, Loop = (1.2, 3.2) };
        yield return new("cello", "Cello", Steps(36, 72, 4), OneLayer, 1, false, 1,
            "one close-miked cello: bow noise, body resonances, a late vibrato") { Render = Cello, Loop = (1.2, 3.2) };
        yield return new("choir", "Choir", Steps(43, 85, 6), OneLayer, 1, false, 1,
            "eight voices on an open vowel") { Render = Choir, Loop = (1.2, 3.2) };
        yield return new("flute", "Breath Flute", Steps(60, 96, 4), SoftHard, 1, false, 1,
            "a wooden flute with a lot of air; overblown when hit hard") { Render = Flute, Loop = (1.0, 3.0) };
        yield return new("upright-bass", "Upright Bass", Steps(28, 60, 4), SoftHard, 2, false, 1,
            "a plucked double bass with finger noise, two alternating plucks") { Render = Upright };
        yield return new("steel-string", "Steel String", Steps(40, 84, 4), SoftHard, 2, false, 1,
            "a bright steel string picked near the bridge") { Render = SteelString };
        yield return new("kalimba", "Kalimba", Steps(55, 91, 4), OneLayer, 2, false, 1,
            "a thumb piano with a buzzing ring on each tine") { Render = Kalimba };
        yield return new("marimba", "Marimba", Steps(43, 91, 6), SoftHard, 2, false, 1,
            "rosewood bars over tuned tubes") { Render = Marimba };
        yield return new("gamelan", "Gamelan", Steps(48, 90, 6), SoftHard, 1, false, 1,
            "bronze bars in pairs tuned a few hertz apart, so every note shimmers") { Render = Gamelan };
        yield return new("chord-stab", "Chord Stab", Steps(36, 72, 3), SoftHard, 1, false, 1,
            "a minor ninth chord sampled into a 12-bit box: one key, the whole chord") { Render = ChordStab };
        yield return new("hoover", "Hoover", Steps(30, 78, 6), OneLayer, 1, false, 1,
            "the rave stab: a pulse stack that swoops up into tune") { Render = Hoover, Loop = (1.0, 3.0) };
        yield return new("sub-808", "Sub 808", Steps(24, 60, 6), SoftHard, 1, false, 1,
            "a long tuned kick, clean when soft and saturated when hard") { Render = Sub808 };
        yield return new("vox-chop", "Vox Chop", Steps(48, 84, 4), SoftHard, 1, false, 1,
            "a sung syllable cut short: 'oh' when soft, 'ay' when hard") { Render = VoxChop };
    }

    // ---- helpers --------------------------------------------------------------------------------
    // Scales both sides so the louder one peaks at `peak`, then fades the very end.
    private static (double[] L, double[] R) Finish(double[] l, double[] r, double peak)
    {
        double top = 1e-9;
        for (int i = 0; i < l.Length; i++) top = Math.Max(top, Math.Max(Math.Abs(l[i]), Math.Abs(r[i])));
        double g = peak / top;
        for (int i = 0; i < l.Length; i++) { l[i] *= g; r[i] *= g; }
        Tail(l, r);
        return (l, r);
    }

    // A band-limited (polyBLEP) saw step: returns the value and advances the phase.
    private static double Saw(ref double phase, double inc)
    {
        double v = 2 * phase - 1 - Blep(phase, inc);
        phase += inc; if (phase >= 1) phase -= 1;
        return v;
    }
    private static double Blep(double t, double dt)
    {
        if (t < dt) { t /= dt; return t + t - t * t - 1; }
        if (t > 1 - dt) { t = (t - 1) / dt; return t * t + t + t + 1; }
        return 0;
    }

    // Parallel resonances over x (centre, Q, gain), plus `dry` of the input.
    private static double[] Resonate(double[] x, double dry, params (double Hz, double Q, double Gain)[] bands)
    {
        var y = new double[x.Length];
        for (int i = 0; i < y.Length; i++) y[i] = x[i] * dry;
        foreach (var (hz, q, gain) in bands)
        {
            var bp = Biquad.BandPass(hz, q, Rate);
            for (int i = 0; i < y.Length; i++) y[i] += bp.Process(x[i]) * gain;
        }
        return y;
    }

    // A plucked string with a fractional delay: `damp` 0 bright … 1 dull, picked at `at` of its
    // length (the comb that makes a bridge pick thin), ringing for `t60` seconds.
    private static double[] Pluck(double f0, double seconds, double t60, double damp, double soft, double at, Rng rng)
    {
        var y = new double[(int)(seconds * Rate)];
        double period = Rate / f0, d = 0.05 + 0.6 * damp;
        double delay = Math.Max(2, period - d / (1 - d));
        int whole = (int)delay; double frac = delay - whole;
        var line = new double[whole + 2];
        var burst = new double[(int)Math.Ceiling(period)];
        for (int i = 0; i < burst.Length; i++) burst[i] = rng.Next();
        Lp(burst, 12000 * Math.Pow(0.06, soft));
        int comb = Math.Max(1, (int)(period * at));
        double g = Math.Pow(10, -3.0 / (f0 * t60)), lp = 0;
        for (int i = 0, w = 0; i < y.Length; i++, w = (w + 1) % line.Length)
        {
            double a = line[(w - whole + line.Length) % line.Length], b = line[(w - whole - 1 + 2 * line.Length) % line.Length];
            double s = a + (b - a) * frac;
            lp = (1 - d) * s + d * lp;
            double e = i < burst.Length ? burst[i] : 0;
            if (i >= comb && i - comb < burst.Length) e -= burst[i - comb];
            line[w] = e + g * lp;
            y[i] = line[w];
        }
        return y;
    }

    private static double Cents(double c) => Math.Pow(2, c / 1200.0);

    // ---- pianos -----------------------------------------------------------------------------------
    private static (double[] L, double[] R) TackPiano(int note, int layer, int rr, bool release, Rng rng)
    {
        double f0 = Hz(note), hard = layer == 0 ? 0.35 : 1;
        var (l, r) = Buf(Math.Clamp(3.4 - (note - 33) * 0.03, 1.4, 3.4));
        double drift = rng.Next() * 9;                                       // the whole key has slipped
        double[] det = { -11 + drift, 2 + drift, 14 + drift };
        for (int k = 1; k <= 26; k++)
        {
            double fk = f0 * k * Math.Sqrt(1 + 0.0005 * k * k);
            if (fk > 15000) break;
            double amp = Math.Pow(k, -(1.15 - 0.45 * hard)) * (0.3 + 0.7 * Math.Abs(Math.Sin(Math.PI * k / 8.4)));
            for (int s = 0; s < 3; s++)
                Partial(l, r, fk * Cents(det[s]), amp, 1.7 / (1 + 0.16 * k), 0.0006, 1.3 - 0.3 * s, 0.7 + 0.3 * s, rng.Next01());
        }
        for (int i = 0; i < Rate / 60; i++) { double tack = rng.Next() * Env(i, 0, 0.0022) * 3.5 * hard; l[i] += tack; r[i] += tack * 0.8; }
        return Finish(l, r, layer == 0 ? 0.32 : 0.8);
    }

    private static (double[] L, double[] R) PreparedPiano(int note, int layer, int rr, bool release, Rng rng)
    {
        double f0 = Hz(note);
        var (l, r) = Buf(1.8);
        double[] ratio = rr == 1 ? new[] { 1, 1.47, 2.09, 2.95, 4.31, 6.17, 8.9 } : new[] { 1, 1.58, 2.24, 3.36, 4.02, 5.63, 9.7 };
        for (int k = 0; k < ratio.Length; k++)
            Partial(l, r, f0 * ratio[k] * Cents(rng.Next() * 12), 1.0 / (1 + 0.45 * k), 0.75 / (1 + 0.5 * k), 0.0008, 1 + 0.4 * rng.Next(), 1 + 0.4 * rng.Next(), rng.Next01());
        // The bolt bounces on the string: ever-closer clicks in the first quarter of a second.
        double gap = rr == 1 ? 0.052 : 0.037, at = gap, hit = 0.55;
        for (int b = 0; b < 7; b++, at += gap, gap *= 0.8, hit *= 0.75)
        {
            int from = (int)(at * Rate);
            for (int i = 0; i < 700 && from + i < l.Length; i++)
            {
                double c = rng.Next() * Env(i, 0.0002, 0.0016) * hit * 1.6;
                l[from + i] += c; r[from + i] += c * 0.7;
            }
        }
        for (int i = 0; i < 2400; i++) { double thud = rng.NextGauss() * Env(i, 0.0005, 0.007); l[i] += thud * 0.8; r[i] += thud * 0.8; }
        return Finish(l, r, 0.75);
    }

    private static (double[] L, double[] R) TapeTines(int note, int layer, int rr, bool release, Rng rng)
    {
        double f0 = Hz(note), hard = layer == 0 ? 0.3 : 1;
        var (l, r) = Buf(3.0);
        double w1 = rng.Next01(), w2 = rng.Next01(), ph = 0, hiss = 0;
        for (int i = 0; i < l.Length; i++)
        {
            double t = i / (double)Rate;
            double wow = 9 * Math.Sin(Tau * (0.7 * t + w1)) + 3 * Math.Sin(Tau * (6.3 * t + w2));
            ph += f0 * Cents(wow) / Rate;
            double mod = Math.Sin(Tau * ph) * (0.5 + 1.1 * hard) * Math.Exp(-t / 0.7);
            double tine = Math.Sin(Tau * ph * 14) * 0.18 * hard * Math.Exp(-t / 0.05);
            double s = (Math.Sin(Tau * ph + mod) + tine) * Math.Exp(-t / 1.5) * Math.Min(1, t / 0.002);
            hiss = 0.6 * hiss + 0.4 * rng.Next();
            s = Math.Tanh(s * (1.1 + hard)) + hiss * 0.02 * Math.Exp(-t / 1.8);
            l[i] = s; r[i] = s * 0.94;
        }
        Lp(l, 5200); Lp(r, 4600);
        return Finish(l, r, layer == 0 ? 0.35 : 0.75);
    }

    // ---- sustaining, looped -------------------------------------------------------------------------
    private static (double[] L, double[] R) Harmonium(int note, int layer, int rr, bool release, Rng rng)
    {
        double f0 = Hz(note);
        var (l, r) = Buf(3.4);
        double a = rng.Next01(), b = rng.Next01(), c = rng.Next01();
        double fa = Math.Round(f0 * 2) / 2, fb = fa + 1.5, fc = fa * 2 + 1;      // whole cycles in the 2 s loop
        for (int i = 0; i < l.Length; i++)
        {
            double t = i / (double)Rate, pump = 1 + 0.07 * Math.Sin(Tau * 1.5 * t);
            double x = Saw(ref a, fa / Rate), y = Saw(ref b, fb / Rate), z = Saw(ref c, fc / Rate) * 0.35;
            double air = rng.NextGauss() * 0.05, e = Math.Min(1, t / 0.09) * pump;
            l[i] = (x + 0.6 * y + z + air) * e; r[i] = (0.6 * x + y + z + air) * e;
        }
        (double, double, double)[] body = { (480, 2, 0.9), (1150, 3, 0.8), (2500, 3, 0.35) };
        return Finish(Resonate(l, 0.18, body), Resonate(r, 0.18, body), 0.5);
    }

    // `voices` players a few cents apart, each with a vibrato that closes in the 2 s loop.
    private static (double[] L, double[] R) Ensemble(double f0, int voices, double cents, double vibrato, double attack, double noise, Rng rng)
    {
        var (l, r) = Buf(3.6);
        for (int v = 0; v < voices; v++)
        {
            double det = Cents(voices == 1 ? 0 : rng.Next() * cents), rate = 4.5 + 0.5 * (v % 4), ph = rng.Next01(), vp = rng.Next01();
            double pan = voices == 1 ? 0.5 : (v + 0.5) / voices, late = attack * (0.7 + 0.6 * rng.Next01());
            for (int i = 0; i < l.Length; i++)
            {
                double t = i / (double)Rate;
                double vib = vibrato * Math.Min(1, t / 0.9) * Math.Sin(Tau * (rate * t + vp));
                double s = (Saw(ref ph, f0 * det * Cents(vib) / Rate) + rng.Next() * noise) * Math.Min(1, t / late);
                l[i] += s * (1.25 - pan); r[i] += s * (0.25 + pan);
            }
        }
        return (l, r);
    }

    private static (double[] L, double[] R) Strings(int note, int layer, int rr, bool release, Rng rng)
    {
        var (l, r) = Ensemble(Hz(note), 7, 9, 11, 0.12, 0.08, rng);
        Lp(l, 3800); Lp(r, 3800);
        (double, double, double)[] body = { (300, 1.5, 0.5), (1000, 2, 0.45), (2600, 2, 0.4) };
        return Finish(Resonate(l, 0.5, body), Resonate(r, 0.5, body), 0.55);
    }

    private static (double[] L, double[] R) Cello(int note, int layer, int rr, bool release, Rng rng)
    {
        var (l, r) = Ensemble(Hz(note), 1, 0, 16, 0.07, 0.16, rng);
        Lp(l, 2600); Lp(r, 2600);
        (double, double, double)[] left = { (110, 3, 0.6), (220, 4, 0.8), (430, 4, 0.7), (1500, 2, 0.5) };
        (double, double, double)[] right = { (105, 3, 0.6), (235, 4, 0.7), (460, 4, 0.8), (1800, 2, 0.5) };
        return Finish(Resonate(l, 0.35, left), Resonate(r, 0.35, right), 0.6);
    }

    private static (double[] L, double[] R) Choir(int note, int layer, int rr, bool release, Rng rng)
    {
        var (l, r) = Ensemble(Hz(note), 8, 14, 20, 0.2, 0.12, rng);
        Lp(l, 1800); Lp(r, 1800);
        double up = Math.Pow(2, (note - 60) / 60.0);                          // higher voices, smaller throats
        (double, double, double)[] ah = { (660 * up, 6, 1), (1120 * up, 8, 0.7), (2750 * up, 9, 0.6), (3400 * up, 9, 0.4) };
        return Finish(Resonate(l, 0.03, ah), Resonate(r, 0.03, ah), 0.6);
    }

    private static (double[] L, double[] R) Flute(int note, int layer, int rr, bool release, Rng rng)
    {
        double f0 = Hz(note), hard = layer;
        var (l, r) = Buf(3.4);
        var air = new double[l.Length];
        for (int i = 0; i < air.Length; i++) air[i] = rng.NextGauss();
        air = Resonate(air, 0.04, (f0, 12, 1.2), (f0 * 2, 10, 0.5), (3200, 1, 0.12));
        double ph = 0;
        for (int i = 0; i < l.Length; i++)
        {
            double t = i / (double)Rate, vib = Math.Sin(Tau * 5 * t) * Math.Min(1, t / 0.8);
            ph += f0 * Cents(6 * vib - 40 * Math.Exp(-t / 0.03)) / Rate;
            double tone = Math.Sin(Tau * ph) + (0.18 + 0.5 * hard) * Math.Sin(2 * Tau * ph) + (0.06 + 0.2 * hard) * Math.Sin(3 * Tau * ph);
            double e = Math.Min(1, t / 0.06), chiff = 1 + 3 * Math.Exp(-t / 0.05);
            double s = tone * e * (1 + 0.12 * vib);
            l[i] = s + air[i] * chiff * (1.4 - 0.4 * hard); r[i] = s * 0.95 + air[Math.Max(0, i - 190)] * chiff * (1.4 - 0.4 * hard);
        }
        return Finish(l, r, layer == 0 ? 0.35 : 0.65);
    }

    // ---- strings, plucked ---------------------------------------------------------------------------
    private static (double[] L, double[] R) Upright(int note, int layer, int rr, bool release, Rng rng)
    {
        double f0 = Hz(note), hard = layer;
        var s = Pluck(f0, 2.4, 2.2, 0.75 - 0.25 * hard, 0.8 - 0.25 * hard, rr == 1 ? 0.24 : 0.31, rng);
        for (int i = 0; i < 1500; i++) s[i] += rng.Next() * Env(i, 0.001, 0.005) * (0.15 + 0.35 * hard);     // the finger
        var l = Resonate(s, 0.8, (95, 3, 0.7), (190, 4, 0.5), (650, 3, 0.35));
        var r = Resonate(s, 0.8, (102, 3, 0.7), (205, 4, 0.5), (720, 3, 0.35));
        return Finish(l, r, layer == 0 ? 0.4 : 0.8);
    }

    private static (double[] L, double[] R) SteelString(int note, int layer, int rr, bool release, Rng rng)
    {
        double f0 = Hz(note), hard = layer;
        var a = Pluck(f0, 2.6, 3.2, 0.18, 0.45 - 0.35 * hard, rr == 1 ? 0.11 : 0.15, rng);
        var b = Pluck(f0 * Cents(3), 2.6, 2.8, 0.22, 0.45 - 0.35 * hard, 0.09, rng);
        var l = new double[a.Length]; var r = new double[a.Length];
        for (int i = 0; i < a.Length; i++) { l[i] = a[i] + 0.45 * b[i]; r[i] = 0.45 * a[i] + b[i]; }
        return Finish(Resonate(l, 0.8, (210, 3, 0.4), (3300, 2, 0.3)), Resonate(r, 0.8, (240, 3, 0.4), (3700, 2, 0.3)), layer == 0 ? 0.35 : 0.75);
    }

    // ---- struck -------------------------------------------------------------------------------------
    private static (double[] L, double[] R) Struck(double seconds, double f0, (double Ratio, double Amp, double Dec)[] modes, Rng rng)
    {
        var (l, r) = Buf(seconds);
        foreach (var (ratio, amp, dec) in modes)
            if (f0 * ratio < 18000 && amp > 0) Partial(l, r, f0 * ratio, amp, dec, 0.0005, 1 + 0.2 * rng.Next(), 1 + 0.2 * rng.Next(), 0);
        return (l, r);
    }

    private static (double[] L, double[] R) Kalimba(int note, int layer, int rr, bool release, Rng rng)
    {
        double f0 = Hz(note) * (rr == 1 ? 1 : Cents(5));
        var (l, r) = Struck(1.8, f0, new[] { (1, 1, 0.75), (2.0, 0.12, 0.3), (5.95, 0.28, 0.09), (11.8, 0.1, 0.03) }, rng);
        for (int i = 0; i < l.Length; i++)                                   // the ring buzzes at the top of each swing
        {
            double buzz = rng.Next() * Math.Max(0, Math.Abs(l[i]) - 0.35) * 0.7;
            l[i] += buzz; r[i] += buzz * 0.6;
        }
        for (int i = 0; i < 900; i++) { double thumb = rng.NextGauss() * Env(i, 0.0005, 0.003) * 0.35; l[i] += thumb; r[i] += thumb; }
        return Finish(l, r, 0.7);
    }

    private static (double[] L, double[] R) Marimba(int note, int layer, int rr, bool release, Rng rng)
    {
        double hard = layer, low = Math.Clamp((91 - note) / 48.0, 0, 1), f0 = Hz(note) * (rr == 1 ? 1 : Cents(3));
        var (l, r) = Struck(1.5, f0, new[] { (1, 1, 0.22 + 0.4 * low), (3.93, 0.12 + 0.25 * hard, 0.08), (9.6, 0.05 + 0.18 * hard, 0.025) }, rng);
        var knock = new double[1400];
        for (int i = 0; i < knock.Length; i++) knock[i] = rng.NextGauss() * Env(i, 0.0004, 0.004);
        Lp(knock, 700 + 2200 * hard);
        for (int i = 0; i < knock.Length; i++) { l[i] += knock[i] * 0.6; r[i] += knock[i] * 0.6; }
        return Finish(l, r, layer == 0 ? 0.35 : 0.8);
    }

    private static (double[] L, double[] R) Gamelan(int note, int layer, int rr, bool release, Rng rng)
    {
        double hard = layer, f0 = Hz(note);
        var (l, r) = Buf(3.2);
        (double Ratio, double Amp, double Dec)[] modes = { (1, 1, 1.6), (2.76, 0.3 + 0.35 * hard, 0.7), (4.72, 0.12 + 0.3 * hard, 0.35), (7.1, 0.25 * hard, 0.15) };
        foreach (var (ratio, amp, dec) in modes)
        {
            if (f0 * ratio > 17000) continue;
            Partial(l, r, f0 * ratio - 3.2, amp, dec, 0.0006, 1.25, 0.75, 0);          // the pair: "breathing out"
            Partial(l, r, f0 * ratio + 3.2, amp * 0.9, dec, 0.0006, 0.75, 1.25, 0);    // … and "breathing in"
        }
        for (int i = 0; i < 1200; i++) { double hit = rng.Next() * Env(i, 0.0002, 0.003) * (0.15 + 0.5 * hard); l[i] += hit; r[i] += hit; }
        return Finish(l, r, layer == 0 ? 0.32 : 0.7);
    }

    // ---- electronic ---------------------------------------------------------------------------------
    private static (double[] L, double[] R) ChordStab(int note, int layer, int rr, bool release, Rng rng)
    {
        int[] chord = { 0, 3, 7, 10, 14 };                                  // m9
        var (l, r) = Buf(1.3);
        for (int c = 0; c < chord.Length; c++)
        {
            double f = Hz(note + chord[c]), a = rng.Next01(), b = rng.Next01(), pan = c / 4.0;
            for (int i = 0; i < l.Length; i++)
            {
                double s = Saw(ref a, f / Rate) + Saw(ref b, f * Cents(8) / Rate) * 0.8;
                l[i] += s * (1.3 - 0.6 * pan); r[i] += s * (0.7 + 0.6 * pan);
            }
        }
        double open = layer == 0 ? 1400 : 5200, l1 = 0, l2 = 0, r1 = 0, r2 = 0, hl = 0, hr = 0;
        for (int i = 0; i < l.Length; i++)
        {
            double t = i / (double)Rate, k = 1 - Math.Exp(-Tau * (350 + open * Math.Exp(-t / 0.11)) / Rate);
            l1 += k * (l[i] - l1); l2 += k * (l1 - l2); r1 += k * (r[i] - r1); r2 += k * (r1 - r2);
            double e = Math.Min(1, t / 0.002) * Math.Exp(-t / 0.38);
            if (i % 2 == 0) { hl = Math.Round(l2 * e * 90) / 90; hr = Math.Round(r2 * e * 90) / 90; }     // the sampler: 24 kHz, coarse steps
            l[i] = hl; r[i] = hr;
        }
        return Finish(l, r, layer == 0 ? 0.4 : 0.75);
    }

    private static (double[] L, double[] R) Hoover(int note, int layer, int rr, bool release, Rng rng)
    {
        double f0 = Hz(note);
        var (l, r) = Buf(3.4);
        double[] mul = { 0.5, 1, 1, 2 }, det = { 0, -14, 13, 6 }, amp = { 0.9, 1, 1, 0.5 };
        for (int v = 0; v < mul.Length; v++)
        {
            double a = rng.Next01(), b = a;
            for (int i = 0; i < l.Length; i++)
            {
                double t = i / (double)Rate, inc = f0 * mul[v] * Cents(det[v] - 1900 * Math.Exp(-t / 0.045)) / Rate;
                double pw = 0.5 + 0.35 * Math.Sin(Tau * (2.5 * t + v * 0.21));
                double s = Saw(ref a, inc);
                double shifted = a + pw; if (shifted >= 1) shifted -= 1;
                b = shifted;
                s -= Saw(ref b, inc) * 0.8;                                   // the moving notch of a PWM saw
                l[i] += s * amp[v] * (v % 2 == 0 ? 1.1 : 0.7); r[i] += s * amp[v] * (v % 2 == 0 ? 0.7 : 1.1);
            }
        }
        for (int i = 0; i < 200; i++) { l[i] *= i / 200.0; r[i] *= i / 200.0; }
        Lp(l, 6500); Lp(r, 6500);
        return Finish(l, r, 0.55);
    }

    private static (double[] L, double[] R) Sub808(int note, int layer, int rr, bool release, Rng rng)
    {
        double f0 = Hz(note), ph = 0, drive = layer == 0 ? 1.0 : 3.6;
        var (l, r) = Buf(2.8);
        for (int i = 0; i < l.Length; i++)
        {
            double t = i / (double)Rate;
            ph += f0 * Cents(2600 * Math.Exp(-t / 0.012) + 180 * Math.Exp(-t / 0.07)) / Rate;
            double e = Math.Min(1, t / 0.0008) * Math.Exp(-t / 0.95);
            double click = i < 480 ? rng.Next() * Env(i, 0, 0.0012) * 0.4 * layer : 0;
            double s = Math.Tanh(Math.Sin(Tau * ph) * e * drive + 0.12 * layer * e) + click;
            l[i] = s; r[i] = s;
        }
        if (layer == 1) { Lp(l, 3000); Lp(r, 3000); }
        return Finish(l, r, layer == 0 ? 0.55 : 0.85);
    }

    private static (double[] L, double[] R) VoxChop(int note, int layer, int rr, bool release, Rng rng)
    {
        double f0 = Hz(note), ph = rng.Next01(), up = Math.Pow(2, (note - 60) / 48.0);
        var x = new double[(int)(0.9 * Rate)];
        for (int i = 0; i < x.Length; i++)
        {
            double t = i / (double)Rate, scoop = -220 * Math.Exp(-t / 0.035) + 18 * Math.Sin(Tau * 5.5 * t) * Math.Min(1, t / 0.3);
            x[i] = (Saw(ref ph, f0 * Cents(scoop) / Rate) + rng.Next() * (0.1 + 0.9 * Math.Exp(-t / 0.018))) * Math.Min(1, t / 0.006) * Math.Exp(-t / 0.42);
        }
        Lp(x, 2600);
        // Two vowels, one fading into the other: oo → oh, or eh → ee.
        (double, double, double)[] a = layer == 0 ? new[] { (330 * up, 6.0, 1.0), (780 * up, 7, 0.6), (2500 * up, 9, 0.3) } : new[] { (560 * up, 6.0, 1.0), (1780 * up, 9, 0.9), (2550 * up, 9, 0.6) };
        (double, double, double)[] b = layer == 0 ? new[] { (470 * up, 6.0, 1.0), (880 * up, 7, 0.8), (2700 * up, 9, 0.3) } : new[] { (310 * up, 6.0, 1.0), (2250 * up, 10, 1.1), (3050 * up, 9, 0.8) };
        var from = Resonate(x, 0.02, a); var to = Resonate(x, 0.02, b);
        var l = new double[x.Length]; var r = new double[x.Length];
        for (int i = 0; i < x.Length; i++)
        {
            double m = Math.Clamp((i / (double)Rate - 0.06) / 0.16, 0, 1), s = from[i] * (1 - m) + to[i] * m;
            l[i] = s; r[i] = i >= 420 ? 0.75 * s + 0.35 * l[i - 420] : 0.75 * s;     // a short slap on one side
        }
        return Finish(l, r, layer == 0 ? 0.4 : 0.75);
    }
}
