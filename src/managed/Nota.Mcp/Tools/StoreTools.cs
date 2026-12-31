// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Nota's plug-in and sample-pack stores behind the download tools (DownloadTools, sources
// "plugins" and "packs"; specs/143 part C, US4, FR-019–FR-023): the
// entries Settings → Downloads shows, and installs and removals that the musician approves in
// one prompt per request. Only Nota's own registries are used: a plug-in Nota's store does not
// have is refused, with the vendor link an installed plug-in skill gives. After a plug-in
// install the catalog is rescanned and the answer names the new plug-ins' catalog ids.

using Nota.Application;
using Nota.Mcp.Skills;

namespace Nota.Mcp.Tools;

public sealed class StoreTools(IServiceProvider services)
{
    public const int MaxIds = 10;
    public const string NotInStore = "not in Nota's store";

    private readonly IPluginStore? _plugins = services.GetService(typeof(IPluginStore)) as IPluginStore;
    private readonly ISampleStore? _packs = services.GetService(typeof(ISampleStore)) as ISampleStore;
    private readonly IPluginCatalog? _catalog = services.GetService(typeof(IPluginCatalog)) as IPluginCatalog;
    private readonly IPluginRescan? _rescan = services.GetService(typeof(IPluginRescan)) as IPluginRescan;
    private readonly IInstallApproval _approval = services.GetService(typeof(IInstallApproval)) as IInstallApproval
        ?? DenyingInstallApproval.Instance;
    private readonly SkillLibrary _library = SkillTools.Library(services);

    public sealed record StoreItemInfo(string Id, string Name, string Developer, string Kind, string License, long Size,
        bool PlatformBuild, string? Installed, bool Update, string? Notes, string? Credit = null, string? Format = null);

    public sealed record StoreOutcome(string Id, string Outcome, string? Reason = null, string[]? PluginIds = null, string? VendorUrl = null);

    public async Task<StoreItemInfo[]> ListStoreItems(string store, string? query = null,
        bool refresh = false, CancellationToken ct = default)
    {
        string q = query?.Trim() ?? "";
        bool Match(params string?[] fields) => q.Length == 0 || fields.Any(f => f?.Contains(q, StringComparison.OrdinalIgnoreCase) == true);
        if (StoreName(store) == "plugins")
        {
            var plugins = Plugins();
            var installed = plugins.Installed.ToDictionary(i => i.Id, i => i.Version);
            return [.. (await plugins.FetchAsync(refresh, ct).ConfigureAwait(false))
                .Where(p => Match([p.Name, p.Developer, p.Description, .. p.Tags]))
                .Select(p =>
                {
                    string? have = installed.GetValueOrDefault(p.Id);
                    return new StoreItemInfo(p.Id, p.Name, p.Developer, p.Kind, p.License, p.Asset?.Size ?? 0, p.Asset is not null,
                        have, have is not null && have != p.Version, p.Notes, Format: p.Format);
                })];
        }
        var packs = Packs();
        var have2 = packs.Installed.ToDictionary(i => i.Id, i => i.Version);
        return [.. (await packs.FetchAsync(refresh, ct).ConfigureAwait(false))
            .Where(p => Match([p.Name, p.Author, p.Description, .. p.Tags]))
            .Select(p =>
            {
                string? have = have2.GetValueOrDefault(p.Id);
                return new StoreItemInfo(p.Id, p.Name, p.Author, p.Kind, p.License, p.Asset.Size, true, have,
                    have is not null && have != p.Version, p.Notes, p.Attribution);
            })];
    }

