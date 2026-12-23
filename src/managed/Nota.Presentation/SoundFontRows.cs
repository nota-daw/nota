// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The SoundFont file rows of the Files tab (specs/138): .sf2 / .sfz files in the browser's
// sample folders and disk browse list use <see cref="FileItem"/> with
// <see cref="BrowserItemKind.SoundFont"/>, so dragging one inserts a Nota Mosaic with it loaded.
// SoundFonts are files, not Instruments-tab devices.

using Nota.Application;
using Nota.Application.Localization;

namespace Nota.Presentation;

public static class SoundFontRows
{
    /// <summary>Whether <paramref name="path"/> names a SoundFont file: an .sf2 bank or an .sfz program.</summary>
    public static bool IsSoundFontFile(string path)
        => path.EndsWith(".sf2", StringComparison.OrdinalIgnoreCase)
           || path.EndsWith(".sfz", StringComparison.OrdinalIgnoreCase);

    /// <summary>A Files-tab row for a SoundFont file, or null for any other file.
    /// <paramref name="size"/> is set only for the browse list, so tree rows stay out of
    /// <c>IsBrowseRow</c> (which keys on Size).</summary>
    public static BrowserItem? FileRow(string path, int depth, long? size = null)
        => IsSoundFontFile(path) ? FileItem(path, depth, size) : null;

    /// <summary>A Files-tab row for a SoundFont file: opens in Nota Mosaic carrying the file path.
    /// <paramref name="size"/> is set only for the browse list, so tree rows stay out of
    /// <c>IsBrowseRow</c> (which keys on Size).</summary>
    public static BrowserItem FileItem(string path, int depth, long? size = null)
    {
        long bytes = 0;
        try { bytes = new FileInfo(path).Length; } catch { }
        bool sfz = path.EndsWith(".sfz", StringComparison.OrdinalIgnoreCase);
        return new BrowserItem
        {
            Name = Path.GetFileName(path),
            Kind = BrowserItemKind.SoundFont,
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
}
