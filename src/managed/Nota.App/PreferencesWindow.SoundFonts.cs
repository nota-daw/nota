// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Preferences → Plug-ins → SoundFont folders (specs/134 US4, 138): the folders searched for .sf2 and
// .sfz files, each of which the browser lists as an instrument that opens in Nota Mosaic. Laid
// out like the plug-in scan folders above it: the list, Add folder… / Remove / Restore
// defaults, and Rescan.

using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Nota.Application;
using Nota.Application.Localization;
using Nota.Application.SoundFont;
using static Nota.App.PreferencesWindow;

namespace Nota.App;

internal sealed class SoundFontFolderSection(Window owner, ISettingsService settings, ISoundFontLibrary? library)
{
    private static readonly IBrush Sunken = NotaPalette.BgSunken, Divider = NotaPalette.BorderDefault, AccentSubtle = NotaPalette.AccentSubtle,
        TextPrimary = NotaPalette.TextPrimary, TextSecondary = NotaPalette.TextSecondary, TextTertiary = NotaPalette.TextTertiary;
    private int _selSoundFontFolder;

    public Control Build()
    {
        string defaultFolder = library?.DefaultFolder ?? "";

        var list = new StackPanel();
        var well = new Border
        {
            Background = Sunken, BorderBrush = Divider, BorderThickness = new Thickness(1),
            CornerRadius = NotaRadius.Group, Padding = new Thickness(4), MinHeight = 96, Child = list,
        };
        var addBtn = Btn(Loc.T("preferences.add_folder"));
        var removeBtn = Btn(Loc.T("preferences.remove"));
        var restoreBtn = Btn(Loc.T("preferences.restore_defaults"));
        var rescan = Btn(Loc.T("preferences.soundfont_rescan"));
        var status = new TextBlock { FontSize = 10, Foreground = TextTertiary, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };

        void Render()
        {
            var folders = SoundFontFolders.Effective(settings.Current.SoundFontFolders, defaultFolder);
            list.Children.Clear();
            if (_selSoundFontFolder >= folders.Count) _selSoundFontFolder = folders.Count - 1;
            for (int i = 0; i < folders.Count; i++)
            {
                int idx = i;
                string path = folders[i];
                bool sel = i == _selSoundFontFolder, readable = SoundFontFolders.IsReadable(path);
                var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 8 };
                grid.Children.Add(new TextBlock
                {
                    Text = path, FontSize = 10, FontFamily = NotaFonts.ValuesFamily,
                    Foreground = !readable ? TextTertiary : sel ? TextPrimary : TextSecondary,
                    VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis,
                });
                string tagText = (SoundFontFolders.IsDefault(path, defaultFolder), readable) switch
                {
                    (true, true) => Loc.T("preferences.default"),
                    (true, false) => Loc.T("preferences.default_unavailable"),
                    (false, false) => Loc.T("preferences.soundfont_unreadable"),
                    _ => "",
                };
                var tag = new TextBlock { Text = tagText, FontSize = 9, Foreground = TextTertiary, VerticalAlignment = VerticalAlignment.Center };
                Grid.SetColumn(tag, 1);
                grid.Children.Add(tag);
                var row = new Border
                {
                    Height = 28, Padding = new Thickness(8, 0), CornerRadius = NotaRadius.Field,
                    Background = sel ? AccentSubtle : Brushes.Transparent, Cursor = new Cursor(StandardCursorType.Hand), Child = grid,
                };
                ToolTip.SetTip(row, path);
                row.PointerPressed += (_, _) => { _selSoundFontFolder = idx; Render(); };
                list.Children.Add(row);
            }
            removeBtn.IsEnabled = _selSoundFontFolder >= 0 && _selSoundFontFolder < folders.Count;
        }

        void Saved()
        {
            settings.Save();
            Render();
        }

        addBtn.Click += async (_, _) =>
        {
            owner.Activate();
            var picked = await owner.PickFoldersAsync(new FolderPickerOpenOptions { Title = Loc.T("preferences.soundfont_add_title"), AllowMultiple = false });
            if (picked.Count == 0 || picked[0].TryGetLocalPath() is not { } path) return;
            if (!SoundFontFolders.Add(settings.Current.SoundFontFolders, defaultFolder, path)) return;
            _selSoundFontFolder = settings.Current.SoundFontFolders.Count - 1;
            Saved();
        };
        removeBtn.Click += (_, _) =>
        {
            if (!SoundFontFolders.Remove(settings.Current.SoundFontFolders, defaultFolder, _selSoundFontFolder)) return;
            _selSoundFontFolder = Math.Max(0, _selSoundFontFolder - 1);
            Saved();
        };
        restoreBtn.Click += (_, _) =>
        {
            SoundFontFolders.RestoreDefaults(settings.Current.SoundFontFolders);
            _selSoundFontFolder = 0;
            Saved();
        };
        rescan.IsEnabled = library is not null;
        rescan.Click += async (_, _) =>
        {
            if (library is null) return;
            rescan.IsEnabled = false;
            status.Text = Loc.Plural("preferences.searching_folders", library.Folders.Count) + "…";
            try
            {
                await library.ScanAsync();
                int playable = library.Entries.Count(e => e.Status == Sf2Status.Playable);
                int failed = library.Entries.Count - playable;
                status.Text = Loc.Plural("preferences.soundfont_found", playable)
                    + (failed > 0 ? " " + Loc.Plural("preferences.soundfont_unread_files", failed) : "");
            }
            catch (Exception) { status.Text = Loc.T("preferences.soundfont_scan_failed"); }
            finally { rescan.IsEnabled = true; Render(); }
        };

        Render();
        return Section(Loc.T("preferences.soundfont_folders"), 10,
            well,
            new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { addBtn, removeBtn, restoreBtn } },
            Caption(Loc.T("preferences.soundfont_caption")),
            new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14, Children = { rescan, status } });
    }
}
