// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

static class TypeMetrics
{
    internal static IEnumerable<Finding> Measure(IEnumerable<SemanticModel> models)
    {
        var parts = new List<Finding>();
        foreach (var model in models)
        {
            string path = model.SyntaxTree.FilePath;
            foreach (var type in model.SyntaxTree.GetRoot().DescendantNodes().OfType<TypeDeclarationSyntax>())
            {
                var lines = type.DescendantTokens(n => n == type || n is not (BaseTypeDeclarationSyntax or DelegateDeclarationSyntax))
                    .Select(t => t.GetLocation().GetLineSpan().StartLinePosition.Line).Distinct().Count();
                parts.Add(new("SIZE", Names.Owner(model, type), "", lines, path, Names.Start(type), Names.End(type)));
                foreach (var member in type.Members.Where(m => m is BaseMethodDeclarationSyntax or BasePropertyDeclarationSyntax))
                {
                    var branches = member.DescendantNodes().Where(IsDecision).ToList();
                    if (branches.Count < 20) continue;
                    var detail = branches.GroupBy(b => b.Kind()).OrderByDescending(g => g.Count()).ThenBy(g => g.Key)
                        .Select(g => $"{g.Key}={g.Count()}");
                    yield return new("FLOW", Names.Owner(model, member), "", 1 + branches.Count,
                        path, Names.Start(member), Names.End(member), string.Join(", ", detail));
                }
            }
        }
        foreach (var group in parts.GroupBy(f => f.Owner))
        {
            int total = group.Sum(f => f.Value);
            if (total <= 500) continue;
            var detail = group.Select(f => $"{f.Path}:{f.Line}-{f.End} ({f.Value})");
            yield return group.First() with
            {
                Value = total,
                Detail = string.Join(", ", detail),
                SourcePaths = group.Select(f => f.Path).Distinct().Order(StringComparer.Ordinal).ToArray()
            };
        }
    }

    static bool IsDecision(SyntaxNode node) => node.Kind() is
        SyntaxKind.IfStatement or SyntaxKind.ForStatement or SyntaxKind.ForEachStatement or
        SyntaxKind.ForEachVariableStatement or SyntaxKind.WhileStatement or SyntaxKind.DoStatement or
        SyntaxKind.CatchClause or SyntaxKind.CaseSwitchLabel or SyntaxKind.CasePatternSwitchLabel or
        SyntaxKind.SwitchExpressionArm or SyntaxKind.ConditionalExpression or
        SyntaxKind.LogicalAndExpression or SyntaxKind.LogicalOrExpression;
}
