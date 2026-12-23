// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// SoundFont browser rows audition as Nota Mosaic playing the file's first preset (specs/138):
// import the program plus the file's envelope and filter settings (the parameters an inserted
// track gets), key the audition by the file's stamp so a changed file renders again, and do the
// file read inside the plan's build so selecting a row never blocks the browser.

using Nota.Application;
using Nota.Application.Localization;
using Nota.Application.Mosaic;
using Nota.Engine;
using System.Collections.Generic;
using System.IO;

namespace Nota.Infrastructure;

internal static class SoundFontAudition
{
    /// <summary>Cache key for a SoundFont subject; changes when the file's size or mtime does.</summary>
    internal static string Key(string path)
    {
        long stamp = 0;
        try { var fi = new FileInfo(path); stamp = fi.LastWriteTimeUtc.Ticks ^ fi.Length; } catch { }
        return $"soundfont:{path}@{stamp}";
    }

    internal static (PresetDocument? Doc, string Error) Load(string path, string name)
    {
        bool sfz = SoundFontEntry.IsSfzPath(path);
        try
        {
            var res = sfz ? SfzImporter.Import(path) : Sf2Importer.Import(path);
            if (res.Program.Zones.Count == 0)
                return (null, Loc.F("device.mosaic.sfz_has_no_playable_zones", Path.GetFileName(path), res.Report.Summary()));
            if (res.Program.Name.Length == 0) res.Program.Name = name;
            if (sfz) res.Program.SourceRef = path;
            var doc = new PresetDocument
            {
                Type = "builtin-instrument",
                BuiltinKind = MosaicModel.Kind,
                MosaicProgram = res.Program.Serialize(),
                NamedParams = SfzImporter.ParamsFrom(res.Report),
            };
            return (doc, "");
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            return (null, Loc.F("device.mosaic.couldnt_read_sfz", Path.GetFileName(path), ex.Message));
        }
    }

    /// <summary>Builds the preview chain on a worker: the import and its parameters run here, not in Plan.</summary>
    internal static bool Build(string path, string name, AuditionRig rig)
    {
        var (doc, _) = Load(path, name);
        if (doc is null) return false;
        if (!rig.SetInstrument(MosaicModel.Kind)) return false;
        foreach (var (id, value) in doc.NamedParams ?? new Dictionary<string, float>())
            if (!InstrumentView.IsViewParam(id)) rig.InstrumentParam(id, value);
        var prog = MosaicProgram.Parse(doc.MosaicProgram);
        return prog is not null && rig.SetMosaicProgram(prog.Serialize());
    }
}
