// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// External file drags onto the Browser (specs/020, 138): read the local paths from Avalonia's
// file list or, when a source has none (some Linux drag sources, #300), from its text or
// URI-list formats, and turn the audio, MIDI and SoundFont files into browser items.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using Nota.Application.Input;
using Nota.Application.Midi;
using Nota.Presentation;

namespace Nota.App;

internal static class BrowserExternalFiles
{
    internal const string DragSentinel = "nota-browser-item";
    private static readonly HashSet<string> AudioExts = new(StringComparer.OrdinalIgnoreCase)
    { ".wav", ".wave", ".aif", ".aiff", ".flac", ".mp3", ".ogg", ".m4a", ".aac" };

    internal static bool HasPathText(IDataTransfer data)
        => data.Formats.Any(f => f.Equals(DataFormat.Text) || UriListFormat(f) is not null);

    private static DataFormat<byte[]>? UriListFormat(DataFormat f)
        => f is DataFormat<byte[]> b && b.Kind == DataFormatKind.Platform
           && DroppedFilePaths.UriListMimeTypes.Contains(f.Identifier) ? b : null;

    /// <summary>Local paths (files or folders) an external drag carries; <paramref name="onUnnamed"/>
    /// gets the formats when a drag named no files.</summary>
    internal static List<string> Paths(DragEventArgs e, bool isBrowserDrag, Action<string>? onUnnamed)
    {
        var paths = new List<string>();
        var data = e.DataTransfer;
        if (data.Contains(DataFormat.File) && data.TryGetFiles() is { } files)
            foreach (var f in files)
                if (f.TryGetLocalPath() is { Length: > 0 } p) paths.Add(p);
        if (paths.Count > 0 || isBrowserDrag) return paths;
        foreach (var f in data.Formats)
        {
            string? text = f.Equals(DataFormat.Text) ? data.TryGetText()
                         : UriListFormat(f) is { } b ? DroppedFilePaths.Decode(data.TryGetValue(b))
                         : null;
            if (text is null || text == DragSentinel) continue;
            foreach (var p in DroppedFilePaths.Parse(text))
                if ((File.Exists(p) || Directory.Exists(p)) && !paths.Contains(p)) paths.Add(p);
        }
        if (paths.Count == 0) onUnnamed?.Invoke(string.Join(", ", data.Formats.Select(f => $"{f.Kind}:{f.Identifier}")));
        return paths;
    }

    // Audio, MIDI and SoundFont files carried by the drag; SoundFonts become Mosaic rows.
    private static List<string> Files(DragEventArgs e, bool isBrowserDrag)
        => Paths(e, isBrowserDrag, null).Where(p => AudioExts.Contains(Path.GetExtension(p))
                                       || MidiFileReader.IsMidiFile(p)
                                       || SoundFontRows.IsSoundFontFile(p)).ToList();

    /// <summary>The items a drop should load: the current browser item (any kind), or one
    /// synthesized Sample / MidiFile / SoundFont row per external file.</summary>
    internal static IReadOnlyList<BrowserItem> DroppedItems(DragEventArgs e, BrowserItem? current, bool isBrowserDrag)
    {
        if (current is { } item) return new[] { item };
        if (DeviceDrag.IsActive) return Array.Empty<BrowserItem>();   // a device card, not files
        var list = new List<BrowserItem>();
        foreach (var p in Files(e, isBrowserDrag))
            list.Add(SoundFontRows.FileRow(p, 0) ?? new BrowserItem
            {
                Name = Path.GetFileNameWithoutExtension(p),
                Kind = MidiFileReader.IsMidiFile(p) ? BrowserItemKind.MidiFile : BrowserItemKind.Sample,
                Path = p,
            });
        return list;
    }
}
