// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Microsoft.CodeAnalysis.CSharp;

static partial class Cases
{
    static void Copies()
    {
        string Lines(int n) => string.Concat(Enumerable.Repeat("Call(1);\n", n));
        Finding[] Find(params string[] sources) => CopyRule.Measure(sources.Select((s, i) =>
            CSharpSyntaxTree.ParseText(s, path: $"Copy{i}.cs"))).ToArray();
        Expect(Find(Lines(19), Lines(19)).Length == 0 && Find(Lines(39)).Length == 0,
            "COPY ignores short and overlapping matches");
        Expect(Find(Lines(20), Lines(20).Replace("1", "2")).Length == 0, "COPY preserves literals");
        var copies = Find(Lines(20), Lines(20), Lines(20));
        Expect(copies.Length == 3 && copies.All(f => f.Rule == "COPY" && f.Line == 1 && f.End == 20)
            && copies.Select(f => f.Target).Distinct().Count() == 1, "COPY retains third owner and ranges");
        string extended = Lines(20) + "Call(2);";
        var merged = CopyRule.Display(Find(extended, extended)).Single();
        Expect(merged.Start == 1 && merged.End == 21 && merged.OtherEnd == 21,
            "COPY merges adjacent windows only for display");
        Expect(Find(Lines(40)).Length == 2, "COPY detects disjoint windows in one file");
    }
}
