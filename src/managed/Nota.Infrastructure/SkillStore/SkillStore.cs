// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The skill registry (github.com/nota-daw/nota-skill-registry, specs/143 R7): one index.json on
// GitHub Pages, built from main only, listing one zip per skill version with its size and
// sha256. RegistryClient fetches, caches and verifies as for the plug-in and sample stores.
//
// Layout under <data>/skills:
//   <id>/SKILL.md …         an installed skill (the folder the skill library reads)
//   registry-index.json     last fetched index (offline fallback, 24 h freshness)
//   registry-index.origin   which index source that copy came from (#1015)
//   installed.json          what was installed, which version, which archive
// An archive's entries are checked against the format's allow-list before anything is written
// (only .md / .json / .txt, no hidden or escaping paths, 256 KB a file, 1 MB in all, SKILL.md
// at the root naming the skill). They are written to a .staging-… folder and swapped in while the
// old version waits in a .backup-… folder, so a failed install leaves the installed version as
// it was. File changes and installed.json move together under one lock: an agent and Settings
// can ask for the same skill at once. NOTA_SKILL_REGISTRY overrides the index URL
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
        RecoverSwaps();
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

    private static readonly TimeSpan FirstWait = TimeSpan.FromSeconds(2), RetryAfter = TimeSpan.FromMinutes(5);
    private Task _renewal = Task.CompletedTask;
    private long? _renewedAt;

    public async Task<SkillRegistryListing?> SavedAsync(CancellationToken ct = default)
    {
        var saved = await ReadSavedAsync(ct).ConfigureAwait(false);
        if (saved is { Stale: false }) return saved;
        var renewal = Renew();
        if (saved is not null) return saved;
        // Nothing to show yet: a registry that answers at once is worth a moment.
        await Task.WhenAny(renewal, Task.Delay(FirstWait, ct)).ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();
        return renewal.IsCompleted ? await ReadSavedAsync(ct).ConfigureAwait(false) : null;
    }

    private async Task<SkillRegistryListing?> ReadSavedAsync(CancellationToken ct)
    {
        if (await _registry.SavedIndexAsync(ct).ConfigureAwait(false) is not { } index) return null;
        try { return new SkillRegistryListing(Parse(index.Json), index.Stale, index.Fetched); }
        catch (JsonException) { return null; }
    }

    // One download of the index at a time, and after it a pause: a registry that does not answer is
    // not asked again by every search.
    private Task Renew()
    {
        lock (_gate)
        {
            if (!_renewal.IsCompleted || _renewedAt is { } at && System.Diagnostics.Stopwatch.GetElapsedTime(at) < RetryAfter) return _renewal;
            _renewedAt = System.Diagnostics.Stopwatch.GetTimestamp();
            return _renewal = Task.Run(async () =>
            {
                try { await _registry.FetchIndexWithStatusAsync(true, j => Parse(j), CancellationToken.None).ConfigureAwait(false); }
                catch (Exception e) when (e is StoreException or IOException or UnauthorizedAccessException) { /* offline: the saved copy stays */ }
            });
        }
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
            await Task.Run(() => Place(skill, file, final, ct), ct).ConfigureAwait(false);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            throw new SkillStoreException(Loc.F("skill_store.couldnt_install", skill.Title, e.Message), e);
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
        lock (_gate)
        {
            var before = _installed;
            string? aside = null;
            try
            {
                // Moved aside first, so a file in use can't leave half a skill behind.
                if (Directory.Exists(dir)) Directory.Move(dir, aside = Aside("backup", id));
                _installed = before.Where(i => i.Id != id).ToList();
                if (_installed.Count != before.Count) SaveInstalled();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                _installed = before;
                if (aside is not null) TryMove(aside, dir);
                throw new SkillStoreException(Loc.F("skill_store.couldnt_remove", id), e);
            }
            if (aside is not null) TryDelete(aside);
        }
        Changed?.Invoke();
    }

    private string SkillDir(string id)
    {
        if (!RegistryClient.IsValidId(id)) throw new SkillStoreException(Loc.F("skill_store.invalid_id", id));
        return Path.Combine(SkillsDir, id);
    }

    /// <summary>Checks the archive's entries, writes them to a staging folder, then swaps that in and
    /// records it. Any failure puts the installed version and its record back.</summary>
    private void Place(RegistrySkill skill, string zip, string final, CancellationToken ct)
    {
        using var archive = OpenZip(zip);
        var entries = Check(skill.Id, archive);
        var staging = Aside("staging", skill.Id);
        try
        {
            Directory.CreateDirectory(staging);
            foreach (var (entry, rel) in entries)
            {
                ct.ThrowIfCancellationRequested();
                var dest = RegistryClient.Resolve(staging, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                entry.ExtractToFile(dest, overwrite: false);
            }
            lock (_gate) Swap(skill, staging, final);
        }
        catch
        {
            TryDelete(staging);
            throw;
        }
    }

    private void Swap(RegistrySkill skill, string staging, string final)
    {
        var before = _installed;
        string? backup = null;
        bool placed = false;
        try
        {
            if (Directory.Exists(final)) Directory.Move(final, backup = Aside("backup", skill.Id));
            Directory.Move(staging, final);
            placed = true;
            _installed = [.. before.Where(i => i.Id != skill.Id), new InstalledSkill(skill.Id, skill.Version, skill.Sha256, DateTimeOffset.UtcNow,
                skill.Title, skill.Kind, skill.Summary, skill.License, skill.Size)];
            SaveInstalled();
        }
        catch
        {
            _installed = before;
            if (placed) TryMove(final, staging);
            if (backup is not null) TryMove(backup, final);
            throw;
        }
        if (backup is not null) TryDelete(backup);
    }

    // A sibling folder of its own for each operation: ".<use>-<id>.<random>" (ids hold no dots).
    private string Aside(string use, string id) => Path.Combine(SkillsDir, $".{use}-{id}.{Guid.NewGuid():N}");

    private static void TryDelete(string dir)
    {
        try { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* swept at the next start */ }
    }

    private static void TryMove(string from, string to)
    {
        try { if (Directory.Exists(from) && !Directory.Exists(to)) Directory.Move(from, to); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* a backup is put back at the next start */ }
    }

    // Left by a crash mid-swap: a recorded skill whose folder is missing comes back from its backup.
    private void RecoverSwaps()
    {
        try
        {
            var recorded = ReadInstalled().Select(i => i.Id).ToHashSet(StringComparer.Ordinal);
            foreach (var dir in Directory.GetDirectories(SkillsDir, ".backup-*"))
            {
                string id = Path.GetFileName(dir)[".backup-".Length..].Split('.')[0];
                if (RegistryClient.IsValidId(id) && recorded.Contains(id)) TryMove(dir, Path.Combine(SkillsDir, id));
                TryDelete(dir);
            }
            foreach (var dir in Directory.GetDirectories(SkillsDir, ".staging-*")) TryDelete(dir);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* best-effort */ }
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

    // Entries whose folders were deleted by hand are dropped.
    private List<InstalledSkill> LoadInstalled() =>
        ReadInstalled().Where(i => RegistryClient.IsValidId(i.Id) && Directory.Exists(Path.Combine(SkillsDir, i.Id))).ToList();

    private List<InstalledSkill> ReadInstalled()
    {
        try
        {
            if (!File.Exists(InstalledPath)) return [];
            return JsonSerializer.Deserialize<InstalledFile>(File.ReadAllText(InstalledPath), Json)?.Skills ?? [];
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private void SaveInstalled() => RegistryClient.WriteAtomic(InstalledPath, JsonSerializer.Serialize(new InstalledFile(_installed), Json));
}
