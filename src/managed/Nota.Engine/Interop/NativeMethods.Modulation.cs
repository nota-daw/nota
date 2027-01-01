// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Runtime.InteropServices;

namespace Nota.Engine.Interop;

internal static partial class NativeMethods
{
    [LibraryImport(Library, EntryPoint = "nota_routing_cv_id")]
    internal static partial ulong RoutingCvId(EngineHandle engine, int owner, int index);

    [LibraryImport(Library, EntryPoint = "nota_routing_remove_cv")]
    internal static partial int RemoveRoutingCv(EngineHandle engine, int owner, ulong id);

    [LibraryImport(Library, EntryPoint = "nota_routing_set_mod_input")]
    internal static partial int SetRoutingModInput(EngineHandle engine, int track, int target, int field, int source);

    [StructLayout(LayoutKind.Sequential)]
    internal readonly record struct NativeModulatorEndpoint(ulong Identity, ulong TrackIdentity, int Track, int Id);

    [StructLayout(LayoutKind.Sequential)]
    internal readonly record struct NativeCvPortAddress(NativeCvEndpointIdentity Identity, int Track, int Rack,
        int Chain, int Slot, int Parameter, int Kind);

    [StructLayout(LayoutKind.Sequential)]
    internal readonly record struct NativeCvTopologyLink(NativeCvPortAddress Source, NativeCvPortAddress Target,
        ulong Identity, int Index);

    [StructLayout(LayoutKind.Sequential)]
    internal readonly record struct NativeCvTopologyModulator(NativeModulatorEndpoint Endpoint, NativeModulatorEndpoint InputA,
        NativeModulatorEndpoint InputB, int Kind, uint Inputs);

    [StructLayout(LayoutKind.Sequential)]
    internal readonly record struct NativeCvTopologySize(int Links, int Modulators);

    [LibraryImport(Library, EntryPoint = "nota_routing_cv_topology")]
    internal static unsafe partial void ReadCvTopology(EngineHandle engine, NativeCvTopologyLink* links, int linkCapacity,
        NativeCvTopologyModulator* modulators, int modulatorCapacity, out NativeCvTopologySize size);

    [LibraryImport(Library, EntryPoint = "nota_routing_cv_parameter_ports")]
    internal static unsafe partial int ReadCvParameterPorts(EngineHandle engine, in NativeCvPortAddress address,
        int first, byte* ports, int capacity);

    [StructLayout(LayoutKind.Sequential)]
    internal readonly record struct NativeModulatorInputEdit(
        NativeModulatorEndpoint Target, NativeModulatorEndpoint Expected, NativeModulatorEndpoint Source, int Field);

    [LibraryImport(Library, EntryPoint = "nota_routing_mod_input")]
    internal static partial void RoutingModInput(
        EngineHandle engine, int track, int target, int field, out NativeModulatorEndpoint source);

    [LibraryImport(Library, EntryPoint = "nota_routing_edit_mod_input")]
    internal static partial int EditRoutingModInput(EngineHandle engine, int track, in NativeModulatorInputEdit edit);

    [LibraryImport(Library, EntryPoint = "nota_engine_modulation_selftest")]
    internal static partial int ModulationSelfTest(EngineHandle engine);

    [LibraryImport(Library, EntryPoint = "nota_track_add_modulator")]
    internal static partial int AddModulator(EngineHandle engine, int trackId, int kind);

    [LibraryImport(Library, EntryPoint = "nota_track_remove_modulator")]
    internal static partial EngineResult RemoveModulator(EngineHandle engine, int trackId, int modId);

    [LibraryImport(Library, EntryPoint = "nota_track_modulator_count")]
    internal static partial int ModulatorCount(EngineHandle engine, int trackId);

    [LibraryImport(Library, EntryPoint = "nota_track_modulator_id_at")]
    internal static partial int ModulatorIdAt(EngineHandle engine, int trackId, int index);

    [LibraryImport(Library, EntryPoint = "nota_track_modulator_kind")]
    internal static partial int ModulatorKind(EngineHandle engine, int trackId, int modId);

    [StructLayout(LayoutKind.Sequential)]
    internal readonly record struct NativeModulatorSettings(int Waveform, int TempoSync, float RateHz, float RateSyncBeats,
        float Depth, float Phase, float Attack, float Release, float Decay, float Sustain, float MathOffset,
        float ScopeWindowMs, int ScopeSync, float ScopeWindowBeats, int ScopeZoom, int ScopeTrigger, float ScopeHeight,
        int RateUnit, int PhaseUnit, float PhaseBeats, float PhaseMs, int Retrigger, float Min, float Max,
        float SlideAfter, int SlideAfterUnit, float SlideBefore, int SlideBeforeUnit, int StepCount, int StepMode,
        float GateLength, float WavePosition, int Seed);

