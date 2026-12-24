// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// What the stores share: one static index.json per registry (on GitHub Pages), cached on disk for
// a day and used as the offline fallback, and downloads that must match the size + sha256 pinned
// in that index before anything is unpacked. Sources may be URLs or local paths (tests, and the
// NOTA_*_REGISTRY overrides).
//
// The cached index belongs to the source it was fetched from (#1015): a registry-index.origin
// sidecar beside it records that source. A client whose source isn't the recorded one treats the
// cache as not its own — so a store switched to another registry lists that registry's entries, or
// says it can't be reached, rather than the previous source's — while a source that comes back
// still finds the copy it fetched before.

using System.Security.Cryptography;
using System.Text.Json;
using Nota.Application.Localization;

namespace Nota.Infrastructure;

/// <summary>An index as fetched: its text, whether it is a cached copy served offline, and when it was fetched.</summary>
internal readonly record struct IndexFetch(string Json, bool Stale, DateTimeOffset Fetched);

internal sealed class RegistryClient
{
    private static readonly TimeSpan CacheFreshFor = TimeSpan.FromHours(24);

    private readonly string _indexSource;
    private readonly string _what;   // "plugin registry" / "sample registry", for messages
    private readonly string _originPath;
    private readonly string _cachePath;

    public RegistryClient(string indexSource, string cachePath, string what, string userAgent, HttpMessageHandler? handler)
    {
        _indexSource = indexSource;
        _what = what;
        _cachePath = cachePath;
        // Only stores that have an index to cache record its source; ModelStore, which only
        // downloads pinned assets, passes an empty cache path.
        _originPath = cachePath.Length == 0 ? "" :
            Path.Combine(Path.GetDirectoryName(Path.GetFullPath(cachePath)) ?? ".",
                         Path.GetFileName(cachePath) + ".origin");
        Http = handler is null ? new HttpClient() : new HttpClient(handler);
        Http.Timeout = Timeout.InfiniteTimeSpan;   // big assets; each request carries its own token
        Http.DefaultRequestHeaders.UserAgent.ParseAdd(userAgent);
    }

    public HttpClient Http { get; }

    /// <summary>The index JSON: the cache while it's fresh (unless <paramref name="refresh"/>),
    /// else the network, falling back to the cache when offline. <paramref name="validate"/>
    /// parses a download before it replaces the cache.</summary>
    public async Task<string> FetchIndexAsync(bool refresh, Action<string> validate, CancellationToken ct)
        => (await FetchIndexWithStatusAsync(refresh, validate, ct).ConfigureAwait(false)).Json;

