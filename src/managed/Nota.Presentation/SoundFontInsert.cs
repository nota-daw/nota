// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// What a SoundFont browser row does once its Nota Mosaic exists (specs/138 R5): import the row's
// file — an .sf2 through Sf2Importer (its first preset), an .sfz through SfzImporter — and give
// the Mosaic that program plus the envelope / filter the file asks for, as loading an SFZ in the
// card does. Only the file's preset data is read here; Mosaic's loader reads the samples in the
// background.
//
// The import runs on a worker thread: the browser starts it when a row is selected (Prefetch),
// and the insert that follows takes the finished result — once, and only while it is fresh:
// any other insert imports the file as it is then (an SFZ's includes and samples may have
// changed). Inserts import first, so a file that won't load changes nothing.

using Nota.Application;
using Nota.Application.Localization;
using Nota.Application.Mosaic;
using Nota.Engine;

namespace Nota.Presentation;

/// <summary>A SoundFont file imported for a Nota Mosaic: the program text, the Mosaic parameters
/// (by id) and the import report the card shows.</summary>
public sealed record SoundFontImport(string Text, IReadOnlyDictionary<string, float> Params, SfzImportReport Report);

public static class SoundFontInsert
{
    private const int Kept = 8;   // prefetches waiting for their insert
    private static readonly TimeSpan Fresh = TimeSpan.FromSeconds(30);
    private static readonly object Gate = new();
    private static readonly List<(string Key, DateTime Started, Task<(SoundFontImport? Import, string Error)> Task)> Waiting = new();

    /// <summary>The program, parameters and report the file imports as, or null with a reason.
    /// Reads the file: call it off the UI thread.</summary>
    public static SoundFontImport? Import(string path, out string error)
    {
        error = "";
        SfzResult res;
        try { res = SoundFontEntry.IsSfzPath(path) ? SfzImporter.Import(path) : Sf2Importer.Import(path); }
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
        return new SoundFontImport(res.Program.Serialize(), SfzImporter.ParamsFrom(res.Report), res.Report);
    }

    /// <summary>Starts importing a SoundFont row's file in the background (the browser selected it),
    /// so the insert that follows finds it ready. Any other row, or none: nothing.</summary>
    public static void Prefetch(BrowserItem? item)
    {
        if (item is not { IsSoundFont: true }) return;
        string path = item.SoundFontPath, key = KeyOf(path);
        lock (Gate)
        {
            Waiting.RemoveAll(w => w.Key == key || DateTime.UtcNow - w.Started > Fresh);
            Waiting.Add((key, DateTime.UtcNow, Task.Run(() => (Import(path, out string error), error))));
            if (Waiting.Count > Kept) Waiting.RemoveAt(0);
        }
    }

    /// <summary>The file's import — the one a fresh prefetch started (used once), else one made now —
    /// or null with a reason.</summary>
    public static SoundFontImport? Prepare(string path, out string error)
    {
        if (Take(path) is { } prefetched)
        {
            (var done, error) = prefetched.GetAwaiter().GetResult();
            return done;
        }
        return Import(path, out error);
    }

    /// <summary>A SoundFont row's import: null with a null error for any other row, null with a
    /// reason when the file won't load.</summary>
    public static SoundFontImport? Prepare(BrowserItem item, out string? error)
    {
        error = null;
        if (!item.IsSoundFont) return null;
        var import = Prepare(item.SoundFontPath, out string why);
        if (import is null) error = why;
        return import;
    }

    /// <summary>Gives the track's Nota Mosaic the import. False when the engine refused it.</summary>
    public static bool Apply(Track track, SoundFontImport import)
    {
        if (!track.SetMosaicProgram(import.Text, undoable: false)) return false;
        var d = track.Devices;
        for (int i = 0, n = d.GetPluginParameterCount(-1); i < n; i++)
            if (import.Params.TryGetValue(d.GetPluginParameterId(-1, i), out float v)) d.SetPluginParameter(-1, i, v);
        return true;
    }

    /// <summary>Gives chain <paramref name="chain"/>'s Nota Mosaic (an Instrument Rack chain or a
    /// Drum Rack pad) the import. False when there is no such Mosaic.</summary>
    public static bool ApplyToChain(Track track, int chain, SoundFontImport import) =>
        chain >= 0 && track.Rack.GetChainInstrumentTarget(chain)?.Instrument is { } instrument && ApplyTo(instrument, import);

