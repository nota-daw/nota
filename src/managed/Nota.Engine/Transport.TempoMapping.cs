// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Engine.Interop;

namespace Nota.Engine;

public sealed partial class Transport
{
    public ulong BeginTempoMapping(double beat) =>
        NativeMethods.TempoMappingBegin(_engine.Handle, beat);

    public bool TryPreviewTempoMapping(ulong mappingHandle, double destinationSeconds, out TempoMappingPreviewInfo preview)
    {
        bool ok = NativeMethods.TempoMappingPreviewAt(_engine.Handle, mappingHandle, destinationSeconds, out var native) == EngineResult.Ok;
        preview = ok
            ? new TempoMappingPreviewInfo(native.Seconds, native.MinimumSeconds, native.MaximumSeconds, native.BpmBefore, native.BpmAfter)
            : default;
        return ok;
    }

    public bool FinishTempoMapping(ulong mappingHandle, bool commit) =>
        NativeMethods.TempoMappingFinish(_engine.Handle, mappingHandle, commit ? 1 : 0) == EngineResult.Ok;

    public double ConvertTempoMapping(ulong mappingHandle, double value, bool toBeat) =>
        NativeMethods.TempoMappingConvert(_engine.Handle, mappingHandle, value, toBeat ? 1 : 0);

    public unsafe AutomationPoint[] GetTempoMappingPoints(ulong mappingHandle)
    {
        EngineHandle handle = _engine.Handle;
        return ClipCollection.ReadPoints((ptr, cap) => NativeMethods.TempoMappingPoints(handle, mappingHandle, ptr, cap));
    }
}

public readonly record struct TempoMappingPreviewInfo(double Seconds, double MinimumSeconds,
    double MaximumSeconds, double BpmBefore, double BpmAfter);
