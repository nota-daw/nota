// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Engine.Interop;

namespace Nota.Engine;

/// <summary>Modulation sources addressed by their current position or native ID on a track.</summary>
public sealed partial class ModulatorCollection
{
    private readonly Engine _engine;
    private readonly Track _track;

    internal ModulatorCollection(Engine engine, Track track)
    {
        _engine = engine;
        _track = track;
    }

    public int Count => NativeMethods.ModulatorCount(Handle, _track.Id);

    /// <summary>Add a modulator and return its current index, or -1 on failure.</summary>
    public int Add(ModulatorKind kind)
    {
        var handle = Handle;
        int id = NativeMethods.AddModulator(handle, _track.Id, (int)kind);
        if (id < 0) return -1;
        int count = NativeMethods.ModulatorCount(handle, _track.Id);
        for (int i = 0; i < count; i++)
            if (NativeMethods.ModulatorIdAt(handle, _track.Id, i) == id) return i;
        return -1;
    }

    public int AddId(ModulatorKind kind) => NativeMethods.AddModulator(Handle, _track.Id, (int)kind);
    public int GetIdAt(int index) => NativeMethods.ModulatorIdAt(Handle, _track.Id, index);
    public ModulatorKind GetKind(int index) => GetKindById(IdAt(Handle, index));
    public ModulatorKind GetKindById(int modulatorId) => (ModulatorKind)NativeMethods.ModulatorKind(Handle, _track.Id, modulatorId);
    public float GetValue(int index) => GetValueById(IdAt(Handle, index));
    public float GetValueById(int modulatorId) => NativeMethods.ModulatorValue(Handle, _track.Id, modulatorId);
    public float ReadField(int index, int field) => ReadFieldById(IdAt(Handle, index), field);
    public float ReadFieldById(int modulatorId, int field) => NativeMethods.ModulatorGet(Handle, _track.Id, modulatorId, field);
    public void SetField(int index, int field, float value) => SetFieldById(IdAt(Handle, index), field, value);
    public void SetFieldById(int modulatorId, int field, float value) =>
        EngineException.Check(NativeMethods.ModulatorSet(Handle, _track.Id, modulatorId, field, value), nameof(SetField));

    public bool Remove(int index) => RemoveById(IdAt(Handle, index));
    public bool RemoveById(int modulatorId) => NativeMethods.RemoveModulator(Handle, _track.Id, modulatorId) == EngineResult.Ok;

    public int ReadScope(int modulatorId, float[] output)
    {
        ArgumentNullException.ThrowIfNull(output);
        return NativeMethods.ModulatorScope(Handle, _track.Id, modulatorId, output, output.Length);
    }

    public int ReadScopeTimed(int modulatorId, float[] values, float[] deltaTimes)
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(deltaTimes);
        return NativeMethods.ModulatorScopeTimed(Handle, _track.Id, modulatorId, values, deltaTimes,
            Math.Min(values.Length, deltaTimes.Length));
    }

    public static int ScopeHistoryCapacity => NativeMethods.ScopeHistoryCapacity();

    /// <summary>Read the live trace using the Scope's current settings and transport tempo.</summary>
    public ScopeTraceInfo ReadScopeTrace(int modulatorId, Span<double> x, Span<float> y) =>
        ReadScopeTrace(modulatorId, x, y, default, default, -1);

    /// <summary>Lay out held samples using the Scope's current settings and transport tempo.</summary>
    public ScopeTraceInfo ReadScopeTrace(
        int modulatorId, Span<double> x, Span<float> y, ReadOnlySpan<float> heldValues, ReadOnlySpan<float> heldDeltaTimes) =>
        ReadScopeTrace(modulatorId, x, y, heldValues, heldDeltaTimes, Math.Min(heldValues.Length, heldDeltaTimes.Length));

    private unsafe ScopeTraceInfo ReadScopeTrace(int modulatorId, Span<double> x, Span<float> y,
        ReadOnlySpan<float> heldValues, ReadOnlySpan<float> heldDeltaTimes, int heldCount)
    {
        fixed (double* xPtr = x)
        fixed (float* yPtr = y, valuesPtr = heldValues, dtsPtr = heldDeltaTimes)
        {
            NativeMethods.ModulatorScopeTrace(Handle, _track.Id, modulatorId, xPtr, yPtr, Math.Min(x.Length, y.Length),
                valuesPtr, dtsPtr, heldCount, out var info);
            return new(info.Count, info.WindowSeconds, info.Zoom, info.Triggered != 0);
        }
    }

    public int ConnectTo(int index, AudioEffect effect, int parameterIndex)
    {
        ArgumentNullException.ThrowIfNull(effect);
        effect.Track.EnsureOwnedBy(_engine);
        var handle = Handle;
        return NativeMethods.AddCvLinkTo(handle, _track.Id, IdAt(handle, index), effect.Track.Id,
            effect.CurrentIndex(), parameterIndex);
    }

    private EngineHandle Handle
    {
        get { _track.EnsureAvailable(); return _engine.Handle; }
    }

    private int IdAt(EngineHandle handle, int index)
    {
        int id = NativeMethods.ModulatorIdAt(handle, _track.Id, index);
        return id >= 0 ? id : throw new ArgumentOutOfRangeException(nameof(index));
    }
}

public enum ModulatorKind { Lfo = 0, EnvelopeFollower = 1, MidiToCv = 2, Adsr = 3, Macro = 4, Math = 5, Scope = 6, Random = 7, Steps = 8 }

public readonly record struct ScopeTraceInfo(int Count, double WindowSeconds, int Zoom, bool Triggered);
