// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using Nota.App;
using Nota.Application;
using Nota.Engine;
using Nota.Infrastructure;
using Nota.Presentation;
using Microsoft.Extensions.DependencyInjection;

/// <summary>--themes: a window that was open when the theme changed keeps its geometry in all four themes. With
/// --pixels, it also looks like one that is built in the theme, and has its first colours back after the way round.</summary>
internal static class ThemeChecks
{
    internal static void Run(Action<bool, string> check, Action pump) => OnDesktop(open =>
    {
        Wear(NotaThemes.BuiltInOrder[0]);
        MenuHint(check, pump, open);
        Away(check, pump, open);
        if (Environment.GetEnvironmentVariable("NOTA_THEME_SHOTS") is { } shots) Capture(pump, open, shots);
        Cards(check, pump, open);
        Main(check, pump, open);
    });

    /// <summary>Run <paramref name="work"/> as in the real app, with the list of windows the services repaint.</summary>
    internal static void OnDesktop(Action<ICollection<Window>> work)
    {
        // The service repaints the windows of a desktop lifetime. The headless app has none.
        var field = typeof(Avalonia.Application).GetFields(BindingFlags.NonPublic | BindingFlags.Instance).First(f => f.FieldType == typeof(IApplicationLifetime));
        var before = field.GetValue(Avalonia.Application.Current);
        var desktop = new ClassicDesktopStyleApplicationLifetime();
        field.SetValue(Avalonia.Application.Current, desktop);
        try
        {
            work(Windows(desktop));
        }
        finally
        {
            Wear("studio-dark");
            field.SetValue(Avalonia.Application.Current, before);
        }
    }

    // It lists the windows opened after its start, which a test cannot run.
    private static ICollection<Window> Windows(ClassicDesktopStyleApplicationLifetime desktop) =>
        (ICollection<Window>)typeof(ClassicDesktopStyleApplicationLifetime).GetFields(BindingFlags.NonPublic | BindingFlags.Instance)
            .Select(f => f.GetValue(desktop)).First(v => v is ICollection<Window>)!;

    private static void Wear(string theme) => NotaThemeService.Set(new AppearanceChoice(false, theme, theme, theme));

    // A page that is not on show while the look or the text size changes, such as another tab of a card.
    private static void Away(Action<bool, string> check, Action pump, ICollection<Window> open)
    {
        static StackPanel Page() => new()
        {
            Children =
            {
                new Border { Width = 60, Height = 30, CornerRadius = NotaRadius.Card, Background = NotaPalette.Accent },
                new TextBlock { Text = "0123", FontFamily = NotaFonts.ValuesFamily, FontSize = 10 },
                new TextBlock { Text = "Gain", FontFamily = NotaFonts.UiFamily, FontSize = 10 },
            },
        };
        static string Wears(Control page) => string.Join(" ", page.GetVisualDescendants().Select(v => v switch
        {
            Border b => $"{b.CornerRadius}",
            TextBlock t => $"{t.FontFamily} {t.FontSize}",
            _ => "",
        }));
        var window = new Window { Width = 200, Height = 100 };
        open.Add(window);
        var host = new ContentControl();
        window.Content = host;
        window.Show();
        Control shown = Page(), unseen = Page(), nested = Page();
        var holder = new Decorator();
        host.Content = holder; pump();
        host.Content = shown; pump();
        string home = Wears(shown);
        host.Content = null; pump();
        try
        {
            NotaThemeService.SetLook(Look.Classic);
            NotaTextSize.Set(2);
            pump();
            var fresh = Page();
            host.Content = fresh; pump();
            string want = Wears(fresh);
            host.Content = shown; pump();
            check(want != home && Wears(shown) == want, $"a page that was away while the look changed wears it when it is back ({Wears(shown)}; a new one {want})");
            host.Content = unseen; pump();
            check(Wears(unseen) == want, $"so does one that was built before and never shown ({Wears(unseen)})");
            host.Content = holder; pump();
            host.Content = null; pump();
            holder.Child = nested;   // put on a page that is up to date, but away
            host.Content = holder; pump();
            check(Wears(nested) == want, $"and one that was put on another page away from the window ({Wears(nested)})");
        }
        finally
        {
            NotaThemeService.SetLook(Look.New);
            NotaTextSize.Set(0);
        }
        host.Content = shown; pump();
        check(Wears(shown) == home, $"and it is as it was after the way back ({Wears(shown)})");
        // The interface font of Settings › Appearance.
        string font = FontManager.Current.SystemFonts.Select(f => f.Name).First(n => !n.Contains("Geist") && NotaThemes.IsFontInstalled(n));
        host.Content = null; pump();
        try
        {
            NotaSkin.SetUserFont(font);
            NotaSkin.Reapply();
            host.Content = shown; pump();
            check(Wears(shown).Contains(font), $"a page that was away while the interface font was picked wears it ({font}; {Wears(shown)})");
        }
        finally
        {
            NotaSkin.SetUserFont(null);
            NotaSkin.Reapply();
        }
        pump();
        check(Wears(shown) == home, $"and Geist again after it ({Wears(shown)})");
        open.Remove(window);
        window.Close();
        pump();
    }

