// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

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
            s.ScopeWindowBeats, s.ScopeZoom, s.ScopeTrigger, s.ScopeHeight), state.InputA, state.InputB);
    }

    /// <summary>Create a source with saved settings. Connect its inputs after all sources exist.</summary>
    public int RestoreModulator(ModulatorKind kind, ModulatorSettings settings)
    {
        var native = new NativeMethods.NativeModulatorSettings(settings.Waveform, settings.TempoSync ? 1 : 0,
            settings.RateHz, settings.RateSyncBeats, settings.Depth, settings.Phase, settings.Attack, settings.Release,
            settings.Decay, settings.Sustain, settings.MathOffset, settings.ScopeWindowMs, settings.ScopeSync ? 1 : 0,
            settings.ScopeWindowBeats, settings.ScopeZoom, settings.ScopeTrigger, settings.ScopeHeight);
        return NativeMethods.RestoreModulator(Handle, _track.Id, (int)kind, in native);
    }
}

public readonly record struct ModulatorSettings(int Waveform, bool TempoSync, float RateHz, float RateSyncBeats,
    float Depth, float Phase, float Attack, float Release, float Decay, float Sustain, float MathOffset,
    float ScopeWindowMs, bool ScopeSync, float ScopeWindowBeats, int ScopeZoom, int ScopeTrigger, float ScopeHeight);

public readonly record struct ModulatorState(int Id, ModulatorKind Kind, ModulatorSettings Settings, int InputA, int InputB);
