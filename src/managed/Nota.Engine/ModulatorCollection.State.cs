// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Engine.Interop;

namespace Nota.Engine;

public sealed partial class ModulatorCollection
{
    public ModulatorState? GetModulatorState(int index)
    {
        if (NativeMethods.ModulatorState(Handle, _track.Id, index, out var state) == 0) return null;
        var s = state.Settings;
        return new(state.Id, (ModulatorKind)state.Kind, new(s.Waveform, s.TempoSync != 0, s.RateHz, s.RateSyncBeats,
            s.Depth, s.Phase, s.Attack, s.Release, s.Decay, s.Sustain, s.MathOffset, s.ScopeWindowMs, s.ScopeSync != 0,
            s.ScopeWindowBeats, s.ScopeZoom, s.ScopeTrigger, s.ScopeHeight,
            RateUnit: s.RateUnit, PhaseUnit: s.PhaseUnit, PhaseBeats: s.PhaseBeats, PhaseMs: s.PhaseMs, Retrigger: s.Retrigger,
            Min: s.Min, Max: s.Max, SlideAfter: s.SlideAfter, SlideAfterUnit: s.SlideAfterUnit, SlideBefore: s.SlideBefore,
            SlideBeforeUnit: s.SlideBeforeUnit, StepCount: s.StepCount, StepMode: s.StepMode, GateLength: s.GateLength,
            WavePosition: s.WavePosition, Seed: s.Seed), state.InputA, state.InputB);
    }

    /// <summary>Create a source with saved settings. Connect its inputs after all sources exist.</summary>
    public int RestoreModulator(ModulatorKind kind, ModulatorSettings settings)
    {
        var native = new NativeMethods.NativeModulatorSettings(settings.Waveform, settings.TempoSync ? 1 : 0,
            settings.RateHz, settings.RateSyncBeats, settings.Depth, settings.Phase, settings.Attack, settings.Release,
            settings.Decay, settings.Sustain, settings.MathOffset, settings.ScopeWindowMs, settings.ScopeSync ? 1 : 0,
            settings.ScopeWindowBeats, settings.ScopeZoom, settings.ScopeTrigger, settings.ScopeHeight,
            RateUnit: settings.RateUnit, PhaseUnit: settings.PhaseUnit, PhaseBeats: settings.PhaseBeats, PhaseMs: settings.PhaseMs, Retrigger: settings.Retrigger,
            Min: settings.Min, Max: settings.Max, SlideAfter: settings.SlideAfter, SlideAfterUnit: settings.SlideAfterUnit, SlideBefore: settings.SlideBefore,
            SlideBeforeUnit: settings.SlideBeforeUnit, StepCount: settings.StepCount, StepMode: settings.StepMode, GateLength: settings.GateLength,
            WavePosition: settings.WavePosition, Seed: settings.Seed);
        return NativeMethods.RestoreModulator(Handle, _track.Id, (int)kind, in native);
    }
}

public readonly record struct ModulatorSettings(int Waveform, bool TempoSync, float RateHz, float RateSyncBeats,
    float Depth, float Phase, float Attack, float Release, float Decay, float Sustain, float MathOffset,
    float ScopeWindowMs, bool ScopeSync, float ScopeWindowBeats, int ScopeZoom, int ScopeTrigger, float ScopeHeight,
    int RateUnit = 0, int PhaseUnit = 0, float PhaseBeats = 0, float PhaseMs = 0, int Retrigger = 3, float Min = -1, float Max = 1,
    float SlideAfter = 0, int SlideAfterUnit = 0, float SlideBefore = 0, int SlideBeforeUnit = 0, int StepCount = 16, int StepMode = 0,
    float GateLength = 0.5f, float WavePosition = 0, int Seed = 0);

public readonly record struct ModulatorState(int Id, ModulatorKind Kind, ModulatorSettings Settings, int InputA, int InputB);
