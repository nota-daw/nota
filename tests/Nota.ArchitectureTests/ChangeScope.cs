// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

/// <summary>The proposed tree relative to the fork point, including local edits.
/// A rename contributes only its destination. Never fall back to HEAD on a bad ref.</summary>
sealed record ChangeScope(string Base, HashSet<string> Paths)
{
    internal static ChangeScope FromGit(string target)
    {
        string revision = CompilerInputs.Run("git", "rev-parse", "--verify", "--end-of-options", target + "^{commit}");
        string basis = CompilerInputs.Run("git", "merge-base", revision, "HEAD");
        var paths = PathsFrom(
            CompilerInputs.Run("git", "diff", "--no-renames", "--diff-filter=AMT", "--name-only", "-z", basis, "--", "src/managed"),
            CompilerInputs.Run("git", "ls-files", "--others", "--exclude-standard", "-z", "--", "src/managed"));
        foreach (var path in paths.Order(StringComparer.Ordinal)) Console.Error.WriteLine($"Review {path}");
        return new(basis, paths);
    }

    internal static HashSet<string> PathsFrom(string diff, string untracked) =>
        (diff + "\0" + untracked).Split('\0', StringSplitOptions.RemoveEmptyEntries)
            .Where(p => RequiresInventory(p) || Path.GetExtension(p) == ".csproj")
            .ToHashSet(StringComparer.Ordinal);

    internal static bool RequiresInventory(string path) =>
        (path.StartsWith("src/managed/Nota.App/", StringComparison.Ordinal) ||
         path.StartsWith("src/managed/Nota.Presentation/", StringComparison.Ordinal) ||
         path.StartsWith("src/managed/Nota.UI/", StringComparison.Ordinal)) &&
        Path.GetExtension(path) is ".cs" or ".axaml";

    internal static Snapshot Restrict(Snapshot snapshot, HashSet<string> keys) => snapshot with
    {
        Limits = snapshot.Limits.Where(p => keys.Contains(p.Key)).ToDictionary(StringComparer.Ordinal),
        Renames = snapshot.Renames?.Where(r => keys.Contains(r.To)).ToArray()
    };
}
