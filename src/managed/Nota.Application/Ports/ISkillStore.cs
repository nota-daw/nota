// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Text.Json;

namespace Nota.Application;

/// <summary>A skill listed in the Nota skill registry's index (github.com/nota-daw/nota-skill-registry,
/// specs/143 contracts/skill-format.md § Registry index).</summary>
public sealed record RegistrySkill(
    string Id,
    string Kind,                          // device | plugin | genre | workflow
    string Version,
    string Title,
    string Summary,
    IReadOnlyList<string> Tags,
    JsonElement Targets,                  // as the index gives it: { device: {…} } | { plugin: {…} } | { genre: id } | {}
    IReadOnlyList<string> RequiresPlugins,
    IReadOnlyList<string> RequiresPacks,
    string License,
    string Author,
    string Url,
    long Size,
    string Sha256);

/// <summary>The registry's skills as last fetched. <see cref="Stale"/>: a cached copy, served because
/// the registry could not be reached.</summary>
public sealed record SkillRegistryListing(IReadOnlyList<RegistrySkill> Skills, bool Stale, DateTimeOffset Fetched);

/// <summary>A skill installed from the registry (<c>&lt;data&gt;/skills/installed.json</c>), with what the
/// registry said about it, so it can still be shown once the registry no longer lists it.</summary>
public sealed record InstalledSkill(string Id, string Version, string Sha256, DateTimeOffset InstalledAt,
    string Title = "", string Kind = "", string Summary = "", string License = "", long Size = 0);

/// <summary>Download, verify and remove skills from the Nota skill registry (specs/143 part C).
/// Skills install to <see cref="SkillsDir"/>/&lt;id&gt;/, the folder the skill library reads; an
/// installed device skill takes the place of the built-in one, and removing it restores that.</summary>
public interface ISkillStore
{
    /// <summary>Where installed skills live, one folder each.</summary>
    string SkillsDir { get; }

    /// <summary>The registry's skills. Served from the on-disk cache unless <paramref name="refresh"/>
    /// is set or the cache is older than a day; falls back to the cache when offline. Throws
    /// <see cref="StoreException"/> only when there is neither network nor cache.</summary>
    Task<SkillRegistryListing> FetchAsync(bool refresh = false, CancellationToken ct = default);

    /// <summary>The registry's skills without waiting for a slow network: the saved copy whatever its
    /// age, renewed in the background when it is older than a day. Null when there is no copy yet and
    /// the registry does not answer within a moment.</summary>
    async Task<SkillRegistryListing?> SavedAsync(CancellationToken ct = default) => await FetchAsync(false, ct).ConfigureAwait(false);

    /// <summary>Skills installed from the registry.</summary>
    IReadOnlyList<InstalledSkill> Installed { get; }

    /// <summary>Downloads the skill's archive, checks its size and sha256 and its files (only .md,
    /// .json and .txt, no hidden or escaping paths, 256 KB a file, 1 MB in all, SKILL.md naming
    /// this id), then puts it in place of any installed version. Throws <see cref="StoreException"/>
    /// with a user-facing message, leaving the installed version untouched.</summary>
    Task InstallAsync(RegistrySkill skill, IProgress<StoreProgress>? progress = null, CancellationToken ct = default);

    /// <summary>Removes an installed skill. No-op when it isn't installed.</summary>
    void Remove(string id);

    /// <summary>A skill was installed or removed.</summary>
    event Action? Changed;
}

public sealed class SkillStoreException(string message, Exception? inner = null) : StoreException(message, inner);
