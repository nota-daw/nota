// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Reflection;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Nota.App;
using Nota.Application;
using Nota.Application.Localization;
using Nota.Presentation;

// Settings → Layout (specs/138, #1308) against the real settings service and main window:
// the cards write once and follow outside changes, Appearance / Editing no longer carry the
// moved choices, and the main window docks the Detail panel where the page says.
// NOTA_LAYOUT_SHOTS=<folder> saves the page and the window in both placements.
internal static class LayoutChecks
{
    internal static void Run(Action<bool, string> check, Action pump)
    {
        var settings = App.Services.GetRequiredService<ISettingsService>();
        var (placement, headers, clipSide) = (settings.Current.DetailPanelPlacement, settings.Current.ArrangementHeadersRight, ClipPanelPrefs.Side);
        int writes = 0;
        void Count() => writes++;
        settings.Changed += Count;
        try
        {
            settings.Current.DetailPanelPlacement = DetailPlacement.Bottom;
            settings.Current.ArrangementHeadersRight = false;
            ClipPanelPrefs.SetSide(ClipPanelSide.Left);
            Cards(check, pump, settings, () => writes);
            Moved(check, pump, settings);
            Window(check, pump, settings);
        }
        finally
        {
            settings.Changed -= Count;
            settings.Current.DetailPanelPlacement = placement;
            settings.Current.ArrangementHeadersRight = headers;
            ClipPanelPrefs.SetSide(clipSide);
            settings.Save();
        }
    }

    private static void Cards(Action<bool, string> check, Action pump, ISettingsService settings, Func<int> writes)
    {
        foreach (var (key, other, read) in new (string, string, Func<bool>)[]
                 {
                     ("preferences.layout.bottom", "preferences.layout.center", () => settings.Current.DetailPanelPlacement == DetailPlacement.Center),
                     ("preferences.left", "preferences.right", () => settings.Current.ArrangementHeadersRight),
                 })
        {
            int start = writes();
            var steps = new List<int>();
            var window = Open(settings, pump);
            steps.Add(writes() - start);
            Click(window, Card(window, key)!, pump);
            steps.Add(writes() - start - steps.Sum());
            Click(window, Card(window, other)!, pump);
            steps.Add(writes() - start - steps.Sum());
            bool moved = Card(window, other)!.IsChecked == true && Card(window, key)!.IsChecked != true && read();
            window.Close(); pump();
            var reopened = Open(settings, pump);
            steps.Add(writes() - start - steps.Sum());
            check(steps.SequenceEqual([0, 0, 1, 0]) && moved && Card(reopened, other)!.IsChecked == true,
                $"L1 {Loc.T(key)} / {Loc.T(other)}: writes {string.Join(", ", steps)} for open, repeat, change, reopen");

            // The View menu saves the header side while the page is open.
            if (key == "preferences.left") settings.Current.ArrangementHeadersRight = false;
            else settings.Current.DetailPanelPlacement = DetailPlacement.Bottom;
            settings.Save();
            pump();
            check(Card(reopened, key)!.IsChecked == true && Card(reopened, other)!.IsChecked != true,
                $"L2 An outside {Loc.T(key)} updates the open cards");
            Shot(reopened, "layout-page.png");
            reopened.Close(); pump();
        }
        // The clip editor panel side: its own pair of Left / Right, the second on the page.
        var page = Open(settings, pump);
        var right = Cards(page, "preferences.right").ElementAt(1);
        Click(page, right, pump);
        check(ClipPanelPrefs.Side == ClipPanelSide.Right && !settings.Current.ArrangementHeadersRight,
            "L1 The clip editor panel cards move the panel side, not the track headers");
        ClipPanelPrefs.SetSide(ClipPanelSide.Left);
        pump();
        check(Cards(page, "preferences.left").ElementAt(1).IsChecked == true, "L2 An outside clip panel side updates its cards");
        page.Close(); pump();
    }

