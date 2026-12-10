// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Runtime.InteropServices;

namespace Nota.Infrastructure;

/// <summary>CV modulation (Phase 3, Modular editor): LFO modulator sources + CV links to device params.</summary>
/// <remarks>Part of <see cref="NotaEngine"/>'s P/Invoke surface; see nota_engine.h.</remarks>
internal static partial class NativeMethods
{
    [StructLayout(LayoutKind.Sequential)]
    internal struct NativeCvRoute
    {
        public int SourceKind, SourceMod, SourceDevice, SourceChain, SourceSlot, SourceParam;
        public int TargetKind, TargetTrack, TargetDevice, TargetChain, TargetSlot, TargetParam;
        public float Depth;
        public int Mode;
        public NativeCvRoute(CvRouting r)
        {
            SourceKind = r.SourceKind; SourceMod = r.SourceMod; SourceDevice = r.SourceDevice;
            SourceChain = r.SourceChain; SourceSlot = r.SourceSlot; SourceParam = r.SourceParam;
            TargetKind = r.TargetKind; TargetTrack = r.TargetTrack; TargetDevice = r.TargetDevice;
            TargetChain = r.TargetChain; TargetSlot = r.TargetSlot; TargetParam = r.TargetParam;
            Depth = r.Depth; Mode = r.Mode;
        }
    }
    [LibraryImport(Lib, EntryPoint = "nota_routing_set_cv")]
    internal static partial int SetRoutingCv(EngineHandle engine, int owner, ulong id, in NativeCvRoute route);
    [LibraryImport(Lib, EntryPoint = "nota_routing_cv_id")]
    internal static partial ulong RoutingCvId(EngineHandle engine, int owner, int index);
    [LibraryImport(Lib, EntryPoint = "nota_routing_remove_cv")]
    internal static partial int RemoveRoutingCv(EngineHandle engine, int owner, ulong id);
    [LibraryImport(Lib, EntryPoint = "nota_routing_set_mod_input")]
    internal static partial int SetRoutingModInput(EngineHandle engine, int track, int target, int field, int source);

    [LibraryImport(Lib, EntryPoint = "nota_engine_modulation_selftest")]
    internal static partial int ModulationSelfTest(EngineHandle engine);

    [LibraryImport(Lib, EntryPoint = "nota_track_add_modulator")]
    internal static partial int AddModulator(EngineHandle engine, int trackId, int kind);

    [LibraryImport(Lib, EntryPoint = "nota_track_remove_modulator")]
    internal static partial NotaResult RemoveModulator(EngineHandle engine, int trackId, int modId);

    [LibraryImport(Lib, EntryPoint = "nota_track_modulator_count")]
    internal static partial int ModulatorCount(EngineHandle engine, int trackId);

    [LibraryImport(Lib, EntryPoint = "nota_track_modulator_id_at")]
    internal static partial int ModulatorIdAt(EngineHandle engine, int trackId, int index);

    [LibraryImport(Lib, EntryPoint = "nota_track_modulator_kind")]
    internal static partial int ModulatorKind(EngineHandle engine, int trackId, int modId);

    [LibraryImport(Lib, EntryPoint = "nota_track_modulator_get")]
    internal static partial float ModulatorGet(EngineHandle engine, int trackId, int modId, int field);

    [LibraryImport(Lib, EntryPoint = "nota_track_modulator_set")]
    internal static partial NotaResult ModulatorSet(EngineHandle engine, int trackId, int modId, int field, float value);

    [LibraryImport(Lib, EntryPoint = "nota_track_modulator_value")]
    internal static partial float ModulatorValue(EngineHandle engine, int trackId, int modId);

    [LibraryImport(Lib, EntryPoint = "nota_track_modulator_scope")]
    internal static partial int ModulatorScope(EngineHandle engine, int trackId, int modId, [Out] float[] outv, int cap);

    [LibraryImport(Lib, EntryPoint = "nota_track_modulator_scope_timed")]
    internal static partial int ModulatorScopeTimed(EngineHandle engine, int trackId, int modId, [Out] float[] values, [Out] float[] dts, int cap);

    [LibraryImport(Lib, EntryPoint = "nota_track_add_cv_link")]
    internal static partial int AddCvLink(EngineHandle engine, int trackId, int modId, int deviceIndex, int paramIndex);

    [LibraryImport(Lib, EntryPoint = "nota_track_add_cv_link_to")]
    internal static partial int AddCvLinkTo(EngineHandle engine, int trackId, int modId, int targetTrack, int deviceIndex, int paramIndex);

    [LibraryImport(Lib, EntryPoint = "nota_track_add_cv_link_from_param")]
    internal static partial int AddCvLinkFromParam(EngineHandle engine, int trackId, int srcDevice, int srcParam, int targetTrack, int targetDevice, int targetParam);

