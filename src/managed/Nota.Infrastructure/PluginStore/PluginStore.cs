// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Get Plug-ins: installs open-source VST3, CLAP, LV2 and VST2 plugins listed in the Nota plugin
// registry (github.com/nota-daw/nota-plugins-registry). The registry is one static index-2.json
// on GitHub Pages (index.json there is the VST3-only list of Nota 0.64 and older); assets download straight from each plugin's GitHub release and must match
// the size + sha256 pinned in the index before anything is unpacked (RegistryClient).
//
// Layout under <data>/plugins:
//   <format>/<id>/<bundle>    installed bundles, one folder per plugin (<format> is a scan path)
//   registry-index-<source>.json   last index fetched from that source (offline fallback, 24 h freshness)
//   installed.json            what was installed from where
// An install unpacks into a temp dir, copies the bundles into <format>/.staging-<id>, then
// swaps that folder in — a failed install never leaves a half-copied plugin behind. An update that
// changes the format keeps the old copy in .replaced-<id> until the new one is recorded; that folder
// goes last, so whatever a failure or a quit left undone is finished at the next start (FinishSwap).
// NOTA_PLUGIN_REGISTRY overrides the index URL (or points at a local index.json).

using System.Text.Json;
using Nota.Application.Localization;

namespace Nota.Infrastructure;

public sealed class PluginStore : IPluginStore
{
    public const string DefaultIndexUrl = "https://nota-daw.github.io/nota-plugins-registry/index-2.json";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    private readonly string _root;
    private readonly IReadOnlyList<string> _platformKeys;
    private readonly RegistryClient _registry;
    private readonly object _gate = new();
    // One change to the store's folders at a time: Settings and an agent (specs/143) can both ask.
    private readonly object _files = new();
    private IReadOnlyList<StorePlugin> _plugins = [];
    private List<InstalledStorePlugin> _installed;

    public PluginStore() : this(NotaPaths.SubDir("plugins")) { }

    /// <param name="root">Store folder (tests pass a temp dir).</param>
    /// <param name="indexSource">Index URL or local path; defaults to NOTA_PLUGIN_REGISTRY, then the public registry.</param>
    /// <param name="platformKeys">Asset keys to install, most specific first; defaults to the running platform.</param>
    public PluginStore(string root, string? indexSource = null, IReadOnlyList<string>? platformKeys = null, HttpMessageHandler? handler = null)
    {
        _root = root;
        var env = Environment.GetEnvironmentVariable("NOTA_PLUGIN_REGISTRY");
        _platformKeys = platformKeys ?? RegistryIndex.PlatformKeys();
        var source = indexSource ?? (string.IsNullOrEmpty(env) ? DefaultIndexUrl : env);
        _registry = new RegistryClient(source, RegistryClient.CachePath(root, source), "plugin registry", "Nota-PluginStore", handler);
        PluginsDir = Path.Combine(root, "VST3");
        Directory.CreateDirectory(PluginsDir);
        _installed = LoadInstalled();
    }

    public string PluginsRootDir => _root;

    public string PluginsDir { get; }

    public string? PluginsDirFor(string format)
    {
        if (string.IsNullOrWhiteSpace(format) || format.IndexOfAny(['/', '\\']) >= 0
            || format.Contains("..", StringComparison.Ordinal))
            return null;
        return string.Equals(format, "VST3", StringComparison.Ordinal)
            ? PluginsDir
            : Path.Combine(_root, format);
    }

    private string InstalledPath => Path.Combine(_root, "installed.json");

    public IReadOnlyList<InstalledStorePlugin> Installed
    {
        get { lock (_gate) return _installed.ToList(); }
    }

    // ---- registry ---------------------------------------------------------------------

    public async Task<IReadOnlyList<StorePlugin>> FetchAsync(bool refresh = false, CancellationToken ct = default)
    {
        var json = await _registry.FetchIndexAsync(refresh, j => RegistryIndex.Parse(j, _platformKeys), ct).ConfigureAwait(false);

        IReadOnlyList<StorePlugin> plugins;
        try { plugins = RegistryIndex.Parse(json, _platformKeys); }
        catch (JsonException e) { throw new PluginStoreException("The plugin registry index is damaged.", e); }
        lock (_gate) _plugins = plugins;
        return plugins;
    }

    public StorePlugin? FindProvider(string pluginIdentifier)
    {
        if (RegistryIndex.ParseIdentifier(pluginIdentifier) is not { } id) return null;
        lock (_gate)
            return _plugins.FirstOrDefault(p => p.Supplies(id.Format, id.Key));
    }

    // ---- install / uninstall ----------------------------------------------------------

