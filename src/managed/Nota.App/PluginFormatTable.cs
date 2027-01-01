// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Preferences → Plug-ins → Formats: each format with its switch, in the order duplicates are kept (#306).

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Nota.Application;
using Nota.Application.Localization;
using Nota.Presentation;
using static Nota.App.PreferencesWindow;

namespace Nota.App;

internal static class PluginFormatTable
{
    /// <summary>Scans one format that was turned on. Returns what went wrong, or an empty text.</summary>
    public static async Task<string> ScanAsync(MainWindowViewModel main, string format)
    {
        try { return await PluginScan.RescanFormatsAsync(main, [format]) is null ? Loc.T("preferences.scanner_worker_not_found") : ""; }
        catch (InvalidOperationException ex) { return ex.Message; }
    }

    /// <summary>Builds the rows. <paramref name="moved"/> runs after a change of order, <paramref name="switched"/> for a switch.</summary>
    public static Control Build(PluginAvailability plugins, IReadOnlySet<string> scanning, Action moved, Action<string, bool> switched)
    {
        var formats = plugins.FormatPriority();
        var counts = plugins.Entries(includeDisabled: true).CountBy(e => e.Format).ToDictionary(StringComparer.Ordinal);
        var rows = new List<Control>(formats.Count);
        for (int i = 0; i < formats.Count; i++)
        {
            int index = i;
            string id = formats[i].Id, format = formats[i].DisplayName;
            bool on = plugins.IsFormatEnabled(id);
            Button Move(string label, string accessibleLabel, int offset)
            {
                var button = Btn(label);
                button.IsEnabled = index + offset >= 0 && index + offset < formats.Count;
                AutomationProperties.SetName(button, accessibleLabel);
                button.Click += (_, _) => { plugins.MoveFormat(index, index + offset); moved(); };
                return button;
            }
            var use = new ToggleSwitch(on, large: true, shell: true) { VerticalAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(use, Loc.F("preferences.plugins.use_format", format));
            use.Changed += value => switched(id, value);
            var name = PluginCell(format);
            if (!on) name.Foreground = NotaPalette.TextDisabled;
            var state = Caption(!on ? Loc.T("preferences.plugins.format_off")
                : scanning.Contains(id) ? Loc.T("preferences.plugins.format_scanning")
                : Loc.Plural("preferences.plugins.format_count", counts.GetValueOrDefault(id)));
            state.TextWrapping = TextWrapping.NoWrap;
            state.TextTrimming = TextTrimming.CharacterEllipsis;
            rows.Add(PluginRow(36, "28,64,*,Auto,Auto", use, name, state,
                Move(Loc.T("preferences.plugins.move_up"), Loc.F("preferences.plugins.move_format_up", format), -1),
                Move(Loc.T("preferences.plugins.move_down"), Loc.F("preferences.plugins.move_format_down", format), 1)));
        }
        return Table(rows);
    }
}
