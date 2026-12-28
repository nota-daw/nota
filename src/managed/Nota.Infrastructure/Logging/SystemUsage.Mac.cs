// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Runtime.InteropServices;

namespace Nota.Infrastructure;

public sealed partial class SystemUsageReader
{
    private const string SystemLibrary = "/usr/lib/libSystem.B.dylib";
    [LibraryImport(SystemLibrary)] private static partial uint mach_host_self();
    [LibraryImport(SystemLibrary)] private static partial int mach_port_deallocate(uint task, uint port);
    [LibraryImport(SystemLibrary)] private static partial int vm_deallocate(uint task, nint address, nuint bytes);
    [LibraryImport(SystemLibrary)] private static partial int host_processor_info(uint host, int flavor, out uint count, out nint data, out uint words);
    [LibraryImport(SystemLibrary)] private static partial int host_statistics64(uint host, int flavor, [Out] uint[] data, ref uint count);
    [LibraryImport(SystemLibrary, StringMarshalling = StringMarshalling.Utf8)] private static partial int sysctlbyname(string name, out long value, ref nuint size, nint input, nuint length);

    private static readonly Lazy<uint> TaskPort = new(() =>
    {
        var lib = NativeLibrary.Load(SystemLibrary);
        try { return (uint)Marshal.ReadInt32(NativeLibrary.GetExport(lib, "mach_task_self_")); }
        finally { NativeLibrary.Free(lib); }
    });

    private static long? Sysctl(string name)
    {
        nuint size = sizeof(long);
        return sysctlbyname(name, out long value, ref size, 0, 0) == 0 ? size == 4 ? (int)value : value : null;
    }

    private static MemoryUsage? MacMemory()
    {
        uint host = mach_host_self();
        try
        {
            var stats = new uint[64];
            uint count = (uint)stats.Length;
            // HOST_VM_INFO64. Free and inactive pages are an estimate of reclaimable memory.
            if (host_statistics64(host, 4, stats, ref count) != 0 || count < 3) return null;
            return Memory(Sysctl("hw.memsize") ?? 0, ((long)stats[0] + stats[2]) * Environment.SystemPageSize, null);
        }
        finally { mach_port_deallocate(TaskPort.Value, host); }
    }

    private static void MacProcessors(Action<int, int?, long, long> add)
    {
        uint host = mach_host_self();
        try
        {
            // PROCESSOR_CPU_LOAD_INFO. Do not guess SMT sibling pairs on Intel Macs.
            if (host_processor_info(host, 2, out uint count, out nint data, out uint words) != 0) return;
            try
            {
                bool single = Sysctl("hw.physicalcpu") == count;
                for (int i = 0; i < count && (i + 1) * 4 <= words; ++i)
                {
                    long Ticks(int state) => (uint)Marshal.ReadInt32(data, (4 * i + state) * sizeof(int));
                    add(i, single ? i : null, Ticks(0) + Ticks(1) + Ticks(2) + Ticks(3), Ticks(2));
                }
            }
            finally { vm_deallocate(TaskPort.Value, data, words * sizeof(int)); }
        }
        finally { mach_port_deallocate(TaskPort.Value, host); }
    }
}
