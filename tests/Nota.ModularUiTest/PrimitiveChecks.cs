// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Nota.App;
using Nota.App.Features.Preferences;
using Nota.Application;
using Nota.Application.Localization;
using Nota.Application.Samples;
using ToggleSwitch = Nota.App.ToggleSwitch;

/// <summary>--primitives: the small shared controls take one pick for one press, and keep it when the theme changes.</summary>
internal static class PrimitiveChecks
{
    internal static void Run(Action<bool, string> check, Action pump)
    {
        Switches(check, pump);
        Keys(check, pump);
        Colours(check, pump);
        Accents(check, pump);
        Sleeping(check, pump);
        Searching(check, pump);
        Texts(check, pump);
        Small(check, pump);
    }

    private static void Searching(Action<bool, string> check, Action pump)
    {
        var field = new SearchField("Search");
        using var s = new Stage(new StackPanel { Children = { field, new TextBox { Classes = { "field" } } } }, pump);
        int changes = 0;
        field.Input.TextChanged += (_, _) => changes++;
        s.Click(s.At(field.Input, 20, field.Input.Bounds.Height / 2));
        string Ring() => field.BorderBrush is ISolidColorBrush b ? $"{b.Color}" : "none";
        string on = Ring();
        s.Window.KeyTextInput("a");
        pump();
        check(field.Input.Text == "a" && changes == 1 && on == $"{NotaPalette.Accent.Color}", $"Search: a click, then a letter, is one change ({field.Input.Text}, {changes}, ring {on})");
        Themes(pump, () => { });
        check(field.Input.Text == "a" && changes == 1 && field.Input.IsFocused, $"Search: a theme leaves the text and the keyboard ({field.Input.Text}, {changes}, {field.Input.IsFocused})");
        s.Window.GetVisualDescendants().OfType<TextBox>().Last().Focus();
        pump();
        check(Ring() == $"{Colors.Transparent}", $"Search: its ring goes with the keyboard ({Ring()})");
    }

    // A text in XAML is the running language's, else English, else its key.
    private static void Texts(Action<bool, string> check, Action pump)
    {
        const string Known = "common.cancel", Other = "common.delete", Unknown = "primitives.no_such_text";
        string Text(string key) => (string)new TExtension(key).ProvideValue(null!);
        string english = Text(Other);
        var picker = new ToggleSwitch(true);
        using var s = new Stage(picker, pump);
        try
        {
            var table = TranslationTable.Parse("{\"formatVersion\":2,\"plural\":\"one_is_0_1\",\"code\":\"xx\",\"name\":\"Test\",\"strings\":{\"" + Known + "\":\"Weg\"}}", out string? error);
            check(table is not null, $"Text: the test language loads ({error})");
            Loc.Install(table, "xx");
            pump();
            check(Text(Known) == "Weg" && Text(Other) == english && Text(Unknown) == Unknown, $"Text: the language, then English, then the key ({Text(Known)}, {Text(Other)}, {Text(Unknown)})");
            check(picker.IsOn, "Text: another language does not flip a switch");
        }
        finally { Loc.Install(null, UiLanguage.Default); }
    }

