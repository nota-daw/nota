// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Runtime.InteropServices;

namespace Nota.Engine.Interop;

/// <summary>Shapes, curves, wavetables and live values of modulation (specs/170).</summary>
internal static partial class NativeMethods
{
    [StructLayout(LayoutKind.Sequential)]
    internal unsafe struct NativeModulatorShape
    {
        public int PointCount;
        public fixed float X[ModulatorShape.MaxPoints];
        public fixed float Y[ModulatorShape.MaxPoints];
        public int WarpCount;
        public fixed int Warps[ModulatorShape.MaxWarps];
        public fixed float Amounts[ModulatorShape.MaxWarps];
        public fixed float Steps[ModulatorShape.MaxSteps];
    }

    [StructLayout(LayoutKind.Sequential)]
    internal unsafe struct NativeCvCurve
    {
        public int Kind, PointCount;
        public fixed float X[CvCurve.MaxPoints];
        public fixed float Y[CvCurve.MaxPoints];
    }

    [StructLayout(LayoutKind.Sequential)]
    internal readonly record struct NativeCvTargetState(float Base, float Low, float High, float Live, int Sources);

    [LibraryImport(Library, EntryPoint = "nota_track_modulator_shape")]
    internal static partial int ReadModulatorShape(EngineHandle engine, int trackId, int modId, out NativeModulatorShape shape);

    [LibraryImport(Library, EntryPoint = "nota_track_modulator_set_shape")]
    internal static unsafe partial int SetModulatorShape(EngineHandle engine, int trackId, int modId,
        in NativeModulatorShape shape, int* warpsFrom);

    [LibraryImport(Library, EntryPoint = "nota_track_replace_modulator")]
    internal static partial int ReplaceModulator(EngineHandle engine, int trackId, int modId, int kind);

    [LibraryImport(Library, EntryPoint = "nota_track_modulator_preview")]
    internal static unsafe partial int ModulatorPreview(EngineHandle engine, int trackId, int modId, int warps, float* output, int cap);

    [LibraryImport(Library, EntryPoint = "nota_track_modulator_cycle")]
    internal static partial double ModulatorCycle(EngineHandle engine, int trackId, int modId);

    [LibraryImport(Library, EntryPoint = "nota_track_modulator_live")]
    internal static partial float ModulatorLive(EngineHandle engine, int trackId, int modId, int field);

    [LibraryImport(Library, EntryPoint = "nota_track_modulator_set_table", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int SetModulatorTable(EngineHandle engine, int trackId, int modId, AuroraTableHandle table, int bank, string? missing);

    internal static int SetModulatorBank(EngineHandle engine, int trackId, int modId, int bank, string? missing)
    {
        using var none = new AuroraTableHandle(IntPtr.Zero);
        return SetModulatorTable(engine, trackId, modId, none, bank, missing);
    }

    [LibraryImport(Library, EntryPoint = "nota_track_modulator_table_info")]
    internal static partial int ModulatorTableInfo(EngineHandle engine, int trackId, int modId, out NotaAuroraTableInfoRaw info);

    [LibraryImport(Library, EntryPoint = "nota_track_modulator_table_read")]
    internal static unsafe partial long ModulatorTableRead(EngineHandle engine, int trackId, int modId, float* output, long cap);

    [LibraryImport(Library, EntryPoint = "nota_routing_restore_numbered_cv")]
    internal static partial int RestoreNumberedCv(EngineHandle engine, int owner, in NativeCvRoute route, float baseValue, int number);

    [LibraryImport(Library, EntryPoint = "nota_routing_cv_curve")]
    internal static partial int RoutingCvCurve(EngineHandle engine, int owner, ulong id, out NativeCvCurve curve);

    [LibraryImport(Library, EntryPoint = "nota_routing_set_cv_curve")]
    internal static partial int SetRoutingCvCurve(EngineHandle engine, int owner, ulong id, in NativeCvCurve curve);

    [LibraryImport(Library, EntryPoint = "nota_routing_cv_live")]
    internal static partial int RoutingCvLive(EngineHandle engine, int owner, ulong id, out CvLive live);

    [LibraryImport(Library, EntryPoint = "nota_routing_cv_target")]
    internal static partial int RoutingCvTarget(EngineHandle engine, int owner, in NativeCvRoute route, out NativeCvTargetState state);

    [LibraryImport(Library, EntryPoint = "nota_routing_clear_cv_target")]
    internal static partial int ClearRoutingCvTarget(EngineHandle engine, int owner, in NativeCvRoute route);
}