    public async Task InstallAsync(StorePlugin plugin, IProgress<StoreProgress>? progress = null, CancellationToken ct = default)
    {
        var asset = plugin.Asset ?? throw new PluginStoreException($"{plugin.Name} has no build for this computer.");
        var work = Directory.CreateTempSubdirectory("nota-plugin-").FullName;
        try
        {
            var file = Path.Combine(work, "asset" + RegistryClient.ExtensionOf(asset.Url, asset.Archive));
            await _registry.DownloadAsync(asset.Url, asset.Size, asset.Sha256, file, plugin.Name, progress, ct).ConfigureAwait(false);

            progress?.Report(new StoreProgress(-1, Loc.F("common.unpacking", plugin.Name)));
            var bundleRoot = await Task.Run(() => Expand(asset, file, work, ct), ct).ConfigureAwait(false);

            progress?.Report(new StoreProgress(-1, Loc.F("plugin_store.installing", plugin.Name)));
            await Task.Run(() =>
            {
                lock (_files)
                {
                    var before = Installed.FirstOrDefault(i => i.Id == plugin.Id);
                    var staged = Stage(plugin, asset, bundleRoot, ct);
                    try
                    {
                        if (before is null || before.Format == plugin.Format) PlaceAndRecord(plugin, asset, staged);
                        else ReplaceFormat(before, plugin, asset, staged);
                    }
                    catch
                    {
                        try { DeleteFiles(StagingDir(plugin)); } catch (PluginStoreException) { /* best-effort */ }
                        throw;
                    }
                }
            }, ct).ConfigureAwait(false);
        }
        finally
        {
            try { Directory.Delete(work, recursive: true); } catch { /* temp; best-effort */ }
        }
    }

    private void PlaceAndRecord(StorePlugin plugin, StoreAsset asset, List<string> bundles)
    {
        var final = PluginDir(plugin.Format, plugin.Id);
        if (Directory.Exists(final)) Directory.Delete(final, recursive: true);
        Directory.Move(StagingDir(plugin), final);
        var record = new InstalledStorePlugin(plugin.Id, plugin.Version, asset.Platform, asset.Sha256, bundles, DateTimeOffset.UtcNow) { Format = plugin.Format };
        lock (_gate) SaveInstalled([.. _installed.Where(i => i.Id != plugin.Id), record]);
    }

    // The registry moved the plugin to another format. The old copy steps aside in one move, which
    // Windows refuses while a project has it loaded: nothing has changed then.
    private void ReplaceFormat(InstalledStorePlugin before, StorePlugin plugin, StoreAsset asset, List<string> bundles)
    {
        FinishSwap(before);
        var swap = SwapDir(plugin.Id);
        try
        {
            ChangeFiles(() =>
            {
                Directory.CreateDirectory(swap);
                var old = PluginDir(before.Format, plugin.Id);
                if (Directory.Exists(old)) Directory.Move(old, Path.Combine(swap, SwapOld));
                File.WriteAllText(Path.Combine(swap, SwapTarget), plugin.Format);
            });
            PlaceAndRecord(plugin, asset, bundles);
        }
        finally { TryFinishSwap(Installed.FirstOrDefault(i => i.Id == plugin.Id) ?? before); }
    }

    // <root>/.replaced-<id>, outside every format's folder so it is never scanned: the old copy, and a
    // file naming the format the new one is going to, written before that copy can be there.
    private string SwapDir(string id) => Path.Combine(_root, ".replaced-" + id);
    private const string SwapOld = "old", SwapTarget = "new-format";

    // Leaves one copy of a plugin whose format was being changed: the one installed.json records. Every step
    // can be repeated and the swap folder goes last, so a failure or a quit anywhere is made good later.
    private void FinishSwap(InstalledStorePlugin recorded)
    {
        var swap = SwapDir(recorded.Id);
        if (!Directory.Exists(swap)) return;
        var home = PluginDir(recorded.Format, recorded.Id);
        ChangeFiles(() =>
        {
            string old = Path.Combine(swap, SwapOld), target = Path.Combine(swap, SwapTarget);
            var format = File.Exists(target) ? File.ReadAllText(target) : null;
            if (format != recorded.Format)   // not recorded yet: the old copy is the one to keep
            {
                if (!Directory.Exists(home) && Directory.Exists(old))
                {
                    Directory.CreateDirectory(FormatDir(recorded.Format));
                    Directory.Move(old, home);
                }
                if (format is not null && PluginStoreFormats.All.Contains(format)) DeleteFiles(PluginDir(format, recorded.Id));
            }
            DeleteFiles(swap);
        });
    }

    private void TryFinishSwap(InstalledStorePlugin recorded)
    {
        try { FinishSwap(recorded); }
        catch (PluginStoreException) { /* in use: the next start, change of format or removal tries again */ }
    }

