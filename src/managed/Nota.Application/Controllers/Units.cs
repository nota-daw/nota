// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// A parameter's value in its own units (specs/163 FR-003): the number a picture draws with and
// the text a knob prints. The formats follow the device cards; the spaces are plain, because a
// controller's screen and the LED font have no thin one.

using System.Globalization;

namespace Nota.Application.Controllers;

public enum UnitKind { Word, Number, Percent, Hz, Seconds, Db, Semitones, Cents, Octaves }

/// <summary>A value in base units (Hz, seconds, dB, a fraction for <see cref="UnitKind.Percent"/>)
/// and as the device card prints it.</summary>
public readonly record struct Reading(double Value, UnitKind Kind, string Text);

public static class Units
{
    public const string Minus = "\u2212";
    private static readonly CultureInfo Culture = MakeCulture();

    private static CultureInfo MakeCulture()
    {
        var c = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        c.NumberFormat.NegativeSign = Minus;
        return CultureInfo.ReadOnly(c);
    }

    public static double Exp(double v, double lo, double hi) => lo * Math.Pow(hi / lo, Math.Clamp(v, 0, 1));
    public static int Index(double v, int steps) => Math.Clamp((int)Math.Round(v * (steps - 1), MidpointRounding.AwayFromZero), 0, steps - 1);
    public static string Str(double v, string format) => v.ToString(format, Culture);

    // ---- text ----------------------------------------------------------------------------------

    public static string Db(double db, bool signed = false) => double.IsNegativeInfinity(db) || db <= -99
        ? Minus + "∞ dB" : Math.Abs(db) < 0.05 ? "0.0 dB"
        : Str(db, signed ? "+0.0;\u22120.0;0.0" : "0.0") + " dB";

    /// <summary>"C", "30L", "100R".</summary>
    public static string Pan(double norm, int scale)
    {
        int p = (int)Math.Round((norm - 0.5) * 2 * scale);
        return p == 0 ? "C" : Math.Abs(p).ToString(Culture) + (p < 0 ? "L" : "R");
    }

    public static string Signed(double v, string format, string unit)
        => Str(v, "+" + format + ";" + Minus + format + ";0") + (unit.Length > 0 ? " " + unit : "");

    public static string Time(double s) => s >= 0.9995 ? Str(s, s >= 9.995 ? "0.0" : "0.00") + " s"
        : s >= 0.00995 ? Str(s * 1000, "0") + " ms" : Str(s * 1000, "0.0") + " ms";

    public static string Hertz(double hz) => hz >= 999.5 ? Str(hz / 1000, hz < 9950 ? "0.0" : "0") + " kHz"
        : hz >= 9.995 ? Str(hz, "0") + " Hz" : Str(hz, hz < 0.995 ? "0.00" : "0.0") + " Hz";

    public static string Percent(double fraction) => Str(fraction * 100, "0") + " %";

    // ---- readings ------------------------------------------------------------------------------

    public static Reading Hz(double hz) => new(hz, UnitKind.Hz, Hertz(hz));
    public static Reading Sec(double s) => new(s, UnitKind.Seconds, Time(s));
    /// <summary>A time that is switched off at the bottom of its travel.</summary>
    public static Reading SecOrOff(double v, double s) => v <= 0.0015 ? new(0, UnitKind.Seconds, "off") : Sec(s);
    public static Reading Level(double db, bool signed = false) => new(Math.Max(db, -120), UnitKind.Db, Db(db, signed));
    /// <summary>A linear gain as dB.</summary>
    public static Reading Gain(double linear) => Level(linear <= 0.001 ? double.NegativeInfinity : 20 * Math.Log10(linear));
    public static Reading Pct(double fraction) => new(fraction, UnitKind.Percent, Percent(fraction));
    /// <summary>A normalized value around its centre: −100 … +100 %.</summary>
    public static Reading Bi(double v) => new((v - 0.5) * 2, UnitKind.Percent, Signed((v - 0.5) * 200, "0", "%"));
    public static Reading St(double st, string format = "0") => new(st, UnitKind.Semitones, Signed(st, format, "st"));
    public static Reading Ct(double cents) => new(cents, UnitKind.Cents, Signed(Math.Round(cents), "0", "ct"));
    public static Reading Oct(double octaves) => new(octaves, UnitKind.Octaves, Signed(octaves, "0.0", "oct"));
    public static Reading Num(double v, string format = "0", string suffix = "") => new(v, UnitKind.Number, Str(v, format) + suffix);
    public static Reading SignedNum(double v, string format = "0", string unit = "") => new(v, UnitKind.Number, Signed(v, format, unit));
    public static Reading Deg(double degrees) => new(degrees, UnitKind.Number, Str(degrees, "0") + "°");
    public static Reading PanOf(double v, int scale = 100) => new((v - 0.5) * 2, UnitKind.Percent, Pan(v, scale));
    public static Reading Word(string text, double value = 0) => new(value, UnitKind.Word, text);
    public static Reading Pick(double v, string[] names) => new(Index(v, names.Length), UnitKind.Word, names[Index(v, names.Length)]);
    public static Reading OnOff(double v) => new(v >= 0.5 ? 1 : 0, UnitKind.Word, v >= 0.5 ? "on" : "off");

    private static readonly string[] NoteNames = { "C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B" };
    public static string Note(int midi) => NoteNames[(midi % 12 + 12) % 12] + (midi / 12 - 1).ToString(Culture);
}
