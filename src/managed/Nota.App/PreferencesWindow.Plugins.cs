// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Preferences → Plug-ins: plug-in window behavior, per-format scan folders (with dynamic
// VST3 | VST2 | ... segmented switcher driven by IPluginCatalog.Formats), and rescan trigger.

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Microsoft.Extensions.DependencyInjection;
using Nota.Application;
using Nota.Application.Localization;
using Nota.Presentation;

namespace Nota.App;

public sealed partial class PreferencesWindow
{
    private string _pluginScanFormat = "VST3";

    private Control PluginsPane()
    {
        var formats = _catalog.Formats.Where(f => f.IsFileBased).ToList();
        if (formats.Count == 0) formats.Add(new PluginFormatInfo("VST3", "VST3", true));
        if (!formats.Any(f => string.Equals(f.Id, _pluginScanFormat, StringComparison.Ordinal)))
            _pluginScanFormat = formats[0].Id;

        var list = new StackPanel();
        var well = new Border
        {
            Background = Sunken, BorderBrush = Divider, BorderThickness = new Thickness(1),
            CornerRadius = NotaRadius.Group, Padding = new Thickness(4), MinHeight = 132, Child = list,
        };
        var addBtn = Btn(Loc.T("preferences.add_folder"));
        var removeBtn = Btn(Loc.T("preferences.remove"));
        var restoreBtn = Btn(Loc.T("preferences.restore_defaults"));
        var caption = Caption("");

        string ActiveFormatDisplay()
            => formats.FirstOrDefault(f => string.Equals(f.Id, _pluginScanFormat, StringComparison.Ordinal)).DisplayName
               ?? _pluginScanFormat;

        // Nota's per-format user plug-in folders (plugins/VST3, plugins/VST2) and OS-standard locations are tagged "Default".
        bool IsDefault(string? path)
        {
            if (_store.PluginsDirFor(_pluginScanFormat) is { } userDir
                && string.Equals(path, userDir, StringComparison.Ordinal))
                return true;
            for (int i = 0, n = _catalog.DefaultScanPathCount(_pluginScanFormat); i < n; i++)
                if (string.Equals(path, _catalog.DefaultScanPath(_pluginScanFormat, i), StringComparison.Ordinal))
                    return true;
            return false;
        }

        void RenderFolders()
        {
            list.Children.Clear();
            int n = _catalog.ScanPathCountFor(_pluginScanFormat);
            if (_selFolder >= n) _selFolder = n - 1;
            for (int i = 0; i < n; i++)
            {
                int idx = i;
                var path = _catalog.ScanPathFor(_pluginScanFormat, i) ?? "?";
                bool sel = i == _selFolder;
                var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 8 };
                grid.Children.Add(new TextBlock
                {
                    Text = path, FontSize = 10, FontFamily = NotaFonts.ValuesFamily, Foreground = sel ? TextPrimary : TextSecondary,
                    VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis,
                });
                var tag = new TextBlock { Text = IsDefault(path) ? Loc.T("preferences.default") : "", FontSize = 9, Foreground = TextTertiary, VerticalAlignment = VerticalAlignment.Center };
                Grid.SetColumn(tag, 1);
                grid.Children.Add(tag);
                var row = new Border
                {
                    Height = 28, Padding = new Thickness(8, 0), CornerRadius = NotaRadius.Field,
                    Background = sel ? AccentSubtle : Brushes.Transparent, Cursor = new Cursor(StandardCursorType.Hand), Child = grid,
                };
                row.PointerPressed += (_, _) => { _selFolder = idx; RenderFolders(); };
                list.Children.Add(row);
            }
            removeBtn.IsEnabled = _selFolder >= 0 && _selFolder < n;
            caption.Text = Loc.F("preferences.folders_are_searched_for_format", ActiveFormatDisplay());
        }

