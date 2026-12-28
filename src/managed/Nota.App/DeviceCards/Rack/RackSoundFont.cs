// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// A built-in instrument row dropped on a rack card, in place of the rack's own calls: a SoundFont
// row (specs/138) puts a Nota Mosaic with the file in it on a chain, the empty chain area or a
// Drum Rack pad, as the instruments panel does. The file is imported before the rack changes, so
// one that won't load leaves the rack as it was and says why in the status line.

using Nota.Application;
using Nota.Application.Localization;
using Nota.Presentation;

namespace Nota.App;

internal static class RackSoundFont
{
    /// <summary>Chain <paramref name="chain"/>'s instrument becomes the row's; false when the rack
    /// refused it or the row's file won't load.</summary>
    internal static bool SetChainInstrument(IRackAccess rack, int chain, BrowserItem item, DeviceCardContext ctx)
    {
        if (!TryPrepare(item, ctx, out var import) || !rack.SetChainInstrument(chain, item.BuiltinKind)) return false;
        Load(rack, chain, import, ctx);
        return true;
    }

    /// <summary>A new chain playing the row's instrument, in place of chain <paramref name="replaced"/>
    /// (−1: none); the new chain, or −1 when the rack refused it or the row's file won't load (then
    /// <paramref name="replaced"/> stays).</summary>
    internal static int ReplaceChain(IRackAccess rack, int replaced, BrowserItem item, DeviceCardContext ctx)
    {
        if (!TryPrepare(item, ctx, out var import)) return -1;
        if (replaced >= 0) rack.RemoveChain(replaced);
        int chain = rack.AddChain(item.BuiltinKind);
        Load(rack, chain, import, ctx);
        return chain;
    }

    // A SoundFont row's import: false, with the reason in the status line, when the file won't
    // load. Any other row: true, with no import.
    private static bool TryPrepare(BrowserItem item, DeviceCardContext ctx, out SoundFontImport? import)
    {
        import = SoundFontInsert.Prepare(item, out string? why);
        if (why is not null) ctx.Status(why);
        return why is null;
    }

    // Gives the chain's new Nota Mosaic the import (none: nothing to do) and opens the import
    // report on its card.
    private static void Load(IRackAccess rack, int chain, SoundFontImport? import, DeviceCardContext ctx)
    {
        if (import is null || chain < 0 || rack.ChainInstrumentKind(chain) != MosaicModel.Kind) return;
        if (rack.BindInstrument?.Invoke(chain)?.Instrument is { } instrument && SoundFontInsert.ApplyTo(instrument, import))
            MosaicInstrumentCard.SetImportReport(instrument.Edit().Place.Project, ctx.TrackId, import.Report);
        else
            ctx.Status(Loc.F("common.couldnt_load", System.IO.Path.GetFileName(import.Report.File)));
    }
}
