// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Finds the manual's sections for a question (specs/098, research R3/R4). Words-only search
// always works: BM25 over the page title (×3), the heading (×2) and the text, with the
// palette's normalisation (ё → е, accents, Russian stems), a light English stemmer, one-typo
// tolerance, the wrong keyboard layout and the palette vocabulary's EN ↔ RU synonyms. When the
// Manual search model is installed, its cosine ranking is fused in by reciprocal rank, so an
// exact control name still wins while a question in other words finds the section too.
// Answers come from one language: the question's (Cyrillic → Russian), else the interface
// language when the manual has it and the script matches, else English (FR-010).

using Nota.Application.Palette;

namespace Nota.Application.Assistant;

/// <summary>Section vectors from the meaning model, in index order (row i = Sections[i]).</summary>
public sealed record SectionVectorSet(int Count, int Dim, float[] Data)
{
    public ReadOnlySpan<float> Row(int i) => Data.AsSpan(i * Dim, Dim);
}

/// <summary>A section found for a question. <see cref="Coverage"/> is the share of the
/// question's words the section has (0–1); <see cref="Cosine"/> the meaning similarity, or
/// null without the model.</summary>
public sealed record SearchHit(ManualSection Section, int Ordinal, double Score, double Coverage, double? Cosine);

public sealed record SearchResult(string Lang, IReadOnlyList<SearchHit> Hits);

public sealed class ManualSearch
{
    private const int TitleWeight = 3, HeadingWeight = 2, BodyWeight = 1;
    private const int Rrf = 60;

    /// <summary>A hit is an answer when it has at least this share of the question's words…</summary>
    public const double MinCoverage = 0.5;
    /// <summary>…or the meaning model rates it at least this similar (e5 cosine).</summary>
    public const double MinCosine = 0.83;

    private static readonly HashSet<string> QuestionWords = new(StringComparer.Ordinal)
    {
        "how", "what", "where", "why", "when", "which", "do", "does", "can", "could", "i", "is", "are",
        "it", "this", "that", "me", "you", "your", "there", "way", "make", "get", "use", "want", "need", "nota",
        "как", "что", "где", "почему", "когда", "какой", "какая", "какие", "можно", "ли", "я", "это", "мне",
        "сделать", "нужно", "надо", "хочу", "есть", "чтобы", "чем", "нота", "nota",
    };

    private readonly ManualIndex _index;
    private readonly Dictionary<string, Bm25Index> _langs = new(StringComparer.Ordinal);

    public ManualIndex Index => _index;

    public ManualSearch(ManualIndex index)
    {
        _index = index;
        for (int i = 0; i < index.Sections.Count; i++)
        {
            var s = index.Sections[i];
            if (!_langs.TryGetValue(s.Lang, out var li)) _langs[s.Lang] = li = new Bm25Index();
            li.Add(i, new Bm25Field(s.PageTitle, TitleWeight, true), new Bm25Field(s.Heading, HeadingWeight, true),
                   new Bm25Field(s.Markdown, BodyWeight));
        }
        foreach (var li in _langs.Values) li.Seal();
    }

    /// <summary>The language the answer comes from (FR-010).</summary>
    public string AnswerLanguage(string question, string uiLanguage)
    {
        bool cyrillic = TextNorm.HasCyrillic(question);
        if (cyrillic && _langs.ContainsKey("ru")) return "ru";
        string ui = (uiLanguage ?? "").Split('-', '_')[0].ToLowerInvariant();
        bool uiCyrillic = ui is "ru" or "uk" or "be" or "bg" or "sr";
        if (ui.Length > 0 && ui != "en" && _langs.ContainsKey(ui) && cyrillic == uiCyrillic) return ui;
        return _langs.ContainsKey("en") ? "en" : _langs.Keys.FirstOrDefault() ?? "en";
    }

    /// <summary>The best sections for <paramref name="question"/>, best first.</summary>
    public SearchResult Search(string question, string uiLanguage, int take = 10,
                               float[]? queryVector = null, SectionVectorSet? vectors = null)
    {
        string lang = AnswerLanguage(question, uiLanguage);
        if (!_langs.TryGetValue(lang, out var li)) return new SearchResult(lang, []);

        var words = li.Score(li.QueryTerms(question, QuestionWords));
        // Nothing for the words as typed: maybe the keyboard layout was wrong ("ысфкп").
        if (words.Count == 0)
        {
            string flipped = TextNorm.HasCyrillic(question) ? TextNorm.RuToEnLayout(TextNorm.Normalize(question))
                                                            : TextNorm.EnToRuLayout(TextNorm.Normalize(question));
            string lang2 = AnswerLanguage(flipped, uiLanguage);
            if (_langs.TryGetValue(lang2, out var li2))
            {
                var w2 = li2.Score(li2.QueryTerms(flipped, QuestionWords));
                if (w2.Count > 0) { lang = lang2; li = li2; words = w2; }
            }
        }

        // Meaning ranking over the same language's sections.
        Dictionary<int, double>? cos = null;
        if (queryVector is not null && vectors is not null && vectors.Count == _index.Sections.Count)
        {
            cos = new Dictionary<int, double>();
            foreach (int ord in li.Ordinals) cos[ord] = Dot(queryVector, vectors.Row(ord));
        }

        var fused = new Dictionary<int, double>();
        int r = 0;
        // A section with more of the question's words ranks above one that repeats a single word.
        foreach (var (ord, _, _) in words.OrderByDescending(w => w.Score * (0.5 + w.Coverage))) fused[ord] = 1.0 / (Rrf + ++r);
        if (cos is not null)
        {
            r = 0;
            foreach (var (ord, c) in cos.OrderByDescending(kv => kv.Value).Take(50).Select(kv => (kv.Key, kv.Value)))
            {
                ++r;
                if (c < MinCosine - 0.08) break;   // far below an answer: don't let it in on rank alone
                fused[ord] = fused.GetValueOrDefault(ord) + 1.0 / (Rrf + r);
            }
        }

        var coverage = words.ToDictionary(w => w.Ordinal, w => w.Coverage);
        var hits = fused.OrderByDescending(kv => kv.Value).Take(take).Select(kv => new SearchHit(
            _index.Sections[kv.Key], kv.Key, kv.Value, coverage.GetValueOrDefault(kv.Key),
            cos is not null ? cos.GetValueOrDefault(kv.Key) : null)).ToList();
        return new SearchResult(lang, hits);
    }

    /// <summary>Whether a hit is good enough to quote (FR-011).</summary>
    public static bool IsAnswer(SearchHit hit) =>
        hit.Coverage >= MinCoverage || hit.Cosine is { } c && c >= MinCosine;

    private static double Dot(float[] a, ReadOnlySpan<float> b)
    {
        double s = 0;
        int n = Math.Min(a.Length, b.Length);
        for (int i = 0; i < n; i++) s += a[i] * b[i];
        return s;
    }

    /// <summary>The searchable terms of a text: normalised, stop words out, stemmed.</summary>
    public static IEnumerable<string> Terms(string text) => Bm25Index.Terms(text);
}
