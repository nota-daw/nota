// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Reflection;
using System.Runtime.InteropServices;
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
        foreach (string file in Directory.EnumerateFiles(managed, "*.cs", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(managed, file).Replace('\\', '/');
            if (relative.Contains("/obj/", StringComparison.OrdinalIgnoreCase) ||
                relative.Contains("/bin/", StringComparison.OrdinalIgnoreCase))
                continue;

            var imports = EntryPoint().Matches(File.ReadAllText(file));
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
        yield return (duplicates.Count == 0, duplicates.Count == 0
            ? "each Nota ABI entry point has one managed declaration"
            : $"duplicate managed engine imports: {string.Join(", ", duplicates)}");
    }

    internal static IEnumerable<(bool Ok, string Label)> CheckWireLayouts()
    {
        Assembly application = typeof(Nota.Application.NotaNote).Assembly;
        Assembly engine = typeof(Nota.Engine.Engine).Assembly;
        foreach (Type wire in engine.GetTypes().Where(type => type.Namespace == "Nota.Engine.Interop" &&
            type.IsValueType && type.Name.StartsWith("Native", StringComparison.Ordinal)))
        {
            string name = wire.Name["Native".Length..];
            Type? legacy = name switch
            {
                "MidiNote" => typeof(Nota.Application.NotaNote),
                "TrackMeter" => typeof(Nota.Application.TrackMeterReading),
                "StereoMeter" => typeof(Nota.Application.NotaMeter),
                _ => application.GetType($"Nota.Application.{name}") ?? application.GetType($"Nota.Application.Nota{name}"),
            };
            if (legacy is not null)
                yield return (MatchesLayout(legacy, wire), $"{legacy.Name} matches the engine wire layout");
        }
    }

    private static bool MatchesLayout(Type legacy, Type wire)
    {
        const BindingFlags fields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        if (Marshal.SizeOf(legacy) != Marshal.SizeOf(wire)) return false;
        var legacyFields = legacy.GetFields(fields).OrderBy(field => Marshal.OffsetOf(legacy, field.Name)).ToArray();
        var wireFields = wire.GetFields(fields).OrderBy(field => Marshal.OffsetOf(wire, field.Name)).ToArray();
        if (legacyFields.Length != wireFields.Length) return false;

        return legacyFields.Zip(wireFields).All(pair =>
        {
            var (original, target) = pair;
            if (Marshal.OffsetOf(legacy, original.Name) != Marshal.OffsetOf(wire, target.Name)) return false;
            Type left = original.FieldType.IsEnum ? Enum.GetUnderlyingType(original.FieldType) : original.FieldType;
            Type right = target.FieldType.IsEnum ? Enum.GetUnderlyingType(target.FieldType) : target.FieldType;
            return left == right || (!left.IsPrimitive && !right.IsPrimitive && MatchesLayout(left, right));
        });
    }

    [GeneratedRegex("EntryPoint\\s*=\\s*\"(nota_\\w+)\"")]
    private static partial Regex EntryPoint();
}
