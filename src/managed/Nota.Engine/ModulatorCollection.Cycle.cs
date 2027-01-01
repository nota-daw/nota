// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Diagnostics.CodeAnalysis;
using Nota.Engine.Interop;

namespace Nota.Engine;

/// <summary>The cycle modulators, and what a cable and a target can tell (specs/170).</summary>
public sealed partial class ModulatorCollection
{
    public unsafe ModulatorShape? ReadShape(int modulatorId)
    {
        if (NativeMethods.ReadModulatorShape(Handle, _track.Id, modulatorId, out var s) == 0) return null;
        var warps = new ModulatorWarp[s.WarpCount];
        for (int i = 0; i < warps.Length; i++) warps[i] = new((ModulatorWarpKind)s.Warps[i], s.Amounts[i]);
        return new(Points(s.X, s.Y, s.PointCount), warps, new ReadOnlySpan<float>(s.Steps, ModulatorShape.MaxSteps).ToArray());
    }

    /// <summary>Replace the shape as one undo step. <paramref name="warpsFrom"/> names the place each warp
    /// had before (-1 = new), so cables into its amount follow it. Omit it when no warp moved.</summary>
    public unsafe bool SetShape(int modulatorId, ModulatorShape shape, ReadOnlySpan<int> warpsFrom = default)
    {
        ArgumentNullException.ThrowIfNull(shape);
        if (shape.Points.Count > ModulatorShape.MaxPoints || shape.Warps.Count > ModulatorShape.MaxWarps) return false;
        var s = new NativeMethods.NativeModulatorShape { PointCount = shape.Points.Count, WarpCount = shape.Warps.Count };
        for (int i = 0; i < shape.Points.Count; i++) (s.X[i], s.Y[i]) = (shape.Points[i].X, shape.Points[i].Y);
        int* from = stackalloc int[ModulatorShape.MaxWarps];
        for (int i = 0; i < shape.Warps.Count; i++)
        {
            (s.Warps[i], s.Amounts[i]) = ((int)shape.Warps[i].Kind, shape.Warps[i].Amount);
            from[i] = warpsFrom.IsEmpty ? i : i < warpsFrom.Length ? warpsFrom[i] : -1;
        }
        for (int i = 0; i < Math.Min(shape.Steps.Count, ModulatorShape.MaxSteps); i++) s.Steps[i] = shape.Steps[i];
        return NativeMethods.SetModulatorShape(Handle, _track.Id, modulatorId, in s, from) != 0;
    }

    /// <summary>Change the kind and keep the id, the cables and the settings both kinds have. Returns how many
    /// cables went with fields the new kind lacks, or -1 when refused: Math and Scope have inputs.</summary>
    public int Replace(int modulatorId, ModulatorKind kind) =>
        NativeMethods.ReplaceModulator(Handle, _track.Id, modulatorId, (int)kind);

    /// <summary>What the modulator's graph draws, −1 to 1: an LFO's cycle with its first <paramref name="warps"/>
    /// warps (-1 = all), eight steps of Random around now, or the pattern of Steps.</summary>
    public unsafe int ReadPreview(int modulatorId, Span<float> output, int warps = -1)
    {
        fixed (float* pointer = output)
            return NativeMethods.ModulatorPreview(Handle, _track.Id, modulatorId, warps, pointer, output.Length);
    }

    /// <summary>Cycles so far with the Phase in them: the fraction is the place in the cycle or step.</summary>
    public double ReadCycle(int modulatorId) => NativeMethods.ModulatorCycle(Handle, _track.Id, modulatorId);

    /// <summary>A field as its cables move it now, or its own value when nothing does.</summary>
    public float ReadLiveField(int modulatorId, int field) => NativeMethods.ModulatorLive(Handle, _track.Id, modulatorId, field);

    /// <summary>Play one of Aurora's banks (0 Analog, 1 Pulse, 2 Formant, 3 Chroma).</summary>
    public bool SetWavetableBank(int modulatorId, int bank) =>
        NativeMethods.SetModulatorBank(Handle, _track.Id, modulatorId, bank, null) != 0;

    public bool SetWavetable(int modulatorId, AuroraWavetable table)
    {
        ArgumentNullException.ThrowIfNull(table);
        return NativeMethods.SetModulatorTable(Handle, _track.Id, modulatorId, table.Handle, -1, null) != 0;
    }

    /// <summary>Remember the name of a wavetable that could not be restored, and play its saved frame if there is one.</summary>
    public bool SetMissingWavetable(int modulatorId, string name, AuroraWavetable? frame = null) =>
        (frame is null ? NativeMethods.SetModulatorBank(Handle, _track.Id, modulatorId, -1, name)
            : NativeMethods.SetModulatorTable(Handle, _track.Id, modulatorId, frame.Handle, -1, name)) != 0;

    /// <summary>The wavetable, and the bank it is or -1.</summary>
    public (int Bank, AuroraWavetableInfo Info) ReadWavetable(int modulatorId)
    {
        int bank = NativeMethods.ModulatorTableInfo(Handle, _track.Id, modulatorId, out var raw);
        return (bank, AuroraWavetable.ToInfo(raw));
    }

