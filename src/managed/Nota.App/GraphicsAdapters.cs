// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Which graphics card is which, on Windows (spec 121, research R4). The UI framework asks Nota to
// pick an adapter but only tells it each one's name and LUID; whether a card is the power-saving or
// the high-performance one is the system's call, so this asks DXGI in the same way Windows Settings
// → Display → Graphics does (IDXGIFactory6::EnumAdapterByGpuPreference). It also names the card
// behind a LUID, for the Preferences "In use" line. Read-only COM calls through the vtable, no
// unsafe code; every failure answers "don't know" (the framework's own pick, or no name), so an old
// Windows without DXGI 1.6 just behaves as Automatic.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using Avalonia.Platform;

namespace Nota.App;

internal static class GraphicsAdapters
{
    /// <summary>The index of the adapter Windows prefers for this kind of work, or 0 (the
    /// framework's usual pick) when that can't be told.</summary>
    public static int Pick(IReadOnlyList<PlatformGraphicsDeviceAdapterDescription> adapters, bool highPerformance)
    {
        try
        {
            if (!OperatingSystem.IsWindows() || adapters.Count < 2) return 0;
            var luid = PreferredLuid(highPerformance);
            if (luid is null) return 0;
            for (var i = 0; i < adapters.Count; i++)
                if (adapters[i].DeviceLuid is { } l && l.SequenceEqual(luid)) return i;
        }
        catch { /* fall through to the default pick */ }
        return 0;
    }

    /// <summary>The LUID of the card Windows ranks first for power saving or high performance.</summary>
    public static byte[]? PreferredLuid(bool highPerformance)
    {
        if (!OperatingSystem.IsWindows()) return null;
        var factory = IntPtr.Zero;
        var factory6 = IntPtr.Zero;
        var adapter = IntPtr.Zero;
        try
        {
            var iidFactory1 = IidFactory1;
            if (CreateDXGIFactory1(ref iidFactory1, out factory) < 0 || factory == IntPtr.Zero) return null;
            var iidFactory6 = IidFactory6;
            if (Marshal.QueryInterface(factory, in iidFactory6, out factory6) < 0 || factory6 == IntPtr.Zero) return null;
            var iidAdapter = IidAdapter;
            var byPreference = Slot<EnumAdapterByGpuPreferenceFn>(factory6, 29);
            var preference = highPerformance ? 2u : 1u;   // DXGI_GPU_PREFERENCE_HIGH_PERFORMANCE / _MINIMUM_POWER
            if (byPreference(factory6, 0, preference, ref iidAdapter, out adapter) < 0 || adapter == IntPtr.Zero) return null;
            return Describe(adapter)?.Luid;
        }
        catch { return null; }
        finally
        {
            Release(adapter);
            Release(factory6);
            Release(factory);
        }
    }

    /// <summary>The name of the card with this LUID, or null.</summary>
    public static string? NameForLuid(byte[]? luid)
    {
        if (!OperatingSystem.IsWindows() || luid is null) return null;
        var factory = IntPtr.Zero;
        try
        {
            var iidFactory1 = IidFactory1;
            if (CreateDXGIFactory1(ref iidFactory1, out factory) < 0 || factory == IntPtr.Zero) return null;
            var enumAdapters = Slot<EnumAdaptersFn>(factory, 7);
            for (uint i = 0; i < 16; i++)
            {
                if (enumAdapters(factory, i, out var adapter) < 0 || adapter == IntPtr.Zero) break;
                try
                {
                    if (Describe(adapter) is { } d && d.Luid.SequenceEqual(luid)) return d.Name;
                }
                finally { Release(adapter); }
            }
        }
        catch { /* no name */ }
        finally { Release(factory); }
        return null;
    }

    // --- DXGI through the vtable ------------------------------------------------------------

    private static readonly Guid IidFactory1 = new("770aae78-f26f-4dba-a829-253c83d1b387");
    private static readonly Guid IidFactory6 = new("c1b6694f-ff09-44a9-b03c-77900a0a1d17");
    private static readonly Guid IidAdapter = new("2411e7e1-12ac-4ccf-bd14-9798e8534dc0");

    [DllImport("dxgi.dll", ExactSpelling = true)]
    private static extern int CreateDXGIFactory1(ref Guid riid, out IntPtr factory);

    // IDXGIFactory::EnumAdapters (slot 7), IDXGIFactory6::EnumAdapterByGpuPreference (slot 29),
    // IDXGIAdapter::GetDesc (slot 8): IUnknown 0–2, IDXGIObject 3–6, then each interface in order.
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int EnumAdaptersFn(IntPtr self, uint index, out IntPtr adapter);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int EnumAdapterByGpuPreferenceFn(IntPtr self, uint index, uint preference, ref Guid riid, out IntPtr adapter);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate int GetDescFn(IntPtr self, out AdapterDesc desc);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct AdapterDesc
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description;
        public uint VendorId, DeviceId, SubSysId, Revision;
        public nuint DedicatedVideoMemory, DedicatedSystemMemory, SharedSystemMemory;
        public uint LuidLowPart;
        public int LuidHighPart;
    }

    private static (string Name, byte[] Luid)? Describe(IntPtr adapter)
    {
        if (Slot<GetDescFn>(adapter, 8)(adapter, out var d) < 0) return null;
        var luid = new byte[8];
        BitConverter.GetBytes(d.LuidLowPart).CopyTo(luid, 0);
        BitConverter.GetBytes(d.LuidHighPart).CopyTo(luid, 4);
        return ((d.Description ?? "").Trim(), luid);
    }

    private static T Slot<T>(IntPtr comObject, int index) where T : Delegate
    {
        var vtable = Marshal.ReadIntPtr(comObject);
        return Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(vtable, index * IntPtr.Size));
    }

    private static void Release(IntPtr comObject)
    {
        if (comObject != IntPtr.Zero) Marshal.Release(comObject);
    }
}
