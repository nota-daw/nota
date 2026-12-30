// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.Application;

/// <summary>A plugin listed in the Nota plugin registry (github.com/nota-daw/nota-plugins-registry),
/// reduced to what the running platform can install.</summary>
public sealed record StorePlugin(
    string Id,
    string Name,
    string Developer,
    string Description,
    string Kind,                          // instrument | effect | midi | bundle
    string License,                       // SPDX id
    string Repo,                          // source repository URL
    string? Homepage,
    IReadOnlyList<string> Tags,
    IReadOnlyList<string> Provides,       // display names in Format, as the plugin scan reports them
    string Version,                       // newest registry version
    StoreAsset? Asset)                    // null: no build for this platform
{
    /// <summary>The one format it comes in: VST3, CLAP, LV2 or VST2.</summary>
    public string Format { get; init; } = PluginStoreFormats.Default;

    /// <summary>The CLAP ids or LV2 URIs it provides; empty for the formats without one.</summary>
    public IReadOnlyList<string> ProvidesIds { get; init; } = [];

    /// <summary>Whether it provides a hosted plug-in of <paramref name="format"/>. <paramref name="key"/>
    /// is the plug-in's own id for CLAP and LV2, its display name for VST3 and VST2. Another format of
    /// the same plug-in never counts: it can't read the saved state.</summary>
    public bool Supplies(string format, string key) => format == Format && (PluginStoreFormats.HasIds(format)
        ? ProvidesIds.Contains(key, StringComparer.Ordinal)
        : Provides.Contains(key, StringComparer.OrdinalIgnoreCase));

    /// <summary>Optional caveat from the registry (e.g. "factory content is a separate download").</summary>
    public string? Notes { get; init; }

    /// <summary>Every asset key the newest version ships (e.g. macos-universal, windows-x64),
    /// including platforms other than this one.</summary>
    public IReadOnlyList<string> Platforms { get; init; } = [];
}

/// <summary>The plug-in formats Nota's store installs.</summary>
public static class PluginStoreFormats
{
    /// <summary>The only format of the first store; what a record without a format means.</summary>
    public const string Default = "VST3";

    /// <summary>Every format, in the order the store shows them.</summary>
    public static IReadOnlyList<string> All { get; } = [Default, "CLAP", "LV2", "VST2"];

    /// <summary>Whether plug-ins of the format carry an id of their own, which catalog identifiers
    /// hold after the format ("CLAP:org.example.synth").</summary>
    public static bool HasIds(string format) => format is "CLAP" or "LV2";

    /// <summary>Whether a file or folder name is a plug-in of the format, by its extension.</summary>
    public static bool IsBundle(string format, string name) => Path.GetExtension(name).ToLowerInvariant() is var ext && format switch
    {
        "VST3" => ext == ".vst3",
        "CLAP" => ext == ".clap",
        "LV2" => ext == ".lv2",
        "VST2" => ext is ".vst" or ".dll" or ".so",   // macOS, Windows, Linux
        _ => false,
    };
}

/// <summary>One downloadable release asset and the plug-in bundles inside it.</summary>
public sealed record StoreAsset(
    string Platform,                      // e.g. macos-universal, windows-x64, linux-x64
    string Url,
    string Sha256,
    long Size,
    string Archive,                       // zip | tar | dmg | pkg | deb
    string? Inner,                        // nested archive to expand as well (a .pkg inside a .dmg)
    IReadOnlyList<string> Bundles);       // relative bundle paths inside the (inner) archive

/// <summary>A registry plugin installed into Nota's managed plugin folder.</summary>
public sealed record InstalledStorePlugin(string Id, string Version, string Platform, string Sha256,
                                          IReadOnlyList<string> Bundles, DateTimeOffset InstalledAt)
{
    /// <summary>The installed copy's format. Records written before the store had more than one hold none: VST3.</summary>
    public string Format { get; init; } = PluginStoreFormats.Default;
}

/// <summary>Install progress: <paramref name="Fraction"/> in 0..1, or negative when unknown.</summary>
public readonly record struct StoreProgress(double Fraction, string Message);

/// <summary>Browse and install open-source plugins from the Nota plugin registry. Installs only
/// unpack archives (never run installers) into the plug-in's format folder
/// (<see cref="PluginsDirFor"/>), which the plugin scan searches; callers rescan the catalog after <see cref="InstallAsync"/> / <see cref="Uninstall"/>.</summary>
public interface IPluginStore
{
    /// <summary>Root folder holding Nota's per-format user plug-in folders (e.g. &lt;data&gt;/plugins).</summary>
    string PluginsRootDir => Path.GetDirectoryName(PluginsDir) ?? PluginsDir;

    /// <summary>Folder that holds installed VST3 bundles, one subfolder per plugin id.</summary>
    string PluginsDir { get; }

    /// <summary>Nota's managed plug-in folder for <paramref name="format"/> (e.g.
    /// <c>plugins/VST3</c>, <c>plugins/VST2</c>), or null when <paramref name="format"/> is invalid.</summary>
    string? PluginsDirFor(string format);

    /// <summary>The registry's plugins (newest version each). Served from the on-disk cache unless
    /// <paramref name="refresh"/> is set or the cache is older than a day; falls back to the cache
    /// when offline. Throws only when there is neither network nor cache.</summary>
    Task<IReadOnlyList<StorePlugin>> FetchAsync(bool refresh = false, CancellationToken ct = default);

    /// <summary>Plugins installed from the registry.</summary>
    IReadOnlyList<InstalledStorePlugin> Installed { get; }

    /// <summary>Downloads, verifies (size + sha256) and unpacks the plugin's asset, replacing any
    /// installed version. Throws <see cref="StoreException"/> with a user-facing message.</summary>
    Task InstallAsync(StorePlugin plugin, IProgress<StoreProgress>? progress = null, CancellationToken ct = default);

    /// <summary>Removes an installed plugin's files. No-op when it isn't installed.</summary>
    void Uninstall(string id);

    /// <summary>The registry plugin providing a hosted-plugin catalog identifier (as saved in
    /// projects: "VST3-Name-hash-uid", "CLAP:id", "LV2:uri"), in the same format, from the last
    /// fetched list; null if none does.</summary>
    StorePlugin? FindProvider(string pluginIdentifier);
}

/// <summary>A registry store failure (plugins or sample packs) with a user-facing message.</summary>
public class StoreException(string message, Exception? inner = null) : Exception(message, inner);

public sealed class PluginStoreException(string message, Exception? inner = null) : StoreException(message, inner);
