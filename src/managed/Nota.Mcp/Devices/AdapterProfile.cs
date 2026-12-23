// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Adapter profiles (specs/143 R4, contracts/skill-format.md § adapter.json): named controls of a
// hosted plug-in, as data. A profile applies to a plug-in whose catalog id is
// "<format>-<name>-<hex>-<uidSuffix>" (any install path hash, so the same plug-in matches across
// installations, but an FX twin or another vendor's id does not). Controls are host-visible
// parameters only; a saved index is never an identity, and a duplicate live id makes that
// control ambiguous. The profiles Nota ships are embedded from Devices/Adapters/*.json; a plug-in
// skill installed from the registry with an adapter.json takes their place (specs/143 T036).

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nota.Mcp.Devices;

public sealed record AdapterIdentity(string Format, string Name, string UidSuffix, string? Versions);

public sealed record AdapterControl(string Id, string Name, string Category, string? Unit = null);

public sealed record AdapterProfile(AdapterIdentity Identity, AdapterControl[] Controls)
{
    /// <summary>Where the profile came from: embedded:&lt;file&gt; or skill:&lt;id&gt;@&lt;version&gt;.</summary>
    [JsonIgnore] public string Source { get; init; } = "";

    public bool Matches(string catalogId)
    {
        string prefix = $"{Identity.Format}-{Identity.Name}-", suffix = "-" + Identity.UidSuffix;
        return catalogId.Length > prefix.Length + suffix.Length && catalogId.Length <= prefix.Length + 8 + suffix.Length
            && catalogId.StartsWith(prefix, StringComparison.Ordinal) && catalogId.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)
            && catalogId[prefix.Length..^suffix.Length].All(Uri.IsHexDigit);
    }

    public AdapterControl? Find(string id, string name) =>
        Array.Find(Controls, c => c.Id == id && c.Name == name);

    public int Resolve(string name, int count, Func<int, string> idAt, Func<int, string> nameAt)
    {
        var control = Controls.SingleOrDefault(c => c.Name == name)
            ?? throw new ArgumentException("Unknown control for this plug-in profile.");
        var indices = IndexParameters(count, idAt);
        if (!indices.TryGetValue(control.Id, out int index))
            throw new InvalidOperationException("Plug-in control is missing.");
        if (index < 0 || nameAt(index) != control.Name)
            throw new InvalidOperationException("Ambiguous or changed plug-in control.");
        return index;
    }

    // A duplicate anywhere in the live list makes the ID ambiguous, even under a different label.
    public static Dictionary<string, int> IndexParameters(int count, Func<int, string> idAt)
    {
        var indices = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < count; i++)
        {
            string id = idAt(i);
            if (!indices.TryAdd(id, i)) indices[id] = -1;
        }
        return indices;
    }

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Reads an adapter.json; throws <see cref="FormatException"/> when it is not a valid profile.</summary>
    public static AdapterProfile Parse(string json, string source)
    {
        AdapterProfile? profile;
        try { profile = JsonSerializer.Deserialize<AdapterProfile>(json, Json); }
        catch (JsonException ex) { throw new FormatException($"{source}: {ex.Message}", ex); }
        if (profile?.Identity is not { Format.Length: > 0, Name.Length: > 0, UidSuffix.Length: > 0 })
            throw new FormatException($"{source}: identity needs format, name and uidSuffix");
        if (profile.Controls is null || profile.Controls.Length == 0) throw new FormatException($"{source}: no controls");
        if (profile.Controls.Any(c => c is null || string.IsNullOrEmpty(c.Id) || string.IsNullOrEmpty(c.Name)))
            throw new FormatException($"{source}: every control needs an id and a name");
        if (profile.Controls.GroupBy(c => c.Name).FirstOrDefault(g => g.Count() > 1) is { } dup)
            throw new FormatException($"{source}: control name '{dup.Key}' appears twice");
        return profile with { Source = source };
    }
}

public static class AdapterProfiles
{
    private const string ResourcePrefix = "adapters/";
    private static readonly Lazy<AdapterProfile[]> Embedded = new(Load);
    // The parsed adapter.json of each loaded skill; a null profile is not a valid one. The library makes
    // new Skill objects when its files change, so an edited adapter.json is read again.
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Skills.Skill, ParsedAdapter> FromSkills = new();
    private sealed record ParsedAdapter(AdapterProfile? Profile);

    /// <summary>The adapter profiles Nota ships.</summary>
    public static IReadOnlyList<AdapterProfile> All => Embedded.Value;

    /// <summary>The profile for a plug-in catalog id, or null (no profile, or more than one would apply).
    /// A profile from an installed plug-in skill (specs/143 T036) comes first; the embedded ones
    /// are the fallback.</summary>
    public static AdapterProfile? Match(string catalogId) => Match(catalogId, Skills.SkillLibrary.Shared);

    /// <summary><see cref="Match(string)"/> against the plug-in skills of <paramref name="library"/>.</summary>
    public static AdapterProfile? Match(string catalogId, Skills.SkillLibrary library)
    {
        var installed = Installed(library).Where(p => p.Matches(catalogId)).Take(2).ToArray();
        if (installed.Length > 0) return installed.Length == 1 ? installed[0] : null;
        var matches = Embedded.Value.Where(p => p.Matches(catalogId)).Take(2).ToArray();
        return matches.Length == 1 ? matches[0] : null;
    }

    /// <summary>The valid adapter profiles of the installed plug-in skills in <paramref name="library"/>.</summary>
    public static IEnumerable<AdapterProfile> Installed(Skills.SkillLibrary library)
    {
        foreach (var skill in library.Skills)
        {
            if (skill.Origin != Skills.SkillOrigin.Installed || skill.Kind != "plugin"
                || !skill.Files.Any(f => f.Name == "adapter.json"))
                continue;
            if (FromSkills.GetValue(skill, Parse).Profile is { } profile) yield return profile;
        }
    }

    // One unreadable or invalid adapter must not take the other plug-ins' profiles with it.
    private static ParsedAdapter Parse(Skills.Skill skill)
    {
        try
        {
            return new(skill.ReadFile("adapter.json") is { } json ? AdapterProfile.Parse(json, $"skill:{skill.Id}@{skill.Version}") : null);
        }
        catch (Exception e) when (e is FormatException or IOException or UnauthorizedAccessException) { return new((AdapterProfile?)null); }
    }

    // Embedded as adapters/<file>.json (Nota.Mcp.csproj).
    private static AdapterProfile[] Load()
    {
        var assembly = typeof(AdapterProfiles).Assembly;
        return [.. assembly.GetManifestResourceNames()
            .Where(n => n.StartsWith(ResourcePrefix, StringComparison.Ordinal) && n.EndsWith(".json", StringComparison.Ordinal))
            .OrderBy(n => n, StringComparer.Ordinal)
            .Select(n =>
            {
                using var stream = assembly.GetManifestResourceStream(n)!;
                using var reader = new StreamReader(stream);
                return AdapterProfile.Parse(reader.ReadToEnd(), "embedded:" + n[ResourcePrefix.Length..]);
            })];
    }
}
