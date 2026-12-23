// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Which skills a request names: "write a UK garage loop", "напиши луп в стиле дабстеп", "сведи
// трек". A skill's names are its title, its id and the ones in aliases.json (English shorthand
// and Russian; the skills themselves are in English). Whole words only, the longest name first, and
// a word counts once: "deep house" is Deep House and not House too. This is stricter than the
// free-text search on purpose — what it finds is put in front of the model unasked.

using System.Text.Json;
using Nota.Application.Palette;

namespace Nota.Mcp.Skills;

public static class SkillMatcher
{
    private static readonly Lazy<Dictionary<string, string[]>> Extra = new(() =>
    {
        using var stream = typeof(SkillMatcher).Assembly.GetManifestResourceStream("skill-aliases.json")!;
        return JsonSerializer.Deserialize<Dictionary<string, string[]>>(stream)!;
    });

    // Russian case endings, for names that take them (хаус → хауса, в хаусе) and for those in -а (опера → оперы).
    private static readonly string[] Endings = ["а", "у", "е", "ы", "и", "ом", "ем", "ов", "ам", "ах", "ный", "ная", "ное", "ную", "овый", "овая", "овое", "овую"];
    private static readonly string[] FeminineEndings = ["ы", "и", "е", "у", "ой", "ам", "ах"];

    public static IReadOnlyList<string> Aliases(string id) => Extra.Value.GetValueOrDefault(id) ?? [];

    /// <summary>The skills <paramref name="text"/> names, in the order it names them.</summary>
    public static List<T> Named<T>(string text, IEnumerable<T> skills, Func<T, (string Id, string Title)> key)
    {
        var words = Words(text);
        var found = new List<(int At, T Skill)>();
        if (words.Length == 0) return [];
        var names = skills.SelectMany(s => Names(key(s)).Select(n => (Skill: s, key(s).Id, Words: n)))
            .OrderByDescending(n => n.Words.Length).ThenByDescending(n => n.Words.Sum(w => w.Length));
        var used = new bool[words.Length];
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (skill, id, name) in names)
            for (int at = 0; at + name.Length <= words.Length; at++)
            {
                if (Enumerable.Range(0, name.Length).Any(i => used[at + i] || !Same(words[at + i], name[i]))) continue;
                Array.Fill(used, true, at, name.Length);
                if (seen.Add(id)) found.Add((at, skill));
            }
        return [.. found.OrderBy(f => f.At).Select(f => f.Skill)];
    }

    private static IEnumerable<string[]> Names((string Id, string Title) s) =>
        s.Title.Split('/').Append(s.Id).Concat(Aliases(s.Id)).Select(Words).Where(w => w.Length > 0);

    private static bool Same(string word, string name)
    {
        if (word == name) return true;
        if (!TextNorm.HasCyrillic(name)) return word.Length == name.Length + 1 && word[^1] == 's' && word.StartsWith(name, StringComparison.Ordinal);
        if (name.Length < 3) return false;
        if (name[^1] == 'а') return word.StartsWith(name[..^1], StringComparison.Ordinal) && FeminineEndings.Contains(word[(name.Length - 1)..]);
        return "оеиуыя".IndexOf(name[^1]) < 0 && word.StartsWith(name, StringComparison.Ordinal) && Endings.Contains(word[name.Length..]);
    }

    private static string[] Words(string text)
    {
        string t = TextNorm.Normalize(text);
        // "R&B" and "D&B" would fall apart into single letters.
        foreach (var (from, to) in new[] { ("r&b", "rnb"), ("r'n'b", "rnb"), ("r and b", "rnb"), ("r-and-b", "rnb"), ("d&b", "dnb"), ("d'n'b", "dnb") })
            t = t.Replace(from, to, StringComparison.Ordinal);
        return new string([.. t.Select(c => char.IsLetterOrDigit(c) ? c : ' ')]).Split(' ', StringSplitOptions.RemoveEmptyEntries);
    }

    /// <summary>Compares two versions in semantic-version order: by their numbers, then a pre-release is
    /// older than its release, then the pre-release identifiers one by one. Build metadata doesn't count.</summary>
    internal static int CompareVersions(string a, string b)
    {
        static (Version Number, string[] Pre) Parse(string v)
        {
            string core = v.Split('+')[0];
            int dash = core.IndexOf('-');
            return (Version.TryParse(dash < 0 ? core : core[..dash], out var n) ? n : new Version(0, 0, 0), dash < 0 ? [] : core[(dash + 1)..].Split('.'));
        }
        var (x, y) = (Parse(a), Parse(b));
        int c = x.Number.CompareTo(y.Number);
        if (c != 0) return c;
        if (x.Pre.Length == 0 || y.Pre.Length == 0) return (x.Pre.Length == 0).CompareTo(y.Pre.Length == 0);
        for (int i = 0; i < Math.Min(x.Pre.Length, y.Pre.Length); i++)
            if ((c = CompareIdentifiers(x.Pre[i], y.Pre[i])) != 0) return c;
        return x.Pre.Length.CompareTo(y.Pre.Length);
    }

    // Numbers compare as numbers (of any length) and come before words, which compare by character.
    private static int CompareIdentifiers(string a, string b)
    {
        bool x = a.Length > 0 && a.All(char.IsAsciiDigit), y = b.Length > 0 && b.All(char.IsAsciiDigit);
        if (x != y) return y.CompareTo(x);
        if (!x) return string.CompareOrdinal(a, b);
        (a, b) = (a.TrimStart('0'), b.TrimStart('0'));
        return a.Length != b.Length ? a.Length.CompareTo(b.Length) : string.CompareOrdinal(a, b);
    }
}
