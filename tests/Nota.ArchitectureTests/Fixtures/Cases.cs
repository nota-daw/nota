// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

static partial class Cases
{
    internal static void Run()
    {
        Dependencies();
        Metrics();
        Copies();
        Policy();
        References();
        FinalMode();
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
