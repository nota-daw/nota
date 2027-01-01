// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Engine;
using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Nota.Application;
using Nota.Application.Localization;


namespace Nota.App;

public sealed partial class PreferencesWindow
{
    private const string PluginColumns = "60,3*,2*,70,74";
    private const string DuplicateColumns = "3*,2*,74,78,78";

    private Control PluginManagementSection()
    {
        var plugins = App.Services.GetRequiredService<PluginAvailability>();
        var formatNames = _catalog.Formats.ToDictionary(f => f.Id, f => f.DisplayName, StringComparer.Ordinal);
        string FormatName(string id) => formatNames.GetValueOrDefault(id, id);
        var status = Caption("");
        status.IsVisible = false;
        var reviewButton = Btn(Loc.T("preferences.plugins.review_duplicates"));
        var applyButton = Btn(Loc.T("preferences.plugins.deactivate_duplicates"));
        var cancelButton = Btn(Loc.T("common.cancel"));
        IReadOnlyList<PluginDuplicate> proposal = [];

        var duplicates = PluginRows<PluginDuplicate>(match => ListRow(28, DuplicateColumns,
            PluginCell(match.Disabled.Name), PluginCell(match.Disabled.Vendor), PluginCell(PluginKind(match.Disabled)),
            PluginCell(FormatName(match.Disabled.Format)),
            PluginCell(FormatName(match.Preferred.Format))));
        var preview = new StackPanel
        {
            Spacing = 8,
            IsVisible = false,
            Children =
            {
                PluginTable(PluginHeader(DuplicateColumns, Loc.T("preferences.plugins.name"),
                    Loc.T("preferences.plugins.vendor"), Loc.T("preferences.plugins.type"),
                    Loc.T("preferences.plugins.deactivate"), Loc.T("preferences.plugins.keep")), duplicates, 168),
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { applyButton, cancelButton } },
            },
        };

        void ShowStatus(string message)
        {
            status.Text = message;
            status.IsVisible = message.Length > 0;
        }

        void ClearReview()
        {
            proposal = [];
            preview.IsVisible = false;
            duplicates.ItemsSource = null;
            ShowStatus("");
        }

        var entries = PluginRows<PluginEntry>(entry =>
        {
            string format = FormatName(entry.Format);
            bool formatOn = plugins.IsFormatEnabled(entry.Format);
            var enabled = new CheckBox
            {
                Classes = { "table-check" }, IsChecked = plugins.IsEnabled(entry.Id), IsEnabled = formatOn,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
            };
            AutomationProperties.SetName(enabled, Loc.F("preferences.plugins.enable_plugin", entry.Name, format));
            enabled.IsCheckedChanged += (_, _) =>
            {
                plugins.SetEnabled(entry.Id, enabled.IsChecked == true);
                ClearReview();
            };
            TextBlock[] cells = [PluginCell(entry.Name), PluginCell(entry.Vendor), PluginCell(format), PluginCell(PluginKind(entry))];
            if (!formatOn)
            {
                enabled.Foreground = TextDisabled;
                ToolTip.SetShowOnDisabled(enabled, true);
                ToolTip.SetTip(enabled, Loc.F("preferences.plugins.format_off_tip", format));
                foreach (var cell in cells) cell.Foreground = TextDisabled;
            }
            return ListRow(28, PluginColumns, [enabled, .. cells]);
        });
        var table = PluginTable(PluginHeader(PluginColumns, Loc.T("preferences.plugins.enabled"),
            Loc.T("preferences.plugins.name"), Loc.T("preferences.plugins.vendor"), Loc.T("preferences.plugins.format"),
            Loc.T("preferences.plugins.type")), entries, 252);
        var empty = EmptyBox(Loc.T("preferences.plugins.no_plugins"));
        var formatTable = new ContentControl();
        var scanning = new HashSet<string>(StringComparer.Ordinal);

        void RefreshEntries()
        {
            var rows = plugins.Entries(includeDisabled: true).OrderBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(e => e.Vendor, StringComparer.CurrentCultureIgnoreCase)
                .ThenBy(e => e.Format, StringComparer.Ordinal)
                .ToArray();
            entries.ItemsSource = rows;
            table.IsVisible = rows.Length > 0;
            empty.IsVisible = rows.Length == 0;
            reviewButton.IsEnabled = rows.Length > 0 && plugins.FormatPriority().Count > 1;
        }