    // A card whose other tab was open once, then the classic look, then that tab again.
    private static void Capture(Action pump, ICollection<Window> open, string folder)
    {
        using var engine = new Engine();
        engine.Audio.Stop();
        using var card = Devices().First(d => d.Item1 == "AutoFilterDeviceBody").Item2(engine, pump);
        open.Add(card.Window);
        card.Click("LFO"); card.Click("Filter");
        NotaThemeService.SetLook(Look.Classic);
        pump();
        card.Click("LFO");
        using (var frame = card.Window.CaptureRenderedFrame()) frame!.Save(Path.Combine(folder, "tab.png"));
        NotaThemeService.SetLook(Look.New);
        open.Remove(card.Window);
    }

    private static void Cards(Action<bool, string> check, Action pump, ICollection<Window> open)
    {
        string home = NotaThemes.BuiltInOrder[0];
        foreach (var (name, make) in Devices())
        {
            using var engine = new Engine();
            engine.Audio.Stop();
            using var card = make(engine, pump);
            open.Add(card.Window);
            card.Tick(); card.Tick();
            if (!CardStage.Pixels)
            {
                string built = Shape(card.Window);
                var moved = new List<string>();
                foreach (string theme in NotaThemes.BuiltInOrder.Skip(1).Append(home))
                {
                    Wear(theme);
                    pump();
                    if (Shape(card.Window) != built) moved.Add(theme);
                }
                open.Remove(card.Window);
                check(moved.Count == 0, $"{name}: open while the theme changes, it keeps its geometry (not in {string.Join(", ", moved)})");
                continue;
            }
            var moving = Moving(card);
            byte[] first = Still(CardStage.Frame(card.Window), moving);
            string shape = Shape(card.Window);
            var faults = new List<string>();
            byte[] Worn(string theme)
            {
                Wear(theme);
                pump();
                if (Shape(card.Window) != shape) faults.Add($"{theme}: another geometry");
                return Still(CardStage.Frame(card.Window), moving);
            }
            // The same open card all the way round, and only then those built in each theme.
            var worn = NotaThemes.BuiltInOrder.Skip(1).Select(theme => (theme, Worn(theme))).ToList();
            if (CardStage.Differs(first, Worn(home), 780) is { } left) faults.Add($"back in {home}: {left}");
            foreach (var (theme, live) in worn)
            {
                Wear(theme); card.Build(); pump(); card.Tick(); card.Tick();
                if (CardStage.Differs(Still(CardStage.Frame(card.Window), moving), live, 780) is { } where) faults.Add($"{theme}: {where}");
                Wear(home); card.Build(); pump(); card.Tick(); card.Tick();
            }
            open.Remove(card.Window);
            check(faults.Count == 0, $"{name}: open while the theme changes, it looks as if built in the new one ({moving.Count} moving graphs left out{(faults.Count > 0 ? "; " : "")}{string.Join("; ", faults)})");
        }
    }

