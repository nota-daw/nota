// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

static partial class Cases
{
    static void Metrics()
    {
        string Part(string name, int lines, string prefix) =>
            $"partial class {name} {{\n" + string.Concat(Enumerable.Range(0, lines - 2)
                .Select(i => $"int {prefix}{i};\n")) + "}";
        string Branches(int count) => string.Concat(Enumerable.Repeat("if (true) {} ", count));
        var compilation = Compile(Part("Panel", 260, "a"), Part("Panel", 260, "b"),
            Part("Panel<T>", 500, "c"), "class Parent {\n" + Part("Child", 501, "d") + "\n}",
            $$"""
            class Logic {
                void Low() { {{Branches(19)}} }
                int High { get { {{Branches(18)}} void Local() { if (true) {} }
                    System.Action action = () => { if (true) {} }; return 0; } }
            }
            """);
        var findings = TypeMetrics.Measure(compilation.SyntaxTrees.Select(t => compilation.GetSemanticModel(t))).ToArray();
        Expect(findings.Count(f => f.Rule == "SIZE") == 2 &&
            findings.Any(f => f.Owner == "Panel" && f.Value == 520 && f.Line == 1 && f.Path == "Part0.cs") &&
            findings.Any(f => f.Owner == "Parent.Child" && f.Value == 501 && f.Line == 2),
            "SIZE combines partials and separates generic and nested types at 500/501");
        var flow = findings.Single(f => f.Rule == "FLOW");
        Expect(flow.Owner == "Logic.High" && flow.Line == 3 && flow.Value == 21,
            "FLOW includes accessors, lambdas and local functions at 20/21");
    }
}
