// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Runtime.InteropServices;

namespace Nota.Engine.Interop;

[StructLayout(LayoutKind.Sequential)]
internal struct NativeAutomationPoint
{
    public double Beat;
    public float Value;
    public float Curve;
}

[StructLayout(LayoutKind.Sequential)]
internal struct NativeTempoMappingPreview
{
    public double Seconds;
    public double MinimumSeconds;
    public double MaximumSeconds;
    public double BpmBefore;
    public double BpmAfter;
}

[StructLayout(LayoutKind.Sequential)]
internal struct NativeMixTarget
{
    public int Kind;
    public int TrackId;
    public int DeviceIndex;
    public int ParamIndex;
}
