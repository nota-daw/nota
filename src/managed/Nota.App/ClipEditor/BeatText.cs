// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Clip positions and lengths as bars.beats.16ths (specs/125, US10): a position counts from
// 1 ("9.1.1" is the start of bar 9), a length from 0 ("4.0.0" is four bars). Typing may leave
// out the trailing parts ("9" is bar 9, "0.2" is two beats). Pure, so the smoke test checks
// that what is shown reads back as the same value.

using System;
using System.Globalization;

namespace Nota.App;

public static class BeatText
{
    public static string Position(double beat, int beatsPerBar, IFormatProvider culture)
    {
        int bpb = Math.Max(1, beatsPerBar);
        int bar = (int)Math.Floor(beat / bpb) + 1, be = (int)Math.Floor(beat % bpb) + 1, six = (int)Math.Round(beat % 1 * 4) + 1;
        if (six > 4) { six = 1; be++; }
        if (be > bpb) { be = 1; bar++; }
        return string.Format(culture, "{0}.{1}.{2}", bar, be, six);
    }

    public static string Duration(double beats, int beatsPerBar, IFormatProvider culture)
    {
        int bpb = Math.Max(1, beatsPerBar);
        int bars = (int)Math.Floor(beats / bpb), be = (int)Math.Floor(beats % bpb), six = (int)Math.Round(beats % 1 * 4);
        if (six > 3) { six = 0; be++; }
        if (be > bpb - 1) { be = 0; bars++; }
        return string.Format(culture, "{0}.{1}.{2}", bars, be, six);
    }

    /// <summary>A typed position ("9", "9.2", "9.2.3"; parts count from 1) in beats from the
    /// timeline's start, or null when it does not read as one.</summary>
    public static double? ParsePosition(string typed, int beatsPerBar)
    {
        if (Parts(typed) is not { } p) return null;
        int bpb = Math.Max(1, beatsPerBar);
        int bar = p[0], beat = p.Length > 1 ? p[1] : 1, six = p.Length > 2 ? p[2] : 1;
        if (bar < 1 || beat < 1 || beat > bpb || six < 1 || six > 4) return null;
        return (bar - 1d) * bpb + (beat - 1) + (six - 1) / 4d;
    }

    /// <summary>A typed length ("4", "4.0", "0.2.1"; parts count from 0) in beats, or null.</summary>
    public static double? ParseDuration(string typed, int beatsPerBar)
    {
        if (Parts(typed) is not { } p) return null;
        int bpb = Math.Max(1, beatsPerBar);
        int bars = p[0], beats = p.Length > 1 ? p[1] : 0, six = p.Length > 2 ? p[2] : 0;
        if (bars < 0 || beats < 0 || beats >= bpb || six < 0 || six > 3) return null;
        return bars * (double)bpb + beats + six / 4d;
    }

    private static int[]? Parts(string typed)
    {
        var parts = typed.Trim().Split('.', ':');
        if (parts.Length is < 1 or > 3) return null;
        var values = new int[parts.Length];
        for (int i = 0; i < parts.Length; i++)
            if (!int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out values[i])) return null;
        return values;
    }
}