    /// <summary>Gives a rack chain's Nota Mosaic (at any rack level) the import. False when it isn't one.</summary>
    public static bool ApplyTo(ChainInstrument instrument, SoundFontImport import)
    {
        if (!instrument.SetMosaicProgram(import.Text, undoable: false)) return false;
        var edit = instrument.Edit();
        for (int i = 0, n = edit.Count; i < n; i++)
            if (import.Params.TryGetValue(edit.Id(i), out float v)) edit.Set(i, v);
        return true;
    }

    /// <summary>Loads the file into chain <paramref name="chain"/>'s Nota Mosaic; null when done, else why not.</summary>
    public static string? IntoChain(Track track, int chain, string path)
    {
        if (Prepare(path, out string error) is not { } import) return error;
        return ApplyToChain(track, chain, import) ? null : Loc.F("common.couldnt_load", Path.GetFileName(path));
    }

    // The prefetch of the file as it is on disk now, if one started lately; it is used once.
    private static Task<(SoundFontImport? Import, string Error)>? Take(string path)
    {
        string key = KeyOf(path);
        lock (Gate)
        {
            int at = Waiting.FindIndex(w => w.Key == key && DateTime.UtcNow - w.Started <= Fresh);
            if (at < 0) return null;
            var task = Waiting[at].Task;
            Waiting.RemoveAt(at);
            return task;
        }
    }

    private static string KeyOf(string path)
    {
        try
        {
            var f = new FileInfo(path);
            return f.Exists ? $"{path}|{f.LastWriteTimeUtc.Ticks}|{f.Length}" : path + "|missing";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return path;
        }
    }
}

/// <summary>The SoundFont side of the browser's inserts (DeviceInsertService): a SoundFont row's
/// file is imported before anything changes, so one that won't load leaves the project as it was
/// and the insert says why; a loaded one hands its import report to the card.</summary>
public sealed class SoundFontLoads
{
    private (BrowserItem Item, string Why)? _failed;   // the last row whose file wouldn't load

    /// <summary>A SoundFont row loaded into a Nota Mosaic on this track: the import report for its card.</summary>
    public event Action<int, SfzImportReport>? Imported;

    /// <summary>The row's import, before anything changes. False only for a SoundFont row whose file
    /// won't load (<see cref="CouldntLoad"/> then says why).</summary>
    public bool Prepare(BrowserItem item, out SoundFontImport? import)
    {
        import = SoundFontInsert.Prepare(item, out string? why);
        _failed = why is null ? null : (item, why);
        return why is null;
    }

    /// <summary>A new track playing <paramref name="kind"/>, its Nota Mosaic given the import, if any.</summary>
    public Track AddInstrument(TrackCollection tracks, InstrumentKind kind, SoundFontImport? import)
    {
        var track = tracks.AddInstrument(kind);
        if (import is not null && SoundFontInsert.Apply(track, import)) Imported?.Invoke(track.Id, import.Report);
        return track;
    }

    /// <summary>The track's instrument becomes <paramref name="kind"/>, its Nota Mosaic given the
    /// import, if any. False when the track refused the instrument.</summary>
    public bool SetInstrument(Track track, int kind, SoundFontImport? import)
    {
        if (!track.Devices.TrySetBuiltinInstrument(kind)) return false;
        if (import is not null && SoundFontInsert.Apply(track, import)) Imported?.Invoke(track.Id, import.Report);
        return true;
    }

    /// <summary>A new chain playing <paramref name="kind"/> on the rack of track
    /// <paramref name="trackId"/>, its Nota Mosaic given the import, if any; the chain, or −1.</summary>
    public int AddChain(int trackId, InstrumentRack rack, int kind, SoundFontImport? import)
    {
        int chain = rack.AddChain(kind);
        if (import is not null && chain >= 0 && rack.GetChainInstrumentTarget(chain)?.Instrument is { } instrument
            && SoundFontInsert.ApplyTo(instrument, import))
            Imported?.Invoke(trackId, import.Report);
        return chain;
    }

    /// <summary>A failed insert of <paramref name="item"/>: why its file wouldn't load, else that it couldn't load.</summary>
    public InsertResult CouldntLoad(BrowserItem item)
    {
        string why = _failed is { } f && ReferenceEquals(f.Item, item) ? f.Why : Loc.F("common.couldnt_load", item.Name);
        _failed = null;
        return InsertResult.Fail(why);
    }
}
