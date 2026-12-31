// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Nota.UI;
using Nota.UI.Showcase;
using Page = Nota.UI.Showcase.Page;

int failures = 0;
void Check(bool ok, string label)
{
    if (!ok) failures++;
    Console.WriteLine($"  [{(ok ? "PASS" : "FAIL")}] {label}");
}

string? shots = args.FirstOrDefault();
var desktop = new ClassicDesktopStyleApplicationLifetime { ShutdownMode = ShutdownMode.OnExplicitShutdown };
AppBuilder.Configure<App>().UseSkia().UseHarfBuzz().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false })
    .WithNotaFonts().SetupWithLifetime(desktop);

// -- the library alone (FR-005, FR-012, FR-015) --
var library = typeof(NotaTheme).Assembly;
string[] Nota(System.Reflection.Assembly a) => a.GetReferencedAssemblies().Select(r => r.Name!).Where(n => n.StartsWith("Nota", StringComparison.Ordinal)).Order().ToArray();
Check(Nota(typeof(App).Assembly).All(n => n is "Nota.UI" or "Nota.UI.Core"), "the Showcase uses only the library");
Check(Nota(library).SequenceEqual(["Nota.UI.Core"]) && Nota(typeof(UiText).Assembly).Length == 0, "the library uses no other part of Nota");

// -- every public control has an example (FR-014) --
var controls = library.GetExportedTypes().Where(t => typeof(Control).IsAssignableFrom(t) && !t.IsAbstract).ToList();
var shown = Page.All.SelectMany(p => p.Controls).ToHashSet();
var missing = controls.Where(c => !shown.Contains(c)).Select(c => c.Name).ToList();
Check(controls.Count > 0 && missing.Count == 0, missing.Count == 0 ? $"every public control has a page ({controls.Count})" : "no example for: " + string.Join(", ", missing));
Check(controls.All(c => c.GetConstructor(Type.EmptyTypes) is not null), "every public control can be made from XAML");

var window = desktop.MainWindow!;   // as the app itself makes it
var view = (MainView)window.Content!;
window.Show();
void Settle() { Dispatcher.UIThread.RunJobs(); AvaloniaHeadlessPlatform.ForceRenderTimerTick(2); Dispatcher.UIThread.RunJobs(); }
void Shot(string name)
{
    if (shots is null) return;
    Directory.CreateDirectory(shots);
    using var frame = window.CaptureRenderedFrame();
    using var file = File.Create(Path.Combine(shots, name + ".png"));
    frame?.Save(file, new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
}

// -- every page in every theme --
foreach (var theme in NotaThemes.BuiltIn)
{
    App.Look.Theme = theme.Id;
    var empty = new List<string>();
    foreach (var page in Page.All)
    {
        view.Open(page);
        Settle();
        var examples = view.GetVisualDescendants().OfType<Example>().ToList();
        if (page.IsFamily && examples.Count == 0) empty.Add(page.Name);
        foreach (var type in page.Controls)
            if (!view.Scroller.GetVisualDescendants().Any(v => v.GetType() == type)) empty.Add($"{page.Name}: {type.Name}");
        if (view.Scroller.GetVisualDescendants().OfType<TextBlock>().Any(t => t is { IsEffectivelyVisible: true, Foreground: null })) empty.Add($"{page.Name}: text without a colour");
        if (shots is null) continue;
        // The picture shows the whole page, not only what fits the window.
        double height = window.Height;
        window.Height = height + Math.Max(0, view.Scroller.Extent.Height - view.Scroller.Viewport.Height);
        Settle();
        Shot($"{theme.Id}-{page.Name.ToLowerInvariant().Replace(' ', '-')}");
        window.Height = height;
        Settle();
    }
    Check(empty.Count == 0, empty.Count == 0 ? $"{theme.Name}: all {Page.All.Count} pages open" : $"{theme.Name}: {string.Join(", ", empty)}");
}

// -- the code on the pages works (US2) --
var broken = new List<string>();
int codes = 0, classes = 0;
foreach (var example in Page.All.SelectMany(p => p.Build()).OfType<Example>())
{
    if (example.InCSharp)
    {
        // The app is built from it, so it works; it must use nothing that is not public.
        classes++;
        if (!example.Code.StartsWith("internal sealed class", StringComparison.Ordinal) || !example.Code.EndsWith('}')) broken.Add($"{example.Title}: no class");
        continue;
    }
    codes++;
    try
    {
        AvaloniaRuntimeXamlLoader.Load($"""<Panel xmlns="https://github.com/avaloniaui" xmlns:nota="using:Nota.UI">{(example.Code.StartsWith("<ContextMenu") ? "<Panel.ContextMenu>" + example.Code + "</Panel.ContextMenu>" : example.Code)}</Panel>""", library);
    }
    catch (Exception e) { broken.Add($"{example.Title}: {e.Message}"); }
}
Check(codes > 0 && classes == 3 && broken.Count == 0, broken.Count == 0 ? $"the code of all {codes} examples loads, and {classes} show a class of the app" : "code that does not load: " + string.Join("; ", broken));
var known = Page.All.First(p => p.Name == "Colours").Build().SelectMany(c => c is Panel p ? p.Children : []).OfType<Button>().Count();
Check(known > 40, $"the Colours page has its swatches ({known})");

// -- the shell --
view.Open(Page.All.First(p => p.Name == "Colours"));
Settle();
view.Scroller.Offset = new Vector(0, 200);
Settle();
var before = view.Scroller.Content;
view.Theme.SelectedIndex = 1;
Settle();
Check(App.Look.Theme == NotaThemes.BuiltIn[1].Id && ReferenceEquals(before, view.Scroller.Content) && view.Scroller.Offset.Y == 200, "another theme keeps the page where it was");
var heading = view.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == "Colours" && t.FontSize > 14);
double plain = heading.FontSize;
view.TextSize.SelectedIndex = 3;
Settle();
Check(heading.FontSize == plain + 2 && ReferenceEquals(before, view.Scroller.Content), $"a larger text size applies at once ({plain} → {heading.FontSize})");
view.TextSize.SelectedIndex = 1;
view.Open(Page.All.First(p => p.Name == "Type"));
Settle();
string SizeOf(string sample)
{
    var text = view.Scroller.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == sample);
    var cells = ((Grid)text.Parent!).Children;
    var shown = ((TextBlock)cells[cells.IndexOf(text) - 1]).Text!;
    return shown.StartsWith(FormattableString.Invariant($"{text.FontSize:0.#} / ")) ? shown : $"{shown}, but it is {text.FontSize}";
}
var small = SizeOf("Lead vocal");
view.TextSize.SelectedIndex = 3;
Settle();
var large = SizeOf("Lead vocal");
Check(small != large && !(small + large).Contains("but"), $"the Type page names the size it shows ({small} → {large})");
view.TextSize.SelectedIndex = 1;