    [StructLayout(LayoutKind.Sequential)]
    internal readonly record struct NativeModulatorState(int Id, int Kind, NativeModulatorSettings Settings, int InputA, int InputB);

    [LibraryImport(Library, EntryPoint = "nota_track_modulator_state")]
    internal static partial int ModulatorState(EngineHandle engine, int trackId, int index, out NativeModulatorState state);

    [LibraryImport(Library, EntryPoint = "nota_track_restore_modulator")]
    internal static partial int RestoreModulator(EngineHandle engine, int trackId, int kind, in NativeModulatorSettings settings);

    [LibraryImport(Library, EntryPoint = "nota_track_modulator_get")]
    internal static partial float ModulatorGet(EngineHandle engine, int trackId, int modId, int field);

    [LibraryImport(Library, EntryPoint = "nota_track_modulator_set")]
    internal static partial EngineResult ModulatorSet(EngineHandle engine, int trackId, int modId, int field, float value);

    [LibraryImport(Library, EntryPoint = "nota_track_modulator_value")]
    internal static partial float ModulatorValue(EngineHandle engine, int trackId, int modId);

    [LibraryImport(Library, EntryPoint = "nota_track_modulator_scope")]
    internal static partial int ModulatorScope(EngineHandle engine, int trackId, int modId, [Out] float[] outv, int cap);

    [LibraryImport(Library, EntryPoint = "nota_track_modulator_scope_timed")]
    internal static partial int ModulatorScopeTimed(EngineHandle engine, int trackId, int modId, [Out] float[] values, [Out] float[] dts, int cap);

    [LibraryImport(Library, EntryPoint = "nota_scope_history_capacity")]
    internal static partial int ScopeHistoryCapacity();

    [StructLayout(LayoutKind.Sequential)]
    internal readonly record struct NativeScopeTraceInfo(double WindowSeconds, int Count, int Zoom, int Triggered);

    [LibraryImport(Library, EntryPoint = "nota_track_modulator_scope_trace")]
    internal static unsafe partial void ModulatorScopeTrace(EngineHandle engine, int trackId, int modId,
        double* x, float* y, int cap, float* heldValues, float* heldDts, int heldCount, out NativeScopeTraceInfo info);

    [LibraryImport(Library, EntryPoint = "nota_track_add_cv_link")]
    internal static partial int AddCvLink(EngineHandle engine, int trackId, int modId, int deviceIndex, int paramIndex);

    [LibraryImport(Library, EntryPoint = "nota_track_add_cv_link_to")]
    internal static partial int AddCvLinkTo(EngineHandle engine, int trackId, int modId, int targetTrack, int deviceIndex, int paramIndex);

    [LibraryImport(Library, EntryPoint = "nota_track_add_cv_link_from_param")]
    internal static partial int AddCvLinkFromParam(EngineHandle engine, int trackId, int srcDevice, int srcParam, int targetTrack, int targetDevice, int targetParam);

    [LibraryImport(Library, EntryPoint = "nota_track_add_cv_link_to_target")]
    internal static partial int AddCvLinkToTarget(EngineHandle engine, int trackId, int modId, int targetKind, int targetTrack, int targetDevice, int targetParam);

    [LibraryImport(Library, EntryPoint = "nota_track_add_cv_link_from_param_target")]
    internal static partial int AddCvLinkFromParamTarget(EngineHandle engine, int trackId, int srcDevice, int srcParam, int targetKind, int targetTrack, int targetDevice, int targetParam);

    [LibraryImport(Library, EntryPoint = "nota_track_cv_link_target_kind")]
    internal static partial int CvLinkTargetKind(EngineHandle engine, int trackId, int index);

    [LibraryImport(Library, EntryPoint = "nota_track_param_modulated")]
    internal static partial int ParamModulated(EngineHandle engine, int targetKind, int trackId, int deviceIndex, int paramIndex);

    [LibraryImport(Library, EntryPoint = "nota_track_cv_link_source_kind")]
    internal static partial int CvLinkSourceKind(EngineHandle engine, int trackId, int index);

    [LibraryImport(Library, EntryPoint = "nota_track_cv_link_source_device")]
    internal static partial int CvLinkSourceDevice(EngineHandle engine, int trackId, int index);

    [LibraryImport(Library, EntryPoint = "nota_track_cv_link_source_param")]
    internal static partial int CvLinkSourceParam(EngineHandle engine, int trackId, int index);

    [LibraryImport(Library, EntryPoint = "nota_track_cv_link_target_track")]
    internal static partial int CvLinkTargetTrack(EngineHandle engine, int trackId, int index);

