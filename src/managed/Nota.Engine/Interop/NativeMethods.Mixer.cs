// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Runtime.InteropServices;

namespace Nota.Engine.Interop;

internal static partial class NativeMethods
{
    [LibraryImport(Library, EntryPoint = "nota_engine_set_master_volume")]
    internal static partial EngineResult SetMasterVolume(EngineHandle engine, float volume);

    [LibraryImport(Library, EntryPoint = "nota_engine_track_meter")]
    internal static partial int TrackMeter(EngineHandle engine, int trackId, out NativeStereoMeter meter);

    [LibraryImport(Library, EntryPoint = "nota_engine_read_track_meters")]
    internal static unsafe partial int ReadTrackMeters(EngineHandle engine, NativeTrackMeter* outEntries, int capacity);

    [LibraryImport(Library, EntryPoint = "nota_engine_master_meter")]
    internal static partial EngineResult MasterMeter(EngineHandle engine, out NativeStereoMeter meter);

    [LibraryImport(Library, EntryPoint = "nota_engine_cue_meter")]
    internal static partial EngineResult CueMeter(EngineHandle engine, out NativeStereoMeter meter);

    [LibraryImport(Library, EntryPoint = "nota_engine_set_cue_volume")]
    internal static partial EngineResult SetCueVolume(EngineHandle engine, float gain);

    [LibraryImport(Library, EntryPoint = "nota_engine_cue_volume")]
    internal static partial float CueVolume(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_set_pan_law")]
    internal static partial EngineResult SetPanLaw(EngineHandle engine, int law, int checkpoint);

    [LibraryImport(Library, EntryPoint = "nota_engine_pan_law")]
    internal static partial int PanLaw(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_master_volume")]
    internal static partial float MasterVolume(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_set_master_pan")]
    internal static partial EngineResult SetMasterPan(EngineHandle e, float pan);

    [LibraryImport(Library, EntryPoint = "nota_engine_master_pan")]
    internal static partial float MasterPan(EngineHandle e);

    [LibraryImport(Library, EntryPoint = "nota_engine_master_automation_selftest")]
    internal static partial int MasterAutomationSelfTest(EngineHandle e);
}

[StructLayout(LayoutKind.Sequential)]
internal struct NativeStereoMeter
{
    public float PeakLeft;
    public float PeakRight;
    public float RmsLeft;
    public float RmsRight;
}

[StructLayout(LayoutKind.Sequential)]
internal struct NativeTrackMeter
{
    public int TrackId;
    public NativeStereoMeter Meter;
}
