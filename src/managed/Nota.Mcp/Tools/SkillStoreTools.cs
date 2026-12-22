// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Skills from the Nota skill registry (specs/143 part C, contracts/skill-tools.md), behind the
// download tools (DownloadTools, source "skills"): list what the registry has, and install,
// update or remove skills. Nothing is downloaded or
// removed without the musician: every call asks once through IInstallApproval, for all its items
// (clarification Q3), and answers one outcome per item. An installed device skill takes the
// place of the built-in one; removing it restores that (FR-013).

using System.Text.Json;
using Nota.Application;
using Nota.Application.Assistant;
using Nota.Mcp.Skills;

namespace Nota.Mcp.Tools;

public sealed class SkillStoreTools(IServiceProvider services)
{
    public const int MaxIds = 20;
    public const string RegistrySource = "Nota skill registry";

    private readonly ISkillStore? _store = services.GetService(typeof(ISkillStore)) as ISkillStore;
    private readonly IInstallApproval _approval = services.GetService(typeof(IInstallApproval)) as IInstallApproval
        ?? DenyingInstallApproval.Instance;
    private readonly SkillLibrary _library = SkillTools.Library(services);

    /// <summary>Installed: the version Nota has, built in or downloaded; Update: the registry's is newer.</summary>
    public sealed record RegistrySkillInfo(string Id, string Kind, string Title, string Version, long Size, string? Installed, bool Update);

    public sealed record RegistryListing(bool Stale, DateTimeOffset Fetched, RegistrySkillInfo[] Skills);

    /// <summary>What happened to one requested item: installed | updated | removed | denied | cancelled | failed.</summary>
    public sealed record ItemOutcome(string Id, string Outcome, string? Reason = null);

    public async Task<RegistryListing> ListRegistrySkills(string? filter = null,
        bool refresh = false, CancellationToken ct = default)
    {
        string? text = filter?.Trim() is { Length: > 0 } f ? f : null;
        var store = Store();
        var listing = await store.FetchAsync(refresh, ct).ConfigureAwait(false);
        var installed = store.Installed.ToDictionary(i => i.Id, i => i.Version);
        var found = text is null ? listing.Skills
            : SkillParser.Kinds.Contains(text.ToLowerInvariant()) ? listing.Skills.Where(s => s.Kind == text.ToLowerInvariant())
            : Search(listing.Skills, text);
        return new(listing.Stale, listing.Fetched, [.. found.Select(s =>
        {
            string? own = installed.GetValueOrDefault(s.Id), have = own ?? _library.Find(s.Id)?.Version;
            return new RegistrySkillInfo(s.Id, s.Kind, s.Title, s.Version, s.Size, have,
                have is not null && (own is not null ? own != s.Version : SkillMatcher.CompareVersions(s.Version, have) > 0));
        })]);
    }

    // The registry's skills for a text, best first: those it names, then by the words of their title,
    // id, summary and tags.
    private static List<RegistrySkill> Search(IReadOnlyList<RegistrySkill> skills, string text)
    {
        var index = new Bm25Index();
        for (int i = 0; i < skills.Count; i++)
            index.Add(i, new Bm25Field(skills[i].Title + " " + skills[i].Id.Replace('-', ' '), 3, Names: true),
                new Bm25Field(string.Join(' ', SkillMatcher.Aliases(skills[i].Id)), 3),
                new Bm25Field(skills[i].Summary, 1), new Bm25Field(string.Join(' ', skills[i].Tags), 2));
        index.Seal();
        var ranked = index.Score(index.QueryTerms(text)).OrderByDescending(h => h.Score).Select(h => skills[h.Ordinal]);
        return [.. SkillMatcher.Named(text, skills, s => (s.Id, s.Title)).Concat(ranked).DistinctBy(s => s.Id)];
    }

