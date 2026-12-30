// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Plugin rescans shared by Preferences (Rescan, Get Plug-ins) and the open-project
// "install missing plugins" offer. The scan runs out-of-process in nota-scanworker,
// shipped beside the app; the native catalog tolerates a scan off the UI thread.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Nota.Application;
using Nota.Engine;
using Nota.Presentation;
using Nota.Application.Localization;

namespace Nota.App;

internal static class PluginScan
{
    /// <summary>The bundled scan worker, or null when it isn't beside the app.</summary>
    public static string? WorkerPath
    {
        get
        {
            var name = OperatingSystem.IsWindows() ? "nota-scanworker.exe" : "nota-scanworker";
            var path = Path.Combine(AppContext.BaseDirectory, name);
            return File.Exists(path) ? path : null;
        }
    }

    /// <summary>Rescans off the UI thread, then rebuilds the browser lists. Returns the number
    /// of known plugins, or null when the scan worker is missing. <paramref name="onlyDirs"/>
    /// limits the search to these folders, one after another (a store install); <paramref name="retryFailed"/>
    /// probes plugins that failed before again (an explicit Rescan). While the scan runs,
    /// <paramref name="progress"/> gets its state a few times a second on the calling thread.</summary>
    public static Task<int?> RescanAsync(MainWindowViewModel main, IProgress<PluginScanProgress>? progress = null,
        IReadOnlyList<string>? onlyDirs = null, bool retryFailed = false)
        => Nota.Presentation.Preferences.PluginRescan.RunAsync(
            WorkerPath is { } worker ? () => ScanAsync(worker, progress, onlyDirs, retryFailed) : null,
            () => main.Browser.RefreshPluginCatalog());

    /// <summary>Rescans only Nota's store folders of these formats, after a store install or removal: it
    /// must not set off a scan of every plugin on the machine (nota-daw/nota#220).</summary>
    public static Task<int?> RescanStoreAsync(MainWindowViewModel main, IPluginStore store, IEnumerable<string> formats,
        IProgress<PluginScanProgress>? progress = null)
        => RescanAsync(main, progress, [.. formats.Distinct().Select(store.PluginsDirFor).OfType<string>()]);

    private static async Task<int> ScanAsync(string worker, IProgress<PluginScanProgress>? progress,
        IReadOnlyList<string>? onlyDirs, bool retryFailed)
    {
        if (onlyDirs is null) return await ScanDirAsync(worker, progress, null, retryFailed);
        int known = 0;
        foreach (var dir in onlyDirs) known = await ScanDirAsync(worker, progress, dir, retryFailed);
        return known;
    }

    private static async Task<int> ScanDirAsync(string worker, IProgress<PluginScanProgress>? progress,
        string? onlyDir, bool retryFailed)
    {
        var scan = Task.Run(() => PluginHost.Scan(worker, onlyDir, retryFailed));
        if (progress is not null)
        {
            // A first scan of a large plugin folder takes minutes: keep showing that it moves.
            while (!scan.IsCompleted)
            {
                await Task.WhenAny(scan, Task.Delay(250));
                if (PluginHost.GetScanProgress() is { } p) progress.Report(p);
            }
        }
        return await scan;
    }

    /// <summary>Status line for a running scan, e.g. "Scanning plugins · 312 of 1,000 · Analytiks".</summary>
    public static string Describe(PluginScanProgress p)
    {
        if (p.Total == 0) return Loc.T("plugin_scan.looking_for_plugins");
        var line = Loc.F("plugin_scan.scanning_plugins_of", p.Done, p.Total);
        return p.Current.Length > 0 ? $"{line} · {p.Current}" : line;
    }

    /// <summary>Share of the scan done, or -1 while the total isn't known yet.</summary>
    public static double Fraction(PluginScanProgress p) => p.Total > 0 ? (double)p.Done / p.Total : -1;
}
