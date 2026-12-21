// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The skill registry (github.com/nota-daw/nota-skill-registry, specs/143 R7): one index.json on
// GitHub Pages, built from main only, listing one zip per skill version with its size and
// sha256. RegistryClient fetches, caches and verifies as for the plug-in and sample stores.
//
// Layout under <data>/skills:
//   <id>/SKILL.md …         an installed skill (the folder the skill library reads)
//   registry-index.json     last fetched index (offline fallback, 24 h freshness)
//   installed.json          what was installed, which version, which archive
// An archive's entries are checked against the format's allow-list before anything is written
// (only .md / .json / .txt, no hidden or escaping paths, 256 KB a file, 1 MB in all, SKILL.md
// at the root naming the skill). They are written to .staging-<id> and swapped in, so a failed
// install leaves the installed version as it was. NOTA_SKILL_REGISTRY overrides the index URL
// (or points at a local index.json).

using System.IO.Compression;
using System.Text.Json;
using Nota.Application.Localization;

namespace Nota.Infrastructure;

public sealed class SkillStore : ISkillStore
{
    public const string DefaultIndexUrl = "https://nota-daw.github.io/nota-skill-registry/index.json";
    public const long MaxFileBytes = 256 * 1024, MaxSkillBytes = 1024 * 1024;
    private static readonly string[] AllowedExtensions = [".md", ".json", ".txt"];
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    private readonly RegistryClient _registry;
    private readonly object _gate = new();
    private List<InstalledSkill> _installed;

    public SkillStore() : this(NotaPaths.SubDir("skills")) { }

    /// <param name="root">The skills folder (tests pass a temp dir).</param>
    /// <param name="indexSource">Index URL or local path; defaults to NOTA_SKILL_REGISTRY, then the public registry.</param>
    public SkillStore(string root, string? indexSource = null, HttpMessageHandler? handler = null)
    {
        SkillsDir = root;
        Directory.CreateDirectory(root);
        var env = Environment.GetEnvironmentVariable("NOTA_SKILL_REGISTRY");
        _registry = new RegistryClient(indexSource ?? (string.IsNullOrEmpty(env) ? DefaultIndexUrl : env),
                                       Path.Combine(root, "registry-index.json"), "skill registry", "Nota-SkillStore", handler);
        _installed = LoadInstalled();
    }

    public string SkillsDir { get; }

    public event Action? Changed;

    private string InstalledPath => Path.Combine(SkillsDir, "installed.json");

    public IReadOnlyList<InstalledSkill> Installed
    {
        get { lock (_gate) return _installed.ToList(); }
    }

    // ---- index ------------------------------------------------------------------------

    public async Task<SkillRegistryListing> FetchAsync(bool refresh = false, CancellationToken ct = default)
    {
        var fetch = await _registry.FetchIndexWithStatusAsync(refresh, j => Parse(j), ct).ConfigureAwait(false);
        try { return new SkillRegistryListing(Parse(fetch.Json), fetch.Stale, fetch.Fetched); }
        catch (JsonException e) { throw new SkillStoreException(Loc.T("skill_store.the_index_is_damaged"), e); }
    }

    private sealed record IndexEntry(string? Id, string? Kind, string? Version, string? Title, string? Summary, string[]? Tags,
        JsonElement Targets, IndexRequires? Requires, string? License, string? Author, string? Url, long Size, string? Sha256);
    private sealed record IndexRequires(string[]? Plugins, string[]? Packs);
    private sealed record IndexFile(int Schema, IndexEntry[]? Skills);

    /// <summary>The index's valid entries; an entry with a bad id, URL or checksum is left out.</summary>
    public static IReadOnlyList<RegistrySkill> Parse(string json)
    {
        var file = JsonSerializer.Deserialize<IndexFile>(json, Json) ?? throw new JsonException("empty index");
        if (file.Schema != 1) throw new JsonException($"index schema {file.Schema} is not 1");
        var skills = new List<RegistrySkill>();
        foreach (var e in file.Skills ?? [])
        {
            if (e.Id is null || !RegistryClient.IsValidId(e.Id) || string.IsNullOrEmpty(e.Url) || e.Size <= 0 || e.Size > MaxSkillBytes * 2
                || e.Sha256 is not { Length: 64 } || e.Kind is not ("device" or "plugin" or "genre" or "workflow")
                || string.IsNullOrEmpty(e.Version) || skills.Any(s => s.Id == e.Id))
                continue;
            skills.Add(new RegistrySkill(e.Id, e.Kind, e.Version, e.Title ?? e.Id, e.Summary ?? "", e.Tags ?? [],
                e.Targets.ValueKind == JsonValueKind.Object ? e.Targets.Clone() : JsonDocument.Parse("{}").RootElement.Clone(),
                e.Requires?.Plugins ?? [], e.Requires?.Packs ?? [], e.License ?? "", e.Author ?? "", e.Url, e.Size, e.Sha256.ToLowerInvariant()));
        }
        return skills;
    }

    // ---- install / remove -------------------------------------------------------------

    public async Task InstallAsync(RegistrySkill skill, IProgress<StoreProgress>? progress = null, CancellationToken ct = default)
    {
        string final = SkillDir(skill.Id);
        var work = Directory.CreateTempSubdirectory("nota-skill-").FullName;
        try
        {
            var file = Path.Combine(work, "skill.zip");
            await _registry.DownloadAsync(skill.Url, skill.Size, skill.Sha256, file, skill.Title, progress, ct).ConfigureAwait(false);
            progress?.Report(new StoreProgress(-1, Loc.F("common.unpacking", skill.Title)));
            await Task.Run(() => Place(skill.Id, file, final, ct), ct).ConfigureAwait(false);
            lock (_gate)
            {
                _installed.RemoveAll(i => i.Id == skill.Id);
                _installed.Add(new InstalledSkill(skill.Id, skill.Version, skill.Sha256, DateTimeOffset.UtcNow));
                SaveInstalled();
            }
        }
        finally
        {
            try { Directory.Delete(work, recursive: true); } catch { /* temp; best-effort */ }
        }
        Changed?.Invoke();
    }

