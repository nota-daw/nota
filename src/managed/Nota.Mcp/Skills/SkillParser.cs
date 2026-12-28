// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Reads and checks a skill (specs/143 contracts/skill-format.md). The front matter is a small
// YAML subset, read here without a YAML library (research R5): `key: scalar`, `key: [a, b]`,
// block lists (`- a`), one nested map (`targets:` with indented keys) whose values may be flow
// maps (`{ kind: 24, version: 1 }`), quoted strings and `#` comments.

using System.Globalization;
using System.Text.RegularExpressions;

namespace Nota.Mcp.Skills;

public static partial class SkillParser
{
    public const long MaxFileBytes = 256 * 1024, MaxSkillBytes = 1024 * 1024;
    public static readonly string[] Kinds = ["device", "plugin", "genre", "workflow"];
    public static readonly string[] Licenses = ["CC-BY-4.0", "CC0-1.0"];
    public static readonly string[] Extensions = [".md", ".json", ".txt"];
    public static readonly string[] DeviceFamilies = ["audio", "midi", "instrument"];

    [GeneratedRegex("^[a-z0-9][a-z0-9-]{1,62}$")]
    public static partial Regex IdPattern();

    // semver.org 2.0.0: no leading zeros in numeric identifiers, no empty prerelease or build identifiers.
    [GeneratedRegex(@"^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)(-((0|[1-9]\d*|\d*[A-Za-z-][0-9A-Za-z-]*)(\.(0|[1-9]\d*|\d*[A-Za-z-][0-9A-Za-z-]*))*))?(\+[0-9A-Za-z-]+(\.[0-9A-Za-z-]+)*)?$")]
    private static partial Regex SemVer();

    /// <summary>
    /// Checks a skill's file list (names relative to the skill folder, with '/' separators, and sizes):
    /// SKILL.md present, only .md / .json / .txt, no hidden files, 256 KB a file, 1 MB in all.
    /// </summary>
    public static List<string> CheckFiles(IReadOnlyCollection<SkillFile> files)
    {
        var errors = new List<string>();
        if (!files.Any(f => f.Name == "SKILL.md")) errors.Add("SKILL.md is missing");
        foreach (var f in files)
        {
            if (f.Name.Split('/').Any(part => part.StartsWith('.') || part.Length == 0))
                errors.Add($"{f.Name}: hidden files are not allowed");
            else if (!Extensions.Contains(Path.GetExtension(f.Name).ToLowerInvariant()))
                errors.Add($"{f.Name}: only {string.Join(", ", Extensions)} files are allowed");
            if (f.Size > MaxFileBytes) errors.Add($"{f.Name}: {f.Size} bytes is over the 256 KB a file");
        }
        long total = files.Sum(f => f.Size);
        if (total > MaxSkillBytes) errors.Add($"the skill's files add up to {total} bytes, over 1 MB");
        return errors;
    }

    /// <summary>Parses SKILL.md. Returns the skill, or null with the reasons in <paramref name="errors"/>.</summary>
    public static Skill? Parse(string skillMd, SkillOrigin origin, IReadOnlyCollection<SkillFile> files,
        Func<string, string?> readFile, out List<string> errors)
    {
        errors = CheckFiles(files);
        if (errors.Count > 0) return null;   // a disallowed or oversized file: SKILL.md is not read further
        if (!TrySplit(skillMd, out var header, out var body)) { errors.Add("SKILL.md must start with a '---' front matter block"); return null; }
        Dictionary<string, object> fm;
        try { fm = ReadFrontMatter(header); }
        catch (FormatException ex) { errors.Add("front matter: " + ex.Message); return null; }

        string? Text(string key) => fm.GetValueOrDefault(key) as string;
        string[] List(string key, List<string> errs)
        {
            switch (fm.GetValueOrDefault(key))
            {
                case null: return [];
                case List<string> l: return [.. l];
                case string s when s.Length == 0: return [];
                default: errs.Add($"{key}: must be a list"); return [];
            }
        }

        string id = Text("name") ?? "";
        if (id.Length == 0) errors.Add("name: required");
        else if (!IdPattern().IsMatch(id)) errors.Add($"name: '{id}' must be lowercase letters, digits and hyphens (2..63, ^[a-z0-9][a-z0-9-]{{1,62}}$)");
        string kind = Text("kind") ?? "";
        if (kind.Length == 0) errors.Add("kind: required");
        else if (!Kinds.Contains(kind)) errors.Add($"kind: '{kind}' must be one of {string.Join(", ", Kinds)}");
        string license = Text("license") ?? "";
        if (license.Length == 0) errors.Add("license: required");
        else if (!Licenses.Contains(license)) errors.Add($"license: '{license}' must be {string.Join(" or ", Licenses)}");
        string description = Text("description") ?? "";
        if (description.Length == 0) errors.Add("description: required");
        else if (description.Length > 200) errors.Add($"description: {description.Length} characters, at most 200");
        string version = Text("version") ?? "";
        if (!SemVer().IsMatch(version)) errors.Add($"version: '{version}' must be a semantic version (1.0.0)");
        string author = Text("author") ?? "";
        if (author.Length == 0) errors.Add("author: required");
        var tags = List("tags", errors);

        var targets = ReadTargets(fm.GetValueOrDefault("targets"), kind, errors);
        string[] plugins = [], packs = [];
        if (fm.GetValueOrDefault("requires") is Dictionary<string, object> req)
        {
            plugins = req.GetValueOrDefault("plugins") is List<string> p ? [.. p] : [];
            packs = req.GetValueOrDefault("packs") is List<string> k ? [.. k] : [];
        }
        else if (fm.ContainsKey("requires") && Text("requires") is not "") errors.Add("requires: must be a map of plugins and packs");

        if (errors.Count > 0) return null;
        return new Skill
        {
            Id = id, Kind = kind, Version = version, Summary = description, Author = author, License = license, Tags = tags,
            Title = Title(body) ?? id, Targets = targets, Requires = new(plugins, packs), Nota = Text("nota"), Origin = origin,
            Files = [.. files.OrderBy(f => f.Name == "SKILL.md" ? 0 : 1).ThenBy(f => f.Name, StringComparer.Ordinal)],
            Body = body, ReadFile = readFile,
        };
    }

