// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// A Custom instrument's sample rows (specs/127 step 6, T122): one per sample() its script
// declares, with the slot's length, Load… (a file picker, or an audio file dropped on the row)
// and Clear.

using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using Nota.Application;
using Nota.Application.Localization;
using static Nota.App.DeviceCardKit;

namespace Nota.App.CustomDevices;

internal static class CustomSampleRows
{
    private static readonly string[] AudioPatterns = ["*.wav", "*.flac", "*.mp3", "*.aif", "*.aiff", "*.ogg"];

    /// <summary>The rows for a track's instrument; null when its script declares no samples.</summary>
    public static CustomCardExtra? Build(DeviceCardContext ctx, ICustomDeviceEditing? svc, int track)
    {
        var names = svc?.SampleNamesOf(track) ?? [];
        if (svc is null || names.Count == 0) return null;
        var rows = new StackPanel { Spacing = 4 };
        var lengths = new List<Action>();
        for (int i = 0; i < names.Count; i++) rows.Children.Add(Row(ctx, svc, track, i, names[i], lengths));
        return new CustomCardExtra(new Border { Margin = new Thickness(0, 6, 0, 0), Child = rows }, () => { foreach (var l in lengths) l(); });
    }

    private static Button Ghost(string text) =>
        new() { Content = text, Classes = { "ghost" }, Padding = new Thickness(8, 0), Height = 18, FontSize = NotaType.RowLabel };

    private static Control Row(DeviceCardContext ctx, ICustomDeviceEditing svc, int track, int slot, string name, List<Action> lengths)
    {
        var label = new TextBlock { Text = name, FontSize = NotaType.RowLabel, Foreground = TextSecondary, VerticalAlignment = VerticalAlignment.Center, Width = 80, TextTrimming = Avalonia.Media.TextTrimming.CharacterEllipsis };
        var info = new TextBlock { FontSize = NotaType.RowLabel, Foreground = TextTertiary, VerticalAlignment = VerticalAlignment.Center };
        var load = Ghost(Loc.T("custom.card.sample_load"));
        var clear = Ghost(Loc.T("custom.card.sample_clear"));
        ToolTip.SetTip(load, Loc.T("custom.card.sample_load_tip"));
        void Show()
        {
            double? s = svc.SampleSeconds(track, slot);
            info.Text = Length(s);
            clear.IsVisible = s is > 0;
        }
        void LoadFrom(string path)
        {
            if (svc.LoadSample(track, slot, path) is { } error) ctx.Status(error);
            Show();
        }
        load.Click += async (_, _) => { if (await Pick(load, name) is { } p) LoadFrom(p); };
        clear.Click += (_, _) => { svc.ClearSample(track, slot); Show(); };
        var row = new DockPanel { Background = Avalonia.Media.Brushes.Transparent };
        DockPanel.SetDock(label, Dock.Left);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Children = { load, clear } };
        DockPanel.SetDock(actions, Dock.Right);
        row.Children.Add(label);
        row.Children.Add(actions);
        row.Children.Add(info);
        AcceptDrops(ctx, row, LoadFrom);
        lengths.Add(Show);
        Show();
        return row;
    }

    private static string Length(double? seconds) => seconds switch
    {
        null => Loc.T("custom.card.sample_missing"),
        <= 0 => Loc.T("custom.card.sample_empty"),
        { } secs => secs.ToString("0.00", NotaNum.Culture) + " s",
    };

    private static async System.Threading.Tasks.Task<string?> Pick(Control anchor, string name)
    {
        if (TopLevel.GetTopLevel(anchor) is not { } top) return null;
        var files = await top.PickFilesAsync(new FilePickerOpenOptions
        {
            Title = Loc.F("custom.card.sample_pick", name), AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType(Loc.T("common.audio")) { Patterns = AudioPatterns }],
        });
        return files.Count > 0 ? files[0].TryGetLocalPath() : null;
    }

    // An audio file from the browser or the desktop dropped on the row loads into its slot.
    private static void AcceptDrops(DeviceCardContext ctx, Control row, Action<string> load)
    {
        DragDrop.SetAllowDrop(row, true);
        DragDrop.AddDragOverHandler(row, (_, e) =>
        {
            if (!BrowserView.IsAcceptableDrag(e)) return;
            e.DragEffects = DragDropEffects.Copy;
            ctx.HideDropGlow();
            e.Handled = true;
        });
        DragDrop.AddDropHandler(row, (_, e) =>
        {
            foreach (var it in BrowserView.DroppedItems(e))
                if (it.Kind == Nota.Presentation.BrowserItemKind.Sample && it.Path is { Length: > 0 } p) { load(p); break; }
            e.Handled = true;
        });
    }
}