    // The three views of the main window with the panels around them.
    private static void Main(Action<bool, string> check, Action pump, ICollection<Window> open)
    {
        const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
        const int Width = 1280;
        var services = App.Services;
        var settings = services.GetRequiredService<ISettingsService>();
        settings.Current.McpEnabled = settings.Current.RemoteEnabled = false;
        var vm = services.GetRequiredService<MainWindowViewModel>();
        vm.Engine.Audio.Stop();
        var synth = vm.Engine.Tracks.AddInstrument(InstrumentKind.Twin);
        int clip = synth.Clips.AddMidi(0, 8);
        synth.Clips.SetNotes(clip, [.. Enumerable.Range(0, 8).Select(i => new MidiNote(48 + i, i, 0.8, 0.7f))]);
        MainWindow Built()
        {
            var window = new MainWindow { DataContext = vm, Width = Width, Height = 800 };
            window.Show();
            open.Add(window);
            pump();
            // Every new window starts the project with tracks of its own, some time after it opened.
            Settle();
            var tracks = vm.Engine.Tracks;
            foreach (var track in Enumerable.Range(0, tracks.Count).Select(i => tracks.At(i)!).Where(t => t.Id != synth.Id).ToList()) tracks.Remove(track);
            typeof(MainWindow).GetMethod("RefreshAfterLoad", Private)!.Invoke(window, null);
            Settle();
            return window;
        }
        void Settle() { for (int i = 0; i < 20; i++) { pump(); Thread.Sleep(20); } }
        void Close(MainWindow window) { open.Remove(window); window.Close(); pump(); }
        // The picture and the geometry of each view.
        List<(string View, byte[] Frame, string Shape)> Look(MainWindow window)
        {
            var seen = new List<(string, byte[], string)>();
            var views = typeof(MainWindow).GetNestedType("MainView", Private)!;
            foreach (string view in Enum.GetNames(views))
            {
                typeof(MainWindow).GetMethod("SetView", Private)!.Invoke(window, [Enum.Parse(views, view)]);
                pump(); pump();
                seen.Add((view, CardStage.Pixels ? CardStage.Frame(window) : [], Shape(window)));
            }
            return seen;
        }
        string home = NotaThemes.BuiltInOrder[0];
        var live = Built();
        var first = Look(live);
        foreach (string theme in NotaThemes.BuiltInOrder.Skip(1))
        {
            Wear(theme);
            pump();
            var changed = Look(live);
            if (!CardStage.Pixels)
            {
                for (int i = 0; i < first.Count; i++) check(changed[i].Shape == first[i].Shape, $"{first[i].View}: in {theme} the open window keeps its geometry");
                continue;
            }
            var fresh = Built();
            var built = Look(fresh);
            Close(fresh);
            for (int i = 0; i < first.Count; i++)
            {
                string? where = CardStage.Differs(changed[i].Frame, built[i].Frame, Width);
                check(where is null && changed[i].Shape == first[i].Shape,
                    $"{first[i].View}: in {theme} the open window looks as one built in it ({where ?? "alike"}; geometry {(changed[i].Shape == first[i].Shape ? "kept" : "changed")})");
            }
        }
        Wear(home);
        pump();
        var back = Look(live);
        for (int i = 0; i < first.Count; i++)
        {
            if (!CardStage.Pixels) { check(back[i].Shape == first[i].Shape, $"{first[i].View}: back in {home} it has its first geometry"); continue; }
            string? where = CardStage.Differs(first[i].Frame, back[i].Frame, Width);
            check(where is null, $"{first[i].View}: back in {home} it has its first colours ({where ?? "alike"})");
        }
        Close(live);
    }

