// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using EnginePluginHost = Nota.Engine.PluginHost;
using ManagedEngineException = Nota.Engine.EngineException;

namespace Nota.Infrastructure;

public sealed partial class NotaEngine
{
    public static void OpenPluginHostTestWindow() => Check(EngineNativeMethods.PluginHostOpenTestWindow());
    public static int PumpPluginHost() => EnginePluginHost.Pump();

    public static int ScanPlugins(string workerPath) => ScanPlugins(workerPath, null, false);

    public static int ScanPlugins(string workerPath, string? onlyDir, bool retryFailed)
    {
        int result = EnginePluginHost.ScanNative(workerPath, onlyDir, retryFailed);
        return result >= 0 ? result : throw new NotaEngineException($"Plugin scan failed (code {result}).");
    }

    public static PluginScanProgress? ScanProgress => EnginePluginHost.GetScanProgress() is { } progress
        ? new PluginScanProgress(progress.Done, progress.Total, progress.Current) : null;

    public static int ScanFailedCount => EnginePluginHost.FailedScanCount;
    public static int PluginCount => EnginePluginHost.Count;
    public static string? PluginDescription(int index) => EnginePluginHost.GetDescription(index);
    public static string? PluginId(int index) => EnginePluginHost.GetId(index);
    public static int PluginIndexOfId(string identifier) => EnginePluginHost.FindIndex(identifier);

    internal static PluginCatalogEntry? ReadPluginEntry(int index)
    {
        if (EnginePluginHost.GetEntry(index) is not { } entry) return null;
        string vendor = entry.Vendor.Trim();
        return new PluginCatalogEntry(entry.Index, entry.Id, entry.Name.Trim(), entry.Format,
            vendor == "?" ? "" : vendor, entry.Category, entry.IsInstrument);
    }

    public static int ScanPathCount => EnginePluginHost.GetScanPathCount();
    public static string? ScanPath(int index) => EnginePluginHost.GetScanPath(index);
    public static int DefaultScanPathCount(string format) => EnginePluginHost.GetDefaultScanPathCount(format);
    public static string? DefaultScanPath(string format, int index) => EnginePluginHost.GetDefaultScanPath(format, index);
    public static int RestoreDefaultScanPaths(string format) => EnginePluginHost.RestoreDefaultScanPaths(format);
    public static bool IsScanPathRemoved(string dir) => EnginePluginHost.IsScanPathRemoved(dir);
    public static int ScanPathCountFor(string format) => EnginePluginHost.GetScanPathCount(format);
    public static string? ScanPathFor(string format, int index) => EnginePluginHost.GetScanPath(format, index);
    public static bool IsScanPathRemovedFor(string format, string dir) => EnginePluginHost.IsScanPathRemoved(format, dir);

    public static IReadOnlyList<PluginFormatInfo> PluginFormats() => EnginePluginHost.GetFormats()
        .Select(static format => new PluginFormatInfo(format.Id, format.DisplayName, format.IsFileBased)).ToArray();

    public static void AddScanPath(string dir) => ConfigurePluginHost(() => EnginePluginHost.AddScanPath(dir));
    public static void RemoveScanPath(int index) => ConfigurePluginHost(() => EnginePluginHost.RemoveScanPath(index));
    public static void AddScanPathFor(string format, string dir) => ConfigurePluginHost(() => EnginePluginHost.AddScanPath(format, dir));
    public static void RemoveScanPathFor(string format, int index) => ConfigurePluginHost(() => EnginePluginHost.RemoveScanPath(format, index));

    private static void ConfigurePluginHost(Action operation)
    {
        try { operation(); }
        catch (ManagedEngineException error) { throw ToApplicationError(error); }
    }
}
