// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// What a CV node, its fields and their values are called, in one place for the node's card, the
// automation lanes and their menus (specs/164).

using System;
using Nota.Application.Localization;
using Nota.Engine;

namespace Nota.App;

internal static class ModulatorText
{
    public static readonly string[] Waves = { Loc.T("modular.sine"), Loc.T("modular.tri"), Loc.T("modular.saw"), Loc.T("modular.sqr"), Loc.T("modular.rnd"), Loc.T("modular.draw"), Loc.T("modular.wavetable") };
    public static readonly string[] MidiSources = { Loc.T("modular.vel"), Loc.T("common.gate"), Loc.T("modular.note") };
    public static readonly string[] MathOps = { Loc.T("modular.add_2"), Loc.T("modular.subtract"), Loc.T("modular.multiply"), Loc.T("modular.invert"), Loc.T("modular.scale"), Loc.T("common.min"), Loc.T("modular.max") };

    /// <summary>"LFO 3", as the node's header names it.</summary>
    public static string Node(ModulatorKind kind, int id) => $"{ModularView.ModKindLabel((int)kind).title} {id}";

    public static string Field(ModulatorKind kind, int field) => (kind, field) switch
    {
        (ModulatorKind.Lfo, ModulatorFields.Choice) => Loc.T("modular.waveform"),
        (ModulatorKind.MidiToCv, ModulatorFields.Choice) => Loc.T("modular.source"),
        (ModulatorKind.Math, ModulatorFields.Choice) => Loc.T("modular.operation"),
        (ModulatorKind.MidiToCv, ModulatorFields.Attack) => Loc.T("modular.smooth"),
        (ModulatorKind.Macro, ModulatorFields.Depth) => Loc.T("modular.macro"),
        (ModulatorKind.Math, ModulatorFields.Depth) => Loc.T("modular.gain"),
        (ModulatorKind.Lfo or ModulatorKind.Random or ModulatorKind.Steps, ModulatorFields.Depth) => Loc.T("modular.amount"),
        (_, ModulatorFields.RateHz) => Loc.T("modular.rate_free"),
        (_, ModulatorFields.RateSyncBeats) => Loc.T("modular.rate_sync"),
        (_, ModulatorFields.Depth) => Loc.T("modular.depth"),
        (_, ModulatorFields.Phase) => Loc.T("modular.phase"),
        (_, ModulatorFields.Attack) => Loc.T("common.attack"),
        (_, ModulatorFields.Release) => Loc.T("common.release"),
        (_, ModulatorFields.Decay) => Loc.T("common.decay"),
        (_, ModulatorFields.Sustain) => Loc.T("common.sustain"),
        (_, ModulatorFields.MathOffset) => Loc.T("modular.offset"),
        _ => Loc.T("arrangement.automation.param"),
    };

    public static string Level(ModulatorKind kind, int level)
    {
        var names = kind switch { ModulatorKind.Lfo => Waves, ModulatorKind.MidiToCv => MidiSources, ModulatorKind.Math => MathOps, _ => [] };
        return level >= 0 && level < names.Length ? names[level] : "";
    }

    public static string Value(ModulatorKind kind, int field, double v) => (kind, field) switch
    {
        (_, ModulatorFields.Choice) => Level(kind, (int)Math.Round(v)),
        (_, ModulatorFields.RateHz) => v.ToString("0.00", NotaNum.Culture) + "\u2009Hz",
        (_, ModulatorFields.RateSyncBeats) => Division(v),
        (ModulatorKind.Math, _) => v.ToString("0.00", NotaNum.Culture),
        (_, ModulatorFields.Phase) => (v * 360).ToString("0", NotaNum.Culture) + "°",
        (_, ModulatorFields.Depth or ModulatorFields.Sustain) => (v * 100).ToString("0", NotaNum.Culture) + "\u2009%",
        _ => v.ToString("0", NotaNum.Culture) + "\u2009ms",
    };

    private static string Division(double beats)
    {
        if (beats >= 3.5) return Loc.T("common.1_bar");
        int denom = (int)Math.Round(4.0 / Math.Max(0.0625, beats));
        return "1/" + Math.Clamp(denom, 1, 64);
    }
}