    public void Remove(string id)
    {
        var dir = SkillDir(id);
        try
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            throw new SkillStoreException(Loc.F("skill_store.couldnt_remove", id), e);
        }
        bool removed;
        lock (_gate)
        {
            removed = _installed.RemoveAll(i => i.Id == id) > 0;
            if (removed) SaveInstalled();
        }
        Changed?.Invoke();
    }

    private string SkillDir(string id)
    {
        if (!RegistryClient.IsValidId(id)) throw new SkillStoreException(Loc.F("skill_store.invalid_id", id));
        return Path.Combine(SkillsDir, id);
    }

    /// <summary>Checks the archive's entries, writes them to .staging-&lt;id&gt; and swaps that in as &lt;id&gt;.</summary>
    internal void Place(string id, string zip, string final, CancellationToken ct)
    {
        using var archive = OpenZip(zip);
        var entries = Check(id, archive);
        var staging = Path.Combine(SkillsDir, ".staging-" + id);
        if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true);
        Directory.CreateDirectory(staging);
        try
        {
            foreach (var (entry, rel) in entries)
            {
                ct.ThrowIfCancellationRequested();
                var dest = RegistryClient.Resolve(staging, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                entry.ExtractToFile(dest, overwrite: false);
            }
            if (Directory.Exists(final)) Directory.Delete(final, recursive: true);
            Directory.Move(staging, final);
        }
        catch
        {
            try { Directory.Delete(staging, recursive: true); } catch { /* best-effort */ }
            throw;
        }
    }

    private static ZipArchive OpenZip(string zip)
    {
        try { return ZipFile.OpenRead(zip); }
        catch (InvalidDataException e) { throw new SkillStoreException(Loc.T("skill_store.not_a_skill_archive"), e); }
    }

    /// <summary>The format's allow-list (contracts/skill-format.md § Folder), on the archive's entries
    /// before anything is written. Returns the files to write with their relative paths.</summary>
    internal static List<(ZipArchiveEntry Entry, string Rel)> Check(string id, ZipArchive archive)
    {
        var files = new List<(ZipArchiveEntry, string)>();
        long total = 0;
        foreach (var e in archive.Entries)
        {
            string rel = e.FullName.Replace('\\', '/');
            if (rel.EndsWith('/')) continue;   // a folder entry
            string[] parts = rel.Split('/');
            if (rel.StartsWith('/') || rel.Contains(':') || parts.Any(p => p is "" or "." or ".."))
                throw Bad(Loc.F("skill_store.unsafe_path", rel));
            if (parts.Any(p => p.StartsWith('.')))
                throw Bad(Loc.F("skill_store.hidden_file", rel));
            if (!AllowedExtensions.Contains(Path.GetExtension(rel).ToLowerInvariant()))
                throw Bad(Loc.F("skill_store.file_type_not_allowed", rel));
            // A Unix symlink entry carries S_IFLNK in the high 16 bits of its attributes.
            if (((e.ExternalAttributes >> 16) & 0xF000) == 0xA000)
                throw Bad(Loc.F("skill_store.unsafe_path", rel));
            if (e.Length > MaxFileBytes) throw Bad(Loc.F("skill_store.file_too_large", rel));
            total += e.Length;
            if (total > MaxSkillBytes) throw Bad(Loc.T("skill_store.skill_too_large"));
            files.Add((e, rel));
        }
        var skillMd = files.FirstOrDefault(f => f.Item2 == "SKILL.md").Item1
            ?? throw Bad(Loc.T("skill_store.skill_md_missing"));
        using (var reader = new StreamReader(skillMd.Open()))
        {
            string text = reader.ReadToEnd();
            if (!NamesSkill(text, id)) throw Bad(Loc.F("skill_store.skill_md_names_another", id));
        }
        return files;

        static SkillStoreException Bad(string why) => new(why);
    }

    // The front matter's name line; the skill library checks the rest of the format when it loads.
    private static bool NamesSkill(string text, string id)
    {
        var lines = text.Replace("\r\n", "\n").Split('\n');
        if (lines.Length == 0 || lines[0].TrimEnd() != "---") return false;
        for (int i = 1; i < lines.Length && lines[i].TrimEnd() != "---"; i++)
        {
            var line = lines[i];
            if (!line.StartsWith("name:", StringComparison.Ordinal)) continue;
            var value = line["name:".Length..].Split('#')[0].Trim().Trim('"', '\'');
            return value == id;
        }
        return false;
    }

    // ---- installed.json ---------------------------------------------------------------

    private sealed record InstalledFile(List<InstalledSkill> Skills);

    private List<InstalledSkill> LoadInstalled()
    {
        try
        {
            if (!File.Exists(InstalledPath)) return [];
            var list = JsonSerializer.Deserialize<InstalledFile>(File.ReadAllText(InstalledPath), Json)?.Skills ?? [];
            // Drop entries whose folders were deleted by hand.
            return list.Where(i => RegistryClient.IsValidId(i.Id) && Directory.Exists(Path.Combine(SkillsDir, i.Id))).ToList();
        }
        catch (Exception e) when (e is JsonException or IOException)
        {
            return [];
        }
    }

    private void SaveInstalled() => RegistryClient.WriteAtomic(InstalledPath, JsonSerializer.Serialize(new InstalledFile(_installed), Json));
}
