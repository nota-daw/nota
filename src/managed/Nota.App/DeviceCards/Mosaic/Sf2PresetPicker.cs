// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Nota Mosaic's SF2 preset picker (specs/138 US3): "‹ 000:004 Electric Piano ⌄ ›" in the card's
// header strip. The field opens the file's presets as "bank:program name" rows, the playing one
// marked, with a search box when there are more than 16 (a General MIDI file has 128 or more);
// ‹ › step through them. Choosing one re-imports that preset into the program.

using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Nota.Application;
using Nota.Application.Localization;
using Nota.Application.Mosaic;
using Nota.Application.SoundFont;
using static Nota.App.DeviceCardKit;

namespace Nota.App;

internal static class Sf2PresetPicker
{
    private const int SearchFrom = 17;

    /// <summary>The picker for an SF2 program whose file has more than one preset, else null. A
    /// pick imports that preset on a worker thread, then switches the instrument to it in place
    /// (sounding notes ring on) with the preset's envelope and filter written through
    /// <paramref name="write"/> — one undo step for all of it — and hands the import to
    /// <paramref name="switched"/>.</summary>
    internal static Control? ForMosaic(MosaicProgram prog, InstrumentCardEditing edit, Action<string, double> write,
        Action<SfzResult> switched, Action<string> status)
    {
        // An SF2 program names its file by absolute path (Sf2Importer, relinked by name when moved).
        string path = prog.SourceRef;
        if (prog.SourceKind != "sf2" || !System.IO.File.Exists(path)) return null;
        var presets = PresetsOf(path);
        if (presets.Count < 2) return null;
        int Current() => prog.SourcePreset is { } sp ? FindIndex(presets, sp.Bank, sp.Program) : -1;
        int picks = 0;   // a later pick wins over an import still under way
        return Build(presets, Current, async i =>
        {
            if (i == Current()) return;
            int pick = ++picks;
            SfzResult res;
            try { res = await System.Threading.Tasks.Task.Run(() => Sf2Importer.Import(path, presets[i].Bank, presets[i].Program)); }
            catch (Exception ex) when (ex is System.IO.IOException or System.IO.InvalidDataException or UnauthorizedAccessException)
            {
                status(Loc.F("device.mosaic.couldnt_read_sfz", System.IO.Path.GetFileName(path), ex.Message));
                return;
            }
            if (pick != picks) return;
            res.Program.Name = prog.Name;
            res.Program.SourceRef = prog.SourceRef;
            edit.BeginUndoGroup();
            try
            {
                if (!edit.SwitchMosaicProgram(res.Program.Serialize())) return;
                foreach (var (id, v) in SfzImporter.ParamsFrom(res.Report)) write(id, v);
            }
            finally { edit.EndUndoGroup(); }
            switched(res);
        }, out _, height: 16) is var picker ? new Border { MaxWidth = 230, Child = picker } : null;
    }

    /// <summary>The missing-samples panel's Locate… for an SF2 program (one file holds every sample),
    /// made with the card's <paramref name="button"/>; null for other programs.</summary>
    internal static Control? LocateButton(MosaicProgram prog, Control anchor, Action<MosaicProgram> found,
        Func<string, Action, string, Control> button) =>
        prog.SourceKind != "sf2" ? null : button(Loc.T("soundfont.locate"),
            async () => { if (await LocateAsync(anchor, prog) is { } p) found(p); }, Loc.T("soundfont.locate_title"));

    /// <summary>Locate… for an SF2 program whose file is gone: pick the .sf2, and the program reads
    /// it instead (the source and its sample refs); null when nothing was picked.</summary>
    internal static async System.Threading.Tasks.Task<MosaicProgram?> LocateAsync(Control anchor, MosaicProgram prog)
    {
        if (TopLevel.GetTopLevel(anchor) is not { } top) return null;
        var files = await top.StorageProvider.OpenFilePickerAsync(new Avalonia.Platform.Storage.FilePickerOpenOptions
        {
            Title = Loc.T("soundfont.locate_title"), AllowMultiple = false,
            FileTypeFilter = new[] { new Avalonia.Platform.Storage.FilePickerFileType("SF2") { Patterns = new[] { "*.sf2" } } },
        });
        return files.Count > 0 && files[0].TryGetLocalPath() is { } path ? Sf2Importer.Relink(prog, path) : null;
    }

    // A file's presets, read once per version of the file (the card rebuilds often).
    private static readonly Dictionary<string, (DateTime Stamp, IReadOnlyList<Sf2Preset> Presets)> Read = new();

    private static IReadOnlyList<Sf2Preset> PresetsOf(string path)
    {
        var stamp = System.IO.File.GetLastWriteTimeUtc(path);
        if (Read.TryGetValue(path, out var r) && r.Stamp == stamp) return r.Presets;
        var presets = Sf2Importer.Presets(path);
        Read[path] = (stamp, presets);
        return presets;
    }

    private static int FindIndex(IReadOnlyList<Sf2Preset> presets, int bank, int program)
    {
        for (int i = 0; i < presets.Count; i++)
            if (presets[i].Bank == bank && presets[i].Program == program) return i;
        return -1;
    }

