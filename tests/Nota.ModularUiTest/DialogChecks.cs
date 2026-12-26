// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Reflection;
using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Nota.App;

/// <summary>--dialogs: a small window or a menu does what was picked once, by pointer or by key, gives the keyboard
/// back to where it was, and leaves nothing behind.</summary>
internal static class DialogChecks
{
    internal static void Run(Action<bool, string> check, Action pump)
    {
        Confirming(check, pump);
        Asking(check, pump);
        Working(check, pump);
        Menus(check, pump);
        TextMenus(check, pump);
        Titled(check, pump);
        Released(check, pump);
    }

    // A title stands in the middle of the whole window, clear of the system's buttons.
    private static void Titled(Action<bool, string> check, Action pump)
    {
        foreach (var (wide, from, to) in new[] { (60.0, 270.0, 330.0), (300, 120, 420), (900, 78, 420) })
        {
            var title = new Border { MinWidth = Math.Min(wide, 342), MaxWidth = 342 };
            var window = new Window { Width = 600, Height = 60, Content = new TitleCenterPanel { LeftInset = 78, RightInset = 180, Children = { title } } };
            window.Show();
            pump();
            check(Math.Abs(title.Bounds.X - from) <= 1 && Math.Abs(title.Bounds.Right - to) <= 1, $"Title: {wide} wide it is in the middle, clear of the buttons ({title.Bounds.X}-{title.Bounds.Right}, {from}-{to})");
            window.Close();
            pump();
        }
    }

    // The window under a dialog, with the keyboard in one of its fields.
    private sealed class Under : IDisposable
    {
        public readonly TextBox Field = new() { Width = 100, Classes = { "field" } };
        public readonly Window Window;
        public readonly List<Key> Keys = [];
        private readonly Action _pump;

        public Under(Action pump)
        {
            _pump = pump;
            Window = new Window { Width = 500, Height = 400, Content = new StackPanel { Children = { new TextBox { Classes = { "field" } }, Field } } };
            Window.KeyDown += (_, e) => Keys.Add(e.Key);
            Window.Show();
            Field.Focus();
            pump();
        }

        public bool HasKeyboard => ReferenceEquals(Window.FocusManager?.GetFocusedElement(), Field) && Window.IsEnabled;
        public void Dispose() { Window.Close(); _pump(); }
    }

    private static void Settle(Action pump, Func<bool>? until = null)
    {
        for (int i = 0; i < 300 && (until is null ? i < 5 : !until()); i++) { pump(); Thread.Sleep(5); }
        pump();
    }

    private static void Click(Window window, Control control, Action pump)
    {
        var at = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
        window.MouseMove(at);
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        pump();
    }

    private static void Tap(Window window, PhysicalKey key, Action pump)
    {
        window.KeyPressQwerty(key, RawInputModifiers.None);
        if (window.IsVisible) window.KeyReleaseQwerty(key, RawInputModifiers.None);
        pump();
    }

    // The window's own close button, which no code asked for.
    private static void CloseButton(Window window, Action pump)
    {
        var platform = typeof(TopLevel).GetProperty("PlatformImpl", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!.GetValue(window)!;
        var closing = platform.GetType().GetProperty("Closing")!.GetValue(platform) as Func<WindowCloseReason, bool>;
        if (closing?.Invoke(WindowCloseReason.WindowClosing) != true)
            (platform.GetType().GetProperty("Closed")!.GetValue(platform) as Action)?.Invoke();
        pump();
    }

    private static Button[] Buttons(Window window) => window.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible && b.Content is string).ToArray();

    private static void Confirming(Action<bool, string> check, Action pump)
    {
        foreach (var (name, act, want) in new (string, Action<Window>, bool)[]
        {
            ("a click on the first button", w => Click(w, Buttons(w).Last(), pump), true),
            ("a click on the other one", w => Click(w, Buttons(w).First(), pump), false),
            ("the window's close button", w => CloseButton(w, pump), false),
        })
        {
            using var under = new Under(pump);
            var dialog = new ConfirmWindow("Delete", "Delete this?", "Delete", "Cancel");
            int clicks = 0, closed = 0;
            dialog.Closed += (_, _) => closed++;
            var answer = dialog.ShowDialog<bool>(under.Window);
            Settle(pump);
            foreach (var b in Buttons(dialog)) b.Click += (_, _) => clicks++;
            act(dialog);
            Settle(pump, () => answer.IsCompleted);
            check(answer is { IsCompleted: true } && answer.Result == want && closed == 1 && clicks <= 1, $"Confirm: {name} answers {want} once ({(answer.IsCompleted ? answer.Result : null)}, closed {closed}, {clicks} clicks)");
            check(under.HasKeyboard && under.Keys.Count == 0, $"  and the field under it has the keyboard again ({under.HasKeyboard}, {under.Keys.Count} keys)");
        }
    }