// Type in the field and click the first page found, as a user does.
view.Open(Page.Find("knobs")!);
view.GetVisualDescendants().OfType<SearchField>().First().Input.Focus();
window.KeyTextInput("fader");
Settle();
var foundRow = view.GetVisualDescendants().OfType<ListBoxItem>().First(i => i.Tag is Page);
var onRow = foundRow.TranslatePoint(new Point(60, foundRow.Bounds.Height / 2), window)!.Value;
window.MouseMove(onRow);
window.MouseDown(onRow, MouseButton.Left);
window.MouseUp(onRow, MouseButton.Left);
Settle();
Check(view.Current.Name == "Sliders and faders", $"the first click on a found page opens it ({view.Current.Name})");
view.Query = "togg";
Check(view.Listed.Contains("Switches and segments") && !view.Listed.Contains("Colours"), $"search lists matching pages ({string.Join(", ", view.Listed)})");
view.Query = "qqq";
Check(view.Listed.Count == 0 && view.NothingFound == "Nothing matches “qqq”", "a search without a match says so");
view.Query = "";
Check(view.Listed.Count == Page.All.Count, "an empty search lists every page");

view.Copy("Brush.Accent").GetAwaiter().GetResult();
Check(view.Message == "Copied Brush.Accent", $"a copied key is confirmed ({view.Message})");
var loose = new MainView();
var unsized = new List<string>();
foreach (double width in new double[] { 0, 1, 20, 40 })
{
    var tiny = new Window { Width = 400, Height = 400, Content = new Border { Width = width, Height = width, Child = new MainView() } };
    try { tiny.Show(); Settle(); tiny.Close(); }
    catch (Exception e) { unsized.Add($"{width}: {e.Message}"); }
}
Check(unsized.Count == 0, unsized.Count == 0 ? "a view without a size yet lays out, as when Android starts" : "without a size: " + string.Join("; ", unsized));
loose.Copy("Brush.Accent").GetAwaiter().GetResult();
Check(loose.Message == "Couldn’t copy Brush.Accent", $"without a clipboard it says that nothing was copied ({loose.Message})");