    private static void Small(Action<bool, string> check, Action pump)
    {
        check(Math.Abs(AudioMath.LinToDb(1)) < 1e-9 && Math.Abs(AudioMath.LinToDb(AudioMath.DbToLin(-12)) + 12) < 1e-9, "Decibels and back");
        var sides = ToolbarSideToAlignmentConverter.Instance;
        var culture = System.Globalization.CultureInfo.InvariantCulture;
        check(new[] { ToolbarSide.Left, ToolbarSide.Right }.All(v => sides.ConvertBack(sides.Convert(v, typeof(HorizontalAlignment), null, culture), typeof(ToolbarSide), null, culture) is ToolbarSide back && back == v), "The toolbar's side and back");

        int ticks = 0;
        var timer = new AvaloniaPeriodicTimerFactory().Create(TimeSpan.FromMilliseconds(5), () => ticks++);
        pump();
        int before = ticks;
        timer.Start();
        // Clocks run only while the dispatcher itself waits.
        static void Loop(int ms)
        {
            var frame = new DispatcherFrame();
            _ = Task.Delay(ms).ContinueWith(_ => Dispatcher.UIThread.Post(() => frame.Continue = false));
            Dispatcher.UIThread.PushFrame(frame);
        }
        for (int i = 0; i < 50 && ticks < 2; i++) Loop(20);
        timer.Dispose();
        int at = ticks;
        Loop(60);
        check(before == 0 && at >= 2 && ticks == at, $"A clock ticks from its start to its end only ({before}, {at}, {ticks})");

        using var engine = new Nota.Engine.Engine();
        engine.Audio.Stop();
        var track = engine.Tracks.AddInstrument();
        string derived = TrackNames.Of(engine.Tracks, track.Id);
        track.Name = "Lead";
        check(derived.Length > 0 && derived != "Lead" && TrackNames.Of(engine.Tracks, track.Id) == "Lead" && TrackNames.Of(engine.Tracks, 9999) == "—", $"A track without a name shows its instrument's ({derived})");

        // Without a picture of the plug-in's window the backdrop is the plain section, in each theme.
        var backdrop = new PluginPreviewBackdrop(track.Devices, 0) { Width = 60, Height = 30 };
        var badge = new NaBadge { Kind = NaBadgeKind.Future };
        using var s = new Stage(new StackPanel { Children = { backdrop, badge } }, pump);
        bool plain = true;
        Themes(pump, () =>
        {
            using var frame = s.Window.CaptureRenderedFrame()!;
            using var px = frame.Lock();
            var p = s.At(backdrop, 30, 15);
            int rgb = System.Runtime.InteropServices.Marshal.ReadInt32(px.Address, (int)p.Y * px.RowBytes + (int)p.X * 4) & 0xFFFFFF;
            var c = NotaPalette.DeviceSection.Color;
            plain &= rgb == (c.R << 16 | c.G << 8 | c.B) || rgb == (c.B << 16 | c.G << 8 | c.R);
        });
        check(plain && !backdrop.IsHitTestVisible, "A plug-in without a picture has a plain section in every theme");
        check(badge.Child is TextBlock { Text: "N/A" } && ToolTip.GetTip(badge) is string { Length: > 0 }, "A badge says what is missing");
    }

    private sealed class Stage : IDisposable
    {
        public readonly Window Window;
        private readonly Action _pump;
        public Stage(Control control, Action pump)
        {
            _pump = pump;
            (control.HorizontalAlignment, control.VerticalAlignment) = (HorizontalAlignment.Left, VerticalAlignment.Top);
            Window = new Window { Width = 400, Height = 300, Content = new Panel { Margin = new Thickness(40), Children = { control } } };
            Window.Show();
            pump();
        }

        public Point At(Control c, double x, double y) => c.TranslatePoint(new Point(x, y), Window)!.Value;
        public void Click(Point at, MouseButton button = MouseButton.Left) { Window.MouseMove(at); Window.MouseDown(at, button); Window.MouseUp(at, button); _pump(); }
        public void Dispose() { Window.Close(); _pump(); }
    }

    private static void Wear(string theme) => NotaThemeService.Set(new AppearanceChoice(false, theme, theme, theme));

    private static void Themes(Action pump, Action inEach)
    {
        foreach (var theme in NotaThemes.BuiltInOrder) { Wear(theme); pump(); inEach(); }
        Wear("studio-dark");
        pump();
    }

    private static void Switches(Action<bool, string> check, Action pump)
    {
        foreach (var (large, shell) in new[] { (false, false), (true, true) })
        {
            var sw = new ToggleSwitch(false, large, shell);
            using var s = new Stage(sw, pump);
            var told = new List<bool>();
            sw.Changed += told.Add;
            var mid = s.At(sw, sw.Width / 2, sw.Height / 2);
            s.Click(mid);
            check(sw.IsOn && told is [true], $"Switch: one click, one change ({sw.IsOn}, {string.Join(" ", told)})");
            s.Click(mid, MouseButton.Right);
            check(sw.IsOn && told.Count == 1, $"  a right click is for the menu ({told.Count})");
            bool kept = true;
            Themes(pump, () => kept &= sw.IsOn);
            check(kept && told.Count == 1, $"  a theme does not flip it ({kept}, {told.Count})");
            sw.Toggle();
            check(!sw.IsOn && told is [true, false], $"  nor does its label flip it twice ({string.Join(" ", told)})");
            sw.IsOn = true;
            check(told.Count == 2, $"  setting it from outside is not a change by the user ({told.Count})");
        }
    }