    private static void Asking(Action<bool, string> check, Action pump)
    {
        foreach (var (name, act, want) in new (string, Action<Window>, string?)[]
        {
            ("Return in the field", w => { w.GetVisualDescendants().OfType<TextBox>().Single().Focus(); pump(); Tap(w, PhysicalKey.Enter, pump); }, "Lead"),
            ("Esc in the field", w => { w.GetVisualDescendants().OfType<TextBox>().Single().Focus(); pump(); Tap(w, PhysicalKey.Escape, pump); }, null),
            ("a click on OK", w => Click(w, Buttons(w).Last(), pump), "Lead"),
            ("a click on Cancel", w => Click(w, Buttons(w).First(), pump), null),
        })
        {
            using var under = new Under(pump);
            var dialog = new TextPromptWindow("Name", "Name", " Lead ");
            int closed = 0;
            dialog.Closed += (_, _) => closed++;
            var answer = dialog.ShowDialog<string?>(under.Window);
            Settle(pump);
            act(dialog);
            Settle(pump, () => answer.IsCompleted);
            check(answer.IsCompleted && answer.Result == want && closed == 1, $"Prompt: {name} answers {want ?? "nothing"} once ({(answer.IsCompleted ? answer.Result ?? "nothing" : "open")}, closed {closed})");
            check(under.HasKeyboard && under.Keys.Count == 0, $"  and the field under it has the keyboard again ({under.HasKeyboard}, {under.Keys.Count} keys)");
        }
    }

    // Work that takes the engine over keeps its window up until it is done.
    private static void Working(Action<bool, string> check, Action pump)
    {
        ProgressWindow? shown = null;
        using var watch = Window.WindowOpenedEvent.AddClassHandler<ProgressWindow>((w, _) => shown = w);
        {
            using var under = new Under(pump);
            var done = new TaskCompletionSource();
            var run = ProgressWindow.RunAsync(under.Window, "Export", "Exporting", _ => done.Task);
            Settle(pump, () => shown is not null);
            CloseButton(shown!, pump);
            check(shown!.IsVisible && !run.IsCompleted, $"Progress: the close button does not take the window away from running work ({shown.IsVisible})");
            done.SetResult();
            Settle(pump, () => run.IsCompleted);
            check(run.IsCompletedSuccessfully && !shown.IsVisible && under.HasKeyboard, $"  it goes when the work is done ({run.Status}, {shown.IsVisible}, {under.HasKeyboard})");
        }
        foreach (var (name, act) in new (string, Action<Window>)[] { ("Cancel", w => Click(w, Buttons(w).Single(), pump)), ("the close button", w => CloseButton(w, pump)) })
        {
            shown = null;
            using var under = new Under(pump);
            int cancelled = 0;
            var stopped = new TaskCompletionSource();
            var run = ProgressWindow.RunAsync(under.Window, "Stems", "Preparing", async (_, ct) =>
            {
                ct.Register(() => cancelled++);
                await stopped.Task;
                ct.ThrowIfCancellationRequested();
            });
            Settle(pump, () => shown is not null);
            act(shown!);
            check(cancelled == 1 && shown!.IsVisible, $"Progress: {name} cancels once, and the window waits for the work to stop ({cancelled}, {shown!.IsVisible})");
            stopped.SetResult();
            Settle(pump, () => run.IsCompleted);
            check(run is { IsCompletedSuccessfully: true, Result: false } && !shown!.IsVisible && under.HasKeyboard, $"  then it goes ({run.Status}, {under.HasKeyboard})");
        }
        {
            using var under = new Under(pump);
            var run = ProgressWindow.RunAsync(under.Window, "Export", "Exporting", _ => throw new IOException("full"));
            Settle(pump, () => run.IsCompleted);
            check(run.Exception?.InnerException is IOException && under.HasKeyboard, $"Progress: work that fails says so after the window is gone ({run.Exception?.InnerException?.Message}, {under.HasKeyboard})");
        }
    }

    // A menu's rows: the pick under the pointer, or the keyboard's, once.
    private static void Menus(Action<bool, string> check, Action pump)
    {
        var picks = new List<string>();
        MenuItem[] Items() =>
        [
            MenuKit.Item("Plain", GlyphKind.Copy, () => picks.Add("plain")),
            MenuKit.SwitchItem("Switch", null, false, () => picks.Add("switch")),
            MenuKit.Segments("Height", [("S", 1), ("M", 2), ("L", 3)], 2, (v, all) => picks.Add($"size {v}{(all ? " all" : "")}")),
            MenuKit.ColourGrid(3, v => picks.Add($"colour {v}")),
        ];
        void With(string name, string want, Action<Window, MenuItem[]> act)
        {
            picks.Clear();
            var items = Items();
            var menu = new Menu { Items = { new MenuItem { Header = "Menu" } } };
            var top = (MenuItem)menu.Items[0]!;
            foreach (var i in items) top.Items.Add(i);
            var window = new Window { Width = 500, Height = 500, Content = new StackPanel { Children = { menu } } };
            window.Show();
            Settle(pump);
            top.Open();
            Settle(pump);
            var popup = TopLevel.GetTopLevel(items[0]);
            act(window, items);
            Settle(pump);
            check(string.Join(", ", picks) == want, $"Menu: {name} ({(picks.Count == 0 ? "nothing" : string.Join(", ", picks))})");
            window.Close();
            pump();
        }
        void Point(TopLevel on, Control at, bool press)
        {
            var p = at.TranslatePoint(new Point(at.Bounds.Width / 2, at.Bounds.Height / 2), on)!.Value;
            on.MouseMove(p);
            pump();
            if (!press) return;
            on.MouseDown(p, MouseButton.Left);
            on.MouseUp(p, MouseButton.Left);
            pump();
        }
        TopLevel Top(Control c) => TopLevel.GetTopLevel(c)!;
        Control Text(Control c, string text) => c.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == text);
        void Key(Control c, PhysicalKey key) { Top(c).KeyPressQwerty(key, RawInputModifiers.None); pump(); }