    /// <summary>As <see cref="FetchIndexAsync"/>, also saying when the index was fetched and whether
    /// it is a cached copy served because the registry could not be reached.</summary>
    public async Task<IndexFetch> FetchIndexWithStatusAsync(bool refresh, Action<string> validate, CancellationToken ct)
    {
        try
        {
            if (IsLocal(_indexSource, out var localPath))
                return new(await File.ReadAllTextAsync(localPath, ct).ConfigureAwait(false), false, File.GetLastWriteTimeUtc(localPath));
            if (OwnsCache() && !refresh && File.Exists(_cachePath)
                && DateTime.UtcNow - File.GetLastWriteTimeUtc(_cachePath) < CacheFreshFor)
                return new(ReadCache(), false, File.GetLastWriteTimeUtc(_cachePath));
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(15));
            var json = await Http.GetStringAsync(_indexSource, cts.Token).ConfigureAwait(false);
            validate(json);   // don't cache something unparseable
            SaveCache(json);
            return new(json, false, DateTimeOffset.UtcNow);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested
                                  || e is JsonException)
        {
            // The source can't be answered: this source's own cached copy stands in, another
            // source's doesn't (#1015).
            if (!OwnsCache() || !File.Exists(_cachePath))
                throw new StoreException(Loc.F("registry.client.couldnt_reach_the_check_your", _what), e);
            return new(ReadCache(), true, File.GetLastWriteTimeUtc(_cachePath));
        }
    }

    // A background renewal can overlap a fetch, and a file being read can't be replaced on Windows:
    // the cached copy is read and written one at a time.
    private readonly object _cacheGate = new();

    /// <summary>Whether the cached index was fetched from <see cref="_indexSource"/> (#1015). A
    /// store with no sidecar yet holds the default source's cache — the one it had before this
    /// was recorded, so it still counts as its own.</summary>
    private bool OwnsCache()
    {
        lock (_cacheGate)
        {
            try { return !File.Exists(_originPath) || File.ReadAllText(_originPath) == _indexSource; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
        }
    }

    private string ReadCache()
    {
        lock (_cacheGate) return File.ReadAllText(_cachePath);
    }

    // Writes this source as the cache's owner alongside it, so a later fetch from another source
    // doesn't fall back to it. The owner is written first: a fetch cut short between the two leaves
    // an index that no source claims, which is the safe way round.
    private void SaveCache(string json)
    {
        lock (_cacheGate)
        {
            WriteAtomic(_originPath, _indexSource);
            WriteAtomic(_cachePath, json);
        }
    }

    /// <summary>The index without the network: a local source, or this source's cached copy
    /// whatever its age (<see cref="IndexFetch.Stale"/> when older than a day). Null when there is
    /// none to read — including when the cached copy came from another source (#1015).</summary>
    public async Task<IndexFetch?> SavedIndexAsync(CancellationToken ct)
    {
        bool local = IsLocal(_indexSource, out var path);
        if (!local)
        {
            if (!OwnsCache()) return null;
            path = _cachePath;
        }
        try
        {
            if (!File.Exists(path)) return null;
            var fetched = File.GetLastWriteTimeUtc(path);
            return new(local ? await File.ReadAllTextAsync(path, ct).ConfigureAwait(false) : ReadCache(), !local && DateTime.UtcNow - fetched >= CacheFreshFor, fetched);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>Downloads <paramref name="url"/> to <paramref name="file"/>, reporting progress, and
    /// refuses it unless it is exactly <paramref name="size"/> bytes with the given sha256.</summary>
    public async Task DownloadAsync(string url, long size, string sha256, string file, string name,
                                    IProgress<StoreProgress>? progress, CancellationToken ct)
    {
        string label = $"Downloading {name}…";
        progress?.Report(new StoreProgress(0, label));
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        long total = 0;
        try
        {
            Stream src;
            HttpResponseMessage? resp = null;
            if (IsLocal(url, out var localPath)) src = File.OpenRead(localPath);
            else
            {
                resp = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
                resp.EnsureSuccessStatusCode();
                src = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            }
            using (resp)
            await using (src)
            await using (var dst = File.Create(file))
            {
                var buf = new byte[1 << 16];
                int n;
                while ((n = await src.ReadAsync(buf, ct).ConfigureAwait(false)) > 0)
                {
                    total += n;
                    if (total > size)
                        throw new StoreException(Loc.F("registry.client.the_download_of_is_larger", name));
                    sha.AppendData(buf, 0, n);
                    await dst.WriteAsync(buf.AsMemory(0, n), ct).ConfigureAwait(false);
                    progress?.Report(new StoreProgress((double)total / size, label));
                }
            }
        }
        catch (HttpRequestException e)
        {
            throw new StoreException(Loc.F("registry.client.couldnt_download", name, e.Message), e);
        }

        var digest = Convert.ToHexStringLower(sha.GetHashAndReset());
        if (total != size || digest != sha256)
            throw new StoreException(Loc.F("registry.client.the_download_of_doesnt_match", name));
    }

    /// <summary>A manifest-relative path ("a/b.vst3") under root; refuses paths that escape it.</summary>
    public static string Resolve(string root, string rel)
    {
        var full = Path.GetFullPath(Path.Combine(root, rel.Replace('/', Path.DirectorySeparatorChar)));
        var prefix = Path.GetFullPath(root) + Path.DirectorySeparatorChar;
        if (!full.StartsWith(prefix, StringComparison.Ordinal))
            throw new StoreException(Loc.F("registry.client.unsafe_path_in_the_registry", rel));
        return full;
    }

    /// <summary>The download's file extension (".tar.gz", ".zip", …), for the unpackers.</summary>
    public static string ExtensionOf(string url, string archive)
    {
        var name = url[(url.LastIndexOf('/') + 1)..].ToLowerInvariant();
        foreach (var ext in new[] { ".tar.gz", ".tar.xz", ".tar.bz2", ".tgz", ".txz", ".tar", ".zip", ".dmg", ".pkg", ".deb" })
            if (name.EndsWith(ext)) return ext;
        return "." + archive;
    }

    /// <summary>Registry ids are [a-z0-9-]; anything else could walk out of a store folder.</summary>
    public static bool IsValidId(string id)
        => id.Length > 0 && id.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '-');

    public static bool IsLocal(string source, out string path)
    {
        if (source.StartsWith("file://", StringComparison.OrdinalIgnoreCase)) { path = new Uri(source).LocalPath; return true; }
        path = source;
        return !source.Contains("://");
    }

    public static void WriteAtomic(string path, string text)
    {
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, text);
        File.Move(tmp, path, overwrite: true);
    }
}
