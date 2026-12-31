// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Runtime.InteropServices;

namespace Nota.Engine.Interop;

internal static partial class NativeMethods
{
    [LibraryImport(Library, EntryPoint = "nota_pluginhost_open_test_window")]
    internal static partial EngineResult PluginHostOpenTestWindow();

    [LibraryImport(Library, EntryPoint = "nota_pluginhost_pump")]
    internal static partial int PluginHostPump();

    [LibraryImport(Library, EntryPoint = "nota_pluginhost_scan", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int PluginHostScan(string workerPath);

    [LibraryImport(Library, EntryPoint = "nota_pluginhost_scan_format", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int PluginHostScanFormat(string workerPath, string? format, string? onlyDir, int flags);

    [LibraryImport(Library, EntryPoint = "nota_pluginhost_scan_progress")]
    internal static partial int PluginHostScanProgress(out int done, out int total);

    [LibraryImport(Library, EntryPoint = "nota_pluginhost_scan_current")]
    internal static partial IntPtr PluginHostScanCurrent();

    [LibraryImport(Library, EntryPoint = "nota_pluginhost_scan_failed_count")]
    internal static partial int PluginHostScanFailedCount();

    [LibraryImport(Library, EntryPoint = "nota_pluginhost_plugin_count")]
    internal static partial int PluginHostPluginCount();

    [LibraryImport(Library, EntryPoint = "nota_pluginhost_plugin_desc")]
    internal static partial IntPtr PluginHostPluginDesc(int index);

    [LibraryImport(Library, EntryPoint = "nota_pluginhost_plugin_id")]
    internal static partial IntPtr PluginHostPluginId(int index);

    [LibraryImport(Library, EntryPoint = "nota_pluginhost_index_of_id", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int PluginHostIndexOfId(string identifier);

    [LibraryImport(Library, EntryPoint = "nota_pluginhost_add_scan_path", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial EngineResult PluginHostAddScanPath(string dir);

    [LibraryImport(Library, EntryPoint = "nota_pluginhost_remove_scan_path")]
    internal static partial EngineResult PluginHostRemoveScanPath(int index);

    [LibraryImport(Library, EntryPoint = "nota_pluginhost_scan_path_count")]
    internal static partial int PluginHostScanPathCount();

    [LibraryImport(Library, EntryPoint = "nota_pluginhost_scan_path")]
    internal static partial IntPtr PluginHostScanPath(int index);

    [LibraryImport(Library, EntryPoint = "nota_pluginhost_default_scan_path_count", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int PluginHostDefaultScanPathCount(string? format);

    [LibraryImport(Library, EntryPoint = "nota_pluginhost_default_scan_path", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial IntPtr PluginHostDefaultScanPath(string? format, int index);

    [LibraryImport(Library, EntryPoint = "nota_pluginhost_restore_default_scan_paths", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int PluginHostRestoreDefaultScanPaths(string? format);

    [LibraryImport(Library, EntryPoint = "nota_pluginhost_is_scan_path_removed", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int PluginHostIsScanPathRemoved(string? dir);

    [LibraryImport(Library, EntryPoint = "nota_pluginhost_format_count")]
    internal static partial int PluginHostFormatCount();

    [LibraryImport(Library, EntryPoint = "nota_pluginhost_format_id")]
    internal static partial IntPtr PluginHostFormatId(int index);

    [LibraryImport(Library, EntryPoint = "nota_pluginhost_format_display_name", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial IntPtr PluginHostFormatDisplayName(string? format);

    [LibraryImport(Library, EntryPoint = "nota_pluginhost_format_is_file_based", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int PluginHostFormatIsFileBased(string? format);

    [LibraryImport(Library, EntryPoint = "nota_pluginhost_add_scan_path_for", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial EngineResult PluginHostAddScanPathFor(string format, string dir);

    [LibraryImport(Library, EntryPoint = "nota_pluginhost_remove_scan_path_for", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial EngineResult PluginHostRemoveScanPathFor(string format, int index);

    [LibraryImport(Library, EntryPoint = "nota_pluginhost_scan_path_count_for", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int PluginHostScanPathCountFor(string format);

    [LibraryImport(Library, EntryPoint = "nota_pluginhost_scan_path_for", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial IntPtr PluginHostScanPathFor(string format, int index);

    [LibraryImport(Library, EntryPoint = "nota_pluginhost_is_scan_path_removed_for", StringMarshalling = StringMarshalling.Utf8)]
    internal static partial int PluginHostIsScanPathRemovedFor(string format, string? dir);

    [StructLayout(LayoutKind.Sequential)]
    internal struct CatalogEntry
    {
        public IntPtr Identifier;
        public IntPtr Name;
        public IntPtr Format;
        public IntPtr Vendor;
        public IntPtr Category;
        public int IsInstrument;
    }

    [LibraryImport(Library, EntryPoint = "nota_pluginhost_plugin_entry")]
    internal static partial EngineResult PluginHostPluginEntry(int index, out CatalogEntry entry);
}
