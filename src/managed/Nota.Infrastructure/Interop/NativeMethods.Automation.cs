// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Runtime.InteropServices;

namespace Nota.Infrastructure;

/// <summary>Parameter automation (M9): lane CRUD, plugin-param lanes, write recording, self-tests.</summary>
/// <remarks>Part of <see cref="NotaEngine"/>'s P/Invoke surface; see nota_engine.h.</remarks>
internal static partial class NativeMethods
{
    [LibraryImport(Lib, EntryPoint = "nota_engine_automation_selftest")]
    internal static partial int AutomationSelfTest(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_automation_curve_selftest")]
    internal static partial int AutomationCurveSelfTest(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_plugin_automation_selftest")]
    internal static partial int PluginAutomationSelfTest(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_rack_selftest")]
    internal static partial int RackSelfTest(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_track_add_plugin_automation_lane", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int AddPluginAutomationLane(EngineHandle engine, int trackId, int deviceIndex, string paramId);

    [LibraryImport(Lib, EntryPoint = "nota_track_automation_lane_path")]
    internal static partial NotaResult AutomationLanePath(EngineHandle engine, int trackId, int laneIndex, out int chain, out int slot);

    [LibraryImport(Lib, EntryPoint = "nota_track_add_nested_automation_lane", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int AddNestedAutomationLane(EngineHandle engine, int trackId, int target, int deviceIndex, int chain,
                                                        int slot, int paramIndex, string? paramId);

    [LibraryImport(Lib, EntryPoint = "nota_track_automation_lane_param_id")]
    internal static partial IntPtr AutomationLaneParamId(EngineHandle engine, int trackId, int laneIndex);

    [LibraryImport(Lib, EntryPoint = "nota_engine_automation_write_selftest")]
    internal static partial int AutomationWriteSelfTest(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_automation_device_remap_selftest")]
    internal static partial int AutomationDeviceRemapSelfTest(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_set_automation_record")]
    internal static partial void SetAutomationRecord(EngineHandle engine, int on);

    [LibraryImport(Lib, EntryPoint = "nota_engine_automation_record")]
    internal static partial int AutomationRecord(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_track_begin_automation_write", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial void BeginAutomationWrite(EngineHandle engine, int trackId, int target, int deviceIndex, int paramIndex, string paramId, int latch);

    [LibraryImport(Lib, EntryPoint = "nota_track_end_automation_write", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial void EndAutomationWrite(EngineHandle engine, int trackId, int target, int deviceIndex, int paramIndex, string paramId);

    [LibraryImport(Lib, EntryPoint = "nota_engine_reenable_automation")]
    internal static partial void ReenableAutomation(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_automation_overridden")]
    internal static partial int AutomationOverridden(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_track_add_automation_lane")]
    internal static partial int AddAutomationLane(EngineHandle engine, int trackId, int target, int deviceIndex, int paramIndex);

    [LibraryImport(Lib, EntryPoint = "nota_track_automation_lane_count")]
    internal static partial int AutomationLaneCount(EngineHandle engine, int trackId);

    [LibraryImport(Lib, EntryPoint = "nota_track_automation_lane_info")]
    internal static partial NotaResult AutomationLaneInfo(EngineHandle engine, int trackId, int laneIndex,
        out int target, out int deviceIndex, out int paramIndex, out int pointCount);

    [LibraryImport(Lib, EntryPoint = "nota_track_automation_get_points")]
    internal static partial int AutomationGetPoints(EngineHandle engine, int trackId, int laneIndex,
        [Out] AutomationPoint[]? outPoints, int cap);

    [LibraryImport(Lib, EntryPoint = "nota_track_automation_set_points")]
    internal static partial NotaResult AutomationSetPoints(EngineHandle engine, int trackId, int laneIndex,
        [In] AutomationPoint[] points, int count);

    [LibraryImport(Lib, EntryPoint = "nota_track_automation_set_points_live")]
    internal static partial NotaResult AutomationSetPointsLive(EngineHandle engine, int trackId, int laneIndex,
        [In] AutomationPoint[] points, int count);

    [LibraryImport(Lib, EntryPoint = "nota_tempo_mapping_begin")]
    internal static partial ulong TempoMappingBegin(EngineHandle engine, double beat);

    [LibraryImport(Lib, EntryPoint = "nota_tempo_mapping_preview")]
    internal static partial NotaResult TempoMappingPreviewAt(EngineHandle engine, ulong handle,
        double destinationSeconds, out TempoMappingPreview preview);

    [LibraryImport(Lib, EntryPoint = "nota_tempo_mapping_finish")]
    internal static partial NotaResult TempoMappingFinish(EngineHandle engine, ulong handle, int commit);
    [LibraryImport(Lib, EntryPoint = "nota_tempo_mapping_convert")]
    internal static partial double TempoMappingConvert(EngineHandle engine, ulong handle, double value, int toBeat);
    [LibraryImport(Lib, EntryPoint = "nota_tempo_mapping_points")]
    internal static partial int TempoMappingPoints(EngineHandle engine, ulong handle, [Out] AutomationPoint[]? points, int cap);

    [LibraryImport(Lib, EntryPoint = "nota_track_remove_automation_lane")]
    internal static partial NotaResult RemoveAutomationLane(EngineHandle engine, int trackId, int laneIndex);

    [LibraryImport(Lib, EntryPoint = "nota_engine_master_volume_automation_count")]
    internal static partial int MasterVolumeAutomationCount(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_engine_master_volume_automation_get")]
    internal static partial int MasterVolumeAutomationGet(EngineHandle engine, [Out] AutomationPoint[]? outPoints, int cap);

    [LibraryImport(Lib, EntryPoint = "nota_engine_master_volume_automation_set")]
    internal static partial NotaResult MasterVolumeAutomationSet(EngineHandle engine, [In] AutomationPoint[] points, int count);

    [LibraryImport(Lib, EntryPoint = "nota_engine_master_volume_automation_set_live")]
    internal static partial NotaResult MasterVolumeAutomationSetLive(EngineHandle engine, [In] AutomationPoint[] points, int count);
}
