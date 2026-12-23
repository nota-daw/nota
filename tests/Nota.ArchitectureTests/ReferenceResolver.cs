// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Text.Json;

record Comparison(string Event, string Tip, string Base, string Target, Snapshot History, Snapshot Policy);

sealed class ReferenceResolver(string directory)
{
    internal const string SnapshotPath = "tests/Nota.ArchitectureTests/Baseline.json";

    internal static Comparison Current(string? localBase)
    {
        var resolver = new ReferenceResolver(".");
        var context = Environment.GetEnvironmentVariable("NOTA_ARCH_EVENT");
        if (context == null) return resolver.Resolve("local", localBase);
        if (context == "local" || localBase != null)
            throw new InvalidDataException("CI requires the event reference.");
        var comparison = resolver.Resolve(context, Environment.GetEnvironmentVariable("NOTA_ARCH_BASE"),
            Environment.GetEnvironmentVariable("NOTA_ARCH_HEAD"));
        if (comparison.Tip != Environment.GetEnvironmentVariable("GITHUB_SHA"))
            throw new InvalidDataException("Checkout differs from the event revision.");
        return comparison;
    }

    string Git(params string[] args)
    {
        try { return CompilerInputs.Run("git", ["-C", directory, ..args]); }
        catch (InvalidOperationException error)
        {
            throw new InvalidDataException($"Missing or invalid history for git {args[0]} in {directory}.", error);
        }
    }

    string Commit(string reference) => Git("rev-parse", "--verify", "--quiet", "--end-of-options", reference + "^{commit}");

    static string Sha(string? value)
    {
        if (value is not { Length: 40 } || !value.All(char.IsAsciiHexDigit) || value.All(c => c == '0'))
            throw new InvalidDataException("Expected a nonzero full comparison SHA.");
        return value.ToLowerInvariant();
    }

    Snapshot Read(string commit)
    {
        if (Git("ls-tree", "--name-only", commit, "--", SnapshotPath) != SnapshotPath)
            throw new InvalidDataException($"Missing {SnapshotPath} at {commit}.");
        var snapshot = JsonSerializer.Deserialize<Snapshot>(Git("show", commit + ":" + SnapshotPath));
        if (snapshot?.Limits == null || snapshot.Policy != 1 || snapshot.Mode is not ("Report" or "Enforce")
            || snapshot.Limits.Values.Any(value => value <= 0))
            throw new InvalidDataException($"Invalid architecture snapshot at {commit}.");
        return snapshot;
    }

    internal Comparison Resolve(string context, string? reference = null, string? head = null)
    {
        var tip = Commit("HEAD");
        string target, basis;
        if (context == "local")
        {
            target = basis = Commit(reference ?? "HEAD");
        }
        else
        {
            if (context is not ("pull_request" or "push" or "workflow_dispatch"))
                throw new InvalidDataException($"Unsupported comparison event: {context}");
            target = Sha(reference);
            var topic = context == "pull_request" ? Sha(head) : null;
            if (target == tip) throw new InvalidDataException("A CI comparison requires a different revision.");
            // Only event-provided full SHAs may be fetched. Local checks never contact origin.
            if (Git("rev-parse", "--is-shallow-repository") == "true")
                Git("fetch", "--quiet", "--no-tags", "--unshallow", "origin", target, topic ?? tip);
            if (context == "push")
            {
                // A force-push can leave the before SHA outside the fetched branches.
                try { Commit(target); }
                catch (InvalidDataException) { Git("fetch", "--quiet", "--no-tags", "origin", target); }
            }
            basis = target;
            if (topic != null)
            {
                if (Git("show", "-s", "--format=%P", tip) != $"{target} {topic}")
                    throw new InvalidDataException("Expected the proposed merge of the event base and head.");
                basis = Git("merge-base", target, topic);
            }
            else if (context == "workflow_dispatch")
            {
                Commit(target);
                Git("merge-base", "--is-ancestor", target, tip);
            }
        }

        var policy = Read(target);
        var history = basis == target ? policy : Read(basis);
        if (history.Mode == "Enforce" && policy.Mode != "Enforce")
            throw new InvalidDataException("Target policy downgraded since the merge base.");
        return new(context, tip, basis, target, history, policy);
    }
}
