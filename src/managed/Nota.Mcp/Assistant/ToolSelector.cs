// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Picks the tools a request is offered (specs/124 R4): a small model can't choose among 400, so
// it sees about a dozen. Each tool is a document — its name's words (×3, naming it), its group
// (×2), its description and its parameters' names and descriptions — scored by the manual
// search's BM25 (Bm25Index, with its EN ↔ RU vocabulary synonyms) against the request and the
// message before it. Always offered besides: get_overview (the project's state), search_skills and get_skill, and find_tools,
// the assistant-only tool that lets the model search the tools itself in English — what makes a
// request in another language work when its words match nothing here.

using Nota.Application.Assistant;

namespace Nota.Mcp.Assistant;

public sealed class ToolSelector
{
    public const int Top = 12;
    public const int FindLimit = 10;
    public const string FindTools = "find_tools";
    public const string Overview = "get_overview";
    private static readonly string[] Skills = ["search_skills", "get_skill"];

    /// <summary>Tools the Assistant never calls: Undo and Redo are the user's (one step per
    /// request, R6). Switching versions replaces the project and clears its Undo history.</summary>
    public static readonly IReadOnlySet<string> NotForAssistant = new HashSet<string>(StringComparer.Ordinal)
        { "undo", "redo", "switch_version" };

    private const int NameWeight = 3, GroupWeight = 2, TextWeight = 1;

    // Words of a request that say nothing about which tool.
    private static readonly HashSet<string> Filler = new(StringComparer.Ordinal)
    {
        "please", "can", "could", "would", "you", "me", "my", "i", "want", "need", "let", "make", "do", "it", "this", "that", "the", "a", "an",
        "пожалуйста", "можешь", "можно", "мне", "мой", "моя", "мои", "я", "хочу", "нужно", "надо", "сделай", "сделать", "это", "этот", "эту",
    };

    private readonly ToolCatalog _catalog;
    private readonly Bm25Index _index = new();

    public ToolCatalog Catalog => _catalog;

    public ToolSelector(ToolCatalog catalog)
    {
        _catalog = catalog;
        for (int i = 0; i < catalog.All.Count; i++)
        {
            var t = catalog.All[i];
            _index.Add(i,
                new Bm25Field(NameWords(t.Name), NameWeight, true),
                new Bm25Field(t.Group, GroupWeight),
                new Bm25Field(t.Description, TextWeight),
                new Bm25Field(string.Join(' ', t.ParameterDescriptions), TextWeight));
        }
        _index.Seal();
    }

    // A tool's name as words; a "re…" verb also gives its root (rename → name, reorder → order).
    private static string NameWords(string name) =>
        string.Join(' ', name.Split('_').SelectMany(w => w.Length > 5 && w.StartsWith("re", StringComparison.Ordinal) ? new[] { w, w[2..] } : new[] { w }));

    /// <summary>Tools for a request, best first; in Ask mode only those that change nothing.
    /// Each of the request's words first brings its own best tool (up to half the places), so
    /// "add two tracks and name the second Bass" offers a naming tool beside the adding ones;
    /// the rest go by score.</summary>
    public IReadOnlyList<ToolDescriptor> Rank(string query, ChatMode mode, int take)
    {
        var terms = _index.QueryTerms(WithToolWords(query), Filler);
        var hits = _index.ScoreWords(terms)
            .Where(h => Allowed(_catalog.All[h.Ordinal], mode))
            .OrderByDescending(h => h.Score * (0.5 + h.Coverage))
            .ToList();
        var picked = new List<int>();
        foreach (var word in terms.Where(kv => kv.Value >= 1).Select(kv => kv.Key))
        {
            if (picked.Count >= (take + 1) / 2) break;
            // The best tool named by that word ("name" → rename_track over a tool that only
            // mentions names), else the best that has it at all.
            var best = hits.FirstOrDefault(h => h.Words.Contains(word) && _index.NamedBy(h.Ordinal, word) && !picked.Contains(h.Ordinal));
            if (best.Words is null) best = hits.FirstOrDefault(h => h.Words.Contains(word) && !picked.Contains(h.Ordinal));
            if (best.Words is not null) picked.Add(best.Ordinal);
        }
        foreach (var h in hits)
        {
            if (picked.Count >= take) break;
            if (!picked.Contains(h.Ordinal)) picked.Add(h.Ordinal);
        }
        // Best first, as scored.
        var rank = hits.Select((h, i) => (h.Ordinal, i)).ToDictionary(x => x.Ordinal, x => x.i);
        var result = picked.OrderBy(o => rank.GetValueOrDefault(o, int.MaxValue)).Select(o => _catalog.All[o]).ToList();
        result.InsertRange(0, RankUser(query, mode, Math.Max(1, take / 3)));
        return result;
    }

    // User tools (specs/127) are few and change while the app runs, so they are matched by the
    // words they share with the request rather than indexed: name words count double.
    private IEnumerable<ToolDescriptor> RankUser(string query, ChatMode mode, int take)
    {
        var words = Bm25Index.Words(WithToolWords(query).ToLowerInvariant()).Where(w => w.Length > 2 && !Filler.Contains(w)).ToHashSet();
        if (words.Count == 0) return [];
        return _catalog.User
            .Where(t => Allowed(t, mode))
            .Select(t => (t, Score: Bm25Index.Words(NameWords(t.Name).ToLowerInvariant()).Count(words.Contains) * 2
                + Bm25Index.Words(t.Description.ToLowerInvariant()).Distinct().Count(words.Contains)))
            .Where(x => x.Score > 0)
            .OrderByDescending(x => x.Score)
            .Take(take)
            .Select(x => x.t);
    }

