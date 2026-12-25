// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Text.Json;

static partial class Cases
{
    static void References()
    {
        var temp = Directory.CreateTempSubdirectory("nota-history-");
        try
        {
            var repo = Path.Combine(temp.FullName, "source");
            var shallow = Path.Combine(temp.FullName, "shallow");
            CompilerInputs.Run("git", "init", "-q", "-b", "target", repo);
            string Git(params string[] args) => CompilerInputs.Run("git", ["-C", repo, ..args]);
            Git("config", "user.name", "Nota fixture");
            Git("config", "user.email", "fixture@example.invalid");
            Git("config", "commit.gpgSign", "false");
            string Commit(string name)
            {
                Git("add", ".");
                Git("commit", "-q", "--allow-empty", "-m", name);
                return Git("rev-parse", "HEAD");
            }

            var missing = Commit("no policy");
            var path = Path.Combine(repo, ReferenceResolver.SnapshotPath);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var item = new Finding("SIZE", "Panel", "", 502, "Panel.cs", 1, 502);
            var original = new Snapshot(1, "Report", new() { [item.Key] = 502 });
            File.WriteAllText(path, JsonSerializer.Serialize(original));
            var common = Commit("common");
            Git("branch", "topic");
            var reduced = new Snapshot(1, "Report", new() { [item.Key] = 501 });
            File.WriteAllText(path, JsonSerializer.Serialize(reduced));
            var target = Commit("reduce");
            Git("switch", "-q", "topic");
            var head = Commit("topic");
            Git("switch", "-q", "target");
            Git("merge", "--no-ff", "-q", "-m", "proposed", head);
            var tip = Git("rev-parse", "HEAD");
            var resolver = new ReferenceResolver(repo);
            Expect(resolver.Resolve("local").Base == tip && resolver.Resolve("local", "topic").Base == head,
                "Local defaults to HEAD and accepts an existing ref");
            Expect(resolver.Resolve("push", target).Base == target &&
                resolver.Resolve("workflow_dispatch", common).Base == common, "Push before and manual ancestor");
            Reject(() => resolver.Resolve("push", new string('0', 40)), "Reject zero before");
            Reject(() => resolver.Resolve("workflow_dispatch", ""), "Reject empty manual input");
            Reject(() => resolver.Resolve("workflow_dispatch", tip), "Reject same-tip manual input");
            Reject(() => resolver.Resolve("workflow_dispatch", new string('f', 40)), "Reject unavailable manual SHA");
            Reject(() => resolver.Resolve("local", "absent"), "Reject missing local ref");
            Reject(() => resolver.Resolve("local", missing), "Reject missing snapshot without fallback");
            Reject(() => resolver.Resolve("pull_request", target, ""), "Reject missing PR head");
            Reject(() => resolver.Resolve("pull_request", common, head), "Reject mismatched merge parents");

            CompilerInputs.Run("git", "clone", "-q", "--depth=1", new Uri(repo).AbsoluteUri, shallow);
            var clone = new ReferenceResolver(shallow);
            Reject(() => clone.Resolve("local", common), "Shallow local checks never fetch");
            var pr = clone.Resolve("pull_request", target, head);
            Expect(pr.Base == common && pr.Target == target && pr.History.Limits[item.Key] == 502 &&
                pr.Policy.Limits[item.Key] == 501, "Shallow PR separates merge base from exact target");
            var report = new Report("fixture", 1, [item]);
            Reject(() => BaselinePolicy.Validate(report, pr.Policy, original, [], false),
                "Reject stale PR restoring a higher ceiling");
            Reject(() => BaselinePolicy.Validate(report, reduced with { Mode = "Enforce" }, reduced, [], false),
                "Reject policy downgrade");
            Git("switch", "-q", "--orphan", "other");
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, JsonSerializer.Serialize(reduced));
            Commit("unrelated");
            Reject(() => resolver.Resolve("workflow_dispatch", target), "Reject unrelated manual reference");
            ReportControls(pr, report, reduced);
        }
        finally
        {
            // Git marks loose objects read-only on Windows.
            if (OperatingSystem.IsWindows())
                foreach (var file in temp.EnumerateFiles("*", SearchOption.AllDirectories))
                    file.IsReadOnly = false;
            temp.Delete(true);
        }
    }

    static void ReportControls(Comparison pr, Report staleReport, Snapshot reduced)
    {
        using var log = new StringWriter();
        var staleGrowth = BaselinePolicy.Validate(staleReport, pr.Policy, reduced, [], false);
        BaselinePolicy.WriteDiagnostics(log, staleReport, pr, reduced, staleGrowth);
        Expect(staleGrowth.Length == 1 && !log.ToString().Contains("Delta "),
            "PR measures deltas against common history while checking the reduced target");
        log.GetStringBuilder().Clear();
        var empty = new Snapshot(1, "Report", new());
        var findings = new[] { "DEP", "SIZE", "FLOW", "COPY" }
            .Select(rule => new Finding(rule, "Fixture", "", 1, "Fixture.cs", 1, 1)).ToArray();
        var report = new Report("fixture", 1, findings);
        var growth = BaselinePolicy.Validate(report, empty, empty, [], false);
        BaselinePolicy.WriteDiagnostics(log, report, pr with { History = empty, Policy = empty }, empty, growth);
        Expect(findings.All(f => log.ToString().Contains($"Delta {f.Key} 0 -> 1") &&
            log.ToString().Contains($"{f.Path}:{f.Line} {f.Key} = 1")), "Report names all controlled deltas and locations");
        Expect(growth.SequenceEqual(findings) && BaselinePolicy.ExitCode(empty, growth) == 0,
            "Report emits DEP, SIZE, FLOW and COPY without blocking metric growth");
        Expect(BaselinePolicy.Enforce(report, empty, empty with { Mode = "Enforce" }, [], false, out _) == 1,
            "Enforce rejects the same controlled findings");
        Reject(() => BaselinePolicy.Validate(report, empty,
            new Snapshot(1, "Report", new() { [findings[0].Key] = 1 }), [], false),
            "Report rejects an unapproved snapshot increase");
    }
}
