// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Nota.SmokeTest;

internal static partial class EngineInteropBoundary
{
    private static readonly Dictionary<string, string[]> ProjectReferences = new(StringComparer.Ordinal)
    {
        ["Nota.Engine"] = [],
        ["Nota.UI.Core"] = [],
        ["Nota.UI"] = ["Nota.UI.Core"],
        ["Nota.Application"] = ["Nota.Engine", "Nota.UI.Core"],
        ["Nota.Presentation"] = ["Nota.Application", "Nota.Engine", "Nota.UI.Core"],
        ["Nota.Infrastructure"] = ["Nota.Application", "Nota.Engine"],
        ["Nota.Mcp"] = ["Nota.Application", "Nota.Engine", "Nota.UI.Core"],
        ["Nota.Remote"] = ["Nota.Application", "Nota.Engine"],
        ["Nota.Scripting"] = ["Nota.Application", "Nota.Engine", "Nota.Mcp"],
        ["Nota.App"] = ["Nota.Application", "Nota.Engine", "Nota.Infrastructure", "Nota.Mcp", "Nota.Presentation", "Nota.Remote", "Nota.Scripting", "Nota.UI", "Nota.UI.Core"],
        ["Nota.ModularUiTest"] = ["Nota.App", "Nota.Application", "Nota.Engine", "Nota.Infrastructure", "Nota.Presentation", "Nota.UI", "Nota.UI.Core"],
        ["Nota.SmokeTest"] = ["Nota.Application", "Nota.Engine", "Nota.Infrastructure", "Nota.Mcp", "Nota.Presentation", "Nota.Remote", "Nota.Scripting", "Nota.UI.Core"],
    };