    /// <summary>Skills search_skills adds from the registry, origin "registry": those the query names
    /// or whose target it gives, and — when Nota has none that fits — the closest by their words.
    /// Empty when the registry is not there or does not answer: the skills Nota has still count.</summary>
    internal static async Task<List<SkillEntry>> SearchRegistryAsync(IServiceProvider services, SkillLibrary library, string? query,
        string? kind, string? tag, string? pluginId, string? genre, bool noneHere, CancellationToken ct)
    {
        const int most = 5;
        if (services.GetService(typeof(ISkillStore)) is not ISkillStore store
            || string.IsNullOrWhiteSpace(query) && pluginId is null && genre is null) return [];
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromSeconds(10));
        SkillRegistryListing? listing;
        // With skills of its own to answer with, Nota doesn't hold them back for the network.
        try { listing = await (noneHere ? store.FetchAsync(false, limit.Token)! : store.SavedAsync(limit.Token)).ConfigureAwait(false); }
        catch (Exception e) when (e is StoreException or HttpRequestException || e is OperationCanceledException && !ct.IsCancellationRequested) { return []; }
        if (listing is null) return [];

        var pool = listing.Skills.Where(s => library.Find(s.Id) is null && (kind is null || s.Kind == kind)
            && (tag is null || s.Tags.Contains(tag, StringComparer.OrdinalIgnoreCase))).ToList();
        var byTarget = pool.Where(s => IsTarget(Targets(s), pluginId, genre));
        var byText = string.IsNullOrWhiteSpace(query) ? []
            : noneHere ? Search(pool, query) : SkillMatcher.Named(query, pool, s => (s.Id, s.Title));
        return [.. byTarget.Concat(byText).DistinctBy(s => s.Id).Take(most)
            .Select(s => new SkillEntry(s.Id, s.Kind, s.Title, s.Summary, [.. s.Tags], s.Version, "registry", Targets(s)))];
    }

    /// <summary>Whether a skill is written for exactly this plug-in or genre.</summary>
    internal static bool IsTarget(SkillTargets targets, string? pluginId, string? genre) =>
        pluginId is not null && targets.Plugin is { } p && SkillLibrary.PluginMatches(p, pluginId)
        || genre is not null && string.Equals(targets.Genre, genre, StringComparison.OrdinalIgnoreCase);

    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    private static SkillTargets Targets(RegistrySkill s)
    {
        try { return s.Targets.ValueKind == JsonValueKind.Object ? s.Targets.Deserialize<SkillTargets>(Web) ?? new() : new(); }
        catch (JsonException) { return new(); }
    }

    public async Task<ItemOutcome[]> InstallSkills(string[] ids, bool update = false, CancellationToken ct = default)
    {
        var wanted = CheckIds(ids);
        var store = Store();
        var listing = await store.FetchAsync(false, ct).ConfigureAwait(false);
        var installed = store.Installed.ToDictionary(i => i.Id, i => i.Version);
        var outcomes = new Dictionary<string, ItemOutcome>();
        var items = new List<(RegistrySkill Skill, InstallItem Item)>();
        foreach (var id in wanted)
        {
            var skill = listing.Skills.FirstOrDefault(s => s.Id == id);
            string? have = installed.GetValueOrDefault(id);
            if (skill is null) outcomes[id] = new(id, "failed", "not in the skill registry (see list_downloads)");
            else if (have is null && _library.Find(id) is { Origin: SkillOrigin.Builtin } own && SkillMatcher.CompareVersions(skill.Version, own.Version) <= 0)
                outcomes[id] = new(id, "installed", $"version {own.Version} is built into Nota; read it with get_skill");
            else if (have == skill.Version) outcomes[id] = new(id, "installed", $"version {have} is already installed");
            else if (have is not null && !update)
                outcomes[id] = new(id, "failed", $"version {have} is installed; pass update: true to install {skill.Version}");
            else
                items.Add((skill, new InstallItem(id, skill.Title, skill.Kind, skill.Size, skill.License, RegistrySource,
                    have is null ? "install" : "update", "skills")));
        }

        if (items.Count > 0)
        {
            var approved = await AskAsync([.. items.Select(i => i.Item)], ct).ConfigureAwait(false);
            foreach (var (skill, item) in items)
            {
                if (ct.IsCancellationRequested) { outcomes[skill.Id] = new(skill.Id, "cancelled"); continue; }
                if (!approved.Contains(skill.Id)) { outcomes[skill.Id] = new(skill.Id, "denied"); continue; }
                try
                {
                    await store.InstallAsync(skill, null, ct).ConfigureAwait(false);
                    outcomes[skill.Id] = new(skill.Id, item.Action == "update" ? "updated" : "installed");
                }
                catch (OperationCanceledException) { outcomes[skill.Id] = new(skill.Id, "cancelled"); }
                catch (Exception e) when (StoreTools.IsItemFailure(e)) { outcomes[skill.Id] = new(skill.Id, "failed", e.Message); }
            }
            _library.Invalidate();
        }
        return [.. wanted.Select(id => outcomes[id])];
    }

    public async Task<ItemOutcome[]> RemoveSkills(string[] ids, CancellationToken ct = default)
    {
        var wanted = CheckIds(ids);
        var store = Store();
        var installed = store.Installed.ToDictionary(i => i.Id);
        var outcomes = new Dictionary<string, ItemOutcome>();
        var items = new List<InstallItem>();
        foreach (var id in wanted)
        {
            if (!installed.TryGetValue(id, out var have))
            {
                outcomes[id] = new(id, "failed", _library.Find(id)?.Origin == SkillOrigin.Builtin
                    ? "a built-in skill; only downloaded skills can be removed" : "not installed from the registry");
                continue;
            }
            var skill = _library.Find(id);
            long size = skill?.Files.Sum(f => f.Size) ?? 0;
            items.Add(new InstallItem(id, skill?.Title ?? id, skill?.Kind ?? "", size, skill?.License ?? "", RegistrySource, "remove", "skills"));
        }

        if (items.Count > 0)
        {
            var approved = await AskAsync(items, ct).ConfigureAwait(false);
            foreach (var item in items)
            {
                if (ct.IsCancellationRequested) { outcomes[item.Id] = new(item.Id, "cancelled"); continue; }
                if (!approved.Contains(item.Id)) { outcomes[item.Id] = new(item.Id, "denied"); continue; }
                try
                {
                    store.Remove(item.Id);
                    outcomes[item.Id] = new(item.Id, "removed");
                }
                catch (Exception e) when (StoreTools.IsItemFailure(e)) { outcomes[item.Id] = new(item.Id, "failed", e.Message); }
            }
            _library.Invalidate();
        }
        return [.. wanted.Select(id => outcomes[id])];
    }

    // The prompt answers with the approved subset; anything it did not echo back is not approved.
    private async Task<HashSet<string>> AskAsync(IReadOnlyList<InstallItem> items, CancellationToken ct)
    {
        try
        {
            var approved = await _approval.AskAsync(items, ct).ConfigureAwait(false);
            return approved.Select(i => i.Id).Where(id => items.Any(i => i.Id == id)).ToHashSet(StringComparer.Ordinal);
        }
        catch (OperationCanceledException) { return []; }
    }

    private ISkillStore Store() => _store ?? throw new InvalidOperationException("The skill registry is not available in this run.");

    internal static string[] CheckIds(string[]? ids)
    {
        if (ids is not { Length: > 0 } || ids.Length > MaxIds) throw new ArgumentException($"ids: 1..{MaxIds} skill ids");
        var clean = ids.Select(i => i?.Trim() ?? "").ToArray();
        if (clean.FirstOrDefault(i => !SkillParser.IdPattern().IsMatch(i)) is { } bad)
            throw new ArgumentException($"ids: '{bad}' is not a skill id (lowercase letters, digits and hyphens)");
        return [.. clean.Distinct(StringComparer.Ordinal)];
    }
}
