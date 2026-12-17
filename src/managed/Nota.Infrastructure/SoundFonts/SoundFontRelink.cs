// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// A Nota Mosaic playing an SF2 names its file by path (specs/134 R12, 138). When a project opens
// on another machine, or after the file moved, the path no longer exists: look the file up by
// name in the SoundFont folders and read that one instead, saying so. Nothing found: the program
// is kept as saved, and the card's missing-samples panel offers Locate….

using System.IO;
using Nota.Application;
using Nota.Application.Localization;
using Nota.Application.Mosaic;
using Nota.Engine;

namespace Nota.Infrastructure.SoundFonts;

public static class SoundFontRelink
{
    /// <summary>A Nota Mosaic playing an SF2 (specs/138) whose file is gone: its program, reading the
    /// same-named file from the SoundFont folders instead (a warning is added); else null.</summary>
    public static string? ResolveMosaic(string text, ISoundFontLibrary? library, Action<string> warn)
    {
        if (library is null || text.Length == 0) return null;
        var program = MosaicProgram.Parse(text);
        if (program.SourceKind != "sf2" || program.SourceRef.Length == 0 || File.Exists(program.SourceRef)) return null;
        string name = FileName(program.SourceRef);
        if (library.FindByName(name) is not { } found) return null;
        warn(Loc.F("soundfont.relinked", name, found.Folder));
        return Sf2Importer.Relink(program, found.Path).Serialize();
    }

    /// <summary>Relinks every SF2 Mosaic of a loaded track: its own instrument, and the chains of
    /// an Instrument or Drum Rack.</summary>
    public static void RelinkMosaics(Track track, ISoundFontLibrary? library, Action<string> warn)
    {
        if (library is null || track.Id <= 0) return;
        if (track.Devices.InstrumentKind == MosaicModel.Kind)
        {
            if (ResolveMosaic(track.GetMosaicProgram(), library, warn) is { } text) track.SetMosaicProgram(text, undoable: false);
            return;
        }
        if (track.Devices.InstrumentKind is not (3 or 4)) return;
        var rack = track.Rack;
        for (int c = 0; c < rack.ChainCount; c++)
            if (rack.GetChainInstrumentKind(c) == MosaicModel.Kind && rack.GetChainInstrumentTarget(c)?.Instrument is { } chain
                && ResolveMosaic(chain.GetMosaicProgram(), library, warn) is { } text)
                chain.SetMosaicProgram(text, undoable: false);
    }

    /// <summary>The file name of a saved path, whichever system wrote it: a project saved on Windows
    /// names its file with backslashes, which Path.GetFileName on macOS and Linux keeps.</summary>
    public static string FileName(string path) => path[(path.LastIndexOfAny(['/', '\\']) + 1)..];
}
