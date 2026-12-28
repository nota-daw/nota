// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// A Nota Mosaic playing an SF2 names its file by path (specs/134 R12, 138). When a project opens
// on another machine, or after the file moved, the path no longer exists: look the file up by
// name in the browser's sample folders and read that one instead, saying so. Nothing found: the
// program is kept as saved, and the card's missing-samples panel offers Locate….

using System.IO;
using Nota.Application;
using Nota.Application.Localization;
using Nota.Application.Mosaic;
using Nota.Engine;

namespace Nota.Infrastructure.SoundFonts;

public static class SoundFontRelink
{
    /// <summary>A Nota Mosaic playing an SF2 (specs/138) whose file is gone: its program, reading the
    /// same-named file from the browser's sample folders instead (a warning is added); else null.</summary>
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

    /// <summary>Relinks every SF2 Mosaic of a loaded track: its own instrument, the chains of an
    /// Instrument or Drum Rack, and the pads of a Drum Rack inside an Instrument Rack chain.</summary>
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
        RelinkChains(rack.ChainCount, rack.GetChainInstrumentKind, c => rack.GetChainInstrumentTarget(c)?.Instrument, library, warn);
    }

    // The Mosaics of a rack's chains; a chain holding a Drum Rack (racks nest one level) has its
    // pads walked too.
    private static void RelinkChains(int count, Func<int, int> kindOf, Func<int, ChainInstrument?> instrumentOf,
        ISoundFontLibrary library, Action<string> warn)
    {
        for (int c = 0; c < count; c++)
        {
            if (instrumentOf(c) is not { } chain) continue;
            if (kindOf(c) == MosaicModel.Kind && ResolveMosaic(chain.GetMosaicProgram(), library, warn) is { } text)
                chain.SetMosaicProgram(text, undoable: false);
            else if (chain.DrumRack is { } drums)
                RelinkChains(drums.ChainCount, drums.GetChainInstrumentKind, i => drums.GetChainInstrumentTarget(i)?.Instrument, library, warn);
        }
    }

    /// <summary>The file name of a saved path, whichever system wrote it: a project saved on Windows
    /// names its file with backslashes, which Path.GetFileName on macOS and Linux keeps.</summary>
    public static string FileName(string path) => path[(path.LastIndexOfAny(['/', '\\']) + 1)..];
}