var drawn = new Tour.Drawn();
((Panel)view.Scroller.Content!).Children.Add(drawn);
Settle();
var old = drawn.Colour;
view.Theme.SelectedIndex = 0;
Settle();
Check(old is not null && old != drawn.Colour && drawn.Colour == NotaThemes.BuiltIn[0]["Accent"], $"a control that draws itself is drawn again in a new theme ({old} to {drawn.Colour})");
view.Open(Page.All.First(p => p.Name == "Buttons"));
window.Width = 340;
Settle();
Check(view.IsNarrow && !view.PagesOpen, "a narrow window has one column");
Shot("phone");
view.PagesOpen = true;
Settle();
Shot("phone-pages");
var wide = new List<string>();
view.PagesOpen = false;
foreach (var page in Page.All)
{
    view.Open(page);
    Settle();
    if (view.Scroller.Extent.Width > view.Scroller.Viewport.Width + .5) wide.Add(page.Name);
    // A cell of a table has its full width: the table scrolls sideways when the window is too narrow.
    foreach (var text in view.Scroller.GetVisualDescendants().OfType<TextBlock>())
        if (text.Parent is Grid && !string.IsNullOrEmpty(text.Text) && (text.Bounds.Width < 1 || text.TextLayout.Width > text.Bounds.Width + 1)) wide.Add($"{page.Name}: “{text.Text}” is cut off");
}
view.Open(Page.Find("overview")!);
Settle();
var cards = view.Scroller.GetVisualDescendants().OfType<Button>().Where(b => b.Parent is Panel { Parent: StackPanel } && b.Bounds.Height > 80).ToArray();
double row = cards[0].Bounds.Width + cards[1].Bounds.Width + 10;
Check(cards.All(c => c.Bounds.Width == cards[0].Bounds.Width) && cards[4].Bounds.Height == cards[5].Bounds.Height && cards[1].Bounds.X > 0 && Math.Abs(row - ((Control)cards[0].Parent!).Bounds.Width) < 1,
    $"on a phone two cards fill a row ({string.Join(", ", cards.Select(c => FormattableString.Invariant($"{c.Bounds.Width:0.##}")).Distinct())} of {((Control)cards[0].Parent!).Bounds.Width:0.##})");
var cut = cards.SelectMany(c => c.GetVisualDescendants().OfType<TextBlock>()).Where(t => t.TextLayout.Width > t.Bounds.Width + 1).Select(t => t.Text).ToArray();
Check(cut.Length == 0, cut.Length == 0 ? "no card cuts its text off" : "cards cut off: " + string.Join(", ", cut));
Shot("phone-overview");
Check(wide.Count == 0, wide.Count == 0 ? "nothing is wider than a phone" : "wider than a phone: " + string.Join(", ", wide));
window.Width = 1180;
Settle();
Check(!view.IsNarrow && view.PagesOpen, "a wide window has the page list again");

// -- a phone is turned (US5): what was at the top of the page stays there --
(window.Width, window.Height) = (390, 760);
view.Open(Page.Find("sliders-and-faders")!);
Settle();
string AtTop() => view.Scroller.GetVisualDescendants().OfType<Example>()
    .First(x => x.TranslatePoint(new Point(0, x.Bounds.Height), view.Scroller)!.Value.Y > 0).Title;
view.Scroller.Offset = new Vector(0, view.Scroller.Extent.Height * .55);
Settle();
string upright = AtTop();
(window.Width, window.Height) = (844, 390);
Settle();
string onItsSide = AtTop();
(window.Width, window.Height) = (390, 760);
Settle();
Check(upright == onItsSide && AtTop() == upright, $"a turned phone keeps the page's place ({upright}, {onItsSide}, {AtTop()})");
view.PagesOpen = true;
window.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(TopLevel.BackRequestedEvent));
Check(!view.PagesOpen, "the back button closes the page list");
(window.Width, window.Height) = (1180, 780);
Settle();

// -- the keyboard (FR-020) --
view.Open(Page.All.First(p => p.Name == "Switches and segments"));
Settle();
var pages = view.GetVisualDescendants().OfType<ListBox>().First();
var live = view.Scroller.GetVisualDescendants().OfType<Nota.UI.ToggleSwitch>().Where(s => s.Focusable).ToList();
bool flipped = live.Count == 3;
foreach (var s in live)
{
    bool was = s.IsOn;
    s.Focus(NavigationMethod.Tab);
    window.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None);
    flipped &= s.IsFocused && s.IsOn != was;
}
Check(flipped, $"the keyboard reaches and flips the live switches ({live.Count})");
((ListBoxItem)pages.SelectedItem!).Focus();
window.KeyPressQwerty(PhysicalKey.ArrowDown, RawInputModifiers.None);
Settle();
Check(view.Current.Name == "Fields", $"an arrow key opens the next page ({view.Current.Name})");

