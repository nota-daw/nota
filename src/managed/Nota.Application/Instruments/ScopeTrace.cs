// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The Scope view's saved control fields, knob mappings and labels.

using System;
using System.Globalization;

namespace Nota.Application;

public static class ScopeTrace
{
    public const int FieldWindowMs = 13, FieldSync = 14, FieldWindowBeats = 15, FieldZoom = 16,
        FieldTrigger = 17, FieldHeight = 18;
    public const double MinWindowMs = 50, MaxWindowMs = 8000, DefaultWindowMs = 1000;
    public const double DefaultWindowBeats = 4;
    public const double MinHeight = 76, MaxHeight = 320;
    /// <summary>Vertical scale at 1×: ±1 CV with a little headroom.</summary>
    public const double Range = 1.15;

    /// <summary>The synced window steps, in beats (1/16 to 8 bars in 4/4).</summary>
    public static readonly float[] BeatSteps = { 0.25f, 0.5f, 1f, 2f, 4f, 8f, 16f, 32f };
    public static readonly int[] Zooms = { 1, 2, 4, 8 };

    /// <summary>The window knob's position for a value (log in ms, stepped in beats).</summary>
    public static double MsToKnob(double ms) =>
        Math.Log(Math.Clamp(ms, MinWindowMs, MaxWindowMs) / MinWindowMs) / Math.Log(MaxWindowMs / MinWindowMs);
    public static double KnobToMs(double frac) => MinWindowMs * Math.Pow(MaxWindowMs / MinWindowMs, Math.Clamp(frac, 0, 1));
    public static int BeatIndex(double beats)
    {
        int best = 0;
        for (int i = 1; i < BeatSteps.Length; i++)
            if (Math.Abs(BeatSteps[i] - beats) < Math.Abs(BeatSteps[best] - beats)) best = i;
        return best;
    }
    public static int ZoomIndex(double zoom) => zoom >= 6 ? 3 : zoom >= 3 ? 2 : zoom >= 1.5 ? 1 : 0;

    public static string MsLabel(double ms) => ms >= 1000
        ? (ms / 1000).ToString(ms >= 10000 ? "0" : "0.0#", CultureInfo.InvariantCulture) + " s"
        : ms.ToString("0", CultureInfo.InvariantCulture) + " ms";

    public static string BeatsLabel(double beats)
    {
        if (beats >= 4) { int bars = (int)Math.Round(beats / 4); return bars == 1 ? "1 bar" : $"{bars} bars"; }
        return "1/" + (int)Math.Round(4 / Math.Max(0.25, beats));
    }

    public static string ZoomLabel(int zoom) => zoom.ToString(CultureInfo.InvariantCulture) + "×";
}
