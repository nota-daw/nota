// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// A line diff between a script's allowed text and a draft or an incoming copy (specs/127 T042,
// T048): the draft bar's counts, the editor's diff view and the trust review show it. A longest
// common subsequence over lines (trailing spaces ignored); texts too large for that fall back to
// a line multiset, which still gives the right counts.

namespace Nota.Application.Scripts;

public enum DiffKind { Same, Added, Removed }

public readonly record struct DiffLine(DiffKind Kind, string Text);

public static class LineDiff
{
    private const long MaxCells = 4_000_000;

    public static List<DiffLine> Compute(string from, string to)
    {
        var a = Lines(from);
        var b = Lines(to);
        int n = a.Length, m = b.Length;
        // Same head and tail lines need no table.
        int head = 0;
        while (head < n && head < m && a[head].TrimEnd() == b[head].TrimEnd()) head++;
        int tail = 0;
        while (tail < n - head && tail < m - head && a[n - 1 - tail].TrimEnd() == b[m - 1 - tail].TrimEnd()) tail++;

        var result = new List<DiffLine>(Math.Max(n, m) + 8);
        for (int i = 0; i < head; i++) result.Add(new(DiffKind.Same, b[i]));
        int an = n - head - tail, bn = m - head - tail;
        if ((long)(an + 1) * (bn + 1) > MaxCells)
        {
            for (int i = 0; i < an; i++) result.Add(new(DiffKind.Removed, a[head + i]));
            for (int j = 0; j < bn; j++) result.Add(new(DiffKind.Added, b[head + j]));
        }
        else
        {
            // lcs[i, j]: the common length of a[i..] and b[j..] (within the middle part).
            var lcs = new int[an + 1, bn + 1];
            for (int i = an - 1; i >= 0; i--)
                for (int j = bn - 1; j >= 0; j--)
                    lcs[i, j] = a[head + i].TrimEnd() == b[head + j].TrimEnd() ? lcs[i + 1, j + 1] + 1 : Math.Max(lcs[i + 1, j], lcs[i, j + 1]);
            int x = 0, y = 0;
            while (x < an || y < bn)
            {
                if (x < an && y < bn && a[head + x].TrimEnd() == b[head + y].TrimEnd()) { result.Add(new(DiffKind.Same, b[head + y])); x++; y++; }
                else if (y < bn && (x == an || lcs[x, y + 1] >= lcs[x + 1, y])) { result.Add(new(DiffKind.Added, b[head + y])); y++; }
                else { result.Add(new(DiffKind.Removed, a[head + x])); x++; }
            }
        }
        for (int i = m - tail; i < m; i++) result.Add(new(DiffKind.Same, b[i]));
        return result;
    }

    public static (int Added, int Removed) Count(string from, string to)
    {
        int added = 0, removed = 0;
        foreach (var l in Compute(from, to))
            if (l.Kind == DiffKind.Added) added++;
            else if (l.Kind == DiffKind.Removed) removed++;
        return (added, removed);
    }

    private static string[] Lines(string s) => s.Replace("\r\n", "\n").Split('\n');
}