// -- the value controls as another app uses them (FR-008, FR-010) --
{
    var stage = new Window { Width = 400, Height = 300 };
    stage.Show();
    // A press somewhere else, so the next one is not the second click of a double-click.
    void Apart()
    {
        stage.MouseDown(new Point(2, 2), MouseButton.Left);
        stage.MouseUp(new Point(2, 2), MouseButton.Left);
    }
    void Drag(Control c, double dx, double dy)
    {
        Apart();
        var from = c.TranslatePoint(new Point(c.Bounds.Width / 2, c.Bounds.Height / 2), stage)!.Value;
        stage.MouseDown(from, MouseButton.Left);
        stage.MouseMove(from + new Vector(dx, dy));
        stage.MouseUp(from + new Vector(dx, dy), MouseButton.Left);
        Settle();
    }
    T Place<T>(T c) where T : Control { stage.Content = c; Settle(); return c; }

    var wrong = new List<string>();
    var kinds = controls.Where(t => typeof(ValueControl).IsAssignableFrom(t) || t == typeof(DragNumber)).ToList();
    foreach (var kind in kinds)
    {
        void Must(bool ok, string what) { if (!ok) wrong.Add($"{kind.Name} {what}"); }
        dynamic c = Activator.CreateInstance(kind)!;
        var control = (Control)c;
        control.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center;
        control.VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center;
        control.Width = 60;
        control.Height = 60;
        // The value comes before the range that allows it.
        bool ranged = kind.GetProperty("Maximum") is not null;
        double at = ranged ? 40 : 0.4, reset = ranged ? 25 : 0.25;
        c.Value = at;
        if (ranged) { c.Minimum = 10; c.Maximum = 60; }
        c.Default = reset;
        c.Label = "Depth";
        Must(Math.Abs((double)c.Value - at) < 1e-9, $"lost its value to its range ({c.Value})");
        var source = new Slider { Minimum = -100, Maximum = 100, Value = at };
        control.Bind(kind == typeof(DragNumber) ? DragNumber.ValueProperty : ValueControl.ValueProperty,
            new Avalonia.Data.Binding("Value") { Source = source, Mode = Avalonia.Data.BindingMode.TwoWay });
        Place(control);
        var heard = new List<string>();
        c.ChangeStarted += (EventHandler)((_, _) => heard.Add("start"));
        c.ChangeCompleted += (EventHandler)((_, _) => heard.Add("end"));
        c.ValueChanged += (Action<double>)(_ => heard.Add("value"));
        Drag(control, 0, -12);
        Must((double)c.Value > at, $"does not follow a drag ({at} → {c.Value}, {string.Join(' ', heard)})");
        Must(heard.Count >= 3 && heard[0] == "start" && heard[^1] == "end" && heard.Skip(1).SkipLast(1).All(h => h == "value"), "does not bracket a drag: " + string.Join(' ', heard));
        Must(Math.Abs(source.Value - (double)c.Value) < 1e-9, "does not write its binding");
        heard.Clear();
        source.Value = at;
        Must(Math.Abs((double)c.Value - at) < 1e-9 && heard.Count == 0, "does not follow its binding in silence");
        Must(Avalonia.Automation.AutomationProperties.GetName(control) == "Depth", "has no name for a screen reader");
        if (kind == typeof(DragNumber)) continue;   // its double-click types
        var middle = control.TranslatePoint(new Point(kind == typeof(PanBar) ? 8 : control.Bounds.Width / 2, control.Bounds.Height / 2), stage)!.Value;
        Apart();
        for (int i = 0; i < 2; i++) { stage.MouseDown(middle, MouseButton.Left); stage.MouseUp(middle, MouseButton.Left); }
        Settle();
        Must(Math.Abs((double)c.Value - reset) < 1e-9, $"does not go back to its default ({c.Value})");
    }
    Check(kinds.Count > 7 && wrong.Count == 0, wrong.Count == 0 ? $"{kinds.Count} value controls bind, follow a drag and go back to the default" : string.Join("; ", wrong));

    // With a finger, in a page that scrolls (US5): the value follows and the page stays.
    var scrolled = new List<string>();
    foreach (var kind in kinds.Append(typeof(RangeSliderTrack)).Append(typeof(ColourPicker)))
    {
        dynamic c = Activator.CreateInstance(kind)!;
        var control = (Control)c;
        control.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center;
        if (kind != typeof(ColourPicker)) { control.Width = 60; control.Height = 60; c.Label = "Depth"; }
        control.Margin = new Thickness(0, 340, 0, 600);
        var pageOf = Place(new ScrollViewer { Content = control });
        pageOf.Offset = new Vector(0, 300);
        Settle();
        int changes = 0;
        if (kind == typeof(RangeSliderTrack)) { c.High = 60; c.Maximum = 100; ((RangeSliderTrack)control).RangeChanged += (_, _) => changes++; }
        else if (kind == typeof(ColourPicker)) ((ColourPicker)control).PropertyChanged += (_, e) => { if (e.Property == ColourPicker.ColourProperty) changes++; };
        else { c.Value = 0.4; c.ValueChanged += (Action<double>)(_ => changes++); }
        Settle();
        var start = control.TranslatePoint(new Point(control.Bounds.Width / 2, 30), stage)!.Value;
        var finger = stage.TouchBegin(start);
        for (int i = 1; i <= 8; i++) { stage.TouchMove(finger, start + new Vector(i, -i * 6)); Settle(); }
        stage.TouchEnd(finger, start + new Vector(8, -48));
        Settle();
        if (changes < 2 || pageOf.Offset.Y != 300) scrolled.Add($"{kind.Name} ({changes} changes, page at {pageOf.Offset.Y:0})");
    }
    Check(scrolled.Count == 0, scrolled.Count == 0 ? "a finger turns a value without scrolling the page" : "a finger scrolls the page instead: " + string.Join("; ", scrolled));

    // From XAML, with the value line beside it, typed.
    var panel = (StackPanel)AvaloniaRuntimeXamlLoader.Load("""
        <StackPanel xmlns="https://github.com/avaloniaui" xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" xmlns:nota="using:Nota.UI">
          <nota:Knob Accent="True" Label="Tune" Value="12" Minimum="-24" Maximum="24" Default="0" StringFormat="0 st" Readout="Tune" />
          <TextBlock x:Name="Tune" />
        </StackPanel>
        """, library);
    Place(panel);
    var (knob, line) = ((Knob)panel.Children[0], (TextBlock)panel.Children[1]);
    Check(knob.Value == 12 && line.Text == "12 st", $"a knob from XAML keeps its value and writes it ({knob.Value}, {line.Text})");
    var centre = knob.TranslatePoint(new Point(18, 18), stage)!.Value;
    stage.MouseDown(centre, MouseButton.Left, RawInputModifiers.Alt);
    stage.MouseUp(centre, MouseButton.Left, RawInputModifiers.Alt);
    Settle();
    stage.KeyTextInput("-7");
    stage.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
    Settle();
    Check(Math.Abs(knob.Value + 7) < 0.01 && line.Text == "−7 st", $"Alt-click types a value ({knob.Value:0.###}, {line.Text})");
    double held = knob.Value;
    Apart();
    stage.MouseDown(centre, MouseButton.Left);
    stage.MouseMove(centre - new Vector(0, 30));
    bool moved = knob.Value != held && knob.Dragging;
    stage.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
    Check(moved && !knob.Dragging && knob.Value == held, "Esc puts a dragged value back");
    stage.MouseUp(centre, MouseButton.Left);

    var range = Place(new RangeSliderTrack { Low = 20, High = 100, Maximum = 127, Width = 200 });
    int moves = 0;
    range.RangeChanged += (_, _) => moves++;
    Drag(range, 15, 0);
    Check(moves > 0 && range.Low == 20 && range.High > 100, $"a range moves the nearer end ({range.Low}–{range.High:0})");

    var key = Place(new TrackMixKey { Kind = TrackMixKind.Solo });
    Drag(key, 0, 0);
    var strip = Place(new Segments { ItemsSource = ["LP", "HP"], SelectedIndex = 0 });
    var second = strip.GetVisualDescendants().OfType<TextBlock>().Last();
    Drag(second, 0, 0);
    Check(key.IsChecked && strip.SelectedIndex == 1, "a click turns a track button on and picks a segment");

    var modes = new System.Collections.ObjectModel.ObservableCollection<string> { "LP", "HP" };
    strip = Place(new Segments { ItemsSource = modes, SelectedIndex = 0 });
    string Words() => string.Join(' ', strip.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text));
    modes.Insert(1, "BP");
    Settle();
    string grown = Words();
    stage.Content = null;
    modes.RemoveAt(0);
    Place(strip);
    Check(grown == "LP BP HP" && Words() == "BP HP", $"segments follow their list, also one that changed while they were away ({grown}; {Words()})");

    void Twice(Control c, double x)
    {
        Apart();
        var at = c.TranslatePoint(new Point(x, c.Bounds.Height / 2), stage)!.Value;
        for (int i = 0; i < 2; i++) { stage.MouseDown(at, MouseButton.Left); stage.MouseUp(at, MouseButton.Left); }
        Settle();
    }
    void Type(string text)
    {
        stage.KeyTextInput(text);
        stage.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Settle();
    }

    range = Place(new RangeSliderTrack { Low = 20, High = 100, Maximum = 127, DefaultLow = 5, DefaultHigh = 120, Width = 200 });
    var bracket = new List<string>();
    range.ChangeStarted += (_, _) => bracket.Add("start");
    range.RangeChanged += (_, _) => bracket.Add("moved");
    range.ChangeCompleted += (_, _) => bracket.Add("end");
    Twice(range, 100 / 127.0 * 200);
    Check(range.Low == 20 && Math.Abs(range.High - 120) < 1e-9 && string.Join(' ', bracket).EndsWith("start moved end", StringComparison.Ordinal),
        $"a range without a label goes back to its default ({range.Low}–{range.High}, {string.Join(' ', bracket)})");

    var stuck = new List<string>();
    foreach (var kind in kinds.Where(t => t != typeof(DragNumber)))
    {
        var bare = (ValueControl)Activator.CreateInstance(kind)!;
        (bare.Width, bare.Height) = (60, 60);
        (bare.Value, bare.Default) = (0.75, 0.25);
        Place(bare);
        var order = new List<string>();
        bare.ChangeStarted += (_, _) => order.Add("start");
        bare.ValueChanged += _ => order.Add("value");
        bare.ChangeCompleted += (_, _) => order.Add("end");
        Twice(bare, kind == typeof(PanBar) ? 8 : 30);
        if (Math.Abs(bare.Value - 0.25) > 1e-9 || !string.Join(' ', order).EndsWith("start value end", StringComparison.Ordinal))
            stuck.Add($"{kind.Name} ({bare.Value}, {string.Join(' ', order)})");
    }
    Check(stuck.Count == 0, stuck.Count == 0 ? "a value control without a label goes back to its default" : "no reset without a label: " + string.Join("; ", stuck));

    var travel = new List<string>();
    foreach (Fader fader in new Fader[] { new VFader { Width = 30, Height = 114 }, new MiniFader { Width = 100 } })
    {
        (fader.Volume, fader.Minimum, fader.Maximum, fader.Value) = (true, 0.1, 1, 1);
        Place(fader);
        // Both have 100 px of travel: half of it is still above the lowest gain, all of it is not.
        bool tall = fader is VFader;
        Drag(fader, tall ? 0 : -50, tall ? 50 : 0);
        double half = fader.Value;
        Drag(fader, tall ? 0 : -45, tall ? 45 : 0);
        double low = fader.Value;
        Drag(fader, tall ? 0 : -20, tall ? 20 : 0);
        double middle = Math.Pow((1 + Math.Cbrt(0.1)) / 2, 3);
        if (Math.Abs(half - middle) > 1e-6 || low <= 0.1 || Math.Abs(fader.Value - 0.1) > 1e-9)
            travel.Add($"{fader.GetType().Name} ({half:0.###}, {low:0.###}, {fader.Value:0.###})");
    }
    Check(travel.Count == 0, travel.Count == 0 ? "a volume fader uses all of its travel, also from a gain above silence" : "travel lost: " + string.Join("; ", travel));

    var number = Place(new DragNumber { Label = "Depth", Value = 12, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center });
    double saved = double.NaN;
    number.ChangeStarted += (_, _) => saved = number.Value;
    Twice(number, number.Bounds.Width / 2);
    Type("12.25");
    double exact = number.Value;
    Check(saved == 12, $"a typed number still has its old value when the change starts ({saved})");
    number = Place(new DragNumber { Label = "Mix", Maximum = 1, Value = 0.2, StringFormat = "0 %", HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center });
    Twice(number, number.Bounds.Width / 2);
    Type("50.5");
    Check(exact == 12.25 && Math.Abs(number.Value - 0.505) < 1e-9, $"a typed number keeps a fraction that is not shown ({exact}, {number.Value})");

    var (first, next) = (new TextBlock(), new TextBlock());
    knob = new Knob { Accent = true, Label = "Tune", Value = 12, Minimum = -24, Maximum = 24, StringFormat = "0 st", Readout = first };
    Place(new StackPanel { Children = { knob, first, next } });
    knob.Readout = next;
    Settle();
    Twice(first, 5);
    Type("3");
    double untouched = knob.Value;
    Twice(next, 5);
    Type("-7");
    Check(untouched == 12 && Math.Abs(knob.Value + 7) < 0.01 && next.Text == "−7 st", $"a value line given later takes over the typing ({untouched}, {knob.Value:0.###}, {next.Text})");
    stage.Close();
}

