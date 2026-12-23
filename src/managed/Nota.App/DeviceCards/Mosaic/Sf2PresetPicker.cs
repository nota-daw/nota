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
    /// (sounding notes ring on) with the preset's envelope and filter — one undo step for all of
    /// it — and hands the import to <paramref name="switched"/>.</summary>
    internal static Control? ForMosaic(MosaicProgram prog, InstrumentCardEditing edit,
        Action<SfzResult> switched, Action<string> status, Action? onPresetsLoaded = null)
    {
        // An SF2 program names its file by absolute path (Sf2Importer, relinked by name when moved).
        string path = prog.SourceRef;
        if (prog.SourceKind != "sf2" || string.IsNullOrEmpty(path)) return null;
        var presets = PresetsOf(path, onPresetsLoaded);
        if (presets is null || presets.Count < 2) return null;
        int Current()
        {
            if (prog.SourcePresetIndex is int idx and >= 0)
            {
                for (int i = 0; i < presets.Count; i++)
                    if (presets[i].Index == idx) return i;
            }
            return prog.SourcePreset is { } sp ? FindIndex(presets, sp.Bank, sp.Program) : -1;
        }
        int picks = 0;   // a later pick wins over an import still under way
        return Build(presets, Current, async i =>
        {
            int pick = ++picks;   // counted first: picking the playing preset cancels one still loading
            if (i < 0 || i >= presets.Count || i == Current()) return;
            SfzResult res;
            var chosen = presets[i];
            try { res = await System.Threading.Tasks.Task.Run(() => Sf2Importer.Import(path, chosen.Bank, chosen.Program, presetIndex: chosen.Index)); }
            catch (Exception ex) when (ex is System.IO.IOException or System.IO.InvalidDataException or UnauthorizedAccessException)
            {
                status(Loc.F("device.mosaic.couldnt_read_sfz", System.IO.Path.GetFileName(path), ex.Message));
                return;
            }
            if (pick != picks) return;
            res.Program.Name = prog.Name;
            res.Program.SourceRef = prog.SourceRef;
            if (!edit.SwitchMosaicProgram(res.Program.Serialize(), SfzImporter.ParamsFrom(res.Report))) return;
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

    // A file's presets, read off the UI thread once per version of the file (the card rebuilds often).
    private const int MaxCachedFiles = 64;
    private static readonly object ReadGate = new();
    private static readonly Dictionary<string, (DateTime Stamp, long Length, IReadOnlyList<Sf2Preset> Presets)> Read = new(StringComparer.OrdinalIgnoreCase);
    private static readonly HashSet<string> Loading = new(StringComparer.OrdinalIgnoreCase);

    private static IReadOnlyList<Sf2Preset>? PresetsOf(string path, Action? onLoaded)
    {
        DateTime stamp;
        long length;
        try
        {
            var info = new System.IO.FileInfo(path);
            if (!info.Exists) { lock (ReadGate) Read.Remove(path); return []; }
            stamp = info.LastWriteTimeUtc;
            length = info.Length;
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            lock (ReadGate) Read.Remove(path);
            return [];
        }
        lock (ReadGate)
        {
            if (Read.TryGetValue(path, out var r) && r.Stamp == stamp && r.Length == length) return r.Presets;
            if (!Loading.Add(path)) return null;
        }
        _ = System.Threading.Tasks.Task.Run(() =>
        {
            var presets = Sf2Importer.Presets(path);
            lock (ReadGate)
            {
                Loading.Remove(path);
                if (Read.Count >= MaxCachedFiles && !Read.ContainsKey(path)) Read.Clear();
                Read[path] = (stamp, length, presets);
            }
            if (onLoaded is not null && presets.Count >= 2)
                Avalonia.Threading.Dispatcher.UIThread.Post(onLoaded);
        });
        return null;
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
            search = new TextBox { Classes = { "field" }, PlaceholderText = Loc.T("soundfont.search_presets"), FontSize = NotaType.DeviceBody };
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
