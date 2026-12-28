// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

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
        var panel = findings.Single(f => f.Owner == "Panel");
        var files = compilation.SyntaxTrees.ToDictionary(t => t.FilePath, t => t.ToString());
        string Hash() => BaselinePolicy.SourceHash([panel], path => files[path]);
        var waiver = new ExceptionEntry("SIZE", panel.Key, 520, "pending extraction", "#1247", "reviewer",
            DateOnly.MaxValue, Hash());
        files["Part2.cs"] += " // unrelated generic type";
        Expect(waiver.Covers(panel, Hash()), "SIZE excludes unrelated files from the exception hash");
        files["Part1.cs"] = files["Part1.cs"].Replace("int b0;", "int changed;");
        Expect(!waiver.Covers(panel, Hash()), "SIZE invalidates an exception after editing another partial");
        var flow = findings.Single(f => f.Rule == "FLOW");
        Expect(flow.Owner == "Logic.High" && flow.Line == 3 && flow.Value == 21,
            "FLOW includes accessors, lambdas and local functions at 20/21");
    }
}
