// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

record Review(string Path, string Scope, string Package, string Origin, string Status, string Owner,
    string Case, string Evidence, string Disposition)
{
    internal static Review Parse(string line) => line.Split('\t') switch
    {
        [var path, var scope, var package, var origin, var status, var owner, var test, var evidence, var disposition]
            => new(path, scope, package, origin, status, owner, test, evidence, disposition),
        _ => throw new InvalidDataException($"Malformed inventory row {line}")
    };
}

static class InventoryCheck
{
    internal static Review[] Read(string lineData)
    {
        using var reader = new StringReader(lineData);
        if (reader.ReadLine() != "path\tscope\tpackage\torigin\tstatus\towner\tcase_id\tevidence\tdisposition")
            throw new InvalidDataException("Missing or invalid review registry header");
        var rows = new List<Review>();
        while (reader.ReadLine() is { } line) rows.Add(Review.Parse(line));
        return rows.ToArray();
    }

    internal static IEnumerable<string> Errors(Review[] rows, IEnumerable<string> tracked,
        IEnumerable<string> seed, bool final, IEnumerable<Review>? prior = null, HashSet<string>? paths = null)
    {
        var files = tracked.ToHashSet(StringComparer.Ordinal);
        var original = seed.ToHashSet(StringComparer.Ordinal);
        var keys = new HashSet<(string, string)>();
        var registered = new HashSet<string>(StringComparer.Ordinal);
        var active = new HashSet<string>(StringComparer.Ordinal);
        foreach (var row in rows)
        {
            if (paths != null && !paths.Contains(row.Path)) continue;
            string id = $"{row.Path}#{row.Scope}";
            if (!keys.Add((row.Path, row.Scope))) yield return $"Duplicate {id}";
            registered.Add(row.Path);
            if (Missing(row.Scope) || Missing(row.Package) || row.Origin != (original.Contains(row.Path) ? "seed" : "added"))
                yield return $"Invalid scope, package or origin for {id}";
            if (row.Status is not ("unreviewed" or "change-required" or "retained" or "verified"))
                yield return $"Unknown status for {id}";
            if (final && row.Status != "verified") yield return $"Pending {id}";
            if (row.Status == "verified" && (Missing(row.Owner) || Missing(row.Case) ||
                Missing(row.Evidence) || Missing(row.Disposition))) yield return $"Missing review evidence for {id}";
            bool moved = row.Disposition.StartsWith("moved:", StringComparison.Ordinal);
            if (!moved && row.Disposition != "retired")
            {
                active.Add(row.Path);
                if (!files.Contains(row.Path)) yield return $"Invalid path disposition for {id}";
            }
            if (moved)
            {
                var target = row.Disposition[6..].Split('#');
                if (target.Length != 2 || !files.Contains(target[0]) || !rows.Any(r =>
                    r.Path == target[0] && r.Scope == target[1] && r.Disposition != "retired" &&
                    !r.Disposition.StartsWith("moved:", StringComparison.Ordinal)))
                    yield return $"Missing moved decision for {id}";
            }
        }
        foreach (var row in prior ?? [])
            if ((paths == null || paths.Contains(row.Path)) && !keys.Contains((row.Path, row.Scope))) yield return $"Lost decision {row.Path}#{row.Scope}";
        foreach (var path in files.Except(active).Union(original.Except(registered)).Order(StringComparer.Ordinal))
            if (paths == null || paths.Contains(path)) yield return $"Missing path {path}";
    }

    static bool Missing(string text) => string.IsNullOrWhiteSpace(text) || text == "-";
}
