// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Application;
using Nota.Application.Browser;
using Nota.Application.Samples;

namespace Nota.Presentation;

// Owned by the browser's UI context. Only Similar runs on a worker. Keep the
// committed anchor visible while its replacement is pending so it can be cleared.
internal sealed class SimilarSearchState(ISampleIndex? index, ISettingsService? settings,
    Action refreshRows, Action refreshStatus) : IDisposable
{
    private long _generation;
    private bool _disposed;

    public BrowserItem? Anchor { get; private set; }
    public IReadOnlyList<BrowserItem> Rows { get; private set; } = [];
    public BrowserItem? Pending { get; private set; }
    public bool Unavailable { get; private set; }

    public async Task SearchAsync(BrowserItem item, int count)
    {
        if (_disposed || index is null || item.Kind != BrowserItemKind.Sample) return;
        long generation = ++_generation;
        Pending = item;
        Unavailable = false;
        refreshStatus();

        List<BrowserItem> rows;
        SampleInfo? sample;
        try
        {
            var hits = await Task.Run(() => index.Similar(item.Path, count));
            if (generation != _generation) return;
            rows = BuildRows(index, hits);
            sample = item.Sample ?? index.Get(item.Path);
        }
        catch (Exception)
        {
            if (generation != _generation) return;
            Pending = null;
            Unavailable = true;
            refreshStatus();
            return;
        }

        // Set the complete result before raising property or collection notifications.
        if (generation != _generation) return;
        Pending = null;
        Unavailable = rows.Count == 0;
        Rows = rows;
        Anchor = item;
        item.Sample = sample;
        refreshRows();
        // Status follows the rows: a view may not observe the collection it shows.
        refreshStatus();
    }

    public void Clear()
    {
        if (_disposed) return;
        bool restoreTree = Anchor != null;
        Reset();
        if (restoreTree) refreshRows();
        refreshStatus();
    }

    // The caller already rebuilds the visible collection for a new tree or reveal.
    public void Reset()
    {
        ++_generation;
        Pending = null;
        Unavailable = false;
        Anchor = null;
        Rows = [];
    }

    public void Dispose()
    {
        _disposed = true;
        ++_generation;
        Pending = null;
    }

    private List<BrowserItem> BuildRows(ISampleIndex source, IReadOnlyList<SimilarSample> hits)
    {
        var roots = settings?.ResolvedSampleFolders().Select(f => f.Path).ToArray() ?? [];
        var rows = new List<BrowserItem>(hits.Count);
        foreach (var hit in hits)
        {
            string path = hit.Info.Path;
            string? root = roots.FirstOrDefault(r => SampleFolderRules.IsSameOrInside(path, r));
            rows.Add(new BrowserItem
            {
                Name = Path.GetFileName(path),
                Kind = BrowserItemKind.Sample,
                Tip = FolderOf(path, root),
                Path = path,
                Sample = source.Get(path)
            });
        }
        return rows;
    }

    private static string FolderOf(string path, string? root)
    {
        var dir = Path.GetDirectoryName(path) ?? "";
        if (root is null) return dir;
        var rel = Path.GetRelativePath(root, dir);
        return rel == "." ? "" : rel.StartsWith("..", StringComparison.Ordinal) ? dir : rel;
    }
}
