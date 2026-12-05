// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

namespace Nota.Infrastructure;

/// <summary>IPluginCatalog over the engine's process-wide plugin host statics.</summary>
public sealed class PluginCatalog : IPluginCatalog
{
    public int Scan(string workerPath) => NotaEngine.ScanPlugins(workerPath);
    public int Scan(string workerPath, string? onlyDir, bool retryFailed) => NotaEngine.ScanPlugins(workerPath, onlyDir, retryFailed);
    public PluginScanProgress? ScanProgress => NotaEngine.ScanProgress;
    public int FailedCount => NotaEngine.ScanFailedCount;
    public int Count => NotaEngine.PluginCount;
    public string? Description(int index) => NotaEngine.PluginDescription(index);
    public string? Id(int index) => NotaEngine.PluginId(index);
    public int IndexOfId(string identifier) => NotaEngine.PluginIndexOfId(identifier);
    public PluginCatalogEntry? Entry(int index) => NotaEngine.ReadPluginEntry(index);
    public IReadOnlyList<PluginFormatInfo> Formats => NotaEngine.PluginFormats();
    public void AddScanPath(string dir) => NotaEngine.AddScanPath(dir);
    public void RemoveScanPath(int index) => NotaEngine.RemoveScanPath(index);
    public int ScanPathCount => NotaEngine.ScanPathCount;
    public string? ScanPath(int index) => NotaEngine.ScanPath(index);
    public void AddScanPathFor(string format, string dir) => NotaEngine.AddScanPathFor(format, dir);
    public void RemoveScanPathFor(string format, int index) => NotaEngine.RemoveScanPathFor(format, index);
    public int ScanPathCountFor(string format) => NotaEngine.ScanPathCountFor(format);
    public string? ScanPathFor(string format, int index) => NotaEngine.ScanPathFor(format, index);
    public bool IsScanPathRemovedFor(string format, string dir) => NotaEngine.IsScanPathRemovedFor(format, dir);
    public int DefaultScanPathCount(string format) => NotaEngine.DefaultScanPathCount(format);
    public string? DefaultScanPath(string format, int index) => NotaEngine.DefaultScanPath(format, index);
    public int RestoreDefaultScanPaths(string format) => NotaEngine.RestoreDefaultScanPaths(format);
    public bool IsScanPathRemoved(string dir) => NotaEngine.IsScanPathRemoved(dir);
}