    public async Task<StoreOutcome[]> InstallStoreItems(string store, string[] ids, CancellationToken ct = default)
    {
        bool plugins = StoreName(store) == "plugins";
        var wanted = CheckIds(ids);
        var outcomes = new Dictionary<string, StoreOutcome>();
        var work = new List<(InstallItem Item, Func<CancellationToken, Task> Install, StorePlugin? Plugin)>();
        if (plugins)
        {
            var store0 = Plugins();
            var list = await store0.FetchAsync(false, ct).ConfigureAwait(false);
            var installed = store0.Installed.ToDictionary(i => i.Id, i => i.Version);
            foreach (var id in wanted)
            {
                var p = list.FirstOrDefault(x => x.Id == id);
                string? have = installed.GetValueOrDefault(id);
                if (p is null) outcomes[id] = new(id, "failed", NotInStore, VendorUrl: VendorUrl(id));
                else if (p.Asset is null) outcomes[id] = new(id, "failed", "no build of it for this computer");
                else if (have == p.Version) outcomes[id] = new(id, "installed", $"version {have} is already installed", CatalogIds(p));
                else work.Add((new InstallItem(id, p.Name, p.Kind, p.Asset.Size, p.License, p.Repo, have is null ? "install" : "update", "plugins"),
                    c => store0.InstallAsync(p, null, c), p));
            }
        }
        else
        {
            var store0 = Packs();
            var list = await store0.FetchAsync(false, ct).ConfigureAwait(false);
            var installed = store0.Installed.ToDictionary(i => i.Id, i => i.Version);
            foreach (var id in wanted)
            {
                var p = list.FirstOrDefault(x => x.Id == id);
                string? have = installed.GetValueOrDefault(id);
                if (p is null) outcomes[id] = new(id, "failed", NotInStore);
                else if (have == p.Version) outcomes[id] = new(id, "installed", $"version {have} is already installed");
                else work.Add((new InstallItem(id, p.Name, p.Kind, p.Asset.Size, p.License, p.Source, have is null ? "install" : "update", "packs"),
                    c => store0.InstallAsync(p, null, c), null));
            }
        }

        if (work.Count > 0)
        {
            var approved = await AskAsync([.. work.Select(w => w.Item)], ct).ConfigureAwait(false);
            var done = new List<(InstallItem Item, StorePlugin? Plugin)>();
            foreach (var (item, install, plugin) in work)
            {
                if (ct.IsCancellationRequested) { outcomes[item.Id] = new(item.Id, "cancelled"); continue; }
                if (!approved.Contains(item.Id)) { outcomes[item.Id] = new(item.Id, "denied"); continue; }
                try
                {
                    await install(ct).ConfigureAwait(false);
                    done.Add((item, plugin));
                }
                catch (OperationCanceledException) { outcomes[item.Id] = new(item.Id, "cancelled"); }
                catch (Exception e) when (IsItemFailure(e)) { outcomes[item.Id] = new(item.Id, "failed", e.Message); }
            }
            bool scanned = !plugins || done.Count == 0 || _rescan is not null && await _rescan.RescanStoreFoldersAsync([.. done.Select(d => d.Plugin!.Format)]).ConfigureAwait(false);
            foreach (var (item, plugin) in done)
                outcomes[item.Id] = new(item.Id, item.Action == "update" ? "updated" : "installed",
                    scanned ? null : "installed; the plug-in catalog was not rescanned — rescan plug-ins in Settings",
                    plugin is null ? null : CatalogIds(plugin));
        }
        return [.. wanted.Select(id => outcomes[id])];
    }

    public async Task<StoreOutcome[]> RemoveStoreItems(string store, string[] ids, CancellationToken ct = default)
    {
        bool plugins = StoreName(store) == "plugins";
        var wanted = CheckIds(ids);
        var outcomes = new Dictionary<string, StoreOutcome>();
        var items = new List<InstallItem>();
        var formats = plugins ? Plugins().Installed.ToDictionary(i => i.Id, i => i.Format) : [];
        IReadOnlyDictionary<string, string> installed = plugins
            ? Plugins().Installed.ToDictionary(i => i.Id, i => i.Version)
            : Packs().Installed.ToDictionary(i => i.Id, i => i.Version);
        foreach (var id in wanted)
            if (!installed.ContainsKey(id)) outcomes[id] = new(id, "failed", "not installed from Nota's store");
        if (wanted.Any(installed.ContainsKey))
        {
            var known = await RemovalDetailsAsync(plugins, ct).ConfigureAwait(false);
            foreach (var id in wanted.Where(installed.ContainsKey))
                items.Add(known.GetValueOrDefault(id) ?? new InstallItem(id, id, "", 0, "", "", "remove", plugins ? "plugins" : "packs"));
        }
        if (items.Count > 0)
        {
            var approved = await AskAsync(items, ct).ConfigureAwait(false);
            var removed = new HashSet<string>(StringComparer.Ordinal);   // the formats that lost a plug-in
            foreach (var item in items)
            {
                if (ct.IsCancellationRequested) { outcomes[item.Id] = new(item.Id, "cancelled"); continue; }
                if (!approved.Contains(item.Id)) { outcomes[item.Id] = new(item.Id, "denied"); continue; }
                try
                {
                    if (plugins) Plugins().Uninstall(item.Id); else Packs().Uninstall(item.Id);
                    outcomes[item.Id] = new(item.Id, "removed");
                    if (plugins) removed.Add(formats[item.Id]);
                }
                catch (Exception e) when (IsItemFailure(e)) { outcomes[item.Id] = new(item.Id, "failed", e.Message); }
            }
            if (removed.Count > 0 && _rescan is not null) await _rescan.RescanStoreFoldersAsync(removed).ConfigureAwait(false);
        }
        return [.. wanted.Select(id => outcomes[id])];
    }

