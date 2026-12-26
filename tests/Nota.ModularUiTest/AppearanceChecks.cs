// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Nota.App;
using Nota.Application;
using Nota.Application.Localization;

// Settings → Appearance against the real settings service: Detail tab labels and menu bar
// (specs/128 slice 007, A1–A2; the track-header side moved to Layout, specs/138). Writes are counted through Changed, which follows every Save.
internal static class AppearanceChecks
{
    internal static void Run(Action<bool, string> check, Action pump)
    {
        var settings = App.Services.GetRequiredService<ISettingsService>();
        bool tabs = settings.Current.DetailTabText, menu = settings.Current.ShowMenuBar, menuKey = MainWindow.HasMenuKey;
        string uiFont = settings.Current.UiFont;
        int writes = 0;
        void Count() => writes++;
        settings.Changed += Count;
        try
        {
            MainWindow.HasMenuKey = true;
            settings.Current.DetailTabText = false;
            settings.Current.ShowMenuBar = true;
            Exercise(check, pump, settings, () => writes);
            FontCheck(check, pump, settings, () => writes);
            MainWindow.HasMenuKey = false;
            var mac = Open(settings, pump);
            check(Button(mac, "preferences.menu_bar_hidden") is null && Button(mac, "preferences.detail_icons") is not null,
                "A2 Without a menu key the in-window menu selector is absent");
            mac.Close(); pump();
        }
        finally
        {
            settings.Changed -= Count;
            MainWindow.HasMenuKey = menuKey;
            settings.Current.DetailTabText = tabs;
            settings.Current.ShowMenuBar = menu;
            settings.Current.UiFont = uiFont;
            settings.Save();
        }
    }

    // Settings → Appearance → Interface font: the picker writes the setting once, the coercion
    // wears the pick over the app's Geist faces, and back to the app default clears it.
    private static void FontCheck(Action<bool, string> check, Action pump, ISettingsService settings, Func<int> writes)
    {
        var window = Open(settings, pump);
        var combo = window.GetVisualDescendants().OfType<ComboBox>().FirstOrDefault(c =>
            c.IsEffectivelyVisible && c.Items.Count > 0 && (c.Items[0] as string) == Loc.T("preferences.ui_font_default"));
        check(combo is not null, "A3 The Appearance pane offers the interface font");
        if (combo is null) { window.Close(); pump(); return; }
        if (combo.Items.Count > 1)
        {
            int before = writes();
            string pick = combo.Items[1] as string ?? "";
            combo.SelectedIndex = 1;
            pump();
            check(settings.Current.UiFont == pick && writes() - before == 1
                && ReferenceEquals(NotaSkin.MapFamily(NotaFonts.UiFamily), NotaSkin.UserFamily),
                $"A4 Picking {pick} writes once and the coercion wears it over Geist");
        }
        combo.SelectedIndex = 0;
        pump();
        check(settings.Current.UiFont.Length == 0 && NotaSkin.UserFamily is null,
            "A5 Back to the app default clears the choice");
        // A saved family this computer has not installed must survive opening the pane: the
        // picker copies the setting in, and that copy is no user choice to save back. Seed an
        // installed pick first so the copy really moves the selection (1 → 0) — the move that
        // used to fire SelectionChanged and erase the saved choice.
        if (combo.Items.Count > 1)
        {
            settings.Current.UiFont = combo.Items[1] as string ?? "";
            settings.Save();
            pump();
        }
        settings.Current.UiFont = "No Such Family 0123456789";
        settings.Save();
        pump();
        check(settings.Current.UiFont == "No Such Family 0123456789",
            "A6 A saved font this computer has not installed survives opening the pane");
        window.Close(); pump();
    }

    private static void Exercise(Action<bool, string> check, Action pump, ISettingsService settings, Func<int> writes)
    {
        foreach (var (key, other, read) in new (string, string, Func<bool>)[]
                 {
                     ("preferences.detail_icons", "preferences.detail_text", () => settings.Current.DetailTabText),
                     ("preferences.menu_bar_shown", "preferences.menu_bar_hidden", () => !settings.Current.ShowMenuBar),
                 })
        {
            int start = writes();
            var steps = new List<int>();
            var window = Open(settings, pump);
            steps.Add(writes() - start);
            Click(window, Button(window, key)!, pump);
            steps.Add(writes() - start - steps.Sum());
            bool repeatKept = Button(window, key)!.IsChecked == true && Button(window, other)!.IsChecked != true;
            Click(window, Button(window, other)!, pump);
            steps.Add(writes() - start - steps.Sum());
            bool moved = Button(window, other)!.IsChecked == true && Button(window, key)!.IsChecked != true && read();
            window.Close(); pump();
            steps.Add(writes() - start - steps.Sum());
            var reopened = Open(settings, pump);
            steps.Add(writes() - start - steps.Sum());
            check(steps.SequenceEqual([0, 0, 1, 0, 0]) && repeatKept && moved && Button(reopened, other)!.IsChecked == true,
                $"A1 {Loc.T(key)} / {Loc.T(other)}: writes {string.Join(", ", steps)} for open, repeat, change, close, reopen");

            // View ▸ … saves the same setting while the pane is open.
            int before = writes();
            if (key == "preferences.detail_icons") settings.Current.DetailTabText = false;
            else settings.Current.ShowMenuBar = true;
            settings.Save();
            pump();
            check(writes() - before == 1 && Button(reopened, key)!.IsChecked == true && Button(reopened, other)!.IsChecked != true,
                $"A2 An external {Loc.T(key)} updates the open selector with no extra write");
            reopened.Close(); pump();
        }
    }

    private static PreferencesWindow Open(ISettingsService settings, Action pump)
    {
        var window = new PreferencesWindow(settings);
        window.Show();
        window.ShowPage("Appearance");
        for (int i = 0; i < 4; i++) pump();
        return window;
    }

    private static ToggleButton? Button(Window window, string key) =>
        window.GetVisualDescendants().OfType<ToggleButton>().FirstOrDefault(b => b.Content as string == Loc.T(key) && b.IsEffectivelyVisible);

    private static void Click(Window window, Control control, Action pump)
    {
        control.BringIntoView();
        pump();
        var point = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        pump();
    }
}
