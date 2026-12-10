// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace Nota.SmokeTest;

internal static partial class EngineInteropBoundary
{
    // These are the remaining legacy import sites after the first engine slice.
    // Remove entries and lower limits when migrating bindings into Nota.Engine.
    private static readonly IReadOnlyDictionary<string, int> LegacyImportLimits = new Dictionary<string, int>
    {
        ["NativeMethods.Audio.cs"] = 80,
        ["NativeMethods.Audition.cs"] = 27,
        ["NativeMethods.Automation.cs"] = 32,
        ["NativeMethods.Devices.cs"] = 158,
        ["NativeMethods.Encode.cs"] = 5,
        ["NativeMethods.Gamepad.cs"] = 7,
        ["NativeMethods.Import.cs"] = 12,
        ["NativeMethods.MidiRack.cs"] = 74,
        ["NativeMethods.Modulation.cs"] = 40,
        ["NativeMethods.PluginHost.cs"] = 29,
        ["NativeMethods.Presets.cs"] = 5,
        ["NativeMethods.Rack.cs"] = 121,
        ["NativeMethods.RackDev.cs"] = 84,
        ["NativeMethods.Session.cs"] = 69,
        ["NativeMethods.Takes.cs"] = 12,
        ["NativeMethods.Tracks.cs"] = 288,
        ["NativeMethods.cs"] = 119,
        ["NotaEngine.Tempo.cs"] = 8,
    };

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

            if (relative.StartsWith("Nota.Engine/Interop/", StringComparison.Ordinal)) continue;
            string fileName = Path.GetFileName(file);
            if (relative != $"Nota.Infrastructure/Interop/{fileName}" ||
                !LegacyImportLimits.TryGetValue(fileName, out int limit) || imports.Count > limit)
                misplaced.Add(relative);
        }

        yield return (misplaced.Count == 0, misplaced.Count == 0
            ? "engine imports use Nota.Engine or existing migration sites"
            : $"engine imports outside the migration boundary: {string.Join(", ", misplaced)}");
        yield return (duplicates.Count == 0, duplicates.Count == 0
            ? "each Nota ABI entry point has one managed declaration"
            : $"duplicate managed engine imports: {string.Join(", ", duplicates)}");
    }

    internal static bool LegacyNoteLayoutMatches()
    {
        var application = typeof(Nota.Application.NotaNote);
        var wire = typeof(Nota.Engine.Engine).Assembly.GetType("Nota.Engine.Interop.NativeMidiNote", throwOnError: true)!;
        if (Marshal.SizeOf(application) != Marshal.SizeOf(wire)) return false;

        // The compatibility adapter transfers the original note buffer without allocating.
        return application.GetFields().All(field =>
        {
            string wireName = field.Name == nameof(Nota.Application.NotaNote.ExprId) ? "ExpressionId" : field.Name;
            return wire.GetField(wireName)?.FieldType == field.FieldType &&
                Marshal.OffsetOf(application, field.Name) == Marshal.OffsetOf(wire, wireName);
        });
    }

    [GeneratedRegex("EntryPoint\\s*=\\s*\"(nota_\\w+)\"")]
    private static partial Regex EntryPoint();
}