    // What the store's list says about its items, for the removal prompt. An item no longer listed, or a
    // list that can't be read, must not stop a removal: the prompt then shows the id.
    private async Task<Dictionary<string, InstallItem>> RemovalDetailsAsync(bool plugins, CancellationToken ct)
    {
        try
        {
            return plugins
                ? (await Plugins().FetchAsync(false, ct).ConfigureAwait(false)).ToDictionary(p => p.Id,
                    p => new InstallItem(p.Id, p.Name, p.Kind, p.Asset?.Size ?? 0, p.License, p.Repo, "remove", "plugins"))
                : (await Packs().FetchAsync(false, ct).ConfigureAwait(false)).ToDictionary(p => p.Id,
                    p => new InstallItem(p.Id, p.Name, p.Kind, p.Asset.Size, p.License, p.Source, "remove", "packs"));
        }
        catch (Exception e) when (IsItemFailure(e)) { return []; }
    }

    /// <summary>A failure of one item (the store's own, a full disk, a file in use, a broken archive):
    /// it becomes that item's outcome and the rest of the request goes on.</summary>
    internal static bool IsItemFailure(Exception e) =>
        e is StoreException or IOException or UnauthorizedAccessException or InvalidDataException;

    // The catalog ids of the store plug-in's bundles: entries of its format that it provides.
    private string[] CatalogIds(StorePlugin plugin)
    {
        if (_catalog is null) return [];
        var ids = new List<string>();
        for (int i = 0; i < _catalog.Count; i++)
            if (_catalog.Entry(i) is { } e && plugin.Supplies(e.Format, PluginStoreFormats.HasIds(e.Format) ? e.Id[(e.Id.IndexOf(':') + 1)..] : e.Name))
                ids.Add(e.Id);
        return [.. ids.Distinct(StringComparer.Ordinal)];
    }

    // An installed plug-in skill for this id (its own id, or the plug-in name it targets) may name the vendor.
    private string? VendorUrl(string id) => _library.Skills
        .Where(s => s.Kind == "plugin" && s.Targets.Plugin is { VendorUrl: not null } t
                    && (s.Id == id || string.Equals(t.Name, id, StringComparison.OrdinalIgnoreCase)))
        .Select(s => s.Targets.Plugin!.VendorUrl).FirstOrDefault();

    private async Task<HashSet<string>> AskAsync(IReadOnlyList<InstallItem> items, CancellationToken ct)
    {
        try
        {
            var approved = await _approval.AskAsync(items, ct).ConfigureAwait(false);
            return approved.Select(i => i.Id).Where(id => items.Any(i => i.Id == id)).ToHashSet(StringComparer.Ordinal);
        }
        catch (OperationCanceledException) { return []; }
    }

    private static string StoreName(string? store) => store?.Trim().ToLowerInvariant() switch
    {
        "plugins" or "plug-ins" => "plugins",
        "packs" or "samples" => "packs",
        _ => throw new ArgumentException("source: skills, plugins or packs"),
    };

    private IPluginStore Plugins() => _plugins ?? throw new InvalidOperationException("The plug-in store is not available in this run.");
    private ISampleStore Packs() => _packs ?? throw new InvalidOperationException("The sample-pack store is not available in this run.");

    private static string[] CheckIds(string[]? ids)
    {
        if (ids is not { Length: > 0 } || ids.Length > MaxIds) throw new ArgumentException($"ids: 1..{MaxIds} store ids");
        var clean = ids.Select(i => i?.Trim() ?? "").ToArray();
        if (clean.FirstOrDefault(i => i.Length == 0 || !i.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '-')) is { } bad)
            throw new ArgumentException($"ids: '{bad}' is not a store id (lowercase letters, digits and hyphens)");
        return [.. clean.Distinct(StringComparer.Ordinal)];
    }
}
