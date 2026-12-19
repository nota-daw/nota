// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// What a SoundFont dropped on a Nota Mosaic card does (specs/138): a Browser SoundFont row or
// an .sf2 file from File Explorer loads the file's first preset into that Mosaic, like an SFZ
// drop. The hook claims SoundFont drags before the card's general drop hook so an .sf2 file
// doesn't fall into the multisample-folder path.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Nota.Application;
using Nota.Application.Localization;
using Nota.Application.Mosaic;
using Nota.Presentation;

namespace Nota.App;

internal static class MosaicCardSoundFont
{
    /// <summary>The program, parameters and report a SoundFont file imports as, or null with
    /// the reason. SFZ keeps its installed-pack references; SF2 goes through the shared import.</summary>
    public static SoundFontImport? Prepare(string path, IMosaicPacks? packs, out string error)
    {
        error = "";
        if (!SoundFontEntry.IsSfzPath(path)) return SoundFontInsert.Import(path, out error);
        SfzResult res;
        try { res = SfzImporter.Import(path, null, packs is null ? null : packs.ToRef); }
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
        res.Program.SourceRef = packs?.ToRef(path) ?? path;
        return new SoundFontImport(res.Program.Serialize(), SfzImporter.ParamsFrom(res.Report), res.Report);
    }

    /// <summary>Whether an import report has something worth opening on its own: missing samples,
    /// ignored features, or regions that didn't come in. A clean import keeps the Voices rail.</summary>
    internal static bool NeedsReport(SfzImportReport report)
        => report.Missing > 0 || report.Ignored.Count > 0 || report.Imported < report.Regions;

    /// <summary>The report rows after Regions / Imported / Groups: SFZ-only fields stay out of
    /// an SF2 report, and Missing shows only when something is missing. Labels come from the card
    /// so its localization allow-list entries stay where they are.</summary>
    internal static IEnumerable<(string Label, string Value, IBrush? Ink)> ReportRows(
        SfzImportReport report, bool sf2, string include, string ccSets, string paths, string missing)
    {
        if (!sf2)
        {
            yield return (include, report.Includes.ToString(NotaNum.Culture), null);
            yield return (ccSets, report.CcState.Count == 0 ? "—" : $"{report.CcState.Count} · via set_cc", null);
            yield return (paths, report.PathsFixed.ToString(NotaNum.Culture), null);
        }
        if (report.Missing > 0) yield return (missing, report.Missing.ToString(NotaNum.Culture), NotaPalette.DangerBright);
    }

    /// <summary>Claims SoundFont drags on a Mosaic card: a Browser SoundFont row or an .sf2
    /// file from Explorer; other drags fall through to the card's general drop hook.</summary>
    public static void Hook(Control target, Control overlay, DeviceCardContext ctx, Action<string> load)
    {
        void Show(string name)
        {
            overlay.IsVisible = true;
            if (overlay.Tag is Action<string, string, string?> set)
                set(Loc.T("device.mosaic.release_to_load_the_soundfont"), name, Loc.T("device.mosaic.its_zones_replace_the_instruments"));
        }
        string? PathOf(DragEventArgs e, out string name)
        {
            var item = BrowserView.CurrentDrag;
            string? path = item is { IsSoundFont: true } sf ? sf.SoundFontPath
                : item is null && BrowserView.IsAcceptableDrag(e)
                    ? BrowserView.ExternalPaths(e).FirstOrDefault(p => p.EndsWith(".sf2", StringComparison.OrdinalIgnoreCase) && File.Exists(p))
                    : null;
            name = path is null ? "" : Path.GetFileName(path);
            return path;
        }
        DragDrop.AddDragOverHandler(target, (_, e) =>
        {
            if (PathOf(e, out string name) is null) return;
            e.DragEffects = DragDropEffects.Copy;
            e.Handled = true;
            ctx.HideDropGlow();
            Show(name);
        });
        DragDrop.AddDragLeaveHandler(target, (_, _) => overlay.IsVisible = false);
        DragDrop.AddDropHandler(target, (sender, e) =>
        {
            overlay.IsVisible = false;
            if (PathOf(e, out _) is not { } path) return;
            e.Handled = true;
            load(path);
        });
    }
}
