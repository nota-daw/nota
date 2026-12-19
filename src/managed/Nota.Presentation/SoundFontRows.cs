// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The SoundFont rows of the instruments tab (specs/134, 138): one row per playable .sf2 / .sfz
// in the browser's sample folders, beside the built-ins. Each file is an entry of its own that
// opens in Nota Mosaic with that file loaded. Rebuilt whenever a scan changes the library.
// Files-tab rows (the sample folder tree and the disk browse list) use <see cref="FileItem"/>,
// so the same file dragged from either place inserts a Nota Mosaic.

using Nota.Application;
using Nota.Application.Localization;
using Nota.Application.SoundFont;

namespace Nota.Presentation;

public sealed class SoundFontRows
{
    private readonly List<BrowserItem> _tree;
    private readonly Action _changed;
    private readonly SynchronizationContext? _ui = SynchronizationContext.Current;

    /// <param name="tree">The instruments tab's rows, where the SoundFont rows go.</param>
    /// <param name="changed">Run on the UI thread after a scan changed the rows.</param>
    public SoundFontRows(ISoundFontLibrary? library, List<BrowserItem> tree, Action changed)
    {
        Library = library;
        _tree = tree;
        _changed = changed;
        if (library is not null) library.Changed += OnChanged;
    }

    /// <summary>The SoundFont files in the browser's sample folders (null where nothing scans them).</summary>
    public ISoundFontLibrary? Library { get; }

    /// <summary>Rescans the Sample folders for SoundFonts; the library raises Changed when the list differs.</summary>
    public Task RescanAsync() => Library?.ScanAsync() ?? Task.CompletedTask;

    /// <summary>Queues a SoundFont rescan without waiting for it.</summary>
    public void Rescan()
    {
        if (Library is not { } library) return;
        _ = library.ScanAsync().ContinueWith(static t => _ = t.Exception, CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
    }

    /// <summary>Whether <paramref name="path"/> names a SoundFont file: an .sf2 bank or an .sfz program.</summary>
    public static bool IsSoundFontFile(string path)
        => path.EndsWith(".sf2", StringComparison.OrdinalIgnoreCase)
           || path.EndsWith(".sfz", StringComparison.OrdinalIgnoreCase);

    /// <summary>A Files-tab row for a SoundFont file: a Nota Mosaic instrument carrying the file
    /// path. <paramref name="size"/> is set only for the browse list, so tree rows stay out of
    /// <c>IsBrowseRow</c> (which keys on Size).</summary>
    public static BrowserItem? FileRow(string path, int depth, long? size = null)
        => IsSoundFontFile(path) ? FileItem(path, depth, size) : null;

    /// <summary>A Files-tab row for a SoundFont file: a Nota Mosaic instrument carrying the file
    /// path. <paramref name="size"/> is set only for the browse list, so tree rows stay out of
    /// <c>IsBrowseRow</c> (which keys on Size).</summary>
    public static BrowserItem FileItem(string path, int depth, long? size = null)
    {
        long bytes = 0;
        try { bytes = new FileInfo(path).Length; } catch { }
        bool sfz = path.EndsWith(".sfz", StringComparison.OrdinalIgnoreCase);
        return new BrowserItem
        {
            Name = Path.GetFileName(path),
            Kind = BrowserItemKind.BuiltinInstrument,
            BuiltinKind = MosaicModel.Kind,
            Sub = sfz ? Loc.T("browser.soundfont_sfz") : Loc.T("browser.soundfont"),
            Tip = path,
            Path = path,
            Depth = depth,
            Size = size,
            SoundFontPath = path,
            SoundFontSize = bytes,
            DeviceCategory = DeviceCategories.ForPlugin(true, "sampler"),
            Keywords = string.Join(' ', "soundfont sf2 sfz sampler mosaic", Path.GetFileNameWithoutExtension(path)),
        };
    }

    private void OnChanged()
    {
        void Apply()
        {
            Rebuild();
            _changed();
        }
        if (_ui is null) Apply();
        else _ui.Post(_ => Apply(), null);
    }

    /// <summary>Replaces the SoundFont rows in the tree with the library's current ones.</summary>
    private void Rebuild()
    {
        _tree.RemoveAll(d => d.IsSoundFont);
        _tree.AddRange(Rows());
    }

    /// <summary>One row per playable file, for the instruments tab (empty without a library).</summary>
    public IEnumerable<BrowserItem> Rows()
    {
        if (Library is null) yield break;
        var playable = Library.Entries.Where(e => e.Status == Sf2Status.Playable).ToList();
        var shared = playable.GroupBy(e => e.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .Where(g => g.Count() > 1).Select(g => g.Key).ToHashSet(StringComparer.CurrentCultureIgnoreCase);
        foreach (var e in playable)
        {
            string format = e.IsSfz ? Loc.T("browser.soundfont_sfz") : Loc.T("browser.soundfont");
            string presetWords = string.Join(' ', e.Presets.Take(64).Select(p => p.Name));
            yield return new BrowserItem
            {
                Name = e.DisplayName,
                Kind = BrowserItemKind.BuiltinInstrument,
                BuiltinKind = MosaicModel.Kind,
                Sub = shared.Contains(e.DisplayName) ? Loc.F("browser.soundfont_in_folder", format, e.Folder) : format,
                Tip = e.IsSfz ? Loc.F("browser.soundfont_sfz_tip", e.Path) : Loc.F("browser.soundfont_tip", e.Presets.Count, e.Path),
                DeviceCategory = DeviceCategories.ForPlugin(true, "sampler"),
                Path = e.Path,
                SoundFontPath = e.Path,
                SoundFontSize = e.Size,
                Keywords = string.Join(' ', "soundfont sf2 sfz sampler mosaic", e.BankName, presetWords),
            };
        }
    }
}
