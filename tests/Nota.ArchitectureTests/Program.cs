// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

switch (args)
{
    case ["--self-test"]:
        return CheckCompiler();
    case ["--check"]:
        // Package 002 supplies the evaluated compiler inputs and the rule engine.
        Console.Error.WriteLine("Architecture checks unavailable: no policy or compiler input loader installed.");
        return 1;
    default:
        Console.Error.WriteLine("Usage: Nota.ArchitectureTests --self-test | --check");
        return 2;
}

// Verify SDK assembly loading and semantic identity before any repository rules run.
static int CheckCompiler()
{
    var parts = new[]
    {
        CSharpSyntaxTree.ParseText("partial class Panel { int Count; }", path: "Panel.State.cs"),
        CSharpSyntaxTree.ParseText("partial class Panel { int Read() => Count; }", path: "Panel.Read.cs")
    };
    var compilation = CSharpCompilation.Create("Fixture", parts,
        [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)],
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
    var errors = compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToArray();
    var panel = compilation.GetTypeByMetadataName("Panel");
    if (errors.Length != 0 || panel?.DeclaringSyntaxReferences.Length != 2)
    {
        foreach (var error in errors) Console.Error.WriteLine(error);
        Console.Error.WriteLine("[FAIL] SDK compiler did not resolve both partial declarations.");
        return 1;
    }

    Console.WriteLine($"[PASS] SDK compiler {typeof(CSharpCompilation).Assembly.GetName().Version} resolved two parts of Panel.");
    return 0;
}
