// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The skills Nota has (specs/143 data-model § SkillLibrary): the built-in skills embedded in
// this assembly — for the devices, the genres and the workflows — and the skills installed under <data>/skills/<id>/. An installed device skill
// takes the place of the built-in one only when it targets the device profile version installed
// (FR-013); otherwise the built-in one is used and the installed one is listed as outdated. So is
// a downloaded skill of any kind that is older than the one this Nota brings.
// It reloads the installed folder when that changes. Search ranks an exact target match first,
// then BM25 over title, summary, tags and body.

using System.Reflection;
using Nota.Application.Assistant;
using Nota.Mcp.Devices;

namespace Nota.Mcp.Skills;

public sealed class SkillLibrary : IDisposable
{
    private const string ResourcePrefix = "skills/";
    private static readonly Lazy<IReadOnlyList<Skill>> Embedded = new(LoadEmbedded);

    private readonly string? _installedDir;
    private readonly object _gate = new();
    private FileSystemWatcher? _watcher;
    private State? _state;

    private sealed record State(Skill[] Active, Skill[] Outdated, Dictionary<string, List<string>> Problems, Bm25Index Index);

    /// <param name="installedDir">Where installed skills live (one folder each); null for built-in skills only.</param>
    public SkillLibrary(string? installedDir = null)
    {
        _installedDir = installedDir;
        if (installedDir is not null && Directory.Exists(installedDir))
        {
            try
            {
                _watcher = new FileSystemWatcher(installedDir) { IncludeSubdirectories = true, EnableRaisingEvents = true };
                _watcher.Changed += (_, _) => Invalidate();
                _watcher.Created += (_, _) => Invalidate();
                _watcher.Deleted += (_, _) => Invalidate();
                _watcher.Renamed += (_, _) => Invalidate();
            }
            catch (Exception ex) when (ex is IOException or ArgumentException or PlatformNotSupportedException) { _watcher = null; }
        }
    }

    /// <summary>The built-in skills only, for hosts that do not install skills (tests, the in-process Assistant before the app wires one).</summary>
    public static SkillLibrary BuiltIn { get; } = new();

    /// <summary>
    /// The library the skill tools use when their host registers none: the built-in skills until
    /// the app calls <see cref="UseInstalledFolder"/> once at start-up.
    /// </summary>
    public static SkillLibrary Shared { get; private set; } = BuiltIn;

    /// <summary>Adds the skills installed under <paramref name="installedDir"/> (the app's data folder) to <see cref="Shared"/>.</summary>
    public static void UseInstalledFolder(string installedDir)
    {
        var previous = Shared;
        Shared = new SkillLibrary(installedDir);
        if (!ReferenceEquals(previous, BuiltIn)) previous.Dispose();
    }

    /// <summary>The skills built into Nota (devices, genres, workflows), embedded in this assembly.</summary>
    public static IReadOnlyList<Skill> BuiltInSkills => Embedded.Value;

    /// <summary>Whether Nota itself has this skill at <paramref name="version"/> or newer.</summary>
    public static bool IsBuiltIn(string id, string version) =>
        Embedded.Value.FirstOrDefault(s => s.Id == id) is { } own && SkillMatcher.CompareVersions(own.Version, version) >= 0;

    /// <summary>The skills in effect: built-in ones, replaced or joined by installed ones.</summary>
    public IReadOnlyList<Skill> Skills => Current.Active;

    /// <summary>Installed skills not used: written for another device version, or older than the built-in one.</summary>
    public IReadOnlyList<Skill> Outdated => Current.Outdated;

    /// <summary>Installed skill folders that failed the format check, with the reasons.</summary>
    public IReadOnlyDictionary<string, List<string>> Problems => Current.Problems;

    public void Invalidate()
    {
        lock (_gate) _state = null;
    }

    public Skill? Find(string id) => Current.Active.FirstOrDefault(s => s.Id == id);

    /// <summary>The skill in effect for a built-in device (family audio / midi / instrument, kind).</summary>
    /// An installed skill for the device's version wins over the built-in one, whatever its id.
    public Skill? ForDevice(string family, int kind) =>
        Current.Active.Where(s => s.Kind == "device" && s.Targets.Device is { } d && d.Family == family && d.Kind == kind)
            .OrderBy(s => s.Origin == SkillOrigin.Builtin).FirstOrDefault();

    /// <summary>An installed skill for the device that was written for a different profile version.</summary>
    public Skill? OutdatedForDevice(string family, int kind) =>
        Current.Outdated.FirstOrDefault(s => s.Targets.Device is { } d && d.Family == family && d.Kind == kind
            && !InstalledProfileVersionMatches(s));

    public IEnumerable<Skill> List(string? kind) => Current.Active.Where(s => kind is null || s.Kind == kind);