// -- meters, the colour picker and menu rows as another app uses them (FR-008, FR-010) --
{
    var stage = new Window { Width = 400, Height = 300 };
    stage.Show();
    T Place<T>(T c) where T : Control { stage.Content = c; Settle(); return c; }
    void Click(Point at) { stage.MouseDown(at, MouseButton.Left); stage.MouseUp(at, MouseButton.Left); Settle(); }
    Color At(Control c, double x, double y)
    {
        Settle();
        using var frame = stage.CaptureRenderedFrame()!;
        using var pixels = frame.Lock();
        var p = c.TranslatePoint(new Point(x, y), stage)!.Value;
        int argb = System.Runtime.InteropServices.Marshal.ReadInt32(pixels.Address, (int)p.Y * pixels.RowBytes + (int)p.X * 4);
        return pixels.Format == Avalonia.Platform.PixelFormat.Rgba8888
            ? Color.FromRgb((byte)argb, (byte)(argb >> 8), (byte)(argb >> 16)) : Color.FromUInt32((uint)argb | 0xFF000000);
    }
    Color Brush(string key) => ((ISolidColorBrush)Application.Current!.FindResource(key)!).Color;

    var signal = new Slider { Minimum = 0, Maximum = 2, Value = 0.9 };
    var bar = new MeterBar { Height = 200, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left };
    bar.Bind(MeterBar.LeftProperty, new Avalonia.Data.Binding("Value") { Source = signal });
    Place(bar);
    // −60 to +6 dB up 200 px: 100 is −27 dB, 21 is −1 dB.
    var (safe, hot) = (At(bar, 1, 100), At(bar, 1, 25));
    Check(safe == Brush("Brush.MeterSafe") && hot == Brush("Brush.MeterHot") && Math.Abs(bar.Left - 0.9) < 1e-6 && bar.Right == 0,
        $"a bound meter shows its level in the theme's colours ({safe}, {hot})");
    signal.Value = 0;
    var held = Enumerable.Range(15, 12).Select(y => At(bar, 1, y)).ToHashSet();
    Click(bar.TranslatePoint(new Point(2, 100), stage)!.Value);
    var cleared = Enumerable.Range(15, 12).Select(y => At(bar, 1, y)).ToHashSet();
    Check(held.Count > 1 && cleared.Count == 1, $"silence leaves the peak mark until a click ({held.Count}, {cleared.Count})");

    var turned = new MeterBar { Horizontal = true };
    var (length, across) = (turned.MinWidth, turned.Height);
    turned.Horizontal = false;
    Check(length == 80 && across == turned.Width && double.IsNaN(turned.Height) && turned.MinWidth == 0, $"a meter lies down and stands up again ({length}, {across})");

    var gr = Place(new GrMeter { Height = 120, Reduction = 6, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left });
    var (above, below) = (At(gr, 3, 30), At(gr, 3, 90));
    gr.Reduction = double.NaN;
    Check(above == Brush("Brush.Accent") && below != above && At(gr, 3, 30) == below, $"gain reduction falls from the top ({above}, {below})");

    var picker = new ColourPicker { Colour = Color.Parse("#6A9FD8"), HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top };
    Place(picker);
    var heard = new List<string>();
    picker.ChangeStarted += (_, _) => heard.Add("start");
    picker.PropertyChanged += (_, e) => { if (e.Property == ColourPicker.ColourProperty) heard.Add("colour"); };
    picker.ChangeCompleted += (_, _) => heard.Add("end");
    var given = picker.Colour;
    Click(new Point(1, 131));   // the dark corner
    Check(given == Color.Parse("#6A9FD8") && picker.Colour.R < 8 && string.Join(' ', heard) == "start colour end", $"the colour picker tells what was picked ({picker.Colour}, {string.Join(' ', heard)})");
    picker.Colour = Colors.White;
    Check(picker.Colour == Colors.White && heard[^1] == "colour", "and shows the colour it is given");

    int chosen = -2;
    var palette = MenuParts.ColourGrid([Brushes.Red, Brushes.Lime, Brushes.Blue, Brushes.Gray], 2, 0, i => chosen = i);
    Place(new Menu { Items = { palette } });
    palette.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Right, Source = palette });
    palette.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
    Check(chosen == 2, $"a palette in a menu picks with the keyboard ({chosen})");
    // Five colours, two in a column: red lime / blue grey / gold. Down from gold there is nothing.
    var reached = new List<int>();
    foreach (Key[] keys in new Key[][] { [], [Key.Down], [Key.Right], [Key.Right, Key.Down], [Key.Right, Key.Down, Key.Up], [Key.Right, Key.Right], [Key.Right, Key.Right, Key.Down] })
    {
        var uneven = MenuParts.ColourGrid([Brushes.Red, Brushes.Lime, Brushes.Blue, Brushes.Gray, Brushes.Gold], 2, 0, reached.Add);
        Place(new Menu { Items = { uneven } });
        // Left from the first colour stays there and gives the row its cursor.
        foreach (var k in keys.Prepend(Key.Left)) uneven.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = k, Source = uneven });
        uneven.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
    }
    Check(reached.SequenceEqual([0, 1, 2, 3, 2, 4, 4]), $"a palette with a shorter last column keeps all its colours ({string.Join(' ', reached)})");
    bool refused = false;
    try { MenuParts.ColourGrid([Brushes.Red], 0, 0, _ => { }); } catch (ArgumentOutOfRangeException) { refused = true; }
    Check(refused, "a palette without rows is refused");
    var groups = new ContextMenu();
    MenuParts.AddGroups(groups.Items, [], [MenuParts.Item("Copy")], null, [MenuParts.Item("Delete")]);
    Check(groups.Items.Count == 3 && groups.Items[1] is Separator, "groups of a menu have one rule between them");

    var tone = new Tone();
    var graph = Place(new FilterProbe { Spectrum = new FilterSpectrum(tone) });
    // The graph reads on a timer, and timers run only in the loop.
    void Loop(int ms) { using var stop = new CancellationTokenSource(ms); Dispatcher.UIThread.MainLoop(stop.Token); }
    for (int i = 0; i < 20 && !graph.Spectrum!.Live; i++) Loop(50);
    var bands = graph.Spectrum!.Bands;
    int peak = Enumerable.Range(0, bands.Count).MaxBy(i => bands[i]);
    double at = 20 * Math.Pow(900, (peak + 0.5) / bands.Count);
    Check(graph.Spectrum.Live && at is > 900 and < 1120, $"a filter graph reads the spectrum of its source (peak at {at:0} Hz)");
    stage.Content = null;
    Settle();
    int reads = tone.Reads;
    Loop(100);
    Check(reads > 0 && tone.Reads == reads, "and stops when it leaves the screen");
    stage.Close();
}