    // The Overdub / Replace flyout's hint line sits on the accent highlight fill on hover and on
    // keyboard selection, so it must take the same ink on accent as the title (and the item itself),
    // never staying in light secondary ink. Checked on the real items from MainWindow.RecordModes in
    // every built-in theme, by pointer hover and by keyboard highlight alike.
    private static void MenuHint(Action<bool, string> check, Action pump, ICollection<Window> open)
    {
        var vm = App.Services.GetRequiredService<MainWindowViewModel>();
        string home = NotaThemes.BuiltInOrder[0];
        try
        {
            foreach (string theme in NotaThemes.BuiltInOrder)
            {
                Wear(theme);
                pump();
                var choices = MainWindow.RecordModes(vm).ToArray();
                var anchor = new Button { Content = "Record modes", Width = 120, Height = 28 };
                var host = new Window { Width = 420, Height = 320, Content = new Border { Padding = new Avalonia.Thickness(8), Child = anchor } };
                open.Add(host);
                host.Show();
                pump(); pump();

                var menu = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedLeft };
                foreach (var entry in choices) menu.Items.Add(entry);
                menu.ShowAt(anchor);
                pump(); pump();
                var popTop = Avalonia.Controls.TopLevel.GetTopLevel(choices[0]);

                static Color Ink(IBrush? brush) => brush is ISolidColorBrush solid ? solid.Color : Colors.Transparent;
                static double Contrast(Color a, Color b)
                {
                    static double Channel(byte v) { double c = v / 255.0; return c <= 0.03928 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4); }
                    static double Luminance(Color c) => 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
                    double la = Luminance(a), lb = Luminance(b);
                    return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
                }
                static (TextBlock Title, TextBlock Hint)? Lines(MenuItem entry) =>
                    entry.Header is StackPanel { Children.Count: 2 } panel
                    && panel.Children[0] is TextBlock title && panel.Children[1] is TextBlock hint
                        ? (title, hint) : null;
                static string Hex(IBrush? b) => b is ISolidColorBrush s ? s.Color.ToString() : b?.GetType().Name ?? "null";
                static string Detail(List<string> notes) => notes.Count == 0 ? "" : " [" + string.Join("; ", notes) + "]";
                bool restOk = popTop is not null, hoverOk = popTop is not null, keyboardOk = popTop is not null;
                double minHoverContrast = double.MaxValue, minKeyboardContrast = double.MaxValue;
                var restNotes = new List<string>();
                var hoverNotes = new List<string>();
                var keyNotes = new List<string>();
                if (popTop is not null)
                {
                    // Hover each row in turn: the row under the pointer highlights (accent fill, TextOnAccent ink),
                    // and the row the pointer just left returns to its resting inks.
                    foreach (int i in new[] { 0, 1 })
                    {
                        var entry = choices[i];
                        var other = choices[1 - i];
                        if (Lines(entry) is not { } here || Lines(other) is not { } left)
                        {
                            restOk = hoverOk = false;
                            hoverNotes.Add($"row {i}: header lines missing");
                            continue;
                        }
                        var at = entry.TranslatePoint(new Point(entry.Bounds.Width / 2, entry.Bounds.Height / 2), popTop)!.Value;
                        popTop.MouseMove(at, RawInputModifiers.None);
                        pump();

                        // Row on the accent fill: both lines take TextOnAccent like the title.
                        bool h = entry.IsSelected && Ink(entry.Foreground) == NotaPalette.TextOnAccent.Color
                            && Ink(here.Hint.Foreground) == NotaPalette.TextOnAccent.Color
                            && Ink(here.Title.Foreground) == NotaPalette.TextOnAccent.Color;
                        hoverOk &= h;
                        if (!h) hoverNotes.Add($"hover[{i}](sel={entry.IsSelected},hint={Hex(here.Hint.Foreground)},title={Hex(here.Title.Foreground)})");
                        minHoverContrast = Math.Min(minHoverContrast, Contrast(Ink(here.Hint.Foreground), NotaPalette.Accent.Color));

                        // The other row, no longer under the pointer: back at rest in primary / secondary ink.
                        bool r = Ink(left.Hint.Foreground) == NotaPalette.TextSecondary.Color
                            && Ink(left.Title.Foreground) == NotaPalette.TextPrimary.Color;
                        restOk &= r;
                        if (!r) restNotes.Add($"after leaving row {1 - i}: hint={Hex(left.Hint.Foreground)},title={Hex(left.Title.Foreground)}");
                    }

                    // Keyboard highlight in a fresh flyout (as opened from the keyboard).
                    menu.Hide();
                    pump();
                    var keyChoices = MainWindow.RecordModes(vm).ToArray();
                    var keyMenu = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedLeft };
                    foreach (var e in keyChoices) keyMenu.Items.Add(e);
                    keyMenu.ShowAt(anchor);
                    pump();
                    var keyTop = TopLevel.GetTopLevel(keyChoices[0]);
                    keyChoices[0].Focus(NavigationMethod.Directional);
                    pump();
                    keyTop?.KeyPressQwerty(PhysicalKey.ArrowDown, RawInputModifiers.None);
                    keyTop?.KeyReleaseQwerty(PhysicalKey.ArrowDown, RawInputModifiers.None);
                    pump();
                    bool anySelected = false;
                    foreach (var entry in keyChoices)
                        if (Lines(entry) is { } lines && entry.IsSelected)
                        {
                            anySelected = true;
                            bool k = Ink(entry.Foreground) == NotaPalette.TextOnAccent.Color
                                && Ink(lines.Hint.Foreground) == NotaPalette.TextOnAccent.Color
                                && Ink(lines.Title.Foreground) == NotaPalette.TextOnAccent.Color;
                            keyboardOk &= k;
                            if (!k) keyNotes.Add($"key(sel={entry.IsSelected},hint={Hex(lines.Hint.Foreground)},title={Hex(lines.Title.Foreground)})");
                            minKeyboardContrast = Math.Min(minKeyboardContrast, Contrast(Ink(lines.Hint.Foreground), NotaPalette.Accent.Color));
                        }
                    keyboardOk &= anySelected;
                    if (!anySelected) keyNotes.Add("no row highlighted by keyboard navigation");
                    keyMenu.Hide();
                    pump();
                }
                // The same rows as a submenu, as in the toolbar's overflow menu: the open parent is highlighted
                // too, and only the row under the highlight may take the ink on accent.
                var nested = MainWindow.RecordModes(vm).ToArray();
                var parent = new MenuItem { Header = "Loop record mode" };
                foreach (var e in nested) parent.Items.Add(e);
                var outer = new MenuFlyout { Placement = PlacementMode.BottomEdgeAlignedLeft };
                outer.Items.Add(parent);
                outer.ShowAt(anchor);
                pump();
                parent.IsSelected = true;
                parent.IsSubMenuOpen = true;
                pump(); pump();
                nested[0].IsSelected = true;
                pump();
                // The pointer may rest over either row from the hover above, so ask which one is lit.
                bool nestedOk = parent.IsSelected && nested.Count(e => e.IsSelected) == 1
                    && nested.All(e => Lines(e) is { } row
                        && Ink(row.Hint.Foreground) == (e.IsSelected ? NotaPalette.TextOnAccent : NotaPalette.TextSecondary).Color);
                string nestedState = $"parent sel={parent.IsSelected}, " + string.Join(", ", nested.Select(e => $"sel={e.IsSelected} hint={Hex(Lines(e)?.Hint.Foreground)}"));
                outer.Hide();
                pump();