    private static SkillTargets ReadTargets(object? raw, string kind, List<string> errors)
    {
        var map = raw as Dictionary<string, object>;
        if (raw is not null && map is null && raw is not "") { errors.Add("targets: must be a map"); return new(); }
        map ??= [];
        foreach (var key in map.Keys.Where(k => k is not ("device" or "plugin" or "genre")))
            errors.Add($"targets.{key}: unknown target (device, plugin or genre)");
        int count = map.Keys.Count(k => k is "device" or "plugin" or "genre");
        if (kind == "workflow")
        {
            if (count > 0) errors.Add("targets: a workflow skill has no targets");
            return new();
        }
        if (Kinds.Contains(kind) && (count != 1 || !map.ContainsKey(kind)))
        {
            errors.Add($"targets: a {kind} skill names exactly one target, targets.{kind}");
            return new();
        }
        switch (kind)
        {
            case "device" when map["device"] is Dictionary<string, object> d:
            {
                string family = d.GetValueOrDefault("family") as string ?? "audio";
                if (!DeviceFamilies.Contains(family)) errors.Add($"targets.device.family: '{family}' must be audio, midi or instrument");
                int k = Int(d, "kind", "targets.device.kind", errors), v = Int(d, "version", "targets.device.version", errors);
                return new(Device: new(family, k, v));
            }
            case "plugin" when map["plugin"] is Dictionary<string, object> p:
            {
                string format = p.GetValueOrDefault("format") as string ?? "", name = p.GetValueOrDefault("name") as string ?? "";
                if (format.Length == 0) errors.Add("targets.plugin.format: required");
                if (name.Length == 0) errors.Add("targets.plugin.name: required");
                string? vendor = p.GetValueOrDefault("vendorUrl") as string;
                if (vendor is not null && !(Uri.TryCreate(vendor, UriKind.Absolute, out var url) && url.Scheme == Uri.UriSchemeHttps))
                    errors.Add("targets.plugin.vendorUrl: an https:// address");
                return new(Plugin: new(format, name, p.GetValueOrDefault("uid") as string, p.GetValueOrDefault("versions") as string)
                {
                    VendorUrl = vendor,
                });
            }
            case "genre" when map["genre"] is string g && IdPattern().IsMatch(g):
                return new(Genre: g);
            case "genre":
                errors.Add("targets.genre: a genre id (lowercase, digits, hyphens)");
                return new();
            default:
                errors.Add($"targets.{kind}: must be a map");
                return new();
        }
    }

