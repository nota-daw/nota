// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

namespace Nota.Application;

/// <summary>Describes an available plug-in hosting format (VST3, AU, VST2, LV2, CLAP).</summary>
public readonly record struct PluginFormatInfo(string Id, string DisplayName, bool IsFileBased);

/// <summary>Metadata read together with its stable ID and current engine index.</summary>
public sealed record PluginCatalogEntry(int Index, string Id, string Name, string Format, string Vendor,
    string Category, bool IsInstrument);

/// <summary>The scanned AU/VST3/VST2 plugin catalog and its per-format user scan paths. Wraps
/// the engine's process-wide plugin host so ViewModels stay Infrastructure-free.</summary>
public interface IPluginCatalog
{
    /// <summary>Rescans installed plugins out-of-process. Returns the known count.</summary>
    int Scan(string workerPath);
    /// <summary>Rescan with options: <paramref name="onlyDir"/> searches just that folder (a store
    /// install); <paramref name="retryFailed"/> probes plugins that failed before again.</summary>
    int Scan(string workerPath, string? onlyDir, bool retryFailed) => Scan(workerPath);
    /// <summary>Progress of the running scan, readable from any thread; null when none runs.</summary>
    PluginScanProgress? ScanProgress => null;
    /// <summary>Plugins that failed to load (crash, hang, nothing inside), skipped until they change.</summary>
    int FailedCount => 0;
    /// <summary>Number of plugins currently in the catalog.</summary>
    int Count { get; }
    /// <summary>Human-readable entry ("Name | Format | inst|fx | Manufacturer | Category"; the category
    /// is the VST3 sub-categories joined by "/" or the AU/VST2 type, "" when unknown), or null.</summary>
    string? Description(int index);
    /// <summary>Stable identifier for a catalog entry, or null.</summary>
    string? Id(int index);
    /// <summary>Catalog index whose identifier matches, or -1 if not installed.</summary>
    int IndexOfId(string identifier);
    /// <summary>Structured metadata for one entry, or null if the index is unavailable.</summary>
    PluginCatalogEntry? Entry(int index);

    /// <summary>Formats supported by the engine's plug-in host registry.</summary>
    IReadOnlyList<PluginFormatInfo> Formats => [new("VST3", "VST3", true)];

    void AddScanPath(string dir);
    void RemoveScanPath(int index);
    int ScanPathCount { get; }
    string? ScanPath(int index);

    void AddScanPathFor(string format, string dir)
    {
        if (string.Equals(format, "VST3", StringComparison.Ordinal)) AddScanPath(dir);
    }
    void RemoveScanPathFor(string format, int index)
    {
        if (string.Equals(format, "VST3", StringComparison.Ordinal)) RemoveScanPath(index);
    }
    int ScanPathCountFor(string format)
        => string.Equals(format, "VST3", StringComparison.Ordinal) ? ScanPathCount : 0;
    string? ScanPathFor(string format, int index)
        => string.Equals(format, "VST3", StringComparison.Ordinal) ? ScanPath(index) : null;
    bool IsScanPathRemovedFor(string format, string dir)
        => string.Equals(format, "VST3", StringComparison.Ordinal) && IsScanPathRemoved(dir);

    /// <summary>Number of OS-standard default scan folders for <paramref name="format"/>
    /// ("VST3", "VST2", etc.; 0 for unknown/non-file formats).</summary>
    int DefaultScanPathCount(string format) => 0;
    /// <summary>Absolute OS-standard default scan folder <paramref name="index"/> for
    /// <paramref name="format"/>, or null when out of range or format unknown.</summary>
    string? DefaultScanPath(string format, int index) => null;
    /// <summary>Re-adds the missing OS-standard defaults for <paramref name="format"/>;
    /// keeps everything else untouched. Returns how many were added.</summary>
    int RestoreDefaultScanPaths(string format) => 0;
    /// <summary>Whether <paramref name="dir"/> was removed by the user (backfill skips it).</summary>
    bool IsScanPathRemoved(string dir) => false;
}

/// <summary>A running plugin scan: probes finished of <see cref="Total"/> (0 while still
/// searching folders), and a plugin being probed now.</summary>
public readonly record struct PluginScanProgress(int Done, int Total, string Current);
