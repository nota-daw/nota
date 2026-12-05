// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The words half of the Assistant's searches (specs/098 R3, specs/124 R4): BM25 over documents
// made of weighted text fields, with the palette's normalisation (ё → е, accents, Russian
// stems), a light English stemmer, word forms the stemmers left apart, one-typo tolerance and
// the palette vocabulary's EN ↔ RU synonyms. The manual's sections and Nota's tools are its
// documents; each caller fuses in what else it ranks by.

using Nota.Application.Palette;

namespace Nota.Application.Assistant;

/// <summary>One field of a document: its text, how much a word in it counts, and whether its
/// words name the document (a title or heading — they count again).</summary>
public readonly record struct Bm25Field(string Text, int Weight, bool Names = false);

public sealed class Bm25Index
{
    private const double K1 = 1.2, B = 0.75;
    public const double TypoWeight = 0.7, SynonymWeight = 0.5, FormWeight = 0.9;
    private const double HeadBonus = 1.5;

    private readonly List<int> _ordinals = new();
    private readonly List<double> _lengths = new();
    private readonly List<HashSet<string>> _heads = new();   // the naming fields' terms per document
    private readonly Dictionary<string, List<(int Doc, double Tf)>> _postings = new(StringComparer.Ordinal);
    private string[] _vocab = [];
    private double _avg;

    /// <summary>The callers' numbers of the documents, in the order added.</summary>
    public IReadOnlyList<int> Ordinals => _ordinals;

    public void Add(int ordinal, params Bm25Field[] fields)
    {
        int doc = _ordinals.Count;
        _ordinals.Add(ordinal);
        var tf = new Dictionary<string, double>(StringComparer.Ordinal);
        var head = new HashSet<string>(StringComparer.Ordinal);
        double len = 0;
        foreach (var f in fields)
        {
            foreach (var t in Terms(f.Text))
            {
                tf[t] = tf.GetValueOrDefault(t) + f.Weight;
                len += f.Weight;
                if (f.Names) head.Add(t);
            }
        }
        _heads.Add(head);
        _lengths.Add(len);
        foreach (var (t, n) in tf)
        {
            if (!_postings.TryGetValue(t, out var list)) _postings[t] = list = new();
            list.Add((doc, n));
        }
    }

    /// <summary>Done adding: averages and the vocabulary for typos and word forms.</summary>
    public void Seal()
    {
        _avg = _lengths.Count > 0 ? Math.Max(1, _lengths.Average()) : 1;
        _vocab = _postings.Keys.Where(k => k.Length >= 3).ToArray();
    }

    public bool Has(string term) => _postings.ContainsKey(term);

    /// <summary>Whether a document's naming fields have the term (by the document's ordinal).</summary>
    public bool NamedBy(int ordinal, string term)
    {
        int doc = _ordinals.IndexOf(ordinal);
        return doc >= 0 && _heads[doc].Contains(term);
    }

    // ---- terms ---------------------------------------------------------------------------

    /// <summary>The searchable terms of a text: normalised, stop words out, stemmed.</summary>
    public static IEnumerable<string> Terms(string text)
    {
        foreach (var raw in Words(text))
        {
            string w = TextNorm.Normalize(raw);
            if (w.Length < 2 && !char.IsDigit(w[0])) continue;
            if (SemanticVocabulary.IsStopWord(w)) continue;
            yield return Stem(w);
        }
    }

    private static string Stem(string w) => TextNorm.HasCyrillic(w) ? TextNorm.RuStem(w) : EnglishStem.Of(w);

    /// <summary>The words of a text; "snake_case" and "two-part" words also give their parts.</summary>
    public static IEnumerable<string> Words(string text)
    {
        int start = -1;
        for (int i = 0; i <= text.Length; i++)
        {
            bool letter = i < text.Length && (char.IsLetterOrDigit(text[i]) || text[i] == '-' && start >= 0);
            if (letter) { if (start < 0) start = i; continue; }
            if (start >= 0)
            {
                var w = text[start..i].Trim('-');
                if (w.Length > 0)
                {
                    yield return w;
                    if (w.Contains('-')) foreach (var part in w.Split('-', StringSplitOptions.RemoveEmptyEntries)) yield return part;
                }
                start = -1;
            }
        }
    }