    /// <summary>What a request starts with: the always-on tools, then the best <see cref="Top"/>.</summary>
    public IReadOnlyList<ToolDescriptor> Pick(string request, string? previousRequest, ChatMode mode, IReadOnlyList<string>? pinned = null)
    {
        var picked = new List<ToolDescriptor>();
        if (_catalog.Find(Overview) is { } overview) picked.Add(overview);
        // Skills come before the work (a genre, a mix, a device): the instructions say to look there first.
        foreach (var name in Skills)
            if (_catalog.Find(name) is { } skill) picked.Add(skill);
        // Tools the context makes certain (an open script: read and draft it, specs/127 FR-005a).
        foreach (var name in pinned ?? [])
            if (_catalog.Find(name) is { } t && !picked.Contains(t) && (mode == ChatMode.Act || t.Safety == Safety.Read)) picked.Add(t);
        string query = previousRequest is { Length: > 0 } prev ? request + "\n" + prev : request;
        foreach (var t in Rank(query, mode, Top))
            if (!picked.Contains(t)) picked.Add(t);
        return picked;
    }

    // People's words for what the tools' names say: "delete the bass" means remove_track.
    private static readonly Dictionary<string, string> ToolWords = new(StringComparer.OrdinalIgnoreCase)
    {
        ["delete"] = "remove", ["erase"] = "remove", ["drop"] = "remove", ["get rid"] = "remove",
        ["create"] = "add", ["make"] = "add", ["write"] = "add", ["compose"] = "add", ["new"] = "add", ["insert"] = "add", ["put"] = "add",
        ["call"] = "name", ["title"] = "name", ["label"] = "name",
        ["louder"] = "volume", ["quieter"] = "volume", ["loudness"] = "volume", ["level"] = "volume", ["gain"] = "volume",
        ["silence"] = "mute", ["bpm"] = "tempo", ["speed"] = "tempo",
        ["copy"] = "duplicate", ["clone"] = "duplicate",
        ["start"] = "play", ["begin"] = "play", ["halt"] = "stop",
        ["colour"] = "color",
        // Music is notes in a MIDI clip: "make a drum loop" needs add_midi_clip and add_notes.
        ["loop"] = "midi clip notes", ["beat"] = "midi clip notes", ["groove"] = "midi clip notes",
        ["melody"] = "midi clip notes", ["bassline"] = "midi clip notes", ["riff"] = "midi clip notes",
        ["chord"] = "midi clip notes", ["chords"] = "midi clip notes", ["progression"] = "midi clip notes",
        ["удали"] = "remove", ["удалить"] = "remove", ["убери"] = "remove", ["убрать"] = "remove",
        ["добавь"] = "add", ["добавить"] = "add", ["создай"] = "add", ["создать"] = "add", ["сделай"] = "add", ["сделать"] = "add", ["напиши"] = "add", ["новую"] = "add new",
        ["переименуй"] = "rename", ["переименовать"] = "rename", ["назови"] = "name",
        ["заглуши"] = "mute", ["выключи"] = "mute", ["замьють"] = "mute", ["громкость"] = "volume", ["громче"] = "volume", ["тише"] = "volume",
        ["темп"] = "tempo", ["дорожку"] = "track", ["дорожка"] = "track", ["дорожки"] = "track", ["трек"] = "track",
        ["аудиодорожку"] = "audio track", ["эффект"] = "effect device", ["ревербер"] = "reverb", ["панораму"] = "pan",
        ["луп"] = "midi clip notes", ["бит"] = "midi clip notes", ["грув"] = "midi clip notes", ["мелодию"] = "midi clip notes",
        ["басовую"] = "midi clip notes", ["аккорды"] = "midi clip notes", ["паттерн"] = "pattern midi clip notes",
        ["соло"] = "solo", ["клип"] = "clip", ["ноты"] = "notes", ["запись"] = "record", ["играй"] = "play", ["стоп"] = "stop",
    };

    private static string WithToolWords(string query)
    {
        var extra = new List<string>();
        foreach (var w in Bm25Index.Words(query.ToLowerInvariant()))
            if (ToolWords.TryGetValue(w, out var tool)) extra.Add(tool);
        foreach (var (phrase, tool) in ToolWords)
            if (phrase.Contains(' ') && query.Contains(phrase, StringComparison.OrdinalIgnoreCase)) extra.Add(tool);
        return extra.Count == 0 ? query : query + " " + string.Join(' ', extra);
    }

    public static bool Allowed(ToolDescriptor t, ChatMode mode) =>
        !NotForAssistant.Contains(t.Name) && (mode == ChatMode.Act || t.Safety == Safety.Read);

    /// <summary>find_tools' schema: English keywords and how many to return.</summary>
    public const string FindToolsDescription =
        "Search Nota's tools by English keywords (e.g. \"reverb send\", \"quantize notes\", \"track volume\"). " +
        "Returns tool names and descriptions; the tools found can be called right after. Use it when no offered tool fits.";

    public const string FindToolsSchema =
        """{"type":"object","properties":{"query":{"type":"string","description":"English keywords for what the tool should do"},"limit":{"type":"integer","minimum":1,"maximum":10,"description":"How many tools to return (default 6)"}},"required":["query"]}""";
}
