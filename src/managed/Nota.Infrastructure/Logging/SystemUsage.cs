// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Runtime.InteropServices;

namespace Nota.Infrastructure;

/// <summary>One reader per monitor. Only used on a background thread, never in the render path.</summary>
public sealed partial class SystemUsageReader : ISystemUsageReader
{
    private readonly record struct Times(long Total, long Idle);
    private Dictionary<int, Times> _previous = new();

    public SystemUsage Read()
    {
        var cpus = new List<LogicalUsage>();
        var current = new Dictionary<int, Times>();
        void Counter(int id, int? core, long total, long idle)
        {
            double? percent = null;
            if (_previous.TryGetValue(id, out var old) && total > old.Total && idle >= old.Idle)
                percent = Math.Clamp(100.0 * (1 - (double)(idle - old.Idle) / (total - old.Total)), 0, 100);
            current[id] = new(total, idle);
            cpus.Add(new(id, core, percent));
        }

        MemoryUsage? memory = null;
        try
        {
            if (OperatingSystem.IsWindows()) memory = WindowsMemory();
            if (OperatingSystem.IsLinux()) memory = LinuxMemory();
            if (OperatingSystem.IsMacOS()) memory = MacMemory();
        }
        catch (Exception e) when (CounterUnavailable(e)) { }
        try
        {
            if (OperatingSystem.IsWindows()) WindowsProcessors(Counter);
            if (OperatingSystem.IsLinux()) LinuxProcessors(Counter);
            if (OperatingSystem.IsMacOS()) MacProcessors(Counter);
        }
        catch (Exception e) when (CounterUnavailable(e)) { }
        _previous = current;
        return new(memory, cpus.ToArray());
    }

    private static bool CounterUnavailable(Exception e) =>
        e is IOException or UnauthorizedAccessException or EntryPointNotFoundException or DllNotFoundException;

    private static MemoryUsage? Memory(long total, long available, long? resident)
    {
        if (total <= 0 || available < 0 || available > total) return null;
        // Counters are read separately. Never produce a negative remainder from inconsistent readings.
        return new(total, available, resident > 0 && resident <= total - available ? resident : null);
    }

    private static MemoryUsage? LinuxMemory()
    {
        static long? Bytes(IEnumerable<string> lines, string key)
        {
            var line = lines.FirstOrDefault(s => s.StartsWith(key + ":", StringComparison.Ordinal));
            return line != null && long.TryParse(line.Split(' ', StringSplitOptions.RemoveEmptyEntries).ElementAtOrDefault(1), out long kb)
                ? kb * 1024 : null;
        }
        var mem = File.ReadAllLines("/proc/meminfo");
        long? resident = null;
        try
        {
            var rollup = File.ReadAllLines("/proc/self/smaps_rollup");
            resident = Bytes(rollup, "Private_Clean") + Bytes(rollup, "Private_Dirty");
        }
        catch (Exception e) when (CounterUnavailable(e)) { }
        return Memory(Bytes(mem, "MemTotal") ?? 0, Bytes(mem, "MemAvailable") ?? -1, resident);
    }

    private static void LinuxProcessors(Action<int, int?, long, long> add)
    {
        var cores = new Dictionary<string, int>();
        foreach (var line in File.ReadLines("/proc/stat").TakeWhile(s => s.StartsWith("cpu", StringComparison.Ordinal)))
        {
            var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 5 || !int.TryParse(parts[0].AsSpan(3), out int id)) continue;
            long total = 0, idle = 0;
            // Guest time is already included in user and nice.
            for (int i = 1; i <= 8 && i < parts.Length; ++i)
            {
                if (!long.TryParse(parts[i], out long ticks)) continue;
                total += ticks;
                if (i is 4 or 5) idle += ticks;
            }
            int? core = null;
            try
            {
                string siblings = File.ReadAllText($"/sys/devices/system/cpu/cpu{id}/topology/thread_siblings_list").Trim();
                cores.TryAdd(siblings, cores.Count);
                core = cores[siblings];
            }
            catch (Exception e) when (CounterUnavailable(e)) { }
            add(id, core, total, idle);
        }
    }

    [LibraryImport("kernel32")] private static partial int GlobalMemoryStatusEx([In, Out] ulong[] memory);
    [LibraryImport("kernel32")] private static partial int K32GetProcessMemoryInfo(nint process, [Out] ulong[] counters, int size);
    [LibraryImport("kernel32")] private static partial int GetSystemCpuSetInformation([Out] byte[]? buffer, int size, out int written, nint process, int flags);
    [LibraryImport("ntdll")] private static partial int NtQuerySystemInformation(int kind, [Out] ProcessorTimes[] buffer, int size, out int written);

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessorTimes
    {
        public long Idle, Kernel, User, Dpc, Interrupt;
        public uint InterruptCount;
    }

    private static MemoryUsage? WindowsMemory()
    {
        // MEMORYSTATUSEX starts with two DWORDs, then total and available physical bytes.
        var status = new ulong[8];
        status[0] = 64;
        if (GlobalMemoryStatusEx(status) == 0) return null;
        // PROCESS_MEMORY_COUNTERS_EX2 on x64/arm64. PrivateUsage is commit, not resident RAM.
        var counters = new ulong[12];
        long? resident = Environment.Is64BitProcess && K32GetProcessMemoryInfo(-1, counters, 96) != 0
            ? (long)counters[10] : null;
        return Memory((long)status[1], (long)status[2], resident);
    }

    private static void WindowsProcessors(Action<int, int?, long, long> add)
    {
        GetSystemCpuSetInformation(null, 0, out int bytes, 0, 0);
        if (bytes <= 0) return;
        var sets = new byte[bytes];
        if (GetSystemCpuSetInformation(sets, bytes, out bytes, 0, 0) == 0) return;
        var cores = new SortedDictionary<int, int>();
        for (int offset = 0; offset + 16 <= bytes;)
        {
            int size = BitConverter.ToInt32(sets, offset);
            if (size < 16 || size > bytes - offset) return;
            if (BitConverter.ToInt32(sets, offset + 4) == 0)
            {
                int group = BitConverter.ToUInt16(sets, offset + 12);
                cores[group * 64 + sets[offset + 14]] = group * 256 + sets[offset + 15];
            }
            offset += size;
        }
        var times = new ProcessorTimes[cores.Count];
        int length = times.Length * Marshal.SizeOf<ProcessorTimes>();
        // SystemProcessorPerformanceInformation. Reject partial results on group-limited systems.
        bool valid = NtQuerySystemInformation(8, times, length, out int written) == 0 && written == length;
        int index = 0;
        foreach (var (id, core) in cores)
        {
            var t = valid ? times[index++] : default;
            add(id, core, t.Kernel + t.User, t.Idle);
        }
    }
}
