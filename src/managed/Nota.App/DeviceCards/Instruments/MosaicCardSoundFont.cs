// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// What a SoundFont dropped on a Nota Mosaic card does (specs/138): a Browser SoundFont row or
// an .sf2 file from File Explorer loads the file's first preset into that Mosaic, like an SFZ
// drop. The hook claims SoundFont drags before the card's general drop hook so an .sf2 file
// doesn't fall into the multisample-folder path.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Nota.Application;
using Nota.Application.Localization;
using Nota.Application.Mosaic;
using Nota.Presentation;
using Path = System.IO.Path;
using static Nota.App.DeviceCardKit;

namespace Nota.App;

internal static class MosaicCardSoundFont
{
    internal static readonly TimeSpan BannerAutoDismiss = TimeSpan.FromSeconds(6);

    /// <summary>Keeps ui.Report aligned with the current program serial (handling undo/redo and
    /// reopening another SoundFont on the same track) while keeping banner dismissal separate.</summary>
    internal static void RestoreReport(MosaicInstrumentCard.UiState ui, MosaicProgram prog, int serial)
    {
        if (ui.ReportSerial == serial) return;
        bool freshPending = ui.ReportSerial == -1;
        ui.ReportSerial = serial;
        if (prog.ImportReport is { } saved)
        {
            ui.Report = saved;
            if (!freshPending)
            {
                ui.ReportDismissed = true;
                ui.ReportOpen = false;
            }
        }
        else if (!freshPending)
        {
            ui.Report = null;
            ui.ReportOpen = false;
        }
    }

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