// -- the theme as another app uses it (FR-027) --
var look = App.Look;
Color Worn(string key) => ((ISolidColorBrush)Application.Current!.FindResource(key)!).Color;
look.Theme = "studio-dark";
var own = Worn("Brush.Accent");
look.Accent = Color.Parse("#3D8BFF");
Check(look.AccentRefusal is null && Worn("Brush.Accent") != own, "an app's own accent is worn");
look.Accent = Color.Parse("#808080");
Check(look.AccentRefusal is not null, "an accent that cannot stand out is refused with a reason");
look.Accent = null;
Check(Worn("Brush.Accent") == own, "without an accent of its own the app has the theme's");
Check(!look.TryLoad("{ \"id\": \"mine\" }", out var problems) && problems.Count > 0 && look.Theme == "studio-dark",
    $"a theme file with mistakes is refused and named ({problems.FirstOrDefault()?.Message})");
using (var stream = library.GetManifestResourceStream("Nota.Themes.ember-paper.json")!)
{
    var file = new StreamReader(stream).ReadToEnd();
    Check(!look.TryLoad(file, out problems) && problems.Count == 1, "a theme file cannot take a built-in's id");
    bool worn = look.TryLoad(file.Replace("\"ember-paper\"", "\"my-paper\""), out problems);
    Check(worn && look.Theme == "my-paper" && Worn("Brush.Accent") == NotaThemes.BuiltIn.First(t => t.Id == "ember-paper")["Accent"],
        $"an app's own theme file is worn{(worn ? "" : ": " + problems[0].Message)}");
}
bool named = false;
try { look.Theme = "nope"; } catch (ArgumentException e) { named = e.Message.Contains("studio-light"); }
Check(named, "an unknown theme is an error that names the ones there are");

Console.WriteLine(failures == 0 ? "SHOWCASE OK" : $"SHOWCASE: {failures} FAILED");
return failures == 0 ? 0 : 1;

/// <summary>A tone of 1 kHz.</summary>
sealed class Tone : ISpectrumSource
{
    public int Reads { get; private set; }
    public bool CanRead => true;
    public double SampleRate => 48000;

    public int Read(float[] samples)
    {
        Reads++;
        for (int i = 0; i < samples.Length; i++) samples[i] = (float)Math.Sin(2 * Math.PI * 1000 * i / SampleRate);
        return samples.Length;
    }
}

/// <summary>A filter graph another app could write.</summary>
sealed class FilterProbe : FilterGraphBase
{
    protected override double CutoffHz => 1000;
    protected override double ResponseDb(double hz) => hz < 1000 ? 0 : -12;

    public override void Render(DrawingContext context)
    {
        DrawBack(context);
        DrawCurve(context, ResponseDb);
        DrawFront(context);
    }
}