    private static int Int(Dictionary<string, object> map, string key, string path, List<string> errors)
    {
        if (map.GetValueOrDefault(key) is string s && int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v) && v >= 0)
            return v;
        errors.Add($"{path}: required, a whole number 0 or more");
        return -1;
    }

    // The first '# ' heading of the body.
    private static string? Title(string body) =>
        body.Split('\n').Select(l => l.TrimEnd('\r')).FirstOrDefault(l => l.StartsWith("# ", StringComparison.Ordinal))?[2..].Trim();

    internal static bool TrySplit(string text, out string header, out string body)
    {
        header = body = "";
        var lines = text.Replace("\r\n", "\n").Split('\n');
        if (lines.Length == 0 || lines[0].TrimEnd() != "---") return false;
        int end = Array.FindIndex(lines, 1, l => l.TrimEnd() == "---");
        if (end < 0) return false;
        header = string.Join('\n', lines[1..end]);
        body = string.Join('\n', lines[(end + 1)..]).TrimStart('\n');
        return true;
    }

    /// <summary>The YAML subset: top-level keys to a string, a string list or a map (one level).</summary>
    internal static Dictionary<string, object> ReadFrontMatter(string header)
    {
        var result = new Dictionary<string, object>(StringComparer.Ordinal);
        var lines = header.Split('\n').Select(l => StripComment(l.TrimEnd('\r')).TrimEnd()).ToList();
        for (int i = 0; i < lines.Count; i++)
        {
            string line = lines[i];
            if (line.Trim().Length == 0) continue;
            if (char.IsWhiteSpace(line[0])) throw new FormatException($"line {i + 1}: unexpected indentation");
            var (key, value) = KeyValue(line, i);
            if (result.ContainsKey(key)) throw new FormatException($"line {i + 1}: '{key}' appears twice");
            if (value.Length > 0) { result[key] = Value(value, i); continue; }
            // A block: indented `- item` lines (a list) or `sub: value` lines (a map), or nothing.
            var block = new List<(string Line, int At)>();
            while (i + 1 < lines.Count && (lines[i + 1].Trim().Length == 0 || char.IsWhiteSpace(lines[i + 1][0])))
            {
                i++;
                if (lines[i].Trim().Length > 0) block.Add((lines[i].Trim(), i));
            }
            if (block.Count == 0) result[key] = "";
            else if (block.All(b => b.Line.StartsWith("- ", StringComparison.Ordinal) || b.Line == "-"))
                result[key] = block.Select(b => Unquote(b.Line[1..].Trim())).ToList();
            else
            {
                var map = new Dictionary<string, object>(StringComparer.Ordinal);
                foreach (var (sub, at) in block)
                {
                    var (k, v) = KeyValue(sub, at);
                    if (!map.TryAdd(k, Value(v, at))) throw new FormatException($"line {at + 1}: '{k}' appears twice");
                }
                result[key] = map;
            }
        }
        return result;
    }

    private static (string Key, string Value) KeyValue(string line, int at)
    {
        int colon = line.IndexOf(':');
        if (colon <= 0) throw new FormatException($"line {at + 1}: expected 'key: value'");
        string key = line[..colon].Trim();
        if (!Regex.IsMatch(key, "^[A-Za-z][A-Za-z0-9_-]*$")) throw new FormatException($"line {at + 1}: bad key '{key}'");
        return (key, line[(colon + 1)..].Trim());
    }

    private static object Value(string value, int at)
    {
        if (value.StartsWith('['))
        {
            if (!value.EndsWith(']')) throw new FormatException($"line {at + 1}: unclosed list");
            string inner = value[1..^1].Trim();
            return inner.Length == 0 ? new List<string>() : SplitFlow(inner).Select(Unquote).ToList();
        }
        if (value.StartsWith('{'))
        {
            if (!value.EndsWith('}')) throw new FormatException($"line {at + 1}: unclosed map");
            var map = new Dictionary<string, object>(StringComparer.Ordinal);
            string inner = value[1..^1].Trim();
            if (inner.Length > 0)
                foreach (var pair in SplitFlow(inner))
                {
                    var (k, v) = KeyValue(pair, at);
                    if (!map.TryAdd(k, v.StartsWith('[') ? Value(v, at) : Unquote(v))) throw new FormatException($"line {at + 1}: '{k}' appears twice");
                }
            return map;
        }
        return Unquote(value);
    }

    // Splits a flow list or map body on commas outside quotes and brackets.
    private static IEnumerable<string> SplitFlow(string text)
    {
        int depth = 0, start = 0;
        char quote = '\0';
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (quote != '\0') { if (c == quote) quote = '\0'; continue; }
            if (c is '"' or '\'') quote = c;
            else if (c is '[' or '{') depth++;
            else if (c is ']' or '}') depth--;
            else if (c == ',' && depth == 0) { yield return text[start..i].Trim(); start = i + 1; }
        }
        yield return text[start..].Trim();
    }

    private static string Unquote(string s) =>
        s.Length >= 2 && (s[0] == '"' && s[^1] == '"' || s[0] == '\'' && s[^1] == '\'') ? s[1..^1] : s;

    // Drops a '#' comment that is outside quotes and starts the line or follows a space.
    private static string StripComment(string line)
    {
        char quote = '\0';
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (quote != '\0') { if (c == quote) quote = '\0'; continue; }
            if (c is '"' or '\'') quote = c;
            else if (c == '#' && (i == 0 || char.IsWhiteSpace(line[i - 1]))) return line[..i];
        }
        return line;
    }
}