    private static void Moved(Action<bool, string> check, Action pump, ISettingsService settings)
    {
        var window = new PreferencesWindow(settings);
        window.Show();
        window.ShowPage("Appearance");
        for (int i = 0; i < 4; i++) pump();
        check(Loc.English.TryGet("preferences.track_headers", out _) && !Texts(window).Contains(Loc.T("preferences.track_headers")),
            "L3 Appearance no longer offers the track-header side");
        window.ShowPage("Editing");
        for (int i = 0; i < 4; i++) pump();
        // The Left / Right pair was the page's only side choice; both texts are still live keys.
        var editing = Texts(window);
        check(Loc.English.TryGet("preferences.left", out _) && Loc.English.TryGet("preferences.right", out _)
              && !editing.Contains(Loc.T("preferences.left")) && !editing.Contains(Loc.T("preferences.right")),
            "L3 Editing no longer offers the clip editor panel side");
        window.Close(); pump();
    }

    private static void Window(Action<bool, string> check, Action pump, ISettingsService settings)
    {
        var vm = App.Services.GetRequiredService<MainWindowViewModel>();
        vm.Engine.Audio.Stop();
        var track = vm.Engine.Tracks.AddInstrument();
        var window = new MainWindow { DataContext = vm, Width = 1400, Height = 900 };
        window.Show();
        const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
        typeof(MainWindow).GetMethod("ShowDevices", flags, [typeof(int), typeof(bool)])!.Invoke(window, [track.Id, true]);
        for (int i = 0; i < 6; i++) pump();
        var browser = window.FindControl<Control>("Browser")!;
        var main = window.FindControl<Control>("MainContent")!;
        var detail = window.FindControl<Control>("DetailPanel")!;
        Rect At(Control c) => new(c.TranslatePoint(default, window)!.Value, c.Bounds.Size);

        var (b, d) = (At(browser), At(detail));
        check(detail.IsVisible && d.X <= b.X + 1 && d.Y >= b.Bottom - 1, "L4 Bottom: the Detail panel runs under the browser too");
        Shot(window, "window-bottom.png");

        settings.Current.DetailPanelPlacement = DetailPlacement.Center;
        settings.Save();
        for (int i = 0; i < 6; i++) pump();
        (b, d) = (At(browser), At(detail));
        var m = At(main);
        check(detail.IsVisible && Math.Abs(d.X - m.X) <= 1 && Math.Abs(d.Right - m.Right) <= 1 && b.Bottom >= d.Bottom - 1,
            "L4 Center: the Detail panel sits under the main view only and the browser runs full height");
        Shot(window, "window-center.png");

        settings.Current.DetailPanelPlacement = DetailPlacement.Bottom;
        settings.Save();
        for (int i = 0; i < 6; i++) pump();
        check(At(detail).X <= At(browser).X + 1, "L4 Back to Bottom without a restart");

        // A splitter drag writes the column; a double-click on the splitter brings back 344.
        var column = window.FindControl<Grid>("BodyGrid")!.ColumnDefinitions[0];
        column.Width = new GridLength(250);
        for (int i = 0; i < 3; i++) pump();
        var body = typeof(MainWindow).GetProperty("Body", flags)!.GetValue(window)!;
        body.GetType().GetMethod("ResetBrowserWidth")!.Invoke(body, null);
        for (int i = 0; i < 3; i++) pump();
        check(column.Width.IsAbsolute && column.Width.Value == 344, $"L4 Double-clicking the splitter after a drag resets the browser width ({column.Width})");
        window.Close(); pump();
    }

    private static PreferencesWindow Open(ISettingsService settings, Action pump)
    {
        var window = new PreferencesWindow(settings);
        window.Show();
        window.ShowPage("Layout");
        for (int i = 0; i < 4; i++) pump();
        return window;
    }

    private static IEnumerable<RadioButton> Cards(Window window, string key) =>
        window.GetVisualDescendants().OfType<RadioButton>().Where(b => AutomationProperties.GetName(b) == Loc.T(key) && b.IsEffectivelyVisible);

    private static RadioButton? Card(Window window, string key) => Cards(window, key).FirstOrDefault();

    private static HashSet<string> Texts(Window window) =>
        window.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && t.Text is not null).Select(t => t.Text!).ToHashSet();

    private static void Click(Window window, Control control, Action pump)
    {
        control.BringIntoView();
        pump();
        var point = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        pump();
    }

    private static void Shot(Window window, string name)
    {
        if (Environment.GetEnvironmentVariable("NOTA_LAYOUT_SHOTS") is not { } folder) return;
        Directory.CreateDirectory(folder);
        window.UpdateLayout();
        using var frame = window.CaptureRenderedFrame()!;
        frame.Save(Path.Combine(folder, name), new PngBitmapEncoderOptions());
    }
}