    [LibraryImport(Lib, EntryPoint = "nota_track_add_cv_link_to_target")]
    internal static partial int AddCvLinkToTarget(EngineHandle engine, int trackId, int modId, int targetKind, int targetTrack, int targetDevice, int targetParam);

    [LibraryImport(Lib, EntryPoint = "nota_track_add_cv_link_from_param_target")]
    internal static partial int AddCvLinkFromParamTarget(EngineHandle engine, int trackId, int srcDevice, int srcParam, int targetKind, int targetTrack, int targetDevice, int targetParam);

    [LibraryImport(Lib, EntryPoint = "nota_track_cv_link_target_kind")]
    internal static partial int CvLinkTargetKind(EngineHandle engine, int trackId, int index);

    [LibraryImport(Lib, EntryPoint = "nota_track_param_modulated")]
    internal static partial int ParamModulated(EngineHandle engine, int targetKind, int trackId, int deviceIndex, int paramIndex);

    [LibraryImport(Lib, EntryPoint = "nota_track_cv_link_source_kind")]
    internal static partial int CvLinkSourceKind(EngineHandle engine, int trackId, int index);

    [LibraryImport(Lib, EntryPoint = "nota_track_cv_link_source_device")]
    internal static partial int CvLinkSourceDevice(EngineHandle engine, int trackId, int index);

    [LibraryImport(Lib, EntryPoint = "nota_track_cv_link_source_param")]
    internal static partial int CvLinkSourceParam(EngineHandle engine, int trackId, int index);

    [LibraryImport(Lib, EntryPoint = "nota_track_cv_link_target_track")]
    internal static partial int CvLinkTargetTrack(EngineHandle engine, int trackId, int index);

    [LibraryImport(Lib, EntryPoint = "nota_track_remove_cv_link")]
    internal static partial NotaResult RemoveCvLink(EngineHandle engine, int trackId, int index);

    [LibraryImport(Lib, EntryPoint = "nota_track_cv_link_count")]
    internal static partial int CvLinkCount(EngineHandle engine, int trackId);

    [LibraryImport(Lib, EntryPoint = "nota_track_cv_link_source")]
    internal static partial int CvLinkSource(EngineHandle engine, int trackId, int index);

    [LibraryImport(Lib, EntryPoint = "nota_track_cv_link_device")]
    internal static partial int CvLinkDevice(EngineHandle engine, int trackId, int index);

    [LibraryImport(Lib, EntryPoint = "nota_track_cv_link_param")]
    internal static partial int CvLinkParam(EngineHandle engine, int trackId, int index);

    [LibraryImport(Lib, EntryPoint = "nota_track_cv_link_path")]
    internal static partial int CvLinkPath(EngineHandle engine, int trackId, int index, out int srcChain, out int srcSlot,
                                           out int tgtChain, out int tgtSlot);

    [LibraryImport(Lib, EntryPoint = "nota_track_add_nested_cv_link")]
    internal static partial int AddNestedCvLink(EngineHandle engine, int trackId, int sourceKind, int modId, int srcDevice,
                                                int srcChain, int srcSlot, int srcParam, int targetKind, int targetTrack,
                                                int targetDevice, int tgtChain, int tgtSlot, int targetParam);

    [LibraryImport(Lib, EntryPoint = "nota_track_cv_link_depth")]
    internal static partial float CvLinkDepth(EngineHandle engine, int trackId, int index);

    [LibraryImport(Lib, EntryPoint = "nota_track_cv_link_mode")]
    internal static partial int CvLinkMode(EngineHandle engine, int trackId, int index);

    [LibraryImport(Lib, EntryPoint = "nota_track_set_cv_link_depth")]
    internal static partial NotaResult SetCvLinkDepth(EngineHandle engine, int trackId, int index, float depth);

    [LibraryImport(Lib, EntryPoint = "nota_track_set_cv_link_mode")]
    internal static partial NotaResult SetCvLinkMode(EngineHandle engine, int trackId, int index, int mode);

    [LibraryImport(Lib, EntryPoint = "nota_track_cv_link_base")]
    internal static partial float CvLinkBase(EngineHandle engine, int trackId, int index);

    [LibraryImport(Lib, EntryPoint = "nota_track_set_cv_link_base")]
    internal static partial NotaResult SetCvLinkBase(EngineHandle engine, int trackId, int index, float baseValue);

    [LibraryImport(Lib, EntryPoint = "nota_track_device_param_modulated")]
    internal static partial int DeviceParamModulated(EngineHandle engine, int trackId, int deviceIndex, int paramIndex);
}
