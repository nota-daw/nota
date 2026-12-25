// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

record ExceptionEntry(string Rule, string Key, int Bound, string Reason, string Issue, string Reviewer,
    DateOnly Expires, string SourceHash)
{
    internal bool Covers(Finding finding, string sourceHash) =>
        Rule is "SIZE" or "FLOW" or "COPY" && Rule == finding.Rule && Key == finding.Key &&
        !Key.Contains('*') && !Key.Contains('?') && Bound >= finding.Value &&
        !string.IsNullOrWhiteSpace(Reason) && !string.IsNullOrWhiteSpace(Reviewer) &&
        Issue.StartsWith('#') && int.TryParse(Issue.AsSpan(1), out int number) && number > 0 &&
        Expires > DateOnly.FromDateTime(DateTime.UtcNow) &&
        !string.IsNullOrWhiteSpace(SourceHash) && SourceHash == sourceHash;
}
