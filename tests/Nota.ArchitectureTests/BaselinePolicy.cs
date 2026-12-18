// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

record Rename(string From, string To, string Reviewer);
record Snapshot(int Policy, string Mode, Dictionary<string, int> Limits, Rename[]? Renames = null);

static class BaselinePolicy
{
    internal static IEnumerable<Finding> Growth(IEnumerable<Finding> findings, Dictionary<string, int> limits)
    {
        foreach (var group in findings.GroupBy(f => f.Key, StringComparer.Ordinal))
        {
            int value = group.Sum(f => f.Value);
            if (value > limits.GetValueOrDefault(group.Key))
                yield return group.First() with { Value = value };
        }
    }

    internal static int ExitCode(Snapshot policy, Finding[] growth) =>
        growth.Length > 0 && policy.Mode == "Enforce" ? 1 : 0;

    internal static int Check(Report report, bool final, Comparison reference, ChangeScope? scope = null)
    {
        var candidate = JsonSerializer.Deserialize<Snapshot>(File.ReadAllText(ReferenceResolver.SnapshotPath))!;
        var exceptions = JsonSerializer.Deserialize<ExceptionEntry[]>(
            File.ReadAllText("tests/Nota.ArchitectureTests/Exceptions.json"))!;
        if (scope != null)
        {
            var keys = report.Findings.Select(f => f.Key).ToHashSet(StringComparer.Ordinal);
            candidate = ChangeScope.Restrict(candidate, keys);
            reference = reference with { History = ChangeScope.Restrict(reference.History, keys) };
            exceptions = exceptions.Where(e => keys.Contains(e.Key)).ToArray();
        }
        var result = Enforce(report, reference.Policy, candidate, exceptions, final, out var growth);
        WriteDiagnostics(Console.Error, report, reference, candidate, growth);
        Console.WriteLine(JsonSerializer.Serialize(report));
        return result;
    }

    internal static int Enforce(Report report, Snapshot trusted, Snapshot candidate,
        ExceptionEntry[] exceptions, bool final, out Finding[] growth)
    {
        // The first strict build still reads Report from the target branch.
        if (candidate.Mode != "Enforce")
            throw new InvalidDataException("The candidate snapshot must enforce architecture limits.");
        growth = Validate(report, trusted, candidate, exceptions, final);
        return ExitCode(candidate, growth);
    }

    internal static void WriteDiagnostics(TextWriter log, Report report, Comparison reference, Snapshot candidate, Finding[] growth)
    {
        log.WriteLine($"Architecture event={reference.Event} tip={reference.Tip} base={reference.Base} " +
            $"target={reference.Target} trustedMode={reference.Policy.Mode} mode={candidate.Mode} policy={report.Policy} sdk={report.Sdk}");
        var totals = report.Findings.GroupBy(f => f.Key).ToDictionary(g => g.Key, g => g.Sum(f => f.Value));
        var previous = reference.History.Limits;
        foreach (var key in previous.Keys.Union(totals.Keys).Order(StringComparer.Ordinal))
        {
            int before = previous.GetValueOrDefault(key), after = totals.GetValueOrDefault(key);
            if (before != after) log.WriteLine($"Delta {key} {before} -> {after}");
        }
        log.WriteLine($"Architecture: {totals.Count} keys, {growth.Length} above candidate limits");
        foreach (var finding in growth)
            log.WriteLine($"{finding.Path}:{finding.Line} {finding.Key} = {finding.Value}");
    }

    internal static Finding[] Validate(Report report, Snapshot trusted, Snapshot candidate,
        ExceptionEntry[] exceptions, bool final)
    {
        if (trusted.Policy != report.Policy || candidate.Policy != report.Policy ||
            trusted.Mode is not ("Report" or "Enforce") ||
            (candidate.Mode != trusted.Mode && candidate.Mode != "Enforce") ||
            final && (trusted.Mode != "Enforce" || candidate.Limits.Count > 0))
            throw new InvalidDataException("Invalid architecture policy or unresolved final debt.");
        var ceilings = new Dictionary<string, int>(trusted.Limits, StringComparer.Ordinal);
        foreach (var rename in candidate.Renames ?? [])
        {
            if (trusted.Renames?.Contains(rename) == true) continue;
            var from = rename.From.Split('|', 3);
            var to = rename.To.Split('|', 3);
            if (from.Length != 3 || to.Length != 3 || from[0] != to[0] || from[2] != to[2] ||
                string.IsNullOrWhiteSpace(rename.Reviewer) || candidate.Limits.ContainsKey(rename.From) ||
                !candidate.Limits.ContainsKey(rename.To) || trusted.Limits.ContainsKey(rename.To) ||
                !trusted.Limits.ContainsKey(rename.From) || !ceilings.Remove(rename.From, out int ceiling) ||
                !ceilings.TryAdd(rename.To, ceiling))
                throw new InvalidDataException($"Invalid rename: {rename.From} to {rename.To}");
        }
        foreach (var (key, value) in candidate.Limits)
            if (value <= 0 || value > ceilings.GetValueOrDefault(key))
                throw new InvalidDataException($"Unapproved baseline increase: {key}");
        var findings = report.Findings.ToLookup(f => f.Key, StringComparer.Ordinal);
        foreach (var (key, value) in candidate.Limits)
            if (findings[key].Sum(f => f.Value) < value)
                throw new InvalidDataException($"Lower the obsolete ceiling: {key}");
        var growth = Growth(report.Findings, candidate.Limits).ToDictionary(f => f.Key);
        foreach (var exception in exceptions)
        {
            if (!growth.Remove(exception.Key, out var finding) || finding.Rule == "DEP")
                throw new InvalidDataException($"Unused or forbidden exception: {exception.Key}");
            var hash = SourceHash(findings[finding.Key], File.ReadAllText);
            if (!exception.Covers(finding, hash)) throw new InvalidDataException($"Invalid exception: {exception.Key}");
        }
        return growth.Values.ToArray();
    }

    internal static string SourceHash(IEnumerable<Finding> findings, Func<string, string> read)
    {
        var paths = findings.SelectMany(f => f.SourcePaths ?? [f.Path]).Distinct().Order(StringComparer.Ordinal);
        var source = new StringBuilder();
        foreach (var path in paths)
        {
            var text = read(path).ReplaceLineEndings("\n");
            source.Append($"{path.Length}:{path}{text.Length}:{text}");
        }
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(source.ToString())));
    }
}
