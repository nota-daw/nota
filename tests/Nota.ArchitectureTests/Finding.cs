// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

record Finding(string Rule, string Owner, string Target, int Value, string Path, int Line, int End,
    string Detail = "")
{
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string[]? SourcePaths { get; init; }
    public string Key => $"{Rule}|{Owner}|{Target}";
}

static class Names
{
    internal static int Start(SyntaxNode node) => node.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
    internal static int End(SyntaxNode node) => node.GetLocation().GetLineSpan().EndLinePosition.Line + 1;

    internal static string Owner(SemanticModel model, SyntaxNode node)
    {
        var symbol = model.GetDeclaredSymbol(node) ?? throw new InvalidDataException($"Unresolved {node.GetLocation()}");
        var type = symbol as INamedTypeSymbol ?? symbol.ContainingType;
        for (; type != null; type = type.ContainingType)
            if (type.IsFileLocal) return $"{model.SyntaxTree.FilePath}:{symbol}";
        return symbol.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat);
    }
}