    /// <summary>
    /// Ranks the skills: those whose target matches exactly (device kind, plug-in catalog id, genre)
    /// come first, then free-text relevance. Without a query or a target, everything that passes
    /// the filters is returned in list order.
    /// </summary>
    public List<Skill> Search(string? query, string? kind, string? tag, int? deviceKind, string? pluginId, string? genre, int limit,
        string? deviceFamily = null)
    {
        var state = Current;
        var pool = state.Active.Select((s, i) => (Skill: s, Ordinal: i))
            .Where(x => kind is null || x.Skill.Kind == kind)
            .Where(x => tag is null || x.Skill.Tags.Contains(tag, StringComparer.OrdinalIgnoreCase))
            .ToList();
        bool Target(Skill s) =>
            deviceKind is { } dk && s.Targets.Device is { } d && d.Kind == dk && (deviceFamily is null || d.Family == deviceFamily)
            || pluginId is { } pid && s.Targets.Plugin is { } p && PluginMatches(p, pid)
            || genre is { } g && string.Equals(s.Targets.Genre, g, StringComparison.OrdinalIgnoreCase);
        bool anyTarget = deviceKind is not null || pluginId is not null || genre is not null;
        var scores = new Dictionary<int, double>();
        if (!string.IsNullOrWhiteSpace(query))
            foreach (var (ordinal, score, _) in state.Index.Score(state.Index.QueryTerms(query)))
                scores[ordinal] = score;
        return pool
            // With a query, text matches stay in the results and exact targets rank above them;
            // without one, a target narrows the list to its matches.
            .Where(x => string.IsNullOrWhiteSpace(query)
                ? !anyTarget || Target(x.Skill)
                : scores.ContainsKey(x.Ordinal) || anyTarget && Target(x.Skill))
            .OrderByDescending(x => anyTarget && Target(x.Skill))
            .ThenByDescending(x => scores.GetValueOrDefault(x.Ordinal))
            .ThenBy(x => x.Ordinal)
            .Take(Math.Clamp(limit, 1, 50))
            .Select(x => x.Skill)
            .ToList();
    }

    /// <summary>The skills a request names (<see cref="SkillMatcher"/>), genres first.</summary>
    public List<Skill> NamedIn(string request) =>
        [.. SkillMatcher.Named(request, Current.Active, s => (s.Id, s.Title)).OrderBy(s => s.Kind != "genre")];

    // A plug-in skill names its format, name and the uid suffix of the catalog id
    // ("<format>-<name>-<hex>-<uid>"), as adapter profiles are matched.
    internal static bool PluginMatches(PluginTarget target, string catalogId)
    {
        // The whole name, then a hash of 1..8 hex digits and the uid: a name that only starts the
        // catalog name ("Foo" in "Foo-Bar") does not match.
        string prefix = $"{target.Format}-{target.Name}-";
        if (!catalogId.StartsWith(prefix, StringComparison.Ordinal)) return false;
        string rest = catalogId[prefix.Length..];
        int dash = rest.IndexOf('-');
        if (dash is < 1 or > 8 || !rest[..dash].All(Uri.IsHexDigit)) return false;
        string uid = rest[(dash + 1)..];
        if (uid.Length == 0 || uid.Contains('-')) return false;
        return target.Uid is not { Length: > 0 } wanted || string.Equals(uid, wanted, StringComparison.OrdinalIgnoreCase);
    }

    private State Current
    {
        get
        {
            lock (_gate) return _state ??= Build();
        }
    }

    private State Build()
    {
        var problems = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        var installed = LoadInstalled(problems);
        var active = new List<Skill>();
        var outdated = new List<Skill>();
        foreach (var builtin in Embedded.Value)
        {
            var replacement = installed.FirstOrDefault(s => s.Id == builtin.Id);
            if (replacement is null) { active.Add(builtin); continue; }
            installed.Remove(replacement);
            // The same id replaces a built-in skill only as the same kind of skill, for the same device.
            var (d, b) = (replacement.Targets.Device, builtin.Targets.Device);
            if (replacement.Kind != builtin.Kind || d?.Family != b?.Family || d?.Kind != b?.Kind)
            {
                problems[replacement.Id] = [$"the id is a built-in {builtin.Kind} skill's; use another id"];
                active.Add(builtin);
            }
            else if (InstalledProfileVersionMatches(replacement) && SkillMatcher.CompareVersions(replacement.Version, builtin.Version) >= 0)
                active.Add(replacement);
            else { active.Add(builtin); outdated.Add(replacement); }
        }
        foreach (var skill in installed)
        {
            // An installed device skill with no built-in twin still has to fit the device installed now.
            if (skill.Kind == "device" && !InstalledProfileVersionMatches(skill)) outdated.Add(skill);
            else active.Add(skill);
        }
        var index = new Bm25Index();
        for (int i = 0; i < active.Count; i++)
        {
            var s = active[i];
            index.Add(i, new Bm25Field(s.Title + " " + s.Id.Replace('-', ' '), 3, Names: true),
                new Bm25Field(string.Join(' ', SkillMatcher.Aliases(s.Id)), 3), new Bm25Field(s.Summary, 2),
                new Bm25Field(string.Join(' ', s.Tags), 2), new Bm25Field(s.Body, 1));
        }
        index.Seal();
        return new([.. active], [.. outdated], problems, index);
    }

