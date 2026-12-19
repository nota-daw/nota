// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Application.Samples;

namespace Nota.Presentation;

/// <summary>Project browser trees into a single replacement batch without
/// changing the expansion flags used after a search is cleared.</summary>
public static class LibraryRows
{
    public static List<BrowserItem> Presets(IEnumerable<BrowserItem> roots, string query)
        => Flatten(roots, query.Trim(), null);

    public static List<BrowserItem> Samples(IEnumerable<BrowserItem> roots, string query, SampleFilter filter)
        => Flatten(roots, query.Trim(), filter.IsEmpty ? null : leaf => Passes(leaf, filter));

    internal static bool Passes(BrowserItem leaf, SampleFilter filter)
        => leaf.Kind == BrowserItemKind.Sample ? filter.Matches(leaf.Sample) : filter.IsEmpty;

    private static List<BrowserItem> Flatten(IEnumerable<BrowserItem> roots, string query, Func<BrowserItem, bool>? leafOk)
    {
        var rows = new List<BrowserItem>();
        foreach (var root in roots) FlattenTree(root, query, false, rows, leafOk);
        return rows;
    }

    internal static bool Matches(BrowserItem it, string q)
        => it.Name.Contains(q, StringComparison.OrdinalIgnoreCase) || it.Sub.Contains(q, StringComparison.OrdinalIgnoreCase);

    // Adds `node` (and, for folders, its visible descendants) to `dst`. Returns whether the
    // node ended up visible. With a query, folders auto-expand and survive only if the folder
    // name or some descendant matches; a folder-name hit reveals its whole subtree. A leaf
    // filter (the Files tab's sample filter) works like a query: folders open to show what
    // passes and drop out when nothing under them does — a folder's name alone never does.
    private static bool FlattenTree(BrowserItem node, string q, bool ancestorMatched, List<BrowserItem> dst,
                             Func<BrowserItem, bool>? leafOk)
    {
        if (node.Kind != BrowserItemKind.Folder)
        {
            bool show = (q.Length == 0 || ancestorMatched || Matches(node, q)) && (leafOk?.Invoke(node) ?? true);
            if (show) dst.Add(node);
            return show;
        }
        bool folderMatched = ancestorMatched || (q.Length > 0 && Matches(node, q));
        if (q.Length == 0 && leafOk is null)
        {
            dst.Add(node);
            if (node.IsExpanded)
                foreach (var c in node.Children) FlattenTree(c, q, ancestorMatched: false, dst, leafOk);
            return true;
        }
        int mark = dst.Count;
        dst.Add(node);                  // tentative — removed below if nothing under it matches
        bool any = folderMatched && leafOk is null;
        foreach (var c in node.Children)
            any |= FlattenTree(c, q, folderMatched, dst, leafOk);
        if (!any) { while (dst.Count > mark) dst.RemoveAt(dst.Count - 1); return false; }
        return true;
    }
}