                open.Remove(host);
                host.Close();
                pump();

                check(nestedOk, $"record-mode submenu in {theme}: only the highlighted row's hint takes TextOnAccent ({nestedState})");
                check(restOk, $"record-mode menu in {theme}: hints rest in secondary ink under primary titles{Detail(restNotes)}");
                check(hoverOk, $"record-mode menu in {theme}: on hover title and hint take TextOnAccent on the accent fill (hint contrast {minHoverContrast:0.00}:1){Detail(hoverNotes)}");
                check(keyboardOk, $"record-mode menu in {theme}: on keyboard highlight title and hint take TextOnAccent on the accent fill (hint contrast {minKeyboardContrast:0.00}:1){Detail(keyNotes)}");
            }
        }
        finally
        {
            Wear(home);
            pump();
        }
    }

    // The graphs that move by themselves, such as a playhead or a falling peak: no two pictures of them are alike.
    private static List<Rect> Moving(CardStage card)
    {
        var graphs = card.Body.GetVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible && !c.GetVisualChildren().Any())
            .Select(c => new Rect(card.At(c, 0, 0), card.At(c, 1, 1))).ToList();
        var moving = new List<Rect>();
        byte[] was = CardStage.Frame(card.Window);
        for (int i = 0; i < 12; i++)
        {
            Thread.Sleep(40);
            card.Tick();
            byte[] now = CardStage.Frame(card.Window);
            for (int p = 0; p < now.Length; p += 4)
            {
                if (Math.Abs(now[p] - was[p]) < 8 && Math.Abs(now[p + 1] - was[p + 1]) < 8) continue;
                var at = new Point(p / 4 % 780, p / 4 / 780);
                if (moving.Any(m => m.Contains(at))) continue;
                moving.AddRange(graphs.Where(g => g.Contains(at)));
            }
            was = now;
        }
        return moving;
    }

    private static byte[] Still(byte[] frame, List<Rect> moving)
    {
        foreach (var m in moving)
            for (int y = (int)Math.Max(0, m.Y - 1); y < Math.Min(frame.Length / 4 / 780, m.Bottom + 1); y++)
                Array.Clear(frame, (y * 780 + (int)Math.Max(0, m.X - 1)) * 4, ((int)Math.Min(780, m.Right + 2) - (int)Math.Max(0, m.X - 1)) * 4);
        return frame;
    }

    // Everything on show and where it is.
    private static string Shape(Window window) =>
        string.Join("|", window.GetVisualDescendants().Where(v => v.IsEffectivelyVisible).Select(v => $"{v.GetType().Name} {v.Bounds}"));

    private static IEnumerable<(string, Func<Engine, Action, CardStage>)> Devices()
    {
        foreach (var kind in Enum.GetValues<InstrumentKind>())
        {
            if (kind is InstrumentKind.InstrumentRack or InstrumentKind.DrumRack or InstrumentKind.Custom) continue;   // the racks are below
            yield return (kind.ToString(), (engine, pump) => new CardStage(engine, engine.Tracks.AddInstrument(kind), pump,
                ctx => new InstrumentCardFactory().Resolve((int)kind, true).Build(ctx)));
        }
        yield return ("Instrument Rack", (engine, pump) =>
        {
            var track = engine.Tracks.AddInstrument(InstrumentKind.InstrumentRack);
            track.Rack.AddChain(0); track.Rack.AddChain(0);
            return new CardStage(engine, track, pump, ctx => new RackCardView(ctx).BuildInstrumentRackBody(out _));
        });
        yield return ("Drum Rack", (engine, pump) =>
        {
            var track = engine.Tracks.AddInstrument(InstrumentKind.DrumRack);
            return new CardStage(engine, track, pump, ctx => new RackCardView(ctx).BuildDrumRackBody(out _));
        });
        for (int kind = 0; kind <= 31; kind++)
        {
            int k = kind;
            if (k is 5 or 28) continue;   // the effect rack and custom devices have no body of their own here
            yield return (new DeviceCardFactory().Resolve(k).GetType().Name, (engine, pump) =>
            {
                var track = engine.Tracks.AddAudio();
                track.Devices.AddAudioEffect(k)!.TryGetIndex(out int at);
                return new CardStage(engine, track, pump, ctx => new DeviceCardFactory().Resolve(k).Build(ctx, at));
            });
        }
        for (int kind = 0; kind < 6; kind++)
        {
            int k = kind;
            yield return ($"MIDI effect {k}", (engine, pump) =>
            {
                var track = engine.Tracks.AddInstrument(InstrumentKind.BassSynth);
                int at = track.Devices.AddMidiEffect(k);
                return new CardStage(engine, track, pump, ctx => new MidiDeviceCardFactory().Resolve(k).Build(ctx, at));
            });
        }
    }
}