    [LibraryImport(Library, EntryPoint = "nota_track_remove_cv_link")]
    internal static partial EngineResult RemoveCvLink(EngineHandle engine, int trackId, int index);

    [LibraryImport(Library, EntryPoint = "nota_track_cv_link_count")]
    internal static partial int CvLinkCount(EngineHandle engine, int trackId);

    [LibraryImport(Library, EntryPoint = "nota_track_cv_link_source")]
    internal static partial int CvLinkSource(EngineHandle engine, int trackId, int index);

    [LibraryImport(Library, EntryPoint = "nota_track_cv_link_device")]
    internal static partial int CvLinkDevice(EngineHandle engine, int trackId, int index);

    [LibraryImport(Library, EntryPoint = "nota_track_cv_link_param")]
    internal static partial int CvLinkParam(EngineHandle engine, int trackId, int index);

    [LibraryImport(Library, EntryPoint = "nota_track_cv_link_path")]
    internal static partial int CvLinkPath(EngineHandle engine, int trackId, int index, out int srcChain, out int srcSlot,
                                           out int tgtChain, out int tgtSlot);

    [LibraryImport(Library, EntryPoint = "nota_track_add_nested_cv_link")]
    internal static partial int AddNestedCvLink(EngineHandle engine, int trackId, int sourceKind, int modId, int srcDevice,
                                                int srcChain, int srcSlot, int srcParam, int targetKind, int targetTrack,
                                                int targetDevice, int tgtChain, int tgtSlot, int targetParam);

    [LibraryImport(Library, EntryPoint = "nota_track_cv_link_depth")]
    internal static partial float CvLinkDepth(EngineHandle engine, int trackId, int index);

    [LibraryImport(Library, EntryPoint = "nota_track_cv_link_mode")]
    internal static partial int CvLinkMode(EngineHandle engine, int trackId, int index);

    [LibraryImport(Library, EntryPoint = "nota_track_set_cv_link_depth")]
    internal static partial EngineResult SetCvLinkDepth(EngineHandle engine, int trackId, int index, float depth);

    [LibraryImport(Library, EntryPoint = "nota_track_set_cv_link_mode")]
    internal static partial EngineResult SetCvLinkMode(EngineHandle engine, int trackId, int index, int mode);

    [LibraryImport(Library, EntryPoint = "nota_track_cv_link_base")]
    internal static partial float CvLinkBase(EngineHandle engine, int trackId, int index);

    [LibraryImport(Library, EntryPoint = "nota_track_set_cv_link_base")]
    internal static partial EngineResult SetCvLinkBase(EngineHandle engine, int trackId, int index, float baseValue);

    [LibraryImport(Library, EntryPoint = "nota_track_device_param_modulated")]
    internal static partial int DeviceParamModulated(EngineHandle engine, int trackId, int deviceIndex, int paramIndex);

    [StructLayout(LayoutKind.Sequential)]
    internal struct NativeCvRoute
    {
        public int SourceKind, SourceMod, SourceDevice, SourceChain, SourceSlot, SourceParam;
        public int TargetKind, TargetTrack, TargetDevice, TargetChain, TargetSlot, TargetParam;
        public float Depth;
        public int Mode;
    }

    [LibraryImport(Library, EntryPoint = "nota_routing_set_cv")]
    internal static partial int SetRoutingCv(EngineHandle engine, int owner, ulong id, in NativeCvRoute route);

    [StructLayout(LayoutKind.Sequential)]
    internal readonly record struct NativeCvEndpointIdentity(ulong Track, ulong Object);

    [StructLayout(LayoutKind.Sequential)]
    internal readonly record struct NativeCvRouteInfo(ulong Identity, NativeCvRoute Route, float Base, int Number);

    [LibraryImport(Library, EntryPoint = "nota_routing_edit_cv")]
    internal static unsafe partial int EditRoutingCv(EngineHandle engine, int owner, ulong id, in NativeCvRoute route,
        in NativeCvEndpointIdentity source, in NativeCvEndpointIdentity target, NativeCvRoute* expected);

    [LibraryImport(Library, EntryPoint = "nota_routing_cv_info")]
    internal static partial int RoutingCvInfo(EngineHandle engine, int owner, int index, out NativeCvRouteInfo info);

    [LibraryImport(Library, EntryPoint = "nota_routing_restore_cv")]
    internal static partial int RestoreRoutingCv(EngineHandle engine, int owner, in NativeCvRoute route, float baseValue);

    [LibraryImport(Library, EntryPoint = "nota_routing_set_cv_live_settings")]
    internal static unsafe partial int SetRoutingCvLiveSettings(EngineHandle engine, int owner, ulong id,
        float* depth, int* mode);
}
