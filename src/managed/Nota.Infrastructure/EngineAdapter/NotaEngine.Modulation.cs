// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using EngineCvRoute = Nota.Engine.CvRoute;
using EngineModulatorCollection = Nota.Engine.ModulatorCollection;
using EngineModulatorKind = Nota.Engine.ModulatorKind;

namespace Nota.Infrastructure;

public sealed partial class NotaEngine
{
    /// <summary>Device-free self-test (Phase 3): LFO eval + apply/restore + link cleanup.</summary>
    public bool ModulationSelfTest()
    { ThrowIfDisposed(); return EngineModulatorCollection.RunSelfTest(_engine); }

    public int SetRoutingCv(int ownerTrack, ulong linkIdentity, CvRouting route)
    {
        ThrowIfDisposed();
        if (TryTrack(ownerTrack) is not { } track) return 0;
        return track.Modulation.SetCvRoute(linkIdentity, new EngineCvRoute(
            route.SourceKind, route.SourceMod, route.SourceDevice, route.SourceChain, route.SourceSlot, route.SourceParam,
            route.TargetKind, route.TargetTrack, route.TargetDevice, route.TargetChain, route.TargetSlot, route.TargetParam,
            route.Depth, route.Mode));
    }
    public ulong RoutingCvId(int ownerTrack, int index)
    { ThrowIfDisposed(); return TryTrack(ownerTrack) is { } track ? track.Modulation.GetRoutingCvId(index) : 0; }
    public bool RemoveRoutingCv(int ownerTrack, ulong linkIdentity)
    { ThrowIfDisposed(); return TryTrack(ownerTrack) is { } track && track.Modulation.RemoveRoutingCv(linkIdentity); }
    public bool SetRoutingModInput(int trackId, int targetMod, int field, int sourceMod)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track && track.Modulation.SetModulatorInput(targetMod, field, sourceMod); }

    public int ModulatorAdd(int trackId, int kind)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? track.Modulation.AddId((EngineModulatorKind)kind) : -1; }
    public void ModulatorRemove(int trackId, int modId)
    { ThrowIfDisposed(); if (TryTrack(trackId) is { } track) track.Modulation.RemoveById(modId); }
    public int ModulatorCount(int trackId)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? track.Modulation.Count : 0; }
    public int ModulatorIdAt(int trackId, int index)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? track.Modulation.GetIdAt(index) : -1; }
    public int ModulatorKind(int trackId, int modId)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? (int)track.Modulation.GetKindById(modId) : -1; }
    public float ModulatorGet(int trackId, int modId, int field)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? track.Modulation.ReadFieldById(modId, field) : 0; }
    public void ModulatorSet(int trackId, int modId, int field, float value)
    { ThrowIfDisposed(); if (TryTrack(trackId) is { } track) track.Modulation.SetFieldById(modId, field, value); }
    public float ModulatorValue(int trackId, int modId)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? track.Modulation.GetValueById(modId) : 0; }
    public int ModulatorScope(int trackId, int modId, float[] outv)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? track.Modulation.ReadScope(modId, outv) : 0; }
    public int ModulatorScopeTimed(int trackId, int modId, float[] values, float[] dts)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? track.Modulation.ReadScopeTimed(modId, values, dts) : 0; }

    public int CvLinkAdd(int trackId, int modId, int deviceIndex, int paramIndex)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? track.Modulation.AddCvLink(modId, deviceIndex, paramIndex) : -1; }
    public int CvLinkAddTo(int trackId, int modId, int targetTrack, int deviceIndex, int paramIndex)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? track.Modulation.AddCvLinkTo(modId, targetTrack, deviceIndex, paramIndex) : -1; }
    public int CvLinkAddFromParam(int trackId, int srcDevice, int srcParam, int targetTrack, int targetDevice, int targetParam)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? track.Modulation.AddCvLinkFromParameter(srcDevice, srcParam, targetTrack, targetDevice, targetParam) : -1; }
    public int CvLinkAddToTarget(int trackId, int modId, int targetKind, int targetTrack, int targetDevice, int targetParam)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? track.Modulation.AddCvLinkToTarget(modId, targetKind, targetTrack, targetDevice, targetParam) : -1; }
    public int CvLinkAddFromParamToTarget(int trackId, int srcDevice, int srcParam, int targetKind, int targetTrack, int targetDevice, int targetParam)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? track.Modulation.AddCvLinkFromParameterToTarget(srcDevice, srcParam, targetKind, targetTrack, targetDevice, targetParam) : -1; }
    public int CvLinkTargetKind(int trackId, int index)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? track.Modulation.GetCvLinkTargetKind(index) : -1; }
    public bool ParamModulated(int targetKind, int trackId, int deviceIndex, int paramIndex)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track && track.Modulation.IsParameterModulated(targetKind, deviceIndex, paramIndex); }
    public int CvLinkSourceKind(int trackId, int index)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? track.Modulation.GetCvLinkSourceKind(index) : -1; }
    public int CvLinkSourceDevice(int trackId, int index)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? track.Modulation.GetCvLinkSourceDevice(index) : -1; }
    public int CvLinkSourceParam(int trackId, int index)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? track.Modulation.GetCvLinkSourceParameter(index) : -1; }
    public int CvLinkTargetTrack(int trackId, int index)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? track.Modulation.GetCvLinkTargetTrack(index) : -1; }
    public void CvLinkRemove(int trackId, int index)
    { ThrowIfDisposed(); if (TryTrack(trackId) is { } track) track.Modulation.RemoveCvLink(index); }
    public int CvLinkCount(int trackId)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? track.Modulation.CvLinkCount : 0; }
    public int CvLinkSource(int trackId, int index)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? track.Modulation.GetCvLinkSource(index) : -1; }
    public int CvLinkDevice(int trackId, int index)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? track.Modulation.GetCvLinkDevice(index) : -1; }
    public int CvLinkParam(int trackId, int index)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? track.Modulation.GetCvLinkParameter(index) : -1; }

    public CvLinkPath CvLinkPath(int trackId, int index)
    {
        ThrowIfDisposed();
        if (TryTrack(trackId) is not { } track) return new CvLinkPath(-1, -1, -1, -1);
        var (sc, ss, tc, ts) = track.Modulation.GetCvLinkPath(index);
        return new CvLinkPath(sc, ss, tc, ts);
    }

    public int CvLinkAddNested(int trackId, int sourceKind, int modId, int srcDevice, int srcChain, int srcSlot, int srcParam,
                               int targetKind, int targetTrack, int targetDevice, int tgtChain, int tgtSlot, int targetParam)
    {
        ThrowIfDisposed();
        return TryTrack(trackId) is { } track
            ? track.Modulation.AddNestedCvLink(sourceKind, modId, srcDevice, srcChain, srcSlot, srcParam,
                targetKind, targetTrack, targetDevice, tgtChain, tgtSlot, targetParam)
            : -1;
    }
    public float CvLinkDepth(int trackId, int index)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? track.Modulation.GetCvLinkDepth(index) : 0; }
    public int CvLinkMode(int trackId, int index)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? track.Modulation.GetCvLinkMode(index) : 0; }
    public void SetCvLinkDepth(int trackId, int index, float depth)
    { ThrowIfDisposed(); if (TryTrack(trackId) is { } track) track.Modulation.SetCvLinkDepth(index, depth); }
    public void SetCvLinkMode(int trackId, int index, int mode)
    { ThrowIfDisposed(); if (TryTrack(trackId) is { } track) track.Modulation.SetCvLinkMode(index, mode); }
    public float CvLinkBase(int trackId, int index)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track ? track.Modulation.GetCvLinkBase(index) : 0; }
    public void SetCvLinkBase(int trackId, int index, float baseValue)
    { ThrowIfDisposed(); if (TryTrack(trackId) is { } track) track.Modulation.SetCvLinkBase(index, baseValue); }
    public bool DeviceParamModulated(int trackId, int deviceIndex, int paramIndex)
    { ThrowIfDisposed(); return TryTrack(trackId) is { } track && track.Modulation.IsDeviceParameterModulated(deviceIndex, paramIndex); }
}
