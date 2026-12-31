// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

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

// Settings → Layout (specs/138, specs/139, #1308, #624) against the real settings service and
// main window: the cards write once and follow outside changes, Appearance / Editing no longer
// carry the moved choices, the main window docks the Detail panel where the page says and puts
// the browser on the side it says, and the piano roll's note labels follow their setting.
// NOTA_LAYOUT_SHOTS=<folder> saves the page and the window in both placements.
internal static class LayoutChecks
{
    internal static void Run(Action<bool, string> check, Action pump)
    {
        var settings = App.Services.GetRequiredService<ISettingsService>();
        var (placement, headers, clipSide, browserSide, labelAll) =
            (settings.Current.DetailPanelPlacement, settings.Current.ArrangementHeadersRight, ClipPanelPrefs.Side,
             settings.Current.BrowserSide, settings.Current.PianoRollLabelAllNotes);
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
            settings.Current.BrowserSide = browserSide;
            settings.Current.PianoRollLabelAllNotes = labelAll;
            ClipPanelPrefs.SetSide(clipSide);
            settings.Save();
        }
    }

    private static void Cards(Action<bool, string> check, Action pump, ISettingsService settings, Func<int> writes)
    {
        // The page carries three Left / Bottom-ish choice sections; the Left / Right pairs are
        // told apart by position: the browser's is first (specs/139), the track headers' second.
        foreach (var (key, other, index, read, external) in new (string, string, int, Func<bool>, Action)[]
                 {
                     ("preferences.layout.bottom", "preferences.layout.center", 0,
                      () => settings.Current.DetailPanelPlacement == DetailPlacement.Center,
                      () => settings.Current.DetailPanelPlacement = DetailPlacement.Bottom),
                     ("preferences.left", "preferences.right", 0,
                      () => settings.Current.BrowserSide == BrowserSide.Right,
                      () => settings.Current.BrowserSide = BrowserSide.Left),
                     ("preferences.left", "preferences.right", 1,
                      () => settings.Current.ArrangementHeadersRight,
                      () => settings.Current.ArrangementHeadersRight = false),
                 })
        {
            int start = writes();
            var steps = new List<int>();
            var window = Open(settings, pump);
            steps.Add(writes() - start);
            Click(window, Card(window, key, index)!, pump);
            steps.Add(writes() - start - steps.Sum());
            Click(window, Card(window, other, index)!, pump);
            steps.Add(writes() - start - steps.Sum());
            bool moved = Card(window, other, index)!.IsChecked == true && Card(window, key, index)!.IsChecked != true && read();
            window.Close(); pump();
            var reopened = Open(settings, pump);
            steps.Add(writes() - start - steps.Sum());
            check(steps.SequenceEqual([0, 0, 1, 0]) && moved && Card(reopened, other, index)!.IsChecked == true,
                $"L1 {Loc.T(key)} / {Loc.T(other)}: writes {string.Join(", ", steps)} for open, repeat, change, reopen");

            // An outside change lands while the page is open — the View menu for the header
            // side, the browser setting itself for the browser's cards.
            external();
            settings.Save();
            pump();
            check(Card(reopened, key, index)!.IsChecked == true && Card(reopened, other, index)!.IsChecked != true,
                $"L2 An outside {Loc.T(key)} updates the open cards");
            Shot(reopened, "layout-page.png");
            reopened.Close(); pump();
        }
        // The clip editor panel side: its own pair of Left / Right, the third on the page.
        var page = Open(settings, pump);
        var right = Cards(page, "preferences.right").ElementAt(2);
        Click(page, right, pump);
        check(ClipPanelPrefs.Side == ClipPanelSide.Right && !settings.Current.ArrangementHeadersRight,
            "L1 The clip editor panel cards move the panel side, not the track headers");
        ClipPanelPrefs.SetSide(ClipPanelSide.Left);
        pump();
        check(Cards(page, "preferences.left").ElementAt(2).IsChecked == true, "L2 An outside clip panel side updates its cards");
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
        typeof(MainWindow).GetMethod("ShowDevices", flags)!.Invoke(window, [track.Id, true, false]);
        for (int i = 0; i < 6; i++) pump();
        var browser = window.FindControl<Control>("Browser")!;
        var main = window.FindControl<Control>("MainContent")!;
        var detail = window.FindControl<Control>("DetailPanel")!;
        var rail = ((BrowserView)browser).RailTabControl(0)!;
        Rect At(Control c) => new(c.TranslatePoint(default, window)!.Value, c.Bounds.Size);

        check(At(rail).X <= At(browser).X + 2, "L4 The icon rail hugs the browser's left edge");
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

        var splitter = window.FindControl<GridSplitter>("BrowserSplitter")!;
        // The column includes the 1px seam outside the browser control.
        var columns = window.FindControl<Grid>("BodyGrid")!.ColumnDefinitions;
        double BrowserWidth() => columns[Grid.GetColumn(browser)].ActualWidth;

        void Drag(double dx, double expected)
        {
            var start = At(splitter).Center;
            var end = start + new Vector(dx, 0);
            window.MouseDown(start, MouseButton.Left);
            window.MouseMove(end, RawInputModifiers.LeftMouseButton);
            window.MouseUp(end, MouseButton.Left);
            pump();
            check(BrowserWidth() == expected,
                $"L4/L5 {settings.Current.BrowserSide}: dragging by {dx} gives {BrowserWidth()} (expected {expected})");
        }

        void Reset()
        {
            var point = At(splitter).Center;
            using (ClickClock.Hold(window))
                for (int i = 0; i < 2; i++)
                {
                    window.MouseDown(point, MouseButton.Left);
                    window.MouseUp(point, MouseButton.Left);
                }
            pump();
            check(BrowserWidth() == 344, $"L4/L5 {settings.Current.BrowserSide}: double-click restores 344");
        }

        Drag(-94, 250);
        Reset();

        // The browser side (specs/139, #624): the window follows the setting live — the browser
        // moves right of the main view, the bottom Detail still spans the whole body.
        settings.Current.BrowserSide = BrowserSide.Right;
        settings.Save();
        for (int i = 0; i < 6; i++) pump();
        m = At(main);
        (b, d) = (At(browser), At(detail));
        check(b.X > m.Right - 1 && detail.IsVisible && d.X <= b.X + 1 && d.Right >= b.Right - 1,
            "L5 Right: the browser sits right of the main view and the bottom Detail spans the body");
        check(At(rail).Right >= At(browser).Right - 2, "L5 Right: the icon rail hugs the window's right edge");
        Shot(window, "window-browser-right.png");

        Drag(240, 160);
        Drag(-400, 480);
        Drag(230, 250);
        var fold = ((BrowserView)browser).CollapseControl;
        Click(window, fold, pump);
        check(!splitter.IsVisible && At(browser).Width == 40,
            $"L5 Right: folding leaves just the rail ({At(browser).Width}) and hides the splitter");
        Click(window, fold, pump);
        check(splitter.IsVisible && BrowserWidth() == 250,
            $"L5 Right: unfolding restores the dragged width ({BrowserWidth()}) and splitter");
        Reset();

        // Center + Right: the Detail sits under the main view only, the browser full height right.
        settings.Current.DetailPanelPlacement = DetailPlacement.Center;
        settings.Save();
        for (int i = 0; i < 6; i++) pump();
        m = At(main);
        (b, d) = (At(browser), At(detail));
        check(detail.IsVisible && Math.Abs(d.X - m.X) <= 1 && b.X > m.Right - 1 && b.Bottom >= d.Bottom - 1,
            "L5 Center + Right: the Detail sits under the main view only and the browser runs full height on the right");
        Shot(window, "window-center-right.png");

        // Back to the traditional default.
        settings.Current.BrowserSide = BrowserSide.Left;
        settings.Current.DetailPanelPlacement = DetailPlacement.Bottom;
        settings.Save();
        for (int i = 0; i < 6; i++) pump();
        check(At(browser).X < At(main).X && At(rail).X <= At(browser).X + 2,
            "L5 Back to Left without a restart, the rail back on the left edge");

        // The piano roll's note names (#624's second half): the default stays off and the
        // MainWindow wiring follows the setting both ways.
        check(!new Settings().PianoRollLabelAllNotes && !PianoRollView.LabelAllNotes, "L6 Note names default off");
        settings.Current.PianoRollLabelAllNotes = true;
        settings.Save();
        for (int i = 0; i < 3; i++) pump();
        check(PianoRollView.LabelAllNotes, "L6 The setting turns the note names on");
        settings.Current.PianoRollLabelAllNotes = false;
        settings.Save();
        for (int i = 0; i < 3; i++) pump();
        check(!PianoRollView.LabelAllNotes, "L6 …and off again");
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

    private static RadioButton? Card(Window window, string key, int index = 0) => Cards(window, key).ElementAtOrDefault(index);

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