        string? Gesture(object? of) => MenuGestureConverter.Instance.Convert(of, typeof(string), null, System.Globalization.CultureInfo.InvariantCulture)?.ToString();
        check(Gesture(new KeyGesture(Avalonia.Input.Key.D, KeyModifiers.Control)) is { Length: > 1 } keys && keys.Contains('D') && string.IsNullOrEmpty(Gesture(null)), "Menu: a shortcut is written beside its item, and none beside one without");
        With("a click runs an item once", "plain", (_, i) => Point(Top(i[0]), i[0], true));
        With("Return runs it once", "plain", (_, i) => { i[0].Focus(); i[0].IsSelected = true; pump(); Key(i[0], PhysicalKey.Enter); });
        With("a click turns a switch once", "switch", (_, i) => Point(Top(i[1]), i[1], true));
        With("a click picks a key of a row once", "size 3", (_, i) => Point(Top(i[2]), Text(i[2], "L"), true));
        With("the arrows and Return pick one once", "size 3", (_, i) => { i[2].Focus(); i[2].IsSelected = true; pump(); Key(i[2], PhysicalKey.ArrowRight); Key(i[2], PhysicalKey.Enter); });
        With("a click on a row's label picks nothing, though the pointer passed a key", "", (_, i) =>
        {
            Point(Top(i[2]), Text(i[2], "S"), false);
            Point(Top(i[2]), Text(i[2], "Height"), true);
        });
        With("a click straight onto a row's label picks nothing", "", (_, i) => Point(Top(i[2]), Text(i[2], "Height"), true));
        With("a key under the pointer shows it", "size 3", (_, i) =>
        {
            Point(Top(i[2]), Text(i[2], "L"), false);
            Key(i[2], PhysicalKey.Enter);
        });
        With("a click picks a colour once", "colour 9", (_, i) => Point(Top(i[3]), i[3].GetVisualDescendants().OfType<Border>().Where(b => b is { Width: 16, Height: 16 }).ElementAt(3), true));
        With("the arrows and Return pick a colour once", "colour 6", (_, i) => { i[3].Focus(); i[3].IsSelected = true; pump(); Key(i[3], PhysicalKey.ArrowRight); Key(i[3], PhysicalKey.Enter); });
    }

    // The Cut / Copy / Paste menu of another language: one for a box, however often it is loaded.
    private static void TextMenus(Action<bool, string> check, Action pump)
    {
        var loaded = typeof(TextBoxMenu).GetMethod("OnLoaded", BindingFlags.Static | BindingFlags.NonPublic)!;
        var box = new TextBox { Text = "abc", Classes = { "field" } };
        var window = new Window { Width = 200, Height = 100, Content = box };
        window.Show();
        pump();
        void Load() => loaded.Invoke(null, [box, new Avalonia.Interactivity.RoutedEventArgs()]);
        Load();
        var first = box.ContextFlyout as MenuFlyout;
        Load();
        check(first is { Items.Count: 3 } && ReferenceEquals(first, box.ContextFlyout), $"Text menu: a box keeps its own ({first?.Items.Count})");
        window.Close();
        pump();
    }

    private static void Released(Action<bool, string> check, Action pump)
    {
        foreach (var (name, make) in new (string, Func<Window>)[]
        {
            ("Confirm", () => new ConfirmWindow("Delete", "Delete this?", "Delete", "Cancel")),
            ("Prompt", () => new TextPromptWindow("Name", "Name", "Lead")),
            ("Progress", () => new ProgressWindow("Export", "Exporting")),
        })
        {
            using var under = new Under(pump);
            var gone = Once(under.Window, make, pump);
            for (int i = 0; i < 20 && gone.IsAlive; i++) { Settle(pump); GC.Collect(); GC.WaitForPendingFinalizers(); }
            check(!gone.IsAlive, $"{name}: a closed window is not kept ({gone.IsAlive})");
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference Once(Window owner, Func<Window> make, Action pump)
    {
        var window = make();
        _ = window.ShowDialog(owner);
        Settle(pump);
        window.Close();
        Settle(pump);
        return new(window);
    }
}
