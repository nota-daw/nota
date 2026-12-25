// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Settings → General → Editing (specs/088): how the editors behave — piano-roll key labels,
// fades on split audio clips, whether a selection opens the detail panel, and which way the
// Session grid runs (specs/108), and which side the clip editor's panel sits on (specs/125). Moved off Appearance as they were (#427): they are
// behaviour, not the look.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Microsoft.Extensions.DependencyInjection;
using Nota.Application;
using Nota.Application.Editing;
using Nota.Application.Localization;

namespace Nota.App;

public sealed partial class PreferencesWindow
{
    private Control EditingPane()
    {
        var settings = App.Services.GetService<ISettingsService>();

        // Piano-roll key labels: every note for beginners, C-only by default.
        var labelAll = SwitchRow(Loc.T("preferences.label_every_note_in_the"), settings?.Current.PianoRollLabelAllNotes ?? false, on =>
        {
            if (settings is null) return;
            settings.Current.PianoRollLabelAllNotes = on;
            settings.Save();
        });

        var detachedDevices = (StackPanel)SwitchRow(Loc.T("preferences.show_devices_in_detached_editor"),
            settings?.Current.DetachedDetailShowDevices ?? true, on =>
            {
                if (settings is null || settings.Current.DetachedDetailShowDevices == on) return;
                settings.Current.DetachedDetailShowDevices = on;
                settings.Save();
            });
        if (settings is not null)
        {
            var toggle = (ToggleSwitch)detachedDevices.Children[0];
            void Follow() => toggle.IsOn = settings.Current.DetachedDetailShowDevices;
            detachedDevices.AttachedToVisualTree += (_, _) => { settings.Changed += Follow; Follow(); };
            detachedDevices.DetachedFromVisualTree += (_, _) => settings.Changed -= Follow;
        }

        // Detail panel (#308): a selection opens a closed panel only when this is on.
        var openOnSelect = SwitchRow(Loc.T("preferences.open_the_detail_panel_when"), settings?.Current.OpenDetailOnSelect ?? false, on =>
        {
            if (settings is null) return;
            settings.Current.OpenDetailOnSelect = on;
            settings.Save();
        });

        var splitFades = SwitchRow(Loc.T("preferences.fade_audio_clips_when_splitting"), settings?.Current.SplitFades ?? true, on =>
        {
            if (settings is null) return;
            settings.Current.SplitFades = on;
            settings.Save();
            if (_main is not null) _main.Engine.Tracks.SplitFades = on;
        });

        return Sections(
            Section(Loc.T("common.piano_roll"), 10, labelAll,
                Caption(Loc.T("preferences.shows_every_note_name_c")),
                Row(Loc.T("preferences.add_note_with"), AddNoteChoice(settings)),
                Caption(Loc.T("preferences.add_note_with_hint")), detachedDevices),
            Section(Loc.T("preferences.arrangement"), 10, splitFades,
                Caption(Loc.T("preferences.splitting_an_audio_clip_adds")),
                Row(Loc.T("preferences.default_new_instrument"), DefaultNewInstrumentChoice(settings)),
                Caption(Loc.T("preferences.default_new_instrument_hint"))),
            Section(Loc.T("preferences.session"), 10,
                Row(Loc.T("preferences.session_grid"), SessionGridChoice(settings)),
                Caption(Loc.T("preferences.session_grid_hint"))),
            Section(Loc.T("preferences.detail_panel"), 10, openOnSelect,
                Caption(Loc.T("preferences.off_a_click_only_selects"))));
    }

