// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

static partial class Cases
{
    internal static void Run()
    {
        Dependencies();
        Metrics();
        ChangedFiles();
        Copies();
        Policy();
        References();
        FinalMode();
    }

    static void ChangedFiles()
    {
        const string app = "src/managed/Nota.App/";
        var selected = ChangeScope.PathsFrom($"{app}Part1.cs\0{app}a b.axaml\0README.md\0", $"New.csproj\0{app}Part1.cs\0");
        var paths = selected.Select(p => p.Replace(app, "")).ToHashSet();
        Expect(paths.SetEquals(["Part1.cs", "a b.axaml", "New.csproj"]), "Include new and edited managed paths once");
        string fields = string.Join("\n", Enumerable.Range(0, 501).Select(i => $"int f{i};"));
        var compilation = Compile($"partial class C {{ {fields} }}", "partial class C { int extra; }",
            $"class Untouched {{ {fields} }}");
        var models = compilation.SyntaxTrees.Select(t => compilation.GetSemanticModel(t)).ToArray();
        var size = TypeMetrics.Measure(models, paths).Single();
        Expect(size.Path == "Part1.cs" && size.Value == 502, "Measure the whole affected partial type at the edited file");
        Expect(!CopyRule.Measure(models, paths).Any() && CopyRule.Measure(models, ["Part0.cs"]).All(f => f.Path == "Part0.cs")
            && CopyRule.Measure(models, ["Part0.cs"]).Any(), "Compare with unchanged sources and report only edited copies");
        var snapshot = new Snapshot(1, "Enforce", new() { [size.Key] = size.Value, ["unrelated"] = 20 });
        var scoped = ChangeScope.Restrict(snapshot, [size.Key]);
        Expect(BaselinePolicy.Validate(new("test", 1, [size]), snapshot, scoped, [], false).Length == 0,
            "Ignore unrelated ceilings in a partial report");
    }

    static void Expect(bool condition, string description)
    {
        if (!condition) throw new InvalidOperationException(description);
        Console.WriteLine("[PASS] " + description);
    }

    static CSharpCompilation Compile(params string[] sources)
    {
        var trees = sources.Select((s, i) => CSharpSyntaxTree.ParseText(s, path: $"Part{i}.cs"));
        var compilation = CSharpCompilation.Create("Nota.App", trees,
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        var errors = compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error);
        if (errors.Any()) throw new InvalidOperationException(string.Join("\n", errors));
        return compilation;
    }
}
