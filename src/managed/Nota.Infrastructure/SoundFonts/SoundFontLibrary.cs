// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The SoundFont files in the browser's sample folders (specs/134, 138). A scan walks the sample
// folders the Files tab shows (subfolders too) for .sf2 and .sfz files and lists each .sf2's
// presets with Sf2Header, which reads a few kilobytes however big the file. What it learns is kept
// in <data dir>/soundfont-index.json so the next start re-reads only files whose size or modified
// time changed.

using System.Text.Json;
using Nota.Application;
using Nota.Application.SoundFont;

namespace Nota.Infrastructure.SoundFonts;

public sealed class SoundFontLibrary : ISoundFontLibrary
{
    private const int IndexVersion = 1;
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    private readonly ISettingsService? _settings;
    private readonly IReadOnlyList<string>? _fixedFolders;
    private readonly string _indexPath;
    private readonly SemaphoreSlim _scan = new(1, 1);
    private readonly object _gate = new();
    private Task? _waiting; // a scan queued behind the running one: later requests share it
    private volatile IReadOnlyList<SoundFontEntry> _entries = [];
    private volatile bool _scanned; // a scan has finished: _entries is the folders' contents

    public SoundFontLibrary(ISettingsService settings)
        : this(settings, Path.Combine(NotaPaths.DataDir, "soundfont-index.json")) { }

    /// <summary>Scans the settings' sample folders, keeping the index at <paramref name="indexPath"/> (tests).</summary>
    public SoundFontLibrary(ISettingsService settings, string indexPath)
    {
        _settings = settings;
        _indexPath = indexPath;
    }

    /// <summary>For tests: fixed folders and index file.</summary>
    public SoundFontLibrary(IReadOnlyList<string> folders, string indexPath)
    {
        _fixedFolders = folders;
        _indexPath = indexPath;
    }

    /// <summary>Scans now, and again whenever a Settings change alters the sample folders (the
    /// app's start). A failed scan goes to <paramref name="onError"/>.</summary>
    public static void Follow(ISoundFontLibrary library, ISettingsService settings, Action<Exception> onError)
    {
        var scanned = library.Folders.ToList();
        async void Scan()
        {
            try { await library.ScanAsync(); }
            catch (Exception e) { onError(e); }
        }
        void Check()
        {
            var folders = library.Folders.ToList();
            if (folders.SequenceEqual(scanned)) return;
            scanned = folders;
            Scan();
        }
        Scan();
        settings.Changed += Check;
        settings.SampleFoldersChanged += Check;
    }

    public event Action? Changed;

    public IReadOnlyList<SoundFontEntry> Entries => _entries;

    public IReadOnlyList<string> Folders
    {
        get
        {
            if (_fixedFolders is not null) return _fixedFolders;
            return _settings!.ResolvedSampleFolders().Select(f => f.Path).ToList();
        }
    }

    public SoundFontEntry? FindByName(string fileName, long? size = null)
    {
        var hit = Pick(_entries, fileName, size);
        if (hit is not null || _scanned) return hit;
        // No scan has finished yet (a project opened at start): look in the folders themselves.
        return Pick(FindOnDisk(fileName), fileName, size);
    }

    private static SoundFontEntry? Pick(IEnumerable<SoundFontEntry> entries, string fileName, long? size)
    {
        var named = entries.Where(e => string.Equals(Path.GetFileName(e.Path), fileName, StringComparison.OrdinalIgnoreCase)).ToList();
        return (size is long s ? named.FirstOrDefault(e => e.Size == s) : null) ?? named.FirstOrDefault();
    }

