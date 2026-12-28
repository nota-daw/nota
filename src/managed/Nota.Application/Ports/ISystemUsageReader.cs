// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.Application;

public readonly record struct LogicalUsage(int Id, int? Core, double? Percent);
public readonly record struct MemoryUsage(long Total, long Available, long? Private)
{
    public long Used => Total - Available;
    public long? Other => Used - Private;
}
public sealed record SystemUsage(MemoryUsage? Ram, LogicalUsage[] Cpus);

/// <summary>Each monitor owns one reader so its system CPU deltas are independent.</summary>
public interface ISystemUsageReader
{
    SystemUsage Read();
}
