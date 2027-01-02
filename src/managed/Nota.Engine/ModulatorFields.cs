// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.Engine;

/// <summary>A CV node's control that takes automation (specs/164), by the field number
/// <see cref="ModulatorCollection.SetFieldById"/> takes. <paramref name="Levels"/> is 0 for a
/// continuous field and the number of choices for a stepped one.</summary>
public readonly record struct ModulatorField(int Id, string Name, float Min, float Max, int Levels = 0);

/// <summary>The automatable fields of each kind of CV node, as its own controls order and range
/// them. The engine keeps the same list and refuses a lane on any other field.</summary>
public static class ModulatorFields
{
    public const int Choice = 0, TempoSync = 1, RateHz = 2, RateSyncBeats = 3, Depth = 4, Phase = 5,
        Attack = 6, Release = 7, Decay = 8, Sustain = 9, MathOffset = 12;
    /// <summary>The cycle of LFO, Random and Steps (specs/170); cables, not lanes, drive these.</summary>
    public const int RateUnit = 19, PhaseUnit = 20, PhaseBeats = 21, PhaseMs = 22, Retrigger = 23, Min = 24, Max = 25,
        SlideAfter = 26, SlideAfterUnit = 27, SlideBefore = 28, SlideBeforeUnit = 29,
        StepCount = 30, StepMode = 31, GateLength = 32, WavePosition = 33, Seed = 34, WarpAmount = 40;

    private static readonly ModulatorField[] Lfo =
    [
        new(Choice, "Waveform", 0, 4, 5), new(RateHz, "Rate (Hz)", 0.01f, 20), new(RateSyncBeats, "Rate (sync)", 0.0625f, 4),
        new(Depth, "Depth", 0, 1), new(Phase, "Phase", 0, 1),
    ];
    private static readonly ModulatorField[] Cycle = Lfo[1..];   // Random and Steps have no waveform
    private static readonly ModulatorField[] Follower =
        [new(Attack, "Attack", 0.1f, 500), new(Release, "Release", 1, 2000), new(Depth, "Depth", 0, 1)];
    private static readonly ModulatorField[] MidiToCv =
        [new(Choice, "Source", 0, 2, 3), new(Attack, "Smooth", 0.1f, 500), new(Depth, "Depth", 0, 1)];
    private static readonly ModulatorField[] Adsr =
    [
        new(Attack, "Attack", 0.1f, 2000), new(Decay, "Decay", 1, 2000), new(Sustain, "Sustain", 0, 1),
        new(Release, "Release", 1, 4000), new(Depth, "Depth", 0, 1),
    ];
    private static readonly ModulatorField[] Macro = [new(Depth, "Macro", 0, 1)];
    private static readonly ModulatorField[] Math =
        [new(Choice, "Operation", 0, 6, 7), new(Depth, "Gain", 0, 2), new(MathOffset, "Offset", -1, 1)];

    public static IReadOnlyList<ModulatorField> Of(ModulatorKind kind) => kind switch
    {
        ModulatorKind.Lfo => Lfo,
        ModulatorKind.Random or ModulatorKind.Steps => Cycle,
        ModulatorKind.EnvelopeFollower => Follower,
        ModulatorKind.MidiToCv => MidiToCv,
        ModulatorKind.Adsr => Adsr,
        ModulatorKind.Macro => Macro,
        ModulatorKind.Math => Math,
        _ => [],   // a Scope only shows
    };

    public static bool TryGet(ModulatorKind kind, int field, out ModulatorField found)
    {
        foreach (var f in Of(kind))
            if (f.Id == field) { found = f; return true; }
        found = default;
        return false;
    }
}