    private List<SoundFontEntry> FindOnDisk(string fileName)
    {
        var found = new List<SoundFontEntry>();
        if (fileName.Length == 0) return found;
        var options = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, MatchCasing = MatchCasing.CaseInsensitive };
        foreach (string folder in Folders)
        {
            try
            {
                if (!Directory.Exists(folder)) continue;
                foreach (string file in Directory.EnumerateFiles(folder, fileName, options))
                {
                    var info = new FileInfo(file);
                    found.Add(new SoundFontEntry(file, Path.GetFileNameWithoutExtension(file), Path.GetFileName(folder.TrimEnd('/', '\\')),
                        info.Length, info.LastWriteTimeUtc, "", [], Sf2Status.Playable));
                }
            }
            catch (Exception) { /* an unreadable folder is skipped */ }
        }
        return found;
    }

    /// <summary>Requests made while a scan waits for the running one share it: a burst of them
    /// costs one more scan, not one each.</summary>
    public Task ScanAsync(CancellationToken ct = default)
    {
        lock (_gate)
        {
            if (_waiting is { } queued) return queued;
            var next = Task.Run(() => RunScanAsync(ct));
            _waiting = next;
            return next;
        }
    }

    private async Task RunScanAsync(CancellationToken ct)
    {
        // Running now (or cancelled while waiting): a later request queues a fresh scan.
        try { await _scan.WaitAsync(ct).ConfigureAwait(false); }
        finally { lock (_gate) _waiting = null; }
        try
        {
            var next = Scan(ct);
            bool same = next.SequenceEqual(_entries, EntryComparer.Instance);
            _entries = next;
            _scanned = true;
            if (!same) Changed?.Invoke();
        }
        finally { _scan.Release(); }
    }

    private List<SoundFontEntry> Scan(CancellationToken ct)
    {
        var known = LoadIndex();
        var found = new List<SoundFontEntry>();
        var seen = new HashSet<string>(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        bool dirty = !File.Exists(_indexPath);
        foreach (string folder in Folders)
        {
            IEnumerable<string> files;
            try
            {
                if (!Directory.Exists(folder)) continue;
                files = Directory.EnumerateFiles(folder, "*.*", new EnumerationOptions
                {
                    RecurseSubdirectories = true, IgnoreInaccessible = true, MatchCasing = MatchCasing.CaseInsensitive,
                }).Where(f => f.EndsWith(".sf2", StringComparison.OrdinalIgnoreCase) || SoundFontEntry.IsSfzPath(f)).ToList();
                // An .sfz that another one #includes is a piece of that program, not one of its own.
                if (files.Any(SoundFontEntry.IsSfzPath))
                {
                    var top = new HashSet<string>(Nota.Application.Mosaic.SfzImporter.TopLevel(folder), seen.Comparer);
                    files = files.Where(f => !SoundFontEntry.IsSfzPath(f) || top.Contains(f)).ToList();
                }
            }
            catch (Exception) { continue; } // an unreadable folder is skipped; the rest still scan
            foreach (string file in files)
            {
                ct.ThrowIfCancellationRequested();
                if (!seen.Add(file)) continue; // the same file under two listed folders
                SoundFontEntry? entry;
                try
                {
                    var info = new FileInfo(file);
                    if (known.TryGetValue(file, out var k) && k.Size == info.Length && k.Modified == info.LastWriteTimeUtc)
                        entry = k;
                    else
                    {
                        dirty = true;
                        // An .sfz is text the Mosaic importer reads when it's inserted; an .sf2's presets are listed now.
                        var h = SoundFontEntry.IsSfzPath(file)
                            ? new Sf2Header(info.Length > 0 ? Sf2Status.Playable : Sf2Status.Invalid, "", [])
                            : Sf2Header.Read(file);
                        entry = new SoundFontEntry(file, Path.GetFileNameWithoutExtension(file), Path.GetFileName(folder.TrimEnd('/', '\\')),
                            info.Length, info.LastWriteTimeUtc, h.BankName, h.Presets, h.Status);
                    }
                }
                catch (Exception) { continue; }
                found.Add(entry with { Folder = Path.GetFileName(folder.TrimEnd('/', '\\')) });
            }
        }
        found.Sort((a, b) => string.Compare(a.DisplayName, b.DisplayName, StringComparison.CurrentCultureIgnoreCase));
        if (dirty || found.Count != known.Count) SaveIndex(found);
        return found;
    }

    // ---- the index ---------------------------------------------------------------------------
    private sealed record IndexPreset(int Bank, int Program, string Name);
    private sealed record IndexFile(string Path, long Size, DateTime Modified, string Status, string BankName, List<IndexPreset> Presets);
    private sealed record IndexDoc(int Version, List<IndexFile> Files);

    private Dictionary<string, SoundFontEntry> LoadIndex()
    {
        var map = new Dictionary<string, SoundFontEntry>(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        try
        {
            if (!File.Exists(_indexPath)) return map;
            var doc = JsonSerializer.Deserialize<IndexDoc>(File.ReadAllText(_indexPath), Json);
            if (doc is not { Version: IndexVersion }) return map;
            foreach (var f in doc.Files)
                if (Enum.TryParse<Sf2Status>(f.Status, out var st))
                    map[f.Path] = new SoundFontEntry(f.Path, Path.GetFileNameWithoutExtension(f.Path), "", f.Size, f.Modified, f.BankName,
                        f.Presets.Select(p => new Sf2Preset(p.Name, p.Bank, p.Program)).ToList(), st);
        }
        catch (Exception) { map.Clear(); } // a damaged index is rebuilt by the scan
        return map;
    }

    private void SaveIndex(List<SoundFontEntry> entries)
    {
        try
        {
            var doc = new IndexDoc(IndexVersion, entries.Select(e => new IndexFile(e.Path, e.Size, e.Modified, e.Status.ToString(),
                e.BankName, e.Presets.Select(p => new IndexPreset(p.Bank, p.Program, p.Name)).ToList())).ToList());
            Directory.CreateDirectory(Path.GetDirectoryName(_indexPath)!);
            File.WriteAllText(_indexPath, JsonSerializer.Serialize(doc, Json));
        }
        catch (Exception) { /* best effort: the next start scans again */ }
    }

    private sealed class EntryComparer : IEqualityComparer<SoundFontEntry>
    {
        public static readonly EntryComparer Instance = new();
        public bool Equals(SoundFontEntry? a, SoundFontEntry? b) =>
            a is not null && b is not null && a.Path == b.Path && a.Size == b.Size && a.Modified == b.Modified
            && a.Status == b.Status && a.Folder == b.Folder;
        public int GetHashCode(SoundFontEntry e) => e.Path.GetHashCode();
    }
}
