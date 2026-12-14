// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Text.Json;

try
{
    switch (args)
    {
        case ["--self-test"]:
            Cases.Run();
            return 0;
        case ["--capture", var folder]:
            CompilerInputs.Capture(Path.GetFullPath(folder));
            return 0;
        case ["--measure", var inputs]:
            Console.WriteLine(JsonSerializer.Serialize(Measure(inputs, false)));
            return 0;
        case ["--bootstrap", var revision]:
            RequireCleanBase(revision);
            var capture = Directory.CreateTempSubdirectory("nota-bootstrap-");
            try
            {
                var directory = Path.Combine(capture.FullName, "inputs");
                CompilerInputs.Capture(directory);
                var measured = Measure(directory, false, bootstrap: true);
                RequireCleanBase(revision);
                Console.WriteLine(JsonSerializer.Serialize(new { Revision = revision, Report = measured }));
                return 0;
            }
            finally { capture.Delete(true); }
        case ["--check"] or ["--check", "--final"] or ["--check", "--base", _] or ["--check", "--base", _, "--final"]:
            bool final = args[^1] == "--final";
            string reference = args.Length >= 3 ? args[2] : "HEAD";
            var commit = CompilerInputs.Run("git", "rev-parse", "--verify", "--end-of-options", reference + "^{commit}");
            var temp = Directory.CreateTempSubdirectory("nota-architecture-");
            try
            {
                CompilerInputs.Capture(Path.Combine(temp.FullName, "inputs"), offline: true);
                var report = Measure(Path.Combine(temp.FullName, "inputs"), final, commit);
                return BaselinePolicy.Check(report, final, commit);
            }
            finally { temp.Delete(true); }
        default:
            Console.Error.WriteLine("Usage: --self-test | --capture DIR | --measure DIR | --bootstrap SHA | --check [--base REF] [--final]");
            return 2;
    }
}
catch (Exception error)
{
    Console.Error.WriteLine(error.Message);
    return 1;
}

static void RequireCleanBase(string revision)
{
    if (CompilerInputs.Run("git", "rev-parse", "HEAD") != revision ||
        CompilerInputs.Run("git", "status", "--porcelain", "--untracked-files=all").Length != 0 ||
        File.Exists("tests/Nota.ArchitectureTests/Baseline.json"))
        throw new InvalidDataException("Bootstrap requires a clean checkout of the pinned revision before policy activation.");
}

static Report Measure(string inputs, bool final, string? commit = null, bool bootstrap = false)
{
    const string home = "tests/Nota.ArchitectureTests";
    var files = CompilerInputs.Run("git", "ls-files", "-z", "--", "src/managed/Nota.App", "src/managed/Nota.Presentation")
        .Split('\0').Where(p => p.EndsWith(".cs") || p.EndsWith(".axaml")).ToArray();
    var seed = File.ReadLines("specs/128-avalonia-ui-refactor/inventory.tsv").Skip(1).Select(s => s.Split('\t')[1]);
    var registry = bootstrap ? AppContext.BaseDirectory : home;
    var reviews = Directory.GetFiles(Path.Combine(registry, "Inventory"), "*.tsv").Order(StringComparer.Ordinal)
        .SelectMany(p => InventoryCheck.Read(File.ReadAllText(p))).ToArray();
    var prior = new List<Review>();
    if (commit != null)
    {
        var paths = CompilerInputs.Run("git", "ls-tree", "-r", "--name-only", commit, "--", home + "/Inventory");
        foreach (string path in paths.Split('\n').Select(s => s.TrimEnd('\r')).Where(s => s.EndsWith(".tsv")))
            prior.AddRange(InventoryCheck.Read(CompilerInputs.Run("git", "show", commit + ":" + path)));
        if (prior.Count == 0) throw new InvalidDataException("Missing reference inventory");
    }
    var errors = InventoryCheck.Errors(reviews, files, seed, final, prior).ToArray();
    if (errors.Length > 0) throw new InvalidDataException(string.Join("\n", errors));
    string sdk = CompilerInputs.Run("dotnet", "--version");
    var models = new List<Microsoft.CodeAnalysis.SemanticModel>();
    var findings = new List<Finding>();
    foreach (string name in new[] { "Engine", "Application", "Presentation", "Infrastructure", "Remote", "Mcp", "Scripting", "App" })
        findings.AddRange(CompilerInputs.Read(inputs, "Nota." + name, models, sdk));
    var sources = models.Select(m => m.SyntaxTree.FilePath).ToHashSet(StringComparer.Ordinal);
    var missing = files.Where(p => p.EndsWith(".cs", StringComparison.Ordinal) && !sources.Contains(p)).ToArray();
    if (missing.Length > 0) throw new InvalidDataException("Missing compiler sources: " + string.Join(", ", missing));
    var adapters = JsonSerializer.Deserialize<Adapter[]>(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "AllowedAdapters.json")))!;
    foreach (var model in models.Where(m => m.Compilation.AssemblyName == "Nota.App"))
        findings.AddRange(DependencyRules.Symbols(model, adapters));
    foreach (var project in models.GroupBy(m => m.Compilation.AssemblyName))
        findings.AddRange(TypeMetrics.Measure(project).Select(f => f with { Owner = project.Key + ":" + f.Owner }));
    findings.AddRange(CopyRule.Measure(models.Select(m => m.SyntaxTree)));
    var ordered = findings.OrderBy(f => f.Key, StringComparer.Ordinal).ThenBy(f => f.Path, StringComparer.Ordinal)
        .ThenBy(f => f.Line).ToArray();
    foreach (var group in ordered.GroupBy(f => f.Rule))
        Console.Error.WriteLine($"{group.Key}: {group.Count()} occurrences, {group.Select(f => f.Key).Distinct().Count()} keys");
    return new Report(sdk, 1, ordered);
}

record Report(string Sdk, int Policy, Finding[] Findings)
{
    public IEnumerable<CopyRule.Match> CopyRanges => CopyRule.Display(Findings);
}
