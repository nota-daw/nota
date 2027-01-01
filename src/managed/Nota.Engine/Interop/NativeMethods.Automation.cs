// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Runtime.InteropServices;

namespace Nota.Engine.Interop;

internal static partial class NativeMethods
{
    [LibraryImport(Library, EntryPoint = "nota_engine_automation_selftest")]
    internal static partial int AutomationSelfTest(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_automation_curve_selftest")]
    internal static partial int AutomationCurveSelfTest(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_plugin_automation_selftest")]
    internal static partial int PluginAutomationSelfTest(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_rack_selftest")]
    internal static partial int RackSelfTest(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_track_add_plugin_automation_lane", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int AddPluginAutomationLane(EngineHandle engine, int trackId, int deviceIndex, string paramId);

    [LibraryImport(Library, EntryPoint = "nota_track_automation_lane_path")]
    internal static partial EngineResult AutomationLanePath(EngineHandle engine, int trackId, int laneIndex, out int chain, out int slot);

    [LibraryImport(Library, EntryPoint = "nota_track_add_nested_automation_lane", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int AddNestedAutomationLane(EngineHandle engine, int trackId, int target, int deviceIndex, int chain,
                                                        int slot, int paramIndex, string? paramId);

    [LibraryImport(Library, EntryPoint = "nota_track_automation_lane_id")]
    internal static partial int AutomationLaneId(EngineHandle engine, int trackId, int laneIndex);

    [LibraryImport(Library, EntryPoint = "nota_track_automation_lane_index_of")]
    internal static partial int AutomationLaneIndexOf(EngineHandle engine, int trackId, int laneId);

    [LibraryImport(Library, EntryPoint = "nota_track_set_automation_lane_id")]
    internal static partial EngineResult SetAutomationLaneId(EngineHandle engine, int trackId, int laneIndex, int laneId);

    [LibraryImport(Library, EntryPoint = "nota_engine_next_automation_lane_id")]
    internal static partial int NextAutomationLaneId(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_set_next_automation_lane_id")]
    internal static partial void SetNextAutomationLaneId(EngineHandle engine, int nextId);

    [LibraryImport(Library, EntryPoint = "nota_track_add_send_automation_lane")]
    internal static partial int AddSendAutomationLane(EngineHandle engine, int trackId, int returnTrackId);

    [LibraryImport(Library, EntryPoint = "nota_track_automation_lane_return")]
    internal static partial int AutomationLaneReturn(EngineHandle engine, int trackId, int laneIndex);

    [LibraryImport(Library, EntryPoint = "nota_track_automation_lane_param_id")]
    internal static partial IntPtr AutomationLaneParamId(EngineHandle engine, int trackId, int laneIndex);

    [LibraryImport(Library, EntryPoint = "nota_engine_automation_write_selftest")]
    internal static partial int AutomationWriteSelfTest(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_automation_device_remap_selftest")]
    internal static partial int AutomationDeviceRemapSelfTest(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_set_automation_record")]
    internal static partial void SetAutomationRecord(EngineHandle engine, int on);

    [LibraryImport(Library, EntryPoint = "nota_engine_automation_record")]
    internal static partial int AutomationRecord(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_track_begin_automation_write", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial void BeginAutomationWrite(EngineHandle engine, int trackId, int target, int deviceIndex, int paramIndex, string paramId, int latch);

    [LibraryImport(Library, EntryPoint = "nota_track_end_automation_write", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial void EndAutomationWrite(EngineHandle engine, int trackId, int target, int deviceIndex, int paramIndex, string paramId);

    [LibraryImport(Library, EntryPoint = "nota_engine_reenable_automation")]
    internal static partial void ReenableAutomation(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_automation_overridden")]
    internal static partial int AutomationOverridden(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_automation_override_count")]
    internal static partial int AutomationOverrideCount(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_engine_automation_override_at")]
    internal static partial int AutomationOverrideAt(EngineHandle engine, int index, out int trackId, out int laneIndex);

    [LibraryImport(Library, EntryPoint = "nota_track_add_silent_send_automation_lane")]
    internal static partial int AddSilentSendAutomationLane(EngineHandle engine, int trackId, int returnTrackId);

    [LibraryImport(Library, EntryPoint = "nota_track_reenable_automation_lane")]
    internal static partial int ReenableAutomationLane(EngineHandle engine, int trackId, int laneIndex);

    [LibraryImport(Library, EntryPoint = "nota_track_add_automation_lane")]
    internal static partial int AddAutomationLane(EngineHandle engine, int trackId, int target, int deviceIndex, int paramIndex);

    [LibraryImport(Library, EntryPoint = "nota_track_automation_lane_count")]
    internal static partial int AutomationLaneCount(EngineHandle engine, int trackId);

    [LibraryImport(Library, EntryPoint = "nota_track_automation_lane_info")]
    internal static partial EngineResult AutomationLaneInfo(EngineHandle engine, int trackId, int laneIndex,
        out int target, out int deviceIndex, out int paramIndex, out int pointCount);

    [LibraryImport(Library, EntryPoint = "nota_tempo_mapping_begin")]
    internal static partial ulong TempoMappingBegin(EngineHandle engine, double beat);

    [LibraryImport(Library, EntryPoint = "nota_tempo_mapping_finish")]
    internal static partial EngineResult TempoMappingFinish(EngineHandle engine, ulong handle, int commit);

    [LibraryImport(Library, EntryPoint = "nota_tempo_mapping_convert")]
    internal static partial double TempoMappingConvert(EngineHandle engine, ulong handle, double value, int toBeat);

    [LibraryImport(Library, EntryPoint = "nota_track_remove_automation_lane")]
    internal static partial EngineResult RemoveAutomationLane(EngineHandle engine, int trackId, int laneIndex);

    [LibraryImport(Library, EntryPoint = "nota_engine_master_volume_automation_count")]
    internal static partial int MasterVolumeAutomationCount(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_track_automation_get_points")]
    internal static unsafe partial int AutomationGetPoints(
        EngineHandle engine,
        int trackId,
        int laneIndex,
        NativeAutomationPoint* outPoints,
        int cap);

    [LibraryImport(Library, EntryPoint = "nota_track_automation_set_points")]
    internal static unsafe partial EngineResult AutomationSetPoints(
        EngineHandle engine,
        int trackId,
        int laneIndex,
        NativeAutomationPoint* points,
        int count);

    [LibraryImport(Library, EntryPoint = "nota_track_automation_set_points_live")]
    internal static unsafe partial EngineResult AutomationSetPointsLive(
        EngineHandle engine,
        int trackId,
        int laneIndex,
        NativeAutomationPoint* points,
        int count);

    [LibraryImport(Library, EntryPoint = "nota_tempo_mapping_preview")]
    internal static partial EngineResult TempoMappingPreviewAt(
        EngineHandle engine,
        ulong handle,
        double destinationSeconds,
        out NativeTempoMappingPreview preview);

    [LibraryImport(Library, EntryPoint = "nota_tempo_mapping_points")]
    internal static unsafe partial int TempoMappingPoints(
        EngineHandle engine,
        ulong handle,
        NativeAutomationPoint* points,
        int cap);

    [LibraryImport(Library, EntryPoint = "nota_engine_master_volume_automation_get")]
    internal static unsafe partial int MasterVolumeAutomationGet(
        EngineHandle engine,
        NativeAutomationPoint* outPoints,
        int cap);

    [LibraryImport(Library, EntryPoint = "nota_engine_master_volume_automation_set")]
    internal static unsafe partial EngineResult MasterVolumeAutomationSet(
        EngineHandle engine,
        NativeAutomationPoint* points,
        int count);

    [LibraryImport(Library, EntryPoint = "nota_engine_master_volume_automation_set_live")]
    internal static unsafe partial EngineResult MasterVolumeAutomationSetLive(
        EngineHandle engine,
        NativeAutomationPoint* points,
        int count);
}
