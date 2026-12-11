// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace Nota.SmokeTest;

internal static partial class EngineInteropBoundary
{
    internal static IEnumerable<(bool Ok, string Label)> CheckSources()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "Nota.sln"))) root = root.Parent;
        if (root is null) yield break;

        string managed = Path.Combine(root.FullName, "src", "managed");
        var misplaced = new List<string>();
        var duplicates = new SortedSet<string>(StringComparer.Ordinal);
        var entryPoints = new HashSet<string>(StringComparer.Ordinal);
        var retiredReferences = new List<string>();
        var remoteFacadeReferences = new List<string>();
        foreach (string file in Directory.EnumerateFiles(managed, "*.cs", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(managed, file).Replace('\\', '/');
            if (relative.Contains("/obj/", StringComparison.OrdinalIgnoreCase) ||
                relative.Contains("/bin/", StringComparison.OrdinalIgnoreCase))
                continue;

            string source = File.ReadAllText(file);
            if (RetiredTypes().IsMatch(source))
                retiredReferences.Add(relative);
            if (relative.StartsWith("Nota.Remote/", StringComparison.Ordinal) && EngineFacade().IsMatch(source))
                remoteFacadeReferences.Add(relative);

            var imports = EntryPoint().Matches(source);
            if (imports.Count == 0) continue;
            foreach (Match import in imports)
            {
                string name = import.Groups[1].Value;
                if (!entryPoints.Add(name)) duplicates.Add(name);
            }

            if (!relative.StartsWith("Nota.Engine/Interop/", StringComparison.Ordinal))
                misplaced.Add(relative);
        }

        yield return (misplaced.Count == 0, misplaced.Count == 0
            ? "engine imports belong to Nota.Engine"
            : $"engine imports outside the migration boundary: {string.Join(", ", misplaced)}");
        yield return (!Directory.Exists(Path.Combine(managed, "Nota.Infrastructure", "Interop")),
            "legacy Infrastructure/Interop directory is retired");
        yield return (retiredReferences.Count == 0, retiredReferences.Count == 0
            ? "retired media and Modular adapters have no production references"
            : $"retired adapter references: {string.Join(", ", retiredReferences)}");
        yield return (remoteFacadeReferences.Count == 0, remoteFacadeReferences.Count == 0
            ? "Nota.Remote uses the public engine API"
            : $"engine facade in Nota.Remote: {string.Join(", ", remoteFacadeReferences)}");
        yield return (duplicates.Count == 0, duplicates.Count == 0
            ? "each Nota ABI entry point has one managed declaration"
            : $"duplicate managed engine imports: {string.Join(", ", duplicates)}");
    }

    internal static IEnumerable<(bool Ok, string Label)> CheckAssemblies()
    {
        Assembly engine = typeof(Nota.Engine.Engine).Assembly;
        yield return (!engine.GetCustomAttributes<InternalsVisibleToAttribute>().Any(),
            "Nota.Engine internals are private to the engine assembly");
        yield return (!engine.GetExportedTypes().Any(type => type.Namespace == "Nota.Engine.Interop"),
            "Nota.Engine does not export ABI types");
    }

    [GeneratedRegex("EntryPoint\\s*=\\s*\"(nota_\\w+)\"")]
    private static partial Regex EntryPoint();

    [GeneratedRegex(@"\b(?:IAudioImport|IAuditionRig|CardSizeEngineProxy|NativeEncoder)\b")]
    private static partial Regex RetiredTypes();

    [GeneratedRegex(@"\b(?:IAudioEngine|NotaEngine)\b")]
    private static partial Regex EngineFacade();
}
