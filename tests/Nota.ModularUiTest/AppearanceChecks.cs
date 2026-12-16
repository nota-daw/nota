// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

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

// Settings → Appearance against the real settings service: track-header side and menu bar
// (specs/128 slice 007, A1–A2). Writes are counted through Changed, which follows every Save.
internal static class AppearanceChecks
{
    internal static void Run(Action<bool, string> check, Action pump)
    {
        var settings = App.Services.GetRequiredService<ISettingsService>();
        bool headers = settings.Current.ArrangementHeadersRight, menu = settings.Current.ShowMenuBar, menuKey = MainWindow.HasMenuKey;
        int writes = 0;
        void Count() => writes++;
        settings.Changed += Count;
        try
        {
            MainWindow.HasMenuKey = true;
            settings.Current.ArrangementHeadersRight = false;
            settings.Current.ShowMenuBar = true;
            Exercise(check, pump, settings, () => writes);
            MainWindow.HasMenuKey = false;
            var mac = Open(settings, pump);
            check(Button(mac, "preferences.menu_bar_hidden") is null && Button(mac, "preferences.left") is not null,
                "A2 Without a menu key the in-window menu selector is absent");
            mac.Close(); pump();
        }
        finally
        {
            settings.Changed -= Count;
            MainWindow.HasMenuKey = menuKey;
            settings.Current.ArrangementHeadersRight = headers;
            settings.Current.ShowMenuBar = menu;
            settings.Save();
        }
    }

    private static void Exercise(Action<bool, string> check, Action pump, ISettingsService settings, Func<int> writes)
    {
        foreach (var (key, other, read) in new (string, string, Func<bool>)[]
                 {
                     ("preferences.detail_icons", "preferences.detail_text", () => settings.Current.DetailTabText),
                     ("preferences.left", "preferences.right", () => settings.Current.ArrangementHeadersRight),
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
            if (key == "preferences.left") settings.Current.ArrangementHeadersRight = false;
            else if (key == "preferences.detail_icons") settings.Current.DetailTabText = false;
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
