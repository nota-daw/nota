// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The SoundFont instrument (built-in kind 21, specs/134) — the engine's value maps in one
// place for the card and the MCP server: what each normalized control means, the telemetry
// layout scopeRead fills, and the status codes. Mirrors SoundFontParams.h and
// SoundFontInstrument.cpp; the parameter order is the saved state layout and is APPEND-ONLY.

using System;
using System.Globalization;

namespace Nota.Application;

public static class SoundFontModel
{
    public const int Kind = 21;

    // Parameters (contracts/state-blob.md) — APPEND-ONLY.
    public const int Volume = 0, Pan = 1, Transpose = 2, Fine = 3, Attack = 4, Decay = 5, Sustain = 6, Release = 7,
        ParamCount = 8;

    public static readonly string[] ParamIds = { "volume", "pan", "transpose", "fine", "attack", "decay", "sustain", "release" };
    // The envelope defaults (5 ms, 300 ms, full, 300 ms) stand until a file's own values replace them.
    public static readonly float[] Defaults = { 0.70710678f, 0.5f, 0.5f, 0.5f, 0.22378f, 0.71279f, 1f, 0.71279f };

    // scopeRead layout (data-model.md § Telemetry) — APPEND-ONLY.
    public const int ScStatus = 0, ScProgress = 1, ScVoices = 2, ScPresetFound = 3, ScBank = 4, ScProgram = 5,
        ScPeak = 6, ScReason = 7, ScEnvDelay = 8, ScEnvAttack = 9, ScEnvHold = 10, ScEnvDecay = 11,
        ScEnvSustain = 12, ScEnvRelease = 13, ScVoiceStage = 16, ScVoiceProgress = 17,
        ScFileAttack = 18, ScFileDecay = 19, ScFileSustain = 20, ScFileRelease = 21, ScHolders = 22, ScopeLength = 24;

    public enum Status { Empty = 0, Loading = 1, Ready = 2, Missing = 3, Unplayable = 4 }

    /// <summary>Why a file can't be played (telemetry ScReason).</summary>
    public enum Reason { None = 0, NotSf2 = 1, Truncated = 2, Unsupported = 3, Inconsistent = 4, Missing = 5 }

    public const int VoiceLimit = 64;

    /// <summary>The plug-in category token the browser shelves SoundFonts by (DeviceCategories).</summary>
    public const string CategoryToken = "sampler";
    /// <summary>Search words every SoundFont row matches, beside its file and preset names.</summary>
    public const string SearchWords = "soundfont sf2 sampler";

    // ---- value maps (the engine's) -------------------------------------------------------
    /// <summary>Linear gain: 2·v² (0.7071 = unity, 1 = +6 dB).</summary>
    public static double VolumeGain(float v) => 2.0 * Math.Clamp(v, 0f, 1f) * Math.Clamp(v, 0f, 1f);
    /// <summary>Volume in dB; null = silent.</summary>
    public static double? VolumeDb(float v)
    {
        double g = VolumeGain(v);
        return g <= 1e-6 ? null : 20.0 * Math.Log10(g);
    }
    public static double PanOf(float v) => (Math.Clamp(v, 0f, 1f) - 0.5) * 2.0;
    public static int TransposeSemis(float v) => (int)Math.Round((Math.Clamp(v, 0f, 1f) - 0.5) * 48.0);
    public static float TransposeValue(int semis) => (float)(0.5 + Math.Clamp(semis, -24, 24) / 48.0);
    public static double FineCents(float v) => (Math.Clamp(v, 0f, 1f) - 0.5) * 200.0;
    /// <summary>Attack / decay / release in seconds: 0 … 3 s on a log scale, (3001^v − 1) / 1000.</summary>
    public static double TimeSeconds(float v) => (Math.Pow(TimeBase, Math.Clamp(v, 0f, 1f)) - 1.0) / 1000.0;
    /// <summary>The Attack / Decay / Release value for a time in seconds (<see cref="TimeSeconds"/> inverted).</summary>
    public static float TimeValue(double seconds) => (float)(Math.Log(Math.Clamp(seconds, 0.0, 3.0) * 1000.0 + 1.0) / Math.Log(TimeBase));
    private const double TimeBase = 3001.0;

    // ---- readouts ---------------------------------------------------------------------------
    public static string FormatVolume(float v) =>
        VolumeDb(v) is double db ? db.ToString("+0.0;-0.0;0.0", CultureInfo.InvariantCulture) + " dB" : "−∞ dB";
    public static string FormatPan(float v)
    {
        int p = (int)Math.Round(PanOf(v) * 50.0);
        return p == 0 ? "C" : p < 0 ? $"{-p}L" : $"{p}R";
    }
    public static string FormatTranspose(float v)
    {
        int s = TransposeSemis(v);
        return s == 0 ? "0 st" : s.ToString("+0;-0", CultureInfo.InvariantCulture) + " st";
    }
    public static string FormatFine(float v)
    {
        int c = (int)Math.Round(FineCents(v));
        return c == 0 ? "0 ct" : c.ToString("+0;-0", CultureInfo.InvariantCulture) + " ct";
    }
    public static string FormatTime(float v) => FormatSeconds(TimeSeconds(v));
    public static string FormatSeconds(double seconds)
    {
        double ms = seconds * 1000.0;
        return ms >= 1000 ? (ms / 1000.0).ToString("0.00", CultureInfo.InvariantCulture) + " s"
             : ms.ToString(ms < 10 ? "0.0" : "0", CultureInfo.InvariantCulture) + " ms";
    }
    /// <summary>The Sustain control is the level itself: in dB.</summary>
    public static string FormatSustain(float v) =>
        v <= 1e-5f ? "−∞ dB" : (20.0 * Math.Log10(Math.Clamp(v, 0f, 1f))).ToString("0.0;-0.0;0.0", CultureInfo.InvariantCulture) + " dB";

    public static string Format(int param, float v) => param switch
    {
        Volume => FormatVolume(v),
        Pan => FormatPan(v),
        Transpose => FormatTranspose(v),
        Fine => FormatFine(v),
        Attack or Decay or Release => FormatTime(v),
        Sustain => FormatSustain(v),
        _ => v.ToString("0.00", CultureInfo.InvariantCulture),
    };

    public static int IndexOf(string id) => Array.IndexOf(ParamIds, id);
}