    private static void Keys(Action<bool, string> check, Action pump)
    {
        var picks = new List<string>();
        var body = KeyPicker.Build(new MusicalKey(9, KeyMode.Minor), "No key", k => picks.Add(k?.Long ?? "none"),
            [("Project key", new MusicalKey(2, KeyMode.Major))], k => picks.Add("mode " + k.Long));
        using var s = new Stage(body, pump);
        var keyboard = body.GetVisualDescendants().OfType<KeyKeyboard>().Single();
        var modes = body.GetVisualDescendants().OfType<ToggleButton>().ToArray();
        string Chosen() => $"{keyboard.Tonic} {keyboard.Mode} {modes[0].IsChecked} {modes[1].IsChecked}";
        string was = Chosen();
        Themes(pump, () => { if (Chosen() != was) picks.Add("moved"); });
        check(picks.Count == 0 && Chosen() == was, $"Key: a theme does not move the choice ({was}, {string.Join(", ", picks)})");
        s.Click(s.At(keyboard, 10, KeyKeyboard.WhiteH - 6));
        check(picks is ["C minor"], $"Key: one press, one key ({string.Join(", ", picks)})");
        picks.Clear();
        s.Click(s.At(modes[0], modes[0].Bounds.Width / 2, modes[0].Bounds.Height / 2));
        check(picks is ["mode C major"], $"Key: Major by the pointer, once ({string.Join(", ", picks)})");
        picks.Clear();
        s.Click(s.At(modes[1], modes[1].Bounds.Width / 2, modes[1].Bounds.Height / 2));
        check(picks is ["mode C minor"] && modes[1].IsChecked == true, $"Key: and back to Minor, once ({string.Join(", ", picks)})");
        picks.Clear();
        s.Click(s.At(modes[1], modes[1].Bounds.Width / 2, modes[1].Bounds.Height / 2));
        check(picks.Count == 0 && modes[1].IsChecked == true, $"Key: the chosen one again changes nothing ({string.Join(", ", picks)}, {modes[1].IsChecked})");
    }

    private static void Colours(Action<bool, string> check, Action pump)
    {
        var picker = new ColourPicker();
        picker.Set(0x3366CC);
        using var s = new Stage(picker, pump);
        var area = (Control)picker.Children[0];
        var strip = (Control)picker.Children[1];
        var told = new List<uint>();
        picker.ColourChanged += told.Add;
        uint was = picker.Rgb;
        Themes(pump, () => { });
        check(picker.Rgb == was && told.Count == 0, $"Colour: a theme does not move it ({was:X6} -> {picker.Rgb:X6}, {told.Count})");
        s.Window.MouseDown(s.At(area, 20, 20), MouseButton.Left);
        pump();
        check(told.Count == 1, $"Colour: a press picks once ({told.Count})");
        s.Window.MouseMove(s.At(area, 60, 60), RawInputModifiers.LeftMouseButton);
        s.Window.MouseUp(s.At(area, 60, 60), MouseButton.Left);
        pump();
        uint left = picker.Rgb;
        s.Window.MouseMove(s.At(area, 100, 20));
        pump();
        check(picker.Rgb == left && told.Count == 2, $"Colour: it stays where the drag ended ({left:X6} -> {picker.Rgb:X6}, {told.Count})");

        s.Window.MouseDown(s.At(area, 20, 20), MouseButton.Left);
        s.Window.MouseMove(s.At(area, 90, 90), RawInputModifiers.LeftMouseButton);
        s.Window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        s.Window.KeyReleaseQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        s.Window.MouseUp(s.At(area, 90, 90), MouseButton.Left);
        pump();
        check(picker.Rgb == left && told[^1] == left, $"Colour: Esc takes a drag back ({left:X6} -> {picker.Rgb:X6}, told {told[^1]:X6})");

        // The pointer is taken away without a release: another app came to the front, the menu closed.
        foreach (var (name, surface) in new[] { ("area", area), ("hue", strip) })
        {
            IPointer? pointer = null;
            void Pressed(object? _, PointerPressedEventArgs e) => pointer = e.Pointer;
            surface.AddHandler(InputElement.PointerPressedEvent, Pressed, handledEventsToo: true);
            s.Window.MouseDown(s.At(surface, 30, 5), MouseButton.Left);
            pump();
            pointer!.Capture(null);
            pump();
            left = picker.Rgb;
            s.Window.MouseMove(s.At(surface, 120, 8));
            pump();
            check(picker.Rgb == left, $"Colour: {name}, a drag whose pointer was taken away is over ({left:X6} -> {picker.Rgb:X6})");
            s.Window.MouseUp(s.At(surface, 120, 8), MouseButton.Left);
            surface.RemoveHandler(InputElement.PointerPressedEvent, Pressed);
        }
    }