    /// <summary>Creates the Mosaic import banner with a working close hit area and auto-dismiss
    /// timer. Clicking Report opens the right-rail Import tab; closing only hides the banner.</summary>
    internal static Border CreateBanner(SfzImportReport? report, bool show, Action onReport, Action onDismiss)
    {
        var dot = new Ellipse { Width = 6, Height = 6, Fill = NotaPalette.Success, VerticalAlignment = VerticalAlignment.Center };
        var text = new TextBlock
        {
            Text = report?.Summary() ?? "", FontSize = 8, Foreground = TextPrimary,
            FontFamily = NotaFonts.ValuesFamily, VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        var reportBtn = new Border
        {
            Background = Brushes.Transparent, Padding = new Thickness(4, 1),
            Cursor = new Cursor(StandardCursorType.Hand), VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock { Text = Loc.T("device.mosaic.import_report_btn"), FontSize = 8, Foreground = TextPrimary },
        };
        var closeBtn = new Border
        {
            Name = "MosaicBannerClose",
            Background = Brushes.Transparent, Padding = new Thickness(4, 2),
            Cursor = new Cursor(StandardCursorType.Hand), VerticalAlignment = VerticalAlignment.Center,
            Child = new Glyph(GlyphKind.Close, 7) { Foreground = TextTertiary, VerticalAlignment = VerticalAlignment.Center },
        };
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto"), ColumnSpacing = 4 };
        grid.Children.Add(dot);
        Grid.SetColumn(text, 1); grid.Children.Add(text);
        Grid.SetColumn(reportBtn, 2); grid.Children.Add(reportBtn);
        Grid.SetColumn(closeBtn, 3); grid.Children.Add(closeBtn);
        var banner = new Border
        {
            Name = "MosaicImportBanner",
            Height = 18, CornerRadius = NotaRadius.Cell, BorderThickness = new Thickness(1),
            BorderBrush = NotaPalette.SuccessDim, Background = NotaPalette.Wash(NotaPalette.Success, 0x14),
            Padding = new Thickness(6, 0, 2, 0), Margin = new Thickness(0, 0, 0, 3),
            IsVisible = show, Child = grid,
        };
        var timer = new DispatcherTimer { Interval = BannerAutoDismiss };
        void Dismiss() { timer.Stop(); banner.IsVisible = false; onDismiss(); }
        timer.Tick += (_, _) => Dismiss();
        reportBtn.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(reportBtn).Properties.IsLeftButtonPressed) return;
            onReport(); e.Handled = true;
        };
        closeBtn.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(closeBtn).Properties.IsLeftButtonPressed) return;
            Dismiss(); e.Handled = true;
        };
        banner.AttachedToVisualTree += (_, _) => { if (banner.IsVisible) timer.Start(); };
        banner.DetachedFromVisualTree += (_, _) => timer.Stop();
        if (show) timer.Start();
        return banner;
    }

    /// <summary>The right-rail tab strip (Voices | Import) matching the left panel's tabs.</summary>
    internal static Control RailTabStrip(double height, bool reportOpen, Action<bool> selectReport)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        Border MakeTab(string name, string label, bool on, bool openReport)
        {
            var tb = new TextBlock
            {
                Text = label, FontSize = NotaType.DeviceSection, VerticalAlignment = VerticalAlignment.Center,
                Foreground = on ? TextPrimary : TextTertiary, FontWeight = on ? FontWeight.SemiBold : FontWeight.Normal,
            };
            var cell = new Border
            {
                Name = name, Padding = new Thickness(8, 0), BorderThickness = new Thickness(0, 0, 0, 2),
                Background = on ? NotaPalette.SurfaceRaised : Brushes.Transparent,
                BorderBrush = on ? Brass : Brushes.Transparent,
                Cursor = new Cursor(StandardCursorType.Hand), Child = tb,
            };
            cell.PointerPressed += (_, e) =>
            {
                if (!e.GetCurrentPoint(cell).Properties.IsLeftButtonPressed) return;
                if (reportOpen != openReport) selectReport(openReport);
                e.Handled = true;
            };
            return cell;
        }
        row.Children.Add(MakeTab("MosaicRailTabVoices", Loc.T("device.mosaic.voices_tab"), !reportOpen, false));
        row.Children.Add(MakeTab("MosaicRailTabImport", Loc.T("device.mosaic.import_tab"), reportOpen, true));
        return new Border
        {
            Height = height, BorderBrush = BorderDef, BorderThickness = new Thickness(0, 0, 0, 1), Child = row,
        };
    }

    /// <summary>The localized body of the Import rail tab.</summary>
    internal static Control ReportBody(SfzImportReport r, bool sf2,
        Func<string, Func<string>, IBrush?, Control> kv, Func<Control> rule, Func<string, Control> caps)
    {
        var list = new StackPanel { Spacing = 0, Margin = new Thickness(0, 0, 9, 0) };
        string file = Path.GetFileName(r.File);
        list.Children.Add(new TextBlock
        {
            Text = Loc.F("device.mosaic.import_file_time", file, NotaNum.Unit(r.Seconds, "0.0", "s")), FontSize = 7,
            Foreground = TextTertiary, FontFamily = NotaFonts.ValuesFamily, Margin = new Thickness(0, 0, 0, 4),
            TextTrimming = TextTrimming.CharacterEllipsis,
        });
        list.Children.Add(kv(Loc.T("device.mosaic.import_regions"), () => r.Regions.ToString(NotaNum.Culture), null));
        list.Children.Add(kv(Loc.T("device.mosaic.import_imported"), () => r.Imported.ToString(NotaNum.Culture), null));
        list.Children.Add(kv(Loc.T("device.mosaic.import_groups"), () => r.Groups.ToString(NotaNum.Culture), null));
        foreach (var row in ReportRows(r, sf2))
            list.Children.Add(kv(row.Label, () => row.Value, row.Ink));
        list.Children.Add(rule());
        list.Children.Add(caps(Loc.T("device.mosaic.import_ignored")));
        foreach (var (fam, n) in r.Ignored.OrderByDescending(kvp => kvp.Value).Take(7))
            list.Children.Add(kv(fam, () => n.ToString(NotaNum.Culture), TextTertiary));
        if (r.Ignored.Count == 0)
            list.Children.Add(new TextBlock { Text = Loc.T("device.mosaic.import_nothing"), FontSize = 8, Foreground = TextTertiary, FontFamily = NotaFonts.ValuesFamily });
        return new ScrollViewer { Content = list, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
    }

    /// <summary>The report rows after Regions / Imported / Groups: SFZ-only fields stay out of
    /// an SF2 report, and Missing shows only when something is missing.</summary>
    internal static IEnumerable<(string Label, string Value, IBrush? Ink)> ReportRows(SfzImportReport report, bool sf2)
    {
        if (!sf2)
        {
            yield return (Loc.T("device.mosaic.import_include"), report.Includes.ToString(NotaNum.Culture), null);
            yield return (Loc.T("device.mosaic.import_cc_sets"), report.CcState.Count == 0 ? "—" : Loc.F("device.mosaic.import_cc_sets_value", report.CcState.Count), null);
            yield return (Loc.T("device.mosaic.import_paths_fixed"), report.PathsFixed.ToString(NotaNum.Culture), null);
        }
        if (report.Missing > 0) yield return (Loc.T("device.mosaic.import_missing"), report.Missing.ToString(NotaNum.Culture), NotaPalette.DangerBright);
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