        void RenderFormats()
        {
            formatTable.Content = PluginFormatTable.Build(plugins, scanning, () => { ClearReview(); RenderFormats(); }, SwitchFormat);
        }

        // Off takes effect at once. On brings back what is known, then looks for what was added meanwhile (#306).
        async void SwitchFormat(string format, bool on)
        {
            plugins.SetFormatEnabled(format, on);
            bool scan = on && _main is not null && scanning.Add(format);
            CatalogChanged();
            if (!scan) return;
            string problem = await PluginFormatTable.ScanAsync(_main!, format);
            scanning.Remove(format);
            CatalogChanged();
            ShowStatus(problem);
        }

        void Review()
        {
            proposal = plugins.ReviewDuplicates();
            duplicates.ItemsSource = proposal;
            preview.IsVisible = proposal.Count > 0;
            ShowStatus(proposal.Count == 0 ? Loc.T("preferences.plugins.no_duplicates") : "");
            if (preview.IsVisible)
                Dispatcher.UIThread.Post(() => preview.BringIntoView(), DispatcherPriority.Loaded);
        }

        reviewButton.Click += (_, _) => Review();
        cancelButton.Click += (_, _) => ClearReview();
        applyButton.Click += (_, _) =>
        {
            int count = proposal.Count;
            if (!plugins.ApplyDuplicates(proposal))
            {
                Review();
                if (preview.IsVisible) ShowStatus(Loc.T("preferences.plugins.review_changed"));
                return;
            }
            ClearReview();
            RefreshEntries();
            ShowStatus(Loc.Plural("preferences.plugins.deactivated_count", count));
        };

        var section = Section(Loc.T("preferences.plugins.detected_plugins"), 8,
            Caption(Loc.T("preferences.plugins.explain_enabled")), empty, table,
            SectionLabel(Loc.T("preferences.plugins.formats")), Caption(Loc.T("preferences.plugins.formats_explain")), formatTable, reviewButton, status, preview);
        void CatalogChanged()
        {
            ClearReview();
            RefreshEntries();
            RenderFormats();
        }

        CatalogChanged();
        if (_main is { } main)
        {
            section.AttachedToVisualTree += (_, _) =>
            {
                main.Browser.PluginCatalogChanged += CatalogChanged;
                CatalogChanged();
            };
            section.DetachedFromVisualTree += (_, _) => main.Browser.PluginCatalogChanged -= CatalogChanged;
        }
        return section;
    }

    private static ListBox PluginRows<T>(Func<T, Control> row) where T : class => new()
    {
        Classes = { "plugin-table" },
        ItemsPanel = new FuncTemplate<Panel?>(() => new VirtualizingStackPanel { CacheLength = 1 }),
        ItemTemplate = new FuncDataTemplate<T>((entry, _) => entry is null ? new Panel() : new Border
        {
            BorderBrush = Hairline, BorderThickness = new Thickness(0, 1, 0, 0), Child = row(entry),
        }, supportsRecycling: false),
    };

    private static Control PluginTable(Control header, ListBox rows, double maxHeight)
    {
        rows.MaxHeight = maxHeight;
        ScrollViewer.SetVerticalScrollBarVisibility(rows, ScrollBarVisibility.Auto);
        ScrollViewer.SetHorizontalScrollBarVisibility(rows, ScrollBarVisibility.Disabled);
        ScrollViewer.SetIsScrollChainingEnabled(rows, false);
        return Table([header, rows]);
    }

    private static Control PluginHeader(string columns, params string[] labels)
        => ListRow(24, columns, labels.Select(label => PluginCell(label, header: true)).ToArray());

    internal static Control PluginRow(double height, string columns, params Control[] cells) => ListRow(height, columns, cells);

    private static string PluginKind(PluginEntry entry)
        => entry.IsInstrument ? Loc.T("common.instrument") : Loc.T("preferences.plugins.effect");

    internal static TextBlock PluginCell(string text, bool header = false)
    {
        var cell = new TextBlock
        {
            Classes = { header ? "SectionLabel" : "Name" },
            Text = text, TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
        };
        ToolTip.SetTip(cell, text);
        return cell;
    }
}