    private static string? FindRoot()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "Nota.sln")))
            root = root.Parent;
        return root?.FullName;
    }

    private static string ProjectFile(string root, string project)
    {
        string directory = project.EndsWith("Test", StringComparison.Ordinal) ? "tests" : Path.Combine("src", "managed");
        return Path.Combine(root, directory, project, project + ".csproj");
    }

    internal static IEnumerable<(bool Ok, string Label)> CheckSources()
    {
        string? root = FindRoot();
        if (root is null)
        {
            yield return (false, "source boundary checks require the Nota checkout");
            yield break;
        }

        foreach (var (project, expected) in ProjectReferences)
        {
            string path = ProjectFile(root, project);
            string directory = Path.GetDirectoryName(path)!;
            string[] actual = XDocument.Load(path).Descendants("ProjectReference")
                .Select(reference => Path.GetFullPath(((string?)reference.Attribute("Include") ?? "").Replace('\\', '/'), directory))
                .Order(StringComparer.Ordinal)
                .ToArray();
            string[] allowed = expected.Select(name => ProjectFile(root, name)).Order(StringComparer.Ordinal).ToArray();
            yield return (actual.SequenceEqual(allowed, StringComparer.Ordinal),
                $"{project} direct project references ({string.Join(", ", actual.Select(path => Path.GetRelativePath(root, path)))})");
        }

        string managed = Path.Combine(root, "src", "managed");
        string tests = Path.Combine(root, "tests");
        foreach (string retiredPath in new[]
        {
            "Nota.Infrastructure/Interop", "Nota.Infrastructure/EngineAdapter",
            "Nota.Application/Engine/IAudioEngine.cs", "Nota.Application/Engine/EngineContracts.cs",
        })
        {
            string path = Path.Combine(managed, retiredPath);
            yield return (!Directory.Exists(path) && !File.Exists(path), $"{retiredPath} is retired");
        }

        var misplaced = new List<string>();
        var duplicates = new SortedSet<string>(StringComparer.Ordinal);
        var entryPoints = new HashSet<string>(StringComparer.Ordinal);
        var retiredReferences = new List<string>();
        var addressArithmetic = new List<string>();
        var engineUses = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (string directory in new[] { managed, tests })
        foreach (string file in Directory.EnumerateFiles(directory, "*.cs", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(directory, file).Replace('\\', '/');
            if (relative.Contains("/obj/", StringComparison.OrdinalIgnoreCase) ||
                relative.Contains("/bin/", StringComparison.OrdinalIgnoreCase) ||
                relative == "Nota.SmokeTest/EngineInteropBoundary.cs")
                continue;

            string source = File.ReadAllText(file);
            if (RetiredTypes().IsMatch(source))
                retiredReferences.Add(relative);

            bool engineSource = directory == managed && relative.StartsWith("Nota.Engine/", StringComparison.Ordinal);
            if (directory == managed && !engineSource)
            {
                string code = CommentsAndStrings().Replace(source, " ");
                if (SyntheticAddressArithmetic().IsMatch(code))
                    addressArithmetic.Add(relative);
                if (relative != "Nota.App/App.axaml.cs")
                {
                    int engineCount = EngineRoot().Count(code);
                    if (engineCount > 0) engineUses.Add(relative, engineCount);
                }
            }

            var imports = EntryPoint().Matches(source);
            if (imports.Count == 0) continue;
            foreach (Match import in imports)
            {
                string name = import.Groups[1].Value;
                if (!entryPoints.Add(name)) duplicates.Add(name);
            }

            if (!engineSource || !relative.StartsWith("Nota.Engine/Interop/", StringComparison.Ordinal))
                misplaced.Add(relative);
        }

        yield return Describe(misplaced, "engine imports belong to Nota.Engine/Interop", "misplaced engine imports");
        yield return Describe(retiredReferences, "managed production and test sources are free of retired engine symbols", "retired engine symbols");
        yield return Describe(addressArithmetic, "rack address arithmetic belongs to Nota.Engine", "misplaced rack address arithmetic");
        string allowlist = Path.Combine(tests, "Nota.SmokeTest", "EngineDependencyAllowList.txt");
        foreach (var check in CheckEngineRootDependencies(allowlist, engineUses))
            yield return check;
        yield return Describe(duplicates, "each Nota ABI entry point has one managed declaration", "duplicate managed engine imports");
    }

    private static IEnumerable<(bool Ok, string Label)> CheckEngineRootDependencies(string allowlist,
        SortedDictionary<string, int> actual)
    {
        var expected = new SortedDictionary<string, int>(StringComparer.Ordinal);
        foreach (string line in File.ReadLines(allowlist))
        {
            if (string.IsNullOrWhiteSpace(line) || line.StartsWith('#')) continue;
            string[] fields = line.Split(' ', 2);
            if (fields.Length != 2 || !int.TryParse(fields[0], out int count) || count <= 0 ||
                !expected.TryAdd(fields[1], count))
                yield return (false, $"invalid engine root dependency entry: {line}");
        }

        string[] changes = actual.Keys.Concat(expected.Keys).Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .Where(path => expected.GetValueOrDefault(path) != actual.GetValueOrDefault(path))
            .Select(path => $"{path} ({expected.GetValueOrDefault(path)} → {actual.GetValueOrDefault(path)})")
            .ToArray();
        yield return Describe(changes, "engine root dependencies match the named DAW workflows", "engine root dependency changes");
    }

    internal static IEnumerable<(bool Ok, string Label)> CheckAssemblies()
    {
        Assembly engine = typeof(Nota.Engine.Engine).Assembly;
        yield return (!engine.GetCustomAttributes<InternalsVisibleToAttribute>().Any(),
            "Nota.Engine internals are private to the engine assembly");
        yield return (!engine.GetExportedTypes().Any(type => type.Namespace == "Nota.Engine.Interop"),
            "Nota.Engine does not export ABI types");
        var snapshot = engine.GetType("Nota.Engine.Interop.NativeTransportSnapshot");
        yield return (snapshot is not null && Marshal.SizeOf(snapshot) == 64,
            "transport snapshot native layout is 64 bytes");

        string[] additionalOutputs = ["Nota.UI", "Nota.App", "Nota.ModularUiTest"];
        foreach (string name in ProjectReferences.Keys.Except(additionalOutputs))
        {
            // These projects are part of the smoke harness's own dependency closure.
            foreach (var check in CheckAssembly(Path.Combine(AppContext.BaseDirectory, name + ".dll")))
                yield return check;
        }

        string? root = FindRoot();
        if (root is null) yield break;

        // A solution build also emits the desktop and both other harnesses. Read
        // their metadata without loading Avalonia or taking a test dependency on the app.
        string? configuration = typeof(EngineInteropBoundary).Assembly
            .GetCustomAttribute<AssemblyConfigurationAttribute>()?.Configuration;
        if (configuration is null) yield break;
        foreach (string name in additionalOutputs)
        {
            string path = Path.Combine(Path.GetDirectoryName(ProjectFile(root, name))!, "bin", configuration, "net10.0", name + ".dll");
            if (!File.Exists(path)) continue;
            foreach (var check in CheckAssembly(path))
                yield return check;
        }
    }

    private static IEnumerable<(bool Ok, string Label)> CheckAssembly(string path)
    {
        string name = Path.GetFileNameWithoutExtension(path);
        using var stream = File.OpenRead(path);
        using var pe = new PEReader(stream);
        MetadataReader metadata = pe.GetMetadataReader();

        string[] forbidden = metadata.AssemblyReferences
            .Select(handle => metadata.GetString(metadata.GetAssemblyReference(handle).Name))
            .Where(reference => reference.StartsWith("Nota.", StringComparison.Ordinal) &&
                !ProjectReferences[name].Contains(reference, StringComparer.Ordinal))
            .ToArray();
        yield return Describe(forbidden, $"{name} emitted assembly follows the managed dependency graph",
            $"{name} emitted assembly adds dependencies");

        string[] retired = metadata.TypeDefinitions.Select(handle =>
            {
                var type = metadata.GetTypeDefinition(handle);
                return metadata.GetString(type.Namespace) + "." + metadata.GetString(type.Name);
            })
            .Concat(metadata.TypeReferences.Select(handle =>
            {
                var type = metadata.GetTypeReference(handle);
                return metadata.GetString(type.Namespace) + "." + metadata.GetString(type.Name);
            }))
            .Where(type => RetiredTypes().IsMatch(type) || RetiredContractTypes().IsMatch(type))
            .Distinct(StringComparer.Ordinal).ToArray();
        yield return Describe(retired, $"{name} emitted assembly is free of retired engine symbols",
            $"{name} emitted assembly contains retired engine symbols");

        if (name == "Nota.Engine") yield break;
        string[] imports = metadata.MethodDefinitions.Select(metadata.GetMethodDefinition)
            .Where(method => (method.Attributes & MethodAttributes.PinvokeImpl) != 0)
            .Select(method => metadata.GetString(method.GetImport().Name))
            .Where(entryPoint => entryPoint.StartsWith("nota_", StringComparison.Ordinal))
            .ToArray();
        yield return Describe(imports, $"{name} leaves engine ABI imports to Nota.Engine", $"{name} imports engine ABI symbols");
    }

    private static (bool Ok, string Label) Describe(IEnumerable<string> problems, string success, string failure)
    {
        string details = string.Join(", ", problems);
        return details.Length == 0 ? (true, success) : (false, $"{failure}: {details}");
    }

    [GeneratedRegex("EntryPoint\\s*=\\s*\"(nota_\\w+)\"")]
    private static partial Regex EntryPoint();

    [GeneratedRegex("""
        \b(?:IAudioEngine|NotaEngine|NotaEngineException|EngineAdapter|IAudioImport|IAuditionRig
        |CardSizeEngineProxy|RackEngineProxies|RackChainEngineProxy|RackChainDeviceEngineProxy
        |NestedRackEngineProxy|DispatchProxy|EngineTools|NativeEncoder|NotaTransportSnapshot
        |NotaArticulationEntry|NotaArticulationAction|NotaNote|NotaExprPoint|NotaTrackInfo|NotaClipInfo
        |NotaAudioClipInfo|NotaTakeInfo|NotaSampleInfo|NotaSamplerInfo|NotaMosaicStatus|NotaSessionAudioSlot
        |NotaSessionClipProps|NotaSlotTakeLength|NotaSlotLandingRule|NotaSceneProps|NotaStreamingStats
        |NotaHybridBufferStats|NotaMeter|TrackMeterReading|RackMacroMapping|MidiEditorData|StereoMeasure)\b
        """, RegexOptions.IgnorePatternWhitespace)]
    private static partial Regex RetiredTypes();

    [GeneratedRegex("""
        ^Nota\.Application\.(?:AutomationPoint|AutomationTarget|AutomationLaneInfo|ClipAdsr
        |PanLaw|PresetSurface|PresetTag|PluginLoadState|TrackMidiInput|MidiInputList|MidiInputRoute
        |ExternalMidiDestination|MixTarget|MainOutputResult)$
        """, RegexOptions.IgnorePatternWhitespace)]
    private static partial Regex RetiredContractTypes();

    [GeneratedRegex(@"\b(?:NestedRackBase|MidiRackBase|MidiDeviceBase)\s*-")]
    private static partial Regex SyntheticAddressArithmetic();

    // Qualified references and aliases, plus the unqualified type in declarations, generic
    // arguments, constructor calls and type tests. Engine is also a property name in DAW code.
    [GeneratedRegex("""
        \bNota\s*\.\s*Engine\s*\.\s*Engine\b
        | (?<![.\w])Engine\b(?=
            \??\s+[a-zA-Z_]\w*\s*(?:[,;)=:{]|=>)
            | \??\s*[>\[]
            | \s*\.\s*(?:Version|DataDirectory|SetDataDirectory|SetSamplePathRoot)\b)
        | \b(?:new|typeof)\s*\(?\s*Engine\b
        """, RegexOptions.IgnorePatternWhitespace)]
    private static partial Regex EngineRoot();

    [GeneratedRegex("""//[^\r\n]*|/\*[\s\S]*?\*/|"{3,}[\s\S]*?"{3,}|@"(?:""|[^"])*"|"(?:\\.|[^"\\\r\n])*"|'(?:\\.|[^'\\\r\n])*'""")]
    private static partial Regex CommentsAndStrings();
}
