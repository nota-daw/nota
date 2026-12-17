// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Engine;

namespace Nota.Infrastructure;

/// <summary>Maintains Nota's per-format user plug-in folders (e.g. &lt;data&gt;/plugins/VST3,
/// &lt;data&gt;/plugins/VST2) in the catalog across startup and "Restore defaults".</summary>
public static class PluginStoreScanPaths
{
    public static void Ensure(IPluginStore store)
    {
        var formats = PluginHost.GetFormats().Where(f => f.IsFileBased).Select(f => f.Id).ToList();
        if (formats.Count == 0) formats.Add("VST3");
        foreach (var format in formats)
            EnsureFormatDir(store, format);
    }

    public static int RestoreDefaults(IPluginStore store, string format = "VST3")
    {
        int added = PluginHost.RestoreDefaultScanPaths(format);
        if (store.PluginsDirFor(format) is { } userDir)
        {
            CreateDirBestEffort(userDir);
            int before = PluginHost.GetScanPathCount(format);
            PluginHost.AddScanPath(format, userDir);
            added += Math.Max(0, PluginHost.GetScanPathCount(format) - before);
        }
        return added;
    }

    private static void EnsureFormatDir(IPluginStore store, string format)
    {
        if (store.PluginsDirFor(format) is not { } dir) return;
        if (PluginHost.IsScanPathRemoved(format, dir)) return;
        CreateDirBestEffort(dir);
        for (int i = 0, n = PluginHost.GetScanPathCount(format); i < n; i++)
            if (string.Equals(PluginHost.GetScanPath(format, i), dir, StringComparison.Ordinal)) return;
        PluginHost.AddScanPath(format, dir);
    }

    private static void CreateDirBestEffort(string dir)
    {
        try { Directory.CreateDirectory(dir); } catch { /* best-effort */ }
    }
}
