// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// SoundFont browser rows audition as Nota Mosaic playing the file's first preset (specs/138):
// import the program (metadata only; the audition rig reads the samples), key the audition by
// the file's stamp so a changed file renders again.

using Nota.Application;
using Nota.Application.Localization;
using Nota.Application.Mosaic;

namespace Nota.Infrastructure;

internal static class SoundFontAudition
{
    internal static (PresetDocument? Doc, string Key, string Error) Load(string path, string name)
    {
        bool sfz = SoundFontEntry.IsSfzPath(path);
        try
        {
            var res = sfz ? SfzImporter.Import(path) : Sf2Importer.Import(path);
            if (res.Program.Zones.Count == 0)
                return (null, "", Loc.F("device.mosaic.sfz_has_no_playable_zones", Path.GetFileName(path), res.Report.Summary()));
            if (res.Program.Name.Length == 0) res.Program.Name = name;
            if (sfz) res.Program.SourceRef = path;
            long stamp = 0;
            try { var fi = new FileInfo(path); stamp = fi.LastWriteTimeUtc.Ticks ^ fi.Length; } catch { }
            var doc = new PresetDocument { Type = "builtin-instrument", BuiltinKind = MosaicModel.Kind, MosaicProgram = res.Program.Serialize() };
            return (doc, $"soundfont:{path}@{stamp}", "");
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            return (null, "", Loc.F("device.mosaic.couldnt_read_sfz", Path.GetFileName(path), ex.Message));
        }
    }
}