        // Dynamic segmented switcher populated from the engine's file-based formats (VST3 | VST2 | ...).
        var strip = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        var segs = new ToggleButton[formats.Count];
        for (int i = 0; i < formats.Count; i++)
        {
            int idx = i;
            var fmt = formats[i];
            segs[i] = new ToggleButton
            {
                Classes = { "seg" },
                FontSize = 11,
                IsChecked = string.Equals(fmt.Id, _pluginScanFormat, StringComparison.Ordinal),
                Content = fmt.DisplayName,
            };
            segs[i].Click += (_, _) =>
            {
                for (int j = 0; j < segs.Length; j++) segs[j].IsChecked = j == idx;
                if (string.Equals(_pluginScanFormat, fmt.Id, StringComparison.Ordinal)) return;
                _pluginScanFormat = fmt.Id;
                _selFolder = 0;
                RenderFolders();
            };
            strip.Children.Add(segs[i]);
        }
        var switcher = new Border
        {
            Classes = { "segmented" },
            Child = strip,
            HorizontalAlignment = HorizontalAlignment.Left,
        };

        RenderFolders();

        addBtn.Click += async (_, _) =>
        {
            Activate();
            var folders = await this.PickFoldersAsync(new FolderPickerOpenOptions { Title = Loc.T("preferences.add_plugin_scan_folder"), AllowMultiple = false });
            if (folders.Count == 0) return;
            var path = folders[0].TryGetLocalPath();
            if (path is null) return;
            _catalog.AddScanPathFor(_pluginScanFormat, path);
            _selFolder = Math.Max(0, _catalog.ScanPathCountFor(_pluginScanFormat) - 1);
            RenderFolders();
        };
        removeBtn.Click += (_, _) =>
        {
            int count = _catalog.ScanPathCountFor(_pluginScanFormat);
            if (_selFolder < 0 || _selFolder >= count) return;
            _catalog.RemoveScanPathFor(_pluginScanFormat, _selFolder);
            _selFolder = Math.Max(0, _selFolder - 1);
            RenderFolders();
        };
        restoreBtn.Click += (_, _) =>
        {
            PluginScan.RestoreDefaultScanPaths(_catalog, _store, _pluginScanFormat);
            _selFolder = Math.Max(0, _catalog.ScanPathCountFor(_pluginScanFormat) - 1);
            RenderFolders();
        };

        var rescanStatus = new TextBlock { FontSize = 10, Foreground = TextTertiary, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
        var rescan = Btn(Loc.T("preferences.rescan_plugins"));
        rescan.Click += async (_, _) =>
        {
            if (_main is null) { rescanStatus.Text = Loc.T("preferences.plugin_scanning_is_unavailable_in"); return; }
            rescan.IsEnabled = false;
            rescan.Content = Loc.T("preferences.scanning");
            int folders = formats.Sum(f => _catalog.ScanPathCountFor(f.Id));
            rescanStatus.Text = Loc.Plural("preferences.searching_folders", folders);
            try
            {
                // An explicit Rescan also retries plugins that failed before.
                var progress = new Progress<PluginScanProgress>(p => rescanStatus.Text = PluginScan.Describe(p));
                int? n = await PluginScan.RescanAsync(_main, progress, retryFailed: true);
                int failed = _catalog.FailedCount;
                rescanStatus.Text = n is not { } c ? Loc.T("preferences.scanner_worker_not_found")
                    : Loc.Plural("preferences.found_plugins", c) +
                      (failed > 0 ? Loc.F("preferences.couldnt_be_loaded_see_plugin", failed) : "");
            }
            finally { rescan.IsEnabled = true; rescan.Content = Loc.T("preferences.rescan_plugins"); }
        };

        var settings = App.Services.GetRequiredService<ISettingsService>();
        var openOnInsert = SwitchRow(Loc.T("preferences.open_plug_in_window_on"), settings.Current.OpenPluginWindowOnInsert, on =>
        {
            settings.Current.OpenPluginWindowOnInsert = on;
            settings.Save();
        });

        return Sections(
            PluginManagementSection(),
            Section(Loc.T("preferences.plug_in_window"), 10, openOnInsert,
                Caption(Loc.T("preferences.adding_a_plug_in_from"))),
            Section(Loc.T("preferences.plugin_scan_folders"), 10,
                switcher,
                well,
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { addBtn, removeBtn, restoreBtn } },
                caption),
            Section(Loc.T("preferences.scan"), 10,
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14, Children = { rescan, rescanStatus } }));
    }
}
