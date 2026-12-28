// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Reflection;
using System.Text.Json;

namespace Nota.Application.Generation;

public sealed record GenreIdea(string Name, string Family, IReadOnlyList<string> Tags);

/// <summary>One group of suggestions. <see cref="One"/>: a new pick replaces the old one;
/// <see cref="Lead"/>: it goes first in the text; <see cref="By"/>: words that follow the leading pick.</summary>
public sealed record IdeaGroup(string Name, bool One, bool Lead, IReadOnlyList<string> Words, IReadOnlyDictionary<string, IReadOnlyList<string>>? By)
{
    public bool IsGenres { get; init; }
}

/// <summary>The words offered under a description (specs/152 FR-023..026). The description stays
/// plain text: a suggestion is picked when its words are in it, so typing and picking never disagree.</summary>
public sealed class PromptIdeas
{
    public const int LongPrompt = 6;
    private const string OtherFamily = "More";

    // Lower-cased inside a sentence, except names.
    private static readonly HashSet<string> Names = ["Latin", "Latin pop", "Motown", "Jersey club"];

    private readonly Dictionary<GenerationKind, IdeaGroup[]> _groups = [];

    public IReadOnlyList<GenreIdea> Genres { get; }

    /// <param name="skills">Nota's genre skills: id, title and tags. One the list doesn't know yet
    /// still appears, under its title.</param>
    public PromptIdeas(IEnumerable<(string Id, string Title, string[] Tags)> skills)
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Nota.PromptIdeas.json")!;
        using var doc = JsonDocument.Parse(stream);
        var left = skills.ToDictionary(s => s.Id, StringComparer.Ordinal);
        var genres = new List<GenreIdea>();
        foreach (var family in doc.RootElement.GetProperty("families").EnumerateArray())
            foreach (var g in family.GetProperty("genres").EnumerateArray())
            {
                string name = g.GetProperty("name").GetString()!;
                string[] tags;
                if (g.TryGetProperty("skill", out var id))
                {
                    if (!left.Remove(id.GetString()!, out var skill)) continue;   // a skill that is gone takes its genre with it
                    tags = skill.Tags;
                }
                else tags = Strings(g.GetProperty("tags"));
                genres.Add(new GenreIdea(name, family.GetProperty("name").GetString()!, tags));
            }
        genres.AddRange(left.Values.OrderBy(s => s.Title, StringComparer.OrdinalIgnoreCase).Select(s => new GenreIdea(s.Title, OtherFamily, s.Tags)));
        Genres = genres;

        var all = genres.Select(g => g.Name).ToArray();
        foreach (var kind in Enum.GetValues<GenerationKind>())
            _groups[kind] = doc.RootElement.GetProperty("kinds").GetProperty(kind.ToString().ToLowerInvariant()).EnumerateArray()
                .Select(g => Group(g, all)).ToArray();
    }

    private static IdeaGroup Group(JsonElement g, string[] genres)
    {
        bool Flag(string n) => g.TryGetProperty(n, out var v) && v.GetBoolean();
        var by = g.TryGetProperty("by", out var b)
            ? b.EnumerateObject().ToDictionary(p => p.Name, p => (IReadOnlyList<string>)Strings(p.Value), StringComparer.OrdinalIgnoreCase) : null;
        bool isGenres = Flag("genres");
        return new IdeaGroup(g.GetProperty("name").GetString()!, Flag("one"), Flag("lead"),
            isGenres ? genres : Strings(g.GetProperty("words")), by) { IsGenres = isGenres };
    }

    private static string[] Strings(JsonElement e) => e.EnumerateArray().Select(x => x.GetString()!).ToArray();

    public IReadOnlyList<IdeaGroup> Groups(GenerationKind kind) => _groups[kind];

    /// <summary>The words and phrases of a description.</summary>
    public static List<string> Phrases(string text)
        => text.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToList();

    public static bool IsLong(string text) => Phrases(text).Count > LongPrompt;

    public static bool IsPicked(string text, string word) => Has(Phrases(text), word);

    /// <summary>What a group offers for this description: details follow the genre or instrument.</summary>
    public IReadOnlyList<string> WordsOf(GenerationKind kind, IdeaGroup group, string text) => WordsOf(kind, group, Phrases(text));

    private IReadOnlyList<string> WordsOf(GenerationKind kind, IdeaGroup group, List<string> phrases)
    {
        var lead = _groups[kind].First(g => g.Lead).Words.FirstOrDefault(w => Has(phrases, w));
        return group.By is { } by && lead is not null && by.TryGetValue(lead, out var words) ? words : group.Words;
    }

    /// <summary>The description after a press on <paramref name="word"/>: in, or out again.</summary>
    public string Toggle(GenerationKind kind, IdeaGroup group, string text, string word)
    {
        var l = Phrases(text);
        if (Has(l, word)) l.RemoveAll(x => Same(x, word));
        else
        {
            var details = _groups[kind].FirstOrDefault(g => g.By is not null);
            var before = details is null ? [] : WordsOf(kind, details, l);
            int old = group.One ? l.FindIndex(x => group.Words.Any(w => Same(w, x))) : -1;
            if (old >= 0) l[old] = word;
            else if (group.Lead) l.Insert(0, word);
            else l.Add(word);
            if (old >= 0 && group.Lead && details is not null)
            {
                // Details of the old genre or instrument leave with it; the user's own words stay.
                var now = WordsOf(kind, details, l);
                l.RemoveAll(x => Has(before, x) && !Has(now, x));
            }
        }
        for (int i = 0; i < l.Count; i++) l[i] = i == 0 ? Upper(l[i]) : Lower(l[i]);
        return string.Join(", ", l);
    }

    /// <summary>Genres whose name or tags hold <paramref name="find"/>, by family in list order.</summary>
    public IEnumerable<IGrouping<string, GenreIdea>> Find(string find)
    {
        string f = Plain(find);
        return Genres.Where(g => f.Length == 0 || Plain(g.Name + " " + string.Join(' ', g.Tags)).Contains(f, StringComparison.Ordinal))
            .GroupBy(g => g.Family);
    }

    private static string Plain(string s) => s.ToLowerInvariant().Replace('-', ' ').Trim();
    private static bool Same(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase);
    private static bool Has(IEnumerable<string> l, string w) => l.Any(x => Same(x, w));
    private static string Upper(string w) => char.ToUpperInvariant(w[0]) + w[1..];
    private static string Lower(string w)
        => w.Length > 1 && char.IsUpper(w[0]) && char.IsLower(w[1]) && !Names.Contains(w) ? char.ToLowerInvariant(w[0]) + w[1..] : w;
}