    public void Uninstall(string id)
    {
        var recorded = Installed.FirstOrDefault(i => i.Id == id);
        var dir = PluginDir(recorded?.Format ?? PluginStoreFormats.Default, id);
        // Called on the UI thread: say so rather than wait for an install to finish copying.
        if (!Monitor.TryEnter(_files)) throw new PluginStoreException(Loc.T("registry.client.store_busy"));
        try
        {
            if (recorded is not null) FinishSwap(recorded);
            DeleteFiles(dir);
            lock (_gate)
            {
                if (_installed.Any(i => i.Id == id)) SaveInstalled([.. _installed.Where(i => i.Id != id)]);
            }
        }
        finally { Monitor.Exit(_files); }
    }

    private static void DeleteFiles(string dir) =>
        ChangeFiles(() => { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); });

    private static void ChangeFiles(Action change)
    {
        try { change(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new PluginStoreException("Couldn't remove the plugin's files — close any project that uses it and try again.", e);
        }
    }

    private string PluginDir(string format, string id)
    {
        if (!RegistryClient.IsValidId(id))
            throw new PluginStoreException($"Invalid plugin id \"{id}\".");
        return Path.Combine(FormatDir(format), id);
    }

    private string FormatDir(string format) => PluginStoreFormats.All.Contains(format) && PluginsDirFor(format) is { } dir
        ? dir : throw new PluginStoreException($"Unknown plugin format \"{format}\".");

    private static string Expand(StoreAsset asset, string file, string work, CancellationToken ct)
    {
        var outer = Path.Combine(work, "outer");
        ArchiveUnpacker.Unpack(file, asset.Archive, outer, ct);
        if (asset.Inner is not { } inner) return outer;

        var nested = RegistryClient.Resolve(outer, inner);
        var kind = ArchiveUnpacker.KindOf(inner) ?? throw new PluginStoreException("Unknown nested archive type.");
        if (!File.Exists(nested) && !Directory.Exists(nested))
            throw new PluginStoreException($"The download doesn't contain {inner}.");
        var innerRoot = Path.Combine(work, "inner");
        ArchiveUnpacker.Unpack(nested, kind, innerRoot, ct);
        return innerRoot;
    }

    private string StagingDir(StorePlugin plugin) => Path.Combine(FormatDir(plugin.Format), ".staging-" + plugin.Id);

    // Copies the manifest's bundles into <format>/.staging-<id>, ready to be moved to <format>/<id>.
    private List<string> Stage(StorePlugin plugin, StoreAsset asset, string bundleRoot, CancellationToken ct)
    {
        _ = PluginDir(plugin.Format, plugin.Id);   // refuses a bad id or format before anything is written
        if (asset.Bundles.FirstOrDefault(b => !PluginStoreFormats.IsBundle(plugin.Format, b)) is { } other)
            throw new PluginStoreException($"{other} is not a {plugin.Format} plugin.");
        var staging = StagingDir(plugin);
        if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true);
        Directory.CreateDirectory(staging);
        try
        {
            var placed = new List<string>();
            foreach (var rel in asset.Bundles)
            {
                ct.ThrowIfCancellationRequested();
                var src = RegistryClient.Resolve(bundleRoot, rel);
                if (!Directory.Exists(src) && !File.Exists(src))
                    throw new PluginStoreException($"The download doesn't contain {rel}.");
                var name = Path.GetFileName(src);
                ArchiveUnpacker.CopyBundle(src, Path.Combine(staging, name), ct);
                placed.Add(name);
            }
            return placed;
        }
        catch
        {
            try { Directory.Delete(staging, recursive: true); } catch { /* best-effort */ }
            throw;
        }
    }

    // ---- installed.json ---------------------------------------------------------------

    private sealed record InstalledFile(List<InstalledStorePlugin> Plugins);

    private List<InstalledStorePlugin> LoadInstalled()
    {
        try
        {
            if (!File.Exists(InstalledPath)) return [];
            var list = JsonSerializer.Deserialize<InstalledFile>(File.ReadAllText(InstalledPath), Json)?.Plugins ?? [];
            var known = list.Where(i => PluginStoreFormats.All.Contains(i.Format) && RegistryClient.IsValidId(i.Id)).ToList();
            known.ForEach(TryFinishSwap);
            // Drop entries whose files were deleted by hand; one whose swap is still unfinished has its files there.
            return known.Where(i => Directory.Exists(Path.Combine(_root, i.Format, i.Id)) || Directory.Exists(SwapDir(i.Id))).ToList();
        }
        catch (Exception e) when (e is JsonException or IOException)
        {
            return [];
        }
    }

    private void SaveInstalled(List<InstalledStorePlugin> plugins)
    {
        RegistryClient.WriteAtomic(InstalledPath, JsonSerializer.Serialize(new InstalledFile(plugins), Json));
        _installed = plugins;
    }
}
