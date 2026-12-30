// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

record Adapter(string Member, string Assembly);

static class DependencyRules
{
    internal static bool Allowed(string project, string target)
    {
        if (target == "Avalonia" || target.StartsWith("Avalonia.", StringComparison.Ordinal))
            return project is not ("Nota.Engine" or "Nota.Application" or "Nota.Presentation" or "Nota.UI.Core");
        if (!target.StartsWith("Nota.", StringComparison.Ordinal)) return true;
        return project switch
        {
            "Nota.UI" => target == "Nota.UI.Core",
            "Nota.App" => target is "Nota.UI" or "Nota.UI.Core" or "Nota.Presentation" or "Nota.Infrastructure" or "Nota.Mcp" or "Nota.Remote"
                or "Nota.Scripting" or "Nota.Application" or "Nota.Engine",
            "Nota.Application" => target is "Nota.Engine" or "Nota.UI.Core",
            "Nota.Scripting" => target is "Nota.Application" or "Nota.Engine" or "Nota.Mcp" or "Nota.UI.Core",
            "Nota.Infrastructure" or "Nota.Presentation" or "Nota.Mcp" or "Nota.Remote" => target is "Nota.Application" or "Nota.Engine" or "Nota.UI.Core",
            _ => false
        };
    }

    internal static IEnumerable<Finding> Symbols(SemanticModel model, Adapter[] adapters)
    {
        var root = model.SyntaxTree.GetRoot();
        foreach (var reference in root.DescendantNodes(n => n is not UsingDirectiveSyntax))
        {
            if (reference is not (SimpleNameSyntax or ImplicitObjectCreationExpressionSyntax)) continue;
            var symbol = model.GetSymbolInfo(reference).Symbol;
            if (symbol is null or INamespaceSymbol) continue;
            var assembly = symbol.ContainingAssembly?.Name;
            if (symbol is IPropertySymbol { Name: "Services" } && symbol.ContainingType.ToDisplayString() == "Nota.App.App")
                assembly = "Nota.App.App.Services";
            else if (assembly is not ("Nota.Infrastructure" or "Nota.Remote" or "Nota.Mcp" or "Nota.Scripting"))
                continue;
            var member = reference.Ancestors().OfType<MemberDeclarationSyntax>().FirstOrDefault();
            if (member == null) continue;
            SyntaxNode declaration = member is BaseFieldDeclarationSyntax field
                ? reference.Ancestors().OfType<VariableDeclaratorSyntax>().FirstOrDefault() ?? field.Declaration.Variables.First()
                : member;
            var owner = Names.Owner(model, declaration);
            if (adapters.Contains(new Adapter(owner, assembly))) continue;
            yield return new("DEP", owner, $"{assembly}:{symbol.OriginalDefinition}", 1, model.SyntaxTree.FilePath,
                Names.Start(reference), Names.End(reference));
        }
    }
}