    // Esc on a drag in the Custom popover: closing it then keeps the accent that was accepted before the drag.
    private static void Accents(Action<bool, string> check, Action pump)
    {
        var worn = NotaThemeService.Accent;
        try
        {
            foreach (bool picked in new[] { false, true })
            {
                var settings = new Remembered();
                NotaThemeService.SetAccent(new AccentChoice("aqua"));
                var anchor = new Button { Content = "Custom" };
                using var s = new Stage(anchor, pump);
                var popover = new AccentPopover(settings);
                popover.Open(anchor);
                pump();
                var body = popover.Body;
                var picker = body.GetVisualDescendants().OfType<ColourPicker>().Single();
                var top = TopLevel.GetTopLevel(body)!;
                Point At(double x, double y) => picker.Children[0].TranslatePoint(new Point(x, y), top)!.Value;
                string Shown() => string.Join(" ", body.GetVisualDescendants().Select(v => v switch
                {
                    TextBox t => t.Text, TextBlock t => t.Text, Border { Background: ISolidColorBrush b } => $"{b.Color}", _ => null,
                }).Where(t => t is not null));
                if (picked) { top.MouseDown(At(150, 40), MouseButton.Left); top.MouseUp(At(150, 40), MouseButton.Left); pump(); }
                var (was, shown) = (NotaThemeService.Accent, Shown());
                top.MouseDown(At(90, 20), MouseButton.Left);
                top.MouseMove(At(190, 30), RawInputModifiers.LeftMouseButton);
                pump();
                bool moved = NotaThemeService.Accent != was;
                // Here the popover is a layer of the window and its keys never reach one. On a desktop it is a window itself.
                foreach (var key in new[] { InputElement.KeyDownEvent, InputElement.KeyUpEvent })
                    top.RaiseEvent(new KeyEventArgs { RoutedEvent = key, Key = Key.Escape, PhysicalKey = PhysicalKey.Escape });
                bool open = popover.IsOpen;
                if (open) top.MouseUp(At(190, 30), MouseButton.Left);
                pump();
                string who = picked ? "a colour picked before" : "a preset";
                check(moved && open && NotaThemeService.Accent == was && Shown() == shown, $"Accent: Esc on a drag goes back to {who} ({moved}, open {open}, {was} -> {NotaThemeService.Accent}; {shown} -> {Shown()})");
                popover.Close();
                pump();
                check(NotaThemeService.Accent == was && settings.Saves == (picked ? 1 : 0), $"Accent: and closing keeps it ({NotaThemeService.Accent}, {settings.Saves} saved)");
            }
        }
        finally { NotaThemeService.SetAccent(worn); pump(); }
    }

    private sealed class Remembered : ISettingsService
    {
        public int Saves;
        public Settings Current { get; } = new() { CustomAccent = "#3366CC" };
        public event Action? Changed { add { } remove { } }
        public void Save() => Saves++;
        public string ResolvedSamplesFolder() => "";
        public string ResolvedProjectsFolder() => "";
        public string PresetsFolder() => "";
    }

    // A section that is switched off and on again across a theme change has the colours of a fresh one.
    private static void Sleeping(Action<bool, string> check, Action pump)
    {
        static StackPanel Section()
        {
            var bound = new TextBlock { Text = "Bound" };
            bound.BindResource(TextBlock.ForegroundProperty, "Brush.TextPrimary");
            return new StackPanel
            {
                Children =
                {
                    new TextBlock { Text = "Text", Foreground = NotaPalette.TextSecondary }, bound,
                    new Border { Width = 20, Height = 8, Background = NotaPalette.Accent, BorderBrush = NotaPalette.BorderBrass, BorderThickness = new Thickness(1) },
                    new Knob(0.4), new ToggleSwitch(true), new Glyph(GlyphKind.Search, 12) { Foreground = NotaPalette.TextTertiary },
                },
            };
        }
        static string Look(Control c) => string.Join(" ", c.GetVisualDescendants().Select(v => v switch
        {
            TextBlock t => $"{(t.Foreground as ISolidColorBrush)?.Color}",
            Border b => $"{(b.Background as ISolidColorBrush)?.Color}/{(b.BorderBrush as ISolidColorBrush)?.Color}",
            Glyph g => $"{(g.Foreground as ISolidColorBrush)?.Color}",
            Knob k => $"knob {k.Value} {k.IsDim}",
            SwitchTrack w => $"switch {w.IsOn} {w.IsDim}",
            _ => "",
        }).Where(t => t.Length > 0));

        Wear("studio-dark");
        var section = Section();
        using var s = new Stage(section, pump);
        string fresh = Look(section);
        Inactive.Set(section, true);
        Inactive.Set(section, true);
        string asleep = Look(section);
        Wear("ember-paper");
        pump();
        Inactive.Set(section, false);
        pump();
        using (var other = new Stage(Section(), pump))
            check(Look(section) == Look((Control)((Panel)other.Window.Content!).Children[0]), $"Section: woken in another theme it looks like a new one there ({Look(section)})");
        Wear("studio-dark");
        pump();
        check(asleep != fresh && Look(section) == fresh, $"Section: and back in the first theme as it was ({fresh} -> {Look(section)})");
        check(section.IsHitTestVisible, "Section: and takes the pointer again");
    }
}
