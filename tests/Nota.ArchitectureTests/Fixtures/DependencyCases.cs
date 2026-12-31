// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

static partial class Cases
{
    static void Dependencies()
    {
        var library = Compile("namespace Infra { public class Service {} }").WithAssemblyName("Nota.Infrastructure");
        var source = """
            using Alias = Infra.Service;
            using static Nota.App.App;
            namespace Nota.App;
            class App { public static object Services => new(); }
            class Panel {
                Alias A() => new();
                Infra.Service B() => new();
                object C() => Services;
                Alias _service;
                void Reset() => _service = new();
            }
            """;
        var app = Compile().AddReferences(library.ToMetadataReference())
            .AddSyntaxTrees(CSharpSyntaxTree.ParseText(source, path: "Panel.cs"));
        var findings = DependencyRules.Symbols(app.GetSemanticModel(app.SyntaxTrees.Single()), []).ToArray();
        foreach (var (member, line) in new[] { ("A", 6), ("B", 7), ("C", 8) })
            Expect(findings.Any(f => f.Owner.EndsWith($"Panel.{member}()") && f.Line == line && f.Rule == "DEP"),
                $"DEP resolves Panel.{member} at line {line}");
        Expect(findings.SingleOrDefault(f => f.Owner == "Nota.App.Panel.Reset()") is
            { Rule: "DEP", Line: 10 } constructor && constructor.Target.StartsWith("Nota.Infrastructure:"),
            "DEP detects a target-typed constructor assigned to a field declared elsewhere");
        var allowed = new Adapter("Nota.App.Panel.A()", "Nota.Infrastructure");
        Expect(!DependencyRules.Symbols(app.GetSemanticModel(app.SyntaxTrees.Single()), [allowed])
            .Any(f => f.Owner == allowed.Member), "DEP allows only registered composition");
        Expect(DependencyRules.Allowed("Nota.Application", "Nota.Engine") &&
            !DependencyRules.Allowed("Nota.Engine", "Nota.Application") &&
            !DependencyRules.Allowed("Nota.Engine", "Avalonia.Base"),
            "DEP keeps the standalone engine independent");
        Expect(DependencyRules.Allowed("Nota.App", "Nota.UI") && DependencyRules.Allowed("Nota.UI", "Avalonia.Base") &&
            !DependencyRules.Allowed("Nota.UI", "Nota.Application") && !DependencyRules.Allowed("Nota.UI", "Nota.Engine") &&
            !DependencyRules.Allowed("Nota.UI.Core", "Avalonia.Base") && !DependencyRules.Allowed("Nota.Presentation", "Nota.UI"),
            "The shared library knows nothing of Nota");
        Expect(!DependencyRules.Allowed("Nota.Application", "Nota.Infrastructure"),
            "DEP rejects even an unused project reference");
    }
}
