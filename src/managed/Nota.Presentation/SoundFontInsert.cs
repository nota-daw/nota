// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// What a SoundFont browser row does once its Nota Mosaic exists (specs/138 R5): import the row's
// file — an .sf2 through Sf2Importer (its first preset), an .sfz through SfzImporter — and give
// the Mosaic that program plus the envelope / filter the file asks for, as loading an SFZ in the
// card does. Only the file's preset data is read here; Mosaic's loader reads the samples in the
// background.

using Nota.Application;
using Nota.Application.Localization;
using Nota.Application.Mosaic;
using Nota.Engine;

namespace Nota.Presentation;

public static class SoundFontInsert
{
    /// <summary>The program and Mosaic parameters (by id) the file imports as, or null with a reason.</summary>
    public static (string Text, Dictionary<string, float> Params)? Import(string path, out string error)
    {
        error = "";
        SfzResult res;
        try { res = SoundFontEntryIsSfz(path) ? SfzImporter.Import(path) : Sf2Importer.Import(path); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            error = Loc.F("device.mosaic.couldnt_read_sfz", Path.GetFileName(path), ex.Message);
            return null;
        }
        if (res.Program.Zones.Count == 0)
        {
            error = Loc.F("device.mosaic.sfz_has_no_playable_zones", Path.GetFileName(path), res.Report.Summary());
            return null;
        }
        if (res.Program.Name.Length == 0) res.Program.Name = Path.GetFileNameWithoutExtension(path);
        return (res.Program.Serialize(), SfzImporter.ParamsFrom(res.Report));
    }

    /// <summary>Loads the file into the track's Nota Mosaic; null when done, else why not.</summary>
    public static string? IntoTrack(Track track, string path)
    {
        if (Import(path, out string error) is not var (text, values)) return error;
        if (!track.SetMosaicProgram(text, undoable: false)) return Loc.F("common.couldnt_load", Path.GetFileName(path));
        var d = track.Devices;
        for (int i = 0, n = d.GetPluginParameterCount(-1); i < n; i++)
            if (values.TryGetValue(d.GetPluginParameterId(-1, i), out float v)) d.SetPluginParameter(-1, i, v);
        return null;
    }

    /// <summary>Loads the file into chain <paramref name="chain"/>'s Nota Mosaic (an Instrument Rack chain or
    /// a Drum Rack pad on the track); null when done, else why not.</summary>
    public static string? IntoChain(Track track, int chain, string path)
    {
        if (chain < 0) return Loc.F("common.couldnt_load", Path.GetFileName(path));
        if (Import(path, out string error) is not var (text, values)) return error;
        if (!track.Rack.GetChainInstrumentTarget(chain)?.Instrument?.SetMosaicProgram(text, undoable: false) ?? true)
            return Loc.F("common.couldnt_load", Path.GetFileName(path));
        var rack = track.Rack;
        for (int i = 0, n = rack.GetChainInstrumentParameterCount(chain); i < n; i++)
            if (values.TryGetValue(rack.GetChainInstrumentParameterId(chain, i), out float v)) rack.SetChainInstrumentParameter(chain, i, v);
        return null;
    }

    /// <summary>A browser row just made a Nota Mosaic track: a SoundFont row loads its file into it.</summary>
    public static void IntoTrack(Track track, BrowserItem item)
    {
        if (item.IsSoundFont && track.Id > 0) IntoTrack(track, item.SoundFontPath);
    }

    /// <summary>A browser row just made a rack chain on track <paramref name="trackId"/>: a SoundFont
    /// row loads its file into it. Null when done (or not a SoundFont row), else why not.</summary>
    public static string? IntoChain(TrackCollection tracks, int trackId, int chain, BrowserItem item) =>
        item.IsSoundFont && tracks.FindById(trackId) is { } track ? IntoChain(track, chain, item.SoundFontPath) : null;

    private static bool SoundFontEntryIsSfz(string path) => SoundFontEntry.IsSfzPath(path);
}
