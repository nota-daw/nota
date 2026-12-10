// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Engine.Interop;

namespace Nota.Engine;

public sealed partial class ModulatorCollection
{
    public int CvLinkCount => NativeMethods.CvLinkCount(Handle, _track.Id);

    public int SetCvRoute(ulong linkIdentity, CvRoute route)
    {
        var native = new NativeMethods.NativeCvRoute
        {
            SourceKind = route.SourceKind,
            SourceMod = route.SourceMod,
            SourceDevice = route.SourceDevice,
            SourceChain = route.SourceChain,
            SourceSlot = route.SourceSlot,
            SourceParam = route.SourceParam,
            TargetKind = route.TargetKind,
            TargetTrack = route.TargetTrack,
            TargetDevice = route.TargetDevice,
            TargetChain = route.TargetChain,
            TargetSlot = route.TargetSlot,
            TargetParam = route.TargetParam,
            Depth = route.Depth,
            Mode = route.Mode,
        };
        return NativeMethods.SetRoutingCv(Handle, _track.Id, linkIdentity, in native);
    }

    public ulong GetRoutingCvId(int index) => NativeMethods.RoutingCvId(Handle, _track.Id, index);
    public bool RemoveRoutingCv(ulong linkIdentity) => NativeMethods.RemoveRoutingCv(Handle, _track.Id, linkIdentity) != 0;
    public bool SetModulatorInput(int targetModulatorId, int field, int sourceModulatorId) =>
        NativeMethods.SetRoutingModInput(Handle, _track.Id, targetModulatorId, field, sourceModulatorId) != 0;

    public int AddCvLink(int modulatorId, int deviceIndex, int parameterIndex) =>
        NativeMethods.AddCvLink(Handle, _track.Id, modulatorId, deviceIndex, parameterIndex);

    public int AddCvLinkTo(int modulatorId, int targetTrackId, int deviceIndex, int parameterIndex) =>
        NativeMethods.AddCvLinkTo(Handle, _track.Id, modulatorId, targetTrackId, deviceIndex, parameterIndex);

    public int AddCvLinkFromParameter(int sourceDevice, int sourceParameter, int targetTrackId, int targetDevice, int targetParameter) =>
        NativeMethods.AddCvLinkFromParam(Handle, _track.Id, sourceDevice, sourceParameter, targetTrackId, targetDevice, targetParameter);

    public int AddCvLinkToTarget(int modulatorId, int targetKind, int targetTrackId, int targetDevice, int targetParameter) =>
        NativeMethods.AddCvLinkToTarget(Handle, _track.Id, modulatorId, targetKind, targetTrackId, targetDevice, targetParameter);

    public int AddCvLinkFromParameterToTarget(int sourceDevice, int sourceParameter, int targetKind, int targetTrackId,
        int targetDevice, int targetParameter) =>
        NativeMethods.AddCvLinkFromParamTarget(Handle, _track.Id, sourceDevice, sourceParameter,
            targetKind, targetTrackId, targetDevice, targetParameter);

    public int AddNestedCvLink(int sourceKind, int modulatorId, int sourceDevice, int sourceChain, int sourceSlot,
        int sourceParameter, int targetKind, int targetTrackId, int targetDevice, int targetChain, int targetSlot, int targetParameter) =>
        NativeMethods.AddNestedCvLink(Handle, _track.Id, sourceKind, modulatorId, sourceDevice, sourceChain, sourceSlot,
            sourceParameter, targetKind, targetTrackId, targetDevice, targetChain, targetSlot, targetParameter);

    public void RemoveCvLink(int index) => NativeMethods.RemoveCvLink(Handle, _track.Id, index);
    public int GetCvLinkTargetKind(int index) => NativeMethods.CvLinkTargetKind(Handle, _track.Id, index);
    public int GetCvLinkSourceKind(int index) => NativeMethods.CvLinkSourceKind(Handle, _track.Id, index);
    public int GetCvLinkSourceDevice(int index) => NativeMethods.CvLinkSourceDevice(Handle, _track.Id, index);
    public int GetCvLinkSourceParameter(int index) => NativeMethods.CvLinkSourceParam(Handle, _track.Id, index);
    public int GetCvLinkTargetTrack(int index) => NativeMethods.CvLinkTargetTrack(Handle, _track.Id, index);
    public int GetCvLinkSource(int index) => NativeMethods.CvLinkSource(Handle, _track.Id, index);
    public int GetCvLinkDevice(int index) => NativeMethods.CvLinkDevice(Handle, _track.Id, index);
    public int GetCvLinkParameter(int index) => NativeMethods.CvLinkParam(Handle, _track.Id, index);

    public (int SourceChain, int SourceSlot, int TargetChain, int TargetSlot) GetCvLinkPath(int index) =>
        NativeMethods.CvLinkPath(Handle, _track.Id, index, out int sc, out int ss, out int tc, out int ts) == 0
            ? (sc, ss, tc, ts) : (-1, -1, -1, -1);

    public float GetCvLinkDepth(int index) => NativeMethods.CvLinkDepth(Handle, _track.Id, index);
    public void SetCvLinkDepth(int index, float depth) => NativeMethods.SetCvLinkDepth(Handle, _track.Id, index, depth);
    public int GetCvLinkMode(int index) => NativeMethods.CvLinkMode(Handle, _track.Id, index);
    public void SetCvLinkMode(int index, int mode) => NativeMethods.SetCvLinkMode(Handle, _track.Id, index, mode);
    public float GetCvLinkBase(int index) => NativeMethods.CvLinkBase(Handle, _track.Id, index);
    public void SetCvLinkBase(int index, float baseValue) => NativeMethods.SetCvLinkBase(Handle, _track.Id, index, baseValue);

    public bool IsDeviceParameterModulated(int deviceIndex, int parameterIndex) =>
        NativeMethods.DeviceParamModulated(Handle, _track.Id, deviceIndex, parameterIndex) != 0;

    public bool IsParameterModulated(int targetKind, int deviceIndex, int parameterIndex) =>
        NativeMethods.ParamModulated(Handle, targetKind, _track.Id, deviceIndex, parameterIndex) != 0;

    internal static bool RunSelfTest(Engine engine) => NativeMethods.ModulationSelfTest(engine.Handle) != 0;
}

public readonly record struct CvRoute(int SourceKind, int SourceMod, int SourceDevice, int SourceChain, int SourceSlot,
    int SourceParam, int TargetKind, int TargetTrack, int TargetDevice, int TargetChain, int TargetSlot, int TargetParam,
    float Depth = 1, int Mode = 0);