    /// <summary>The picker for <paramref name="presets"/>; <paramref name="current"/> is the
    /// playing one's index (or −1), <paramref name="pick"/> switches to an index.</summary>
    internal static Control Build(IReadOnlyList<Sf2Preset> presets, Func<int> current, Action<int> pick,
        out Action sync, double height = NotaSize.Dropdown)
    {
        var label = new TextBlock
        {
            FontSize = NotaType.DeviceValue, Foreground = TextPrimary, VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };
        label.BindResource(TextBlock.FontFamilyProperty, "Font.Measure");
        sync = () =>
        {
            int i = current();
            label.Text = i >= 0 && i < presets.Count ? presets[i].Label : "";
        };
        sync();
        if (presets.Count <= 1)
            return new Border { Height = height, Padding = new Thickness(8, 0), Child = label };

        var chevron = new Glyph(GlyphKind.ChevronDown, 7)
            { Foreground = TextTertiary, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) };
        DockPanel.SetDock(chevron, Dock.Right);
        var field = new Border
        {
            Height = height, Padding = new Thickness(8, 0, 7, 0), Background = NotaPalette.SurfaceHover,
            CornerRadius = NotaRadius.Field, Cursor = new Cursor(StandardCursorType.Hand),
            Child = new DockPanel { Children = { chevron, label } },
        };
        field.BindResource(Border.BoxShadowProperty, "Shadow.Lifted");
        ToolTip.SetTip(field, Loc.T("soundfont.choose_preset"));
        field.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(field).Properties.IsLeftButtonPressed) return;
            e.Handled = true;
            List(field, presets, current(), pick);
        };

        void Step(int dir)
        {
            int i = current();
            int next = i < 0 ? (dir > 0 ? 0 : presets.Count - 1) : (i + dir + presets.Count) % presets.Count;
            pick(next);
        }
        Border Arrow(int dir)
        {
            var g = new Glyph(dir < 0 ? GlyphKind.ChevronLeft : GlyphKind.ChevronRight, 8)
                { Foreground = TextTertiary, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var b = new Border { Width = 18, Background = Brushes.Transparent, Cursor = new Cursor(StandardCursorType.Hand), Child = g };
            ToolTip.SetTip(b, dir < 0 ? Loc.T("device.card.previous_preset") : Loc.T("device.card.next_preset"));
            b.PointerEntered += (_, _) => g.Foreground = TextPrimary;
            b.PointerExited += (_, _) => g.Foreground = TextTertiary;
            b.PointerPressed += (_, e) =>
            {
                if (!e.GetCurrentPoint(b).Properties.IsLeftButtonPressed) return;
                e.Handled = true;
                Step(dir);
            };
            return b;
        }
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), ColumnSpacing = 2, Height = height };
        var left = Arrow(-1);
        var right = Arrow(+1);
        Grid.SetColumn(field, 1);
        Grid.SetColumn(right, 2);
        row.Children.Add(left);
        row.Children.Add(field);
        row.Children.Add(right);
        return row;
    }

    // The list, under the field: every preset, the playing one marked; filtered as you type.
    private static void List(Control anchor, IReadOnlyList<Sf2Preset> presets, int current, Action<int> pick)
    {
        var rows = new StackPanel();
        var scroll = new ScrollViewer { MaxHeight = 320, Content = rows, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        var panel = new StackPanel { Width = Math.Max(240, anchor.Bounds.Width), Spacing = 4 };
        var flyout = new Flyout { Content = panel, Placement = PlacementMode.BottomEdgeAlignedLeft };
        TextBox? search = null;
        if (presets.Count >= SearchFrom)
        {
            search = new TextBox { PlaceholderText = Loc.T("soundfont.search_presets"), FontSize = NotaType.DeviceBody };
            panel.Children.Add(search);
        }
        panel.Children.Add(scroll);

        Control? playing = null;
        int firstShown = -1;
        void Fill(string filter)
        {
            rows.Children.Clear();
            playing = null;
            firstShown = -1;
            for (int i = 0; i < presets.Count; i++)
            {
                var p = presets[i];
                if (filter.Length > 0 && !p.Label.Contains(filter, StringComparison.OrdinalIgnoreCase)) continue;
                int iv = i;
                if (firstShown < 0) firstShown = i;
                bool on = i == current;
                var text = new TextBlock
                {
                    Text = p.Label, FontSize = NotaType.DeviceBody, TextTrimming = TextTrimming.CharacterEllipsis,
                    Foreground = TextPrimary,
                };
                text.BindResource(TextBlock.FontFamilyProperty, "Font.Measure");
                var item = new Border
                {
                    Padding = new Thickness(8, 3), CornerRadius = NotaRadius.Cell, Cursor = new Cursor(StandardCursorType.Hand),
                    Background = on ? NotaPalette.AccentSoft : Brushes.Transparent, Child = text,
                };
                item.PointerEntered += (_, _) => { if (!on) item.Background = NotaPalette.SurfaceHover; };
                item.PointerExited += (_, _) => { if (!on) item.Background = Brushes.Transparent; };
                item.PointerPressed += (_, e) =>
                {
                    if (!e.GetCurrentPoint(item).Properties.IsLeftButtonPressed) return;
                    e.Handled = true;
                    flyout.Hide();
                    pick(iv);
                };
                if (on) playing = item;
                rows.Children.Add(item);
            }
        }
        Fill("");
        if (search is not null)
        {
            search.TextChanged += (_, _) => Fill(search.Text?.Trim() ?? "");
            search.KeyDown += (_, e) =>
            {
                if (e.Key != Key.Enter || firstShown < 0) return;   // Enter takes the first match
                e.Handled = true;
                flyout.Hide();
                pick(firstShown);
            };
        }
        flyout.Opened += (_, _) =>
        {
            playing?.BringIntoView();
            search?.Focus();
        };
        flyout.ShowAt(anchor);
    }
}