    /// <summary>A query's weighted terms: its own words (minus <paramref name="ignore"/>), each
    /// typo'd word's one-edit neighbours in this index's vocabulary, other forms of the word,
    /// and vocabulary synonyms.</summary>
    public Dictionary<string, double> QueryTerms(string query, IReadOnlySet<string>? ignore = null)
    {
        var terms = new Dictionary<string, double>(StringComparer.Ordinal);
        void Put(string t, double w) { if (w > terms.GetValueOrDefault(t)) terms[t] = w; }

        foreach (var raw in Words(query))
        {
            string w = TextNorm.Normalize(raw);
            if (ignore is not null && ignore.Contains(w) || SemanticVocabulary.IsStopWord(w)) continue;
            if (w.Length < 2 && !char.IsDigit(w[0])) continue;
            string t = Stem(w);
            Put(t, 1);
            // Other forms of the word the crude stems didn't fold: "записать" ~ "запис", "дублей" ~
            // "дубл" — vocabulary terms sharing a long common start.
            if (t.Length >= 4)
                foreach (var form in SameStart(t)) Put(form, FormWeight);
            if (!Has(t) && t.Length >= 4)
                foreach (var near in WithinOneEdit(t)) Put(near, TypoWeight);
            if (SemanticVocabulary.Lookup(w) is { } term)
                foreach (var syn in term.Words)
                    foreach (var st in Terms(syn))
                        if (st != t) Put(st, SynonymWeight);
        }
        return terms;
    }

    // The query word a matched form stands for (its full-weight term with the same start).
    private static string Root(string term, Dictionary<string, double> query)
    {
        foreach (var (q, w) in query)
            if (w >= 1 && (q == term || q.Length >= 4 && term.StartsWith(q[..Math.Max(4, q.Length - 2)], StringComparison.Ordinal)))
                return q;
        return term;
    }

    /// <summary>Terms that share a long start with <paramref name="term"/>: word forms the
    /// stemmers left apart.</summary>
    public IEnumerable<string> SameStart(string term)
    {
        // Russian endings run two letters and more; English ones are folded by EnglishStem.
        int need = TextNorm.HasCyrillic(term) ? Math.Max(4, term.Length - 2) : Math.Max(5, term.Length - 1);
        if (need > term.Length) yield break;
        string head = term[..need];
        foreach (var v in _vocab)
            if (v.Length >= need && v.Length <= term.Length + 3 && v.StartsWith(head, StringComparison.Ordinal) && v != term)
                yield return v;
    }

    public IEnumerable<string> WithinOneEdit(string term)
    {
        foreach (var v in _vocab)
            if (Math.Abs(v.Length - term.Length) <= 1 && TextNorm.WithinOneEdit(v, term)) yield return v;
    }

    /// <summary>Documents with any of the terms: (ordinal, BM25 score, coverage — the share of
    /// the query's words the document has, 0–1).</summary>
    public List<(int Ordinal, double Score, double Coverage)> Score(Dictionary<string, double> query) =>
        ScoreWords(query).Select(h => (h.Ordinal, h.Score, h.Coverage)).ToList();

    /// <summary><see cref="Score"/> with the query words each document has (by their full-weight
    /// term; a typo or synonym stand-in counts for its word).</summary>
    public List<(int Ordinal, double Score, double Coverage, IReadOnlySet<string> Words)> ScoreWords(Dictionary<string, double> query)
    {
        var result = new List<(int, double, double, IReadOnlySet<string>)>();
        if (query.Count == 0) return result;
        int n = _ordinals.Count;
        var score = new Dictionary<int, double>();
        var covered = new Dictionary<int, HashSet<string>>();
        // Coverage counts a query word once, through itself or its typo/synonym stand-in.
        double full = query.Count(kv => kv.Value >= 1);
        if (full == 0) full = 1;
        foreach (var (term, weight) in query)
        {
            if (!_postings.TryGetValue(term, out var list)) continue;
            double idf = Math.Log(1 + (n - list.Count + 0.5) / (list.Count + 0.5));
            foreach (var (doc, tf) in list)
            {
                double norm = tf * (K1 + 1) / (tf + K1 * (1 - B + B * _lengths[doc] / _avg));
                // A word the document is named by counts again: "sidechain" belongs to the
                // Sidechain heading more than to a preset list that names it ten times.
                double head = _heads[doc].Contains(term) ? HeadBonus : 0;
                score[doc] = score.GetValueOrDefault(doc) + weight * idf * (norm + head);
                if (!covered.TryGetValue(doc, out var set)) covered[doc] = set = new(StringComparer.Ordinal);
                set.Add(weight >= FormWeight ? Root(term, query) : "~" + term);
            }
        }
        foreach (var (doc, s) in score)
        {
            // A word found in several forms still counts once.
            double c = covered[doc].Count(t => t[0] != '~') + 0.6 * covered[doc].Count(t => t[0] == '~');
            result.Add((_ordinals[doc], s, Math.Min(1, c / full), covered[doc]));
        }
        return result;
    }
}