    // Devices without a profile (Reverb, Delay, Chamber, Fusion) have no version to compare.
    private static bool InstalledProfileVersionMatches(Skill skill) =>
        skill.Targets.Device is not { } d || SkillNames.ProfileOf(d) is not { } p || p.Version == d.Version;

    private List<Skill> LoadInstalled(Dictionary<string, List<string>> problems)
    {
        var skills = new List<Skill>();
        if (_installedDir is null || !Directory.Exists(_installedDir)) return skills;
        foreach (var dir in Directory.EnumerateDirectories(_installedDir).OrderBy(d => d, StringComparer.Ordinal))
        {
            string name = Path.GetFileName(dir);
            if (name.StartsWith('.')) continue;   // staging folders of an install in progress
            try
            {
                if (Load(dir, problems) is { } skill)
                {
                    if (skill.Id != name) problems[name] = [$"the folder is named '{name}' but the skill is '{skill.Id}'"];
                    else skills.Add(skill);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                problems[name] = [ex.Message];
            }
        }
        return skills;
    }

    private static Skill? Load(string dir, Dictionary<string, List<string>> problems)
    {
        string name = Path.GetFileName(dir);
        var errors = new List<string>();
        var files = new List<SkillFile>();
        var root = new DirectoryInfo(dir);
        if (root.Attributes.HasFlag(FileAttributes.ReparsePoint)) errors.Add("the skill folder is a link");
        else
            foreach (var entry in root.EnumerateFileSystemInfos("*", SearchOption.AllDirectories))
            {
                string rel = Path.GetRelativePath(dir, entry.FullName).Replace('\\', '/');
                if (entry.Attributes.HasFlag(FileAttributes.ReparsePoint)) errors.Add($"{rel}: links are not allowed");
                else if (entry is FileInfo f) files.Add(new(rel, f.Length));
            }
        string skillMd = Path.Combine(dir, "SKILL.md");
        // Names, types and sizes are checked before any file is read.
        if (errors.Count == 0) errors = SkillParser.CheckFiles(files);
        if (errors.Count > 0 || !File.Exists(skillMd))
        {
            problems[name] = errors.Count > 0 ? errors : ["SKILL.md is missing"];
            return null;
        }
        var allowed = files.Select(f => f.Name).ToHashSet(StringComparer.Ordinal);
        string? Read(string file) => allowed.Contains(file) ? Lines(File.ReadAllText(Path.Combine(dir, file.Replace('/', Path.DirectorySeparatorChar)))) : null;
        var skill = SkillParser.Parse(Lines(File.ReadAllText(skillMd)), SkillOrigin.Installed, files, Read, out var parseErrors);
        if (skill is null) problems[name] = parseErrors;
        return skill;
    }

    // Embedded as skills/<id>/<file> (Nota.Mcp.csproj).
    private static IReadOnlyList<Skill> LoadEmbedded()
    {
        var assembly = typeof(SkillLibrary).Assembly;
        var byId = assembly.GetManifestResourceNames()
            .Where(n => n.StartsWith(ResourcePrefix, StringComparison.Ordinal))
            .Select(n => (Resource: n, Path: n[ResourcePrefix.Length..].Replace('\\', '/')))
            .Where(x => x.Path.Contains('/'))
            .GroupBy(x => x.Path[..x.Path.IndexOf('/')], StringComparer.Ordinal);
        var skills = new List<Skill>();
        foreach (var group in byId.OrderBy(g => g.Key, StringComparer.Ordinal))
        {
            var texts = group.ToDictionary(x => x.Path[(group.Key.Length + 1)..], x => ReadResource(assembly, x.Resource), StringComparer.Ordinal);
            if (!texts.TryGetValue("SKILL.md", out var skillMd))
                throw new InvalidOperationException($"Built-in skill {group.Key} has no SKILL.md");
            var files = texts.Select(t => new SkillFile(t.Key, System.Text.Encoding.UTF8.GetByteCount(t.Value))).ToList();
            var skill = SkillParser.Parse(skillMd, SkillOrigin.Builtin, files, f => texts.GetValueOrDefault(f), out var errors)
                ?? throw new InvalidOperationException($"Built-in skill {group.Key}: {string.Join("; ", errors)}");
            if (skill.Id != group.Key) throw new InvalidOperationException($"Built-in skill folder {group.Key} holds skill {skill.Id}");
            skills.Add(skill);
        }
        return skills;
    }

    private static string ReadResource(Assembly assembly, string name)
    {
        using var stream = assembly.GetManifestResourceStream(name)!;
        using var reader = new StreamReader(stream);
        return Lines(reader.ReadToEnd());
    }

    // A checkout on Windows gives CRLF files: the same skill must not take more of the model's context there.
    private static string Lines(string text) => text.Replace("\r\n", "\n");

    public void Dispose()
    {
        _watcher?.Dispose();
        _watcher = null;
    }
}
