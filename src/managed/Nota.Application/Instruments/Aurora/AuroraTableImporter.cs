// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Importing a file as a Nota Aurora wavetable (specs/053): the decode and the table build
// run on a worker (they can take a moment for a long recording), then the table goes into
// the oscillator on the caller's thread as one undo step. The file picker and a drop both
// come here, so each says the same thing about a file it could not use.

using System;
using System.IO;
using System.Threading.Tasks;
using Nota.Application.Localization;
using Nota.Engine;

namespace Nota.Application;

public enum AuroraImportOutcome { Ok, Shortened, FirstFrames, Unreadable, Format, Silent, NotAurora }

public readonly record struct AuroraImportResult(AuroraImportOutcome Outcome, AuroraWavetableInfo Info)
{
    public bool Loaded => Outcome is AuroraImportOutcome.Ok or AuroraImportOutcome.Shortened or AuroraImportOutcome.FirstFrames;

    /// <summary>The one line the card shows; "" for a plain success.</summary>
    public string Message => Outcome switch
    {
        AuroraImportOutcome.Shortened => Loc.T("device.aurora.import_shortened_to_60_s"),
        AuroraImportOutcome.FirstFrames => Loc.T("device.aurora.import_first_256_frames"),
        AuroraImportOutcome.Format => Loc.T("device.aurora.import_couldnt_read_this_file"),
        AuroraImportOutcome.Unreadable => Loc.T("device.aurora.import_couldnt_read_this_file"),
        AuroraImportOutcome.Silent => Loc.T("device.aurora.import_this_file_is_silent"),
        AuroraImportOutcome.NotAurora => Loc.T("device.aurora.import_this_track_has_no"),
        _ => "",
    };
}

public static class AuroraTableImporter
{
    /// <summary>The file types a table can come from.</summary>
    public static readonly string[] Extensions = { ".wav", ".flac", ".mp3" };

    public static bool IsSupported(string path)
    {
        string ext = Path.GetExtension(path ?? "");
        foreach (var e in Extensions) if (string.Equals(ext, e, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    /// <summary>Builds the table on a worker and calls <paramref name="install"/> before
    /// disposing the temporary table handle. Call from the UI thread to install there.</summary>
    public static async Task<AuroraImportResult> ImportAsync(string path, Func<AuroraWavetable, bool> install)
    {
        if (!IsSupported(path)) return new(AuroraImportOutcome.Format, default);
        var (code, table) = await Task.Run(() =>
        {
            var result = AuroraWavetable.Build(path, out var wavetable);
            return (result, wavetable);
        });
        using var wavetable = table;
        if (code != AuroraWavetableResult.Ok || wavetable is null)
            return new(code switch
            {
                AuroraWavetableResult.Silent => AuroraImportOutcome.Silent,
                AuroraWavetableResult.UnsupportedFormat => AuroraImportOutcome.Format,
                _ => AuroraImportOutcome.Unreadable,
            }, default);
        var info = wavetable.GetInfo();
        if (!install(wavetable)) return new(AuroraImportOutcome.NotAurora, info);
        var outcome = info.TruncatedFrames ? AuroraImportOutcome.FirstFrames
            : info.TruncatedLength ? AuroraImportOutcome.Shortened : AuroraImportOutcome.Ok;
        return new(outcome, info);
    }

    /// <summary>Picks built-in bank <paramref name="value"/> (the table parameter
    /// <paramref name="paramId"/> at <paramref name="paramIndex"/>) for oscillator
    /// <paramref name="osc"/>. When the oscillator was playing its imported table, it also goes
    /// back to the bank. The two are one undo step: undo brings back both the old bank and the
    /// imported table.</summary>
    public static void PickBank(InstrumentEdit instrument, int osc, int paramIndex, string paramId, float value)
    {
        if (!instrument.IsAvailable) return;
        if (instrument.InChain)
        {
            instrument.WriteParameters([(paramIndex, value)]);
            return;
        }

        var aurora = instrument.Track.Aurora;
        instrument.BeginWrite(paramId);
        try
        {
            if (aurora.TryGetTableInfo(osc, out var info) && info.UseCustom)
                aurora.SetSource(osc, false, undoable: true);
            // Switching table source can republish the instrument during this gesture.
            instrument.Track.Devices.SetPluginParameter(-1, paramIndex, value);
        }
        finally { instrument.Track.Automation.EndWrite(Nota.Engine.AutomationTarget.PluginParameter, -1, -1, paramId); }
    }
}