    public unsafe float[] ReadWavetableFrames(int modulatorId)
    {
        var handle = Handle;
        long count = NativeMethods.ModulatorTableRead(handle, _track.Id, modulatorId, null, 0);
        if (count is <= 0 or > int.MaxValue) return [];
        var frames = new float[count];
        fixed (float* pointer = frames)
            return NativeMethods.ModulatorTableRead(handle, _track.Id, modulatorId, pointer, count) == count ? frames : [];
    }

    /// <summary>Restore a saved cable with its number, so that other cables can name it.</summary>
    public bool RestoreCvRoute(CvRoute route, float baseValue, int number) =>
        NativeMethods.RestoreNumberedCv(Handle, _track.Id, ToNative(route), baseValue, number) != 0;

    public unsafe CvCurve ReadCvCurve(ulong identity) =>
        NativeMethods.RoutingCvCurve(Handle, _track.Id, identity, out var c) == 0 ? CvCurve.Linear
            : new((CvCurveKind)c.Kind, Points(c.X, c.Y, c.PointCount));

    /// <summary>How the cable answers its source. One undo step.</summary>
    public unsafe bool SetCvCurve(ulong identity, CvCurve curve)
    {
        ArgumentNullException.ThrowIfNull(curve);
        if (curve.Points.Count > CvCurve.MaxPoints) return false;
        var c = new NativeMethods.NativeCvCurve { Kind = (int)curve.Kind, PointCount = curve.Points.Count };
        for (int i = 0; i < curve.Points.Count; i++) (c.X[i], c.Y[i]) = (curve.Points[i].X, curve.Points[i].Y);
        return NativeMethods.SetRoutingCvCurve(Handle, _track.Id, identity, in c) != 0;
    }

    public bool TryReadCvLive(ulong identity, out CvLive live) => NativeMethods.RoutingCvLive(Handle, _track.Id, identity, out live) != 0;

    /// <summary>Where a modulated target stands. Only the target half of <paramref name="route"/> counts.</summary>
    public bool TryReadCvTarget(CvRoute route, [NotNullWhen(true)] out CvTargetState? state)
    {
        bool found = NativeMethods.RoutingCvTarget(Handle, _track.Id, ToNative(route), out var s) != 0;
        state = found ? new(s.Base, s.Low, s.High, s.Live, s.Sources) : null;
        return found;
    }

    /// <summary>Remove every cable into a target as one undo step; returns how many.</summary>
    public int ClearCvTarget(CvRoute route) => NativeMethods.ClearRoutingCvTarget(Handle, _track.Id, ToNative(route));

    private static unsafe ShapePoint[] Points(float* x, float* y, int count)
    {
        var points = new ShapePoint[count];
        for (int i = 0; i < count; i++) points[i] = new(x[i], y[i]);
        return points;
    }
}

/// <summary>The modulator fields that native code names by number (see nota_engine.h).</summary>
public static class ModulatorField
{
    public const int Waveform = 0, TempoSync = 1, RateHz = 2, RateBeats = 3, Amount = 4, Phase = 5;
    public const int RateUnit = 19, PhaseUnit = 20, PhaseBeats = 21, PhaseMs = 22, Retrigger = 23, Min = 24, Max = 25;
    public const int SlideAfter = 26, SlideAfterUnit = 27, SlideBefore = 28, SlideBeforeUnit = 29;
    public const int StepCount = 30, StepMode = 31, GateLength = 32, WavePosition = 33, Seed = 34, WarpAmount = 40;
}

public readonly record struct ShapePoint(float X, float Y);
public enum ModulatorWarpKind { Bend, Skew, Mirror, Fold, Sync, Quantize, Smooth }
public readonly record struct ModulatorWarp(ModulatorWarpKind Kind, float Amount);

/// <summary>An LFO's drawn points and warps, and the values of Steps. Points and steps run from 0 to 1.</summary>
public sealed record ModulatorShape(IReadOnlyList<ShapePoint> Points, IReadOnlyList<ModulatorWarp> Warps, IReadOnlyList<float> Steps)
{
    public const int MaxPoints = 64, MaxWarps = 16, MaxSteps = 32;
}

public enum CvCurveKind { Linear, Exponential, Logarithmic, S, Drawn }

public sealed record CvCurve(CvCurveKind Kind, IReadOnlyList<ShapePoint> Points)
{
    public const int MaxPoints = 32;
    public static CvCurve Linear { get; } = new(CvCurveKind.Linear, []);
}

/// <summary>A cable's depth now, as other cables move it, what its source gives and what that can reach.</summary>
[System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
public readonly record struct CvLive(float Depth, float Source, float Low, float High)
{
    /// <summary>The source as a share 0 to 1 of its reach.</summary>
    public double Share => High - Low > 1e-9f ? Math.Clamp((Source - Low) / (High - Low), 0, 1) : 0;
}

/// <summary>Shares 0 to 1 of the target's range: its own value, how far its cables reach, and its value now.</summary>
public readonly record struct CvTargetState(float Base, float Low, float High, float Live, int Sources);
