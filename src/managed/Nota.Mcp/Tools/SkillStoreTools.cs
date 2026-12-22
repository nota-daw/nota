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

    public sealed record RegistrySkillInfo(string Id, string Kind, string Title, string Version, long Size, JsonElement Targets,
        string? Installed, bool Update);

    public sealed record RegistryListing(bool Stale, DateTimeOffset Fetched, RegistrySkillInfo[] Skills);

    /// <summary>What happened to one requested item: installed | updated | removed | denied | cancelled | failed.</summary>
    public sealed record ItemOutcome(string Id, string Outcome, string? Reason = null);

    public async Task<RegistryListing> ListRegistrySkills(string? kind = null,
        bool refresh = false, CancellationToken ct = default)
    {
        if (kind is not null && !SkillParser.Kinds.Contains(kind))
            throw new ArgumentException($"filter: a skill kind, one of {string.Join(", ", SkillParser.Kinds)}");
        var store = Store();
        var listing = await store.FetchAsync(refresh, ct).ConfigureAwait(false);
        var installed = store.Installed.ToDictionary(i => i.Id, i => i.Version);
        return new(listing.Stale, listing.Fetched, [.. listing.Skills.Where(s => kind is null || s.Kind == kind).Select(s =>
        {
            string? have = installed.GetValueOrDefault(s.Id);
            return new RegistrySkillInfo(s.Id, s.Kind, s.Title, s.Version, s.Size, s.Targets, have, have is not null && have != s.Version);
        })]);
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
