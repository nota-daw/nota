// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Diagnostics;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

static class CompilerInputs
{
    internal static string Run(string command, params string[] args)
    {
        var start = new ProcessStartInfo(command) { RedirectStandardOutput = true, UseShellExecute = false };
        foreach (var arg in args) start.ArgumentList.Add(arg);
        using var process = Process.Start(start) ?? throw new IOException(command);
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0) throw new InvalidOperationException($"{command} failed: {output}");
        return output.TrimEnd();
    }

    internal static void Capture(string output, bool offline = false)
    {
        if (Directory.Exists(output) || File.Exists(output)) throw new IOException("Capture requires a fresh directory.");
        var target = Path.Combine(AppContext.BaseDirectory, "CompilerInputs.targets");
        if (!File.Exists(target)) throw new FileNotFoundException(target);
        var arguments = new List<string>
        {
            "build", "src/managed/Nota.App", "-c", "Release", "--artifacts-path", Path.Combine(output, "build"),
            $"-p:CustomAfterMicrosoftCommonTargets={target}", $"-p:NotaCapture={output}"
        };
        if (offline)
        {
            // Use the packages cached by the preceding solution build. Missing packages fail locally.
            arguments.Add("--source");
            arguments.Add(Directory.CreateDirectory(Path.Combine(output, "offline-feed")).FullName);
        }
        Run("dotnet", arguments.ToArray());
    }

    internal static IEnumerable<Finding> Read(string directory, string project, List<SemanticModel> models, string sdk)
    {
        string folder = Path.Combine(directory, project);
        string source = Path.GetFullPath(Path.Combine("src/managed", project));
        string projectFile = $"src/managed/{project}/{project}.csproj";
        string[] output = File.ReadAllLines(Path.Combine(folder, "output.txt"));
        if (output.Length != 2 || output[1] != sdk) throw new InvalidDataException($"SDK mismatch for {project}");
        using var stream = File.OpenRead(output[0]);
        using var pe = new PEReader(stream);
        var metadata = pe.GetMetadataReader();
        if (metadata.GetString(metadata.GetAssemblyDefinition().Name) != project) throw new InvalidDataException(project);
        foreach (var reference in metadata.AssemblyReferences)
        {
            var name = metadata.GetString(metadata.GetAssemblyReference(reference).Name);
            if (!DependencyRules.Allowed(project, name))
                yield return new("DEP", project, "assembly:" + name, 1, projectFile, 1, 1);
        }
        foreach (var reference in File.ReadLines(Path.Combine(folder, "projects.txt")))
        {
            var name = Path.GetFileNameWithoutExtension(reference);
            if (!DependencyRules.Allowed(project, name))
                yield return new("DEP", project, "project:" + name, 1, projectFile, 1, 1);
        }
        var args = CSharpCommandLineParser.Default.Parse(File.ReadLines(Path.Combine(folder, "args.txt")), source, null);
        if (args.Errors.Any(e => e.Severity == DiagnosticSeverity.Error) || !args.ParseOptions.PreprocessorSymbolNames.Contains("RELEASE"))
            throw new InvalidDataException($"Invalid Release arguments for {project}: {string.Join(", ", args.Errors)}");
        if (project is "Nota.Engine" or "Nota.Application" or "Nota.Presentation" or "Nota.UI.Core")
        {
            foreach (var reference in args.MetadataReferences)
            {
                var name = Path.GetFileNameWithoutExtension(reference.Reference);
                if (!DependencyRules.Allowed(project, name))
                    yield return new("DEP", project, "reference:" + name, 1, projectFile, 1, 1);
            }
        }
        if (project is not ("Nota.App" or "Nota.Presentation" or "Nota.UI")) yield break;
        var paths = args.SourceFiles.Select(f => f.Path)
            .Concat(Directory.GetFiles(Path.Combine(folder, "generated"), "*.cs", SearchOption.AllDirectories));
        var trees = paths.Select(path => CSharpSyntaxTree.ParseText(File.ReadAllText(path).ReplaceLineEndings("\n"),
            args.ParseOptions, Path.GetRelativePath(Environment.CurrentDirectory, path).Replace('\\', '/'))).ToArray();
        var references = args.MetadataReferences.Select(r =>
            MetadataReference.CreateFromFile(Path.GetFullPath(r.Reference, source), r.Properties));
        var compilation = CSharpCompilation.Create(project, trees, references, args.CompilationOptions);
        var errors = compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).Take(10).ToList();
        if (errors.Count > 0) throw new InvalidDataException(string.Join("\n", errors));
        var measured = trees.Where(t => t.FilePath.StartsWith($"src/managed/{project}/", StringComparison.Ordinal))
            .OrderBy(t => t.FilePath, StringComparer.Ordinal).Select(t => compilation.GetSemanticModel(t)).ToList();
        if (measured.Count == 0) throw new InvalidDataException($"No measured sources for {project}");
        models.AddRange(measured);
    }
}