    // Nota Volt / None (#451): what a new instrument track starts with.
    private static Control DefaultNewInstrumentChoice(ISettingsService? settings)
    {
        string[] labels = { Loc.T("preferences.default_instrument_volt"), Loc.T("preferences.default_instrument_none") };
        string[] values = { "volt", "none" };
        int cur = string.Equals(settings?.Current.DefaultNewInstrument, "none", System.StringComparison.OrdinalIgnoreCase) ? 1 : 0;
        var strip = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        var segs = new ToggleButton[labels.Length];
        for (int i = 0; i < labels.Length; i++)
        {
            int idx = i;
            segs[i] = new ToggleButton { Classes = { "seg" }, FontSize = 11, IsChecked = i == cur, Content = labels[i] };
            segs[i].Click += (_, _) =>
            {
                cur = idx;
                for (int k = 0; k < segs.Length; k++) segs[k].IsChecked = k == cur;
                string v = values[idx];
                if (settings is null || string.Equals(settings.Current.DefaultNewInstrument, v, System.StringComparison.OrdinalIgnoreCase)) return;
                settings.Current.DefaultNewInstrument = v;
                settings.Save();
            };
            strip.Children.Add(segs[i]);
        }
        return new Border { Classes = { "segmented" }, Child = strip, HorizontalAlignment = HorizontalAlignment.Left };
    }

    // Single click / Double click (#1224): how the Select tool adds a note on empty grid.
    private static Control AddNoteChoice(ISettingsService? settings)
    {
        string[] labels = { Loc.T("preferences.single_click"), Loc.T("preferences.double_click") };
        int cur = settings?.Current.PianoRollSingleClickAddsNote == true ? 0 : 1;
        var strip = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        var segs = new ToggleButton[labels.Length];
        for (int i = 0; i < labels.Length; i++)
        {
            int idx = i;
            segs[i] = new ToggleButton { Classes = { "seg" }, FontSize = 11, IsChecked = i == cur, Content = labels[i] };
            segs[i].Click += (_, _) =>
            {
                cur = idx;
                for (int k = 0; k < segs.Length; k++) segs[k].IsChecked = k == cur;   // a toggle never clears itself
                if (settings is null || settings.Current.PianoRollSingleClickAddsNote == (idx == 0)) return;
                settings.Current.PianoRollSingleClickAddsNote = idx == 0;
                settings.Save();
            };
            strip.Children.Add(segs[i]);
        }
        return new Border { Classes = { "segmented" }, Child = strip, HorizontalAlignment = HorizontalAlignment.Left };
    }

    // Scenes down / Scenes across (specs/108): an open Session view turns at once — it listens
    // to the settings' Changed event.
    private static Control SessionGridChoice(ISettingsService? settings)
    {
        string[] labels = { Loc.T("preferences.scenes_down"), Loc.T("preferences.scenes_across") };
        int cur = SessionGridNav.IsAcross(settings?.Current.SessionGrid) ? 1 : 0;
        var strip = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        var segs = new ToggleButton[labels.Length];
        for (int i = 0; i < labels.Length; i++)
        {
            int idx = i;
            segs[i] = new ToggleButton { Classes = { "seg" }, FontSize = 11, IsChecked = i == cur, Content = labels[i] };
            segs[i].Click += (_, _) =>
            {
                cur = idx;
                for (int k = 0; k < segs.Length; k++) segs[k].IsChecked = k == cur;   // a toggle never clears itself
                if (settings is null) return;
                string v = idx == 1 ? SessionGridNav.Across : SessionGridNav.Down;
                if (settings.Current.SessionGrid == v) return;
                settings.Current.SessionGrid = v;
                settings.Save();
            };
            strip.Children.Add(segs[i]);
        }
        var box = new Border { Classes = { "segmented" }, Child = strip, HorizontalAlignment = HorizontalAlignment.Left };
        // The Session toolbar's turn key writes the same setting: follow it while the page shows.
        void Follow()
        {
            cur = SessionGridNav.IsAcross(settings?.Current.SessionGrid) ? 1 : 0;
            for (int k = 0; k < segs.Length; k++) segs[k].IsChecked = k == cur;
        }
        if (settings is not null)
        {
            box.AttachedToVisualTree += (_, _) => { settings.Changed += Follow; Follow(); };
            box.DetachedFromVisualTree += (_, _) => settings.Changed -= Follow;
        }
        return box;
    }
}
