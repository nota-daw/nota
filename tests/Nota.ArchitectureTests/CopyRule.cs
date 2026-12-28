// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Security.Cryptography;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

static class CopyRule
{
    const int Width = 20;
    record Line(int Number, string Text, string[] Owners);
    record Window(string Path, Line[] Lines, int Index)
    {
        public int Start => Lines[Index].Number;
        public int End => Lines[Index + Width - 1].Number;
        public string Text => string.Concat(Lines.Skip(Index).Take(Width).Select(l => l.Text));
    }

    internal record Match(string First, int Start, int End, string Second, int OtherStart, int OtherEnd);

    internal static IEnumerable<Match> Display(IEnumerable<Finding> findings)
    {
        var matches = new List<Match>();
        foreach (var group in findings.Where(f => f.Rule == "COPY").GroupBy(f => f.Target))
        {
            var occurrences = group.DistinctBy(f => (f.Path, f.Line, f.End))
                .OrderBy(f => f.Path, StringComparer.Ordinal).ThenBy(f => f.Line).ToArray();
            for (int i = 0; i < occurrences.Length; i++)
            for (int j = i + 1; j < occurrences.Length; j++)
            {
                var first = occurrences[i];
                var second = occurrences[j];
                if (first.Path == second.Path && first.End >= second.Line) continue;
                matches.Add(new(first.Path, first.Line, first.End, second.Path, second.Line, second.End));
            }
        }
        foreach (var group in matches.GroupBy(m => (m.First, m.Second, Offset: m.OtherStart - m.Start)))
        {
            Match? previous = null;
            foreach (var match in group.OrderBy(m => m.Start))
            {
                if (previous != null && match.Start <= previous.End && match.OtherStart <= previous.OtherEnd &&
                    (match.First != match.Second || match.End < previous.OtherStart))
                    previous = previous with { End = match.End, OtherEnd = match.OtherEnd };
                else
                {
                    if (previous != null) yield return previous;
                    previous = match;
                }
            }
            if (previous != null) yield return previous;
        }
    }

    static string Frame(string text) => $"{text.Length}:{text}";

    static IEnumerable<Window> Windows(SemanticModel model)
    {
        var tree = model.SyntaxTree;
        var owners = new Dictionary<SyntaxNode, string>();
        string Owner(SyntaxNode type)
        {
            if (!owners.TryGetValue(type, out var owner))
                owners[type] = owner = Names.Owner(model, type);
            return owner;
        }

        var tokens = tree.GetRoot().DescendantTokens(n => n is not UsingDirectiveSyntax)
            .Where(t => t.Text.Length > 0);
        var lines = tokens.GroupBy(t => t.GetLocation().GetLineSpan().StartLinePosition.Line + 1)
            .Select(g => new Line(g.Key, Frame(string.Concat(g.Select(t => Frame(t.Text)))),
                g.Select(t => t.Parent!.AncestorsAndSelf().FirstOrDefault(n =>
                        n is BaseTypeDeclarationSyntax or DelegateDeclarationSyntax))
                    .OfType<SyntaxNode>().Distinct().Select(Owner).ToArray())).ToArray();
        for (int i = 0; i <= lines.Length - Width; i++)
            yield return new Window(tree.FilePath, lines, i);
    }

    internal static IEnumerable<Finding> Measure(IEnumerable<SemanticModel> models, HashSet<string>? paths = null)
    {
        // Index with a cheap hash. Compare complete framed text before publishing a stable fingerprint.
        var index = new Dictionary<int, List<Window>>();
        foreach (var window in models.SelectMany(Windows))
        {
            var hash = new HashCode();
            for (int i = 0; i < Width; i++) hash.Add(window.Lines[window.Index + i].Text, StringComparer.Ordinal);
            int key = hash.ToHashCode();
            if (!index.TryGetValue(key, out var bucket)) index.Add(key, bucket = []);
            bucket.Add(window);
        }
        foreach (var bucket in index.Values.Where(b => b.Count > 1))
        foreach (var group in bucket.GroupBy(w => w.Text, StringComparer.Ordinal))
        {
            if (paths != null && !group.Any(w => paths.Contains(w.Path))) continue;
            var fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(group.Key)));
            foreach (var window in group)
            {
                if (paths != null && !paths.Contains(window.Path)) continue;
                if (!group.Any(w => w.Path != window.Path || w.Start > window.End || w.End < window.Start)) continue;
                var owners = window.Lines.Skip(window.Index).Take(Width)
                    .SelectMany(line => line.Owners).Distinct(StringComparer.Ordinal);
                foreach (var owner in owners.DefaultIfEmpty(""))
                    yield return new("COPY", window.Path + "#" + owner, fingerprint, 1,
                        window.Path, window.Start, window.End);
            }
        }
    }
}
