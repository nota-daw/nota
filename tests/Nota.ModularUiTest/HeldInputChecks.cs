// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Keys go to one place (#1247, 051): a focused text field keeps what is typed into it, and what a key
// or a gamepad button holds ends once when its window loses the keyboard.

using System.Reflection;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using AvaloniaEdit;
using Microsoft.Extensions.DependencyInjection;
using Nota.App;
using Nota.App.Input;
using Nota.Presentation;

using Nota.Application.Input;
using Nota.Engine;

internal static class HeldInputChecks
{
    private const BindingFlags Flags = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;

    /// <summary>Runs the cases and returns how many checks ran.</summary>
    internal static int Run(Action<bool, string> check, Action pump, string? shots = null)
    {
        int ran = 0;
        void Check(bool ok, string label) { ran++; check(ok, label); }
        var vm = App.Services.GetRequiredService<MainWindowViewModel>();
        var engine = vm.Engine;
        engine.Audio.Stop();
        var track = engine.Tracks.AddInstrument();
        track.SetArmed(true);
        engine.Session.SetLaunchQuantization(0);
        engine.Session.AddMidiClip(track, 0);
        engine.Session.SetNotes(track, 0, [new MidiNote(72, 0, 1, 0.8f)]);
        if (engine.Session.TryGetClipProps(track, 0, out var props)) engine.Session.SetClipProps(track, 0, props with { LaunchMode = (int)SessionLaunchMode.Gate });
        bool pad = vm.Settings.Current.GamepadEnabled;
        var window = new MainWindow { DataContext = vm, Width = 1280, Height = 900 };
        window.Show();
        pump();
        var other = new ModularWindow(window);
        other.Show();
        pump();
        window.Activate();
        pump();

        T Field<T>(string name) => (T)typeof(MainWindow).GetField(name, Flags)!.GetValue(window)!;
        object? Call(string name, params object[] a) => typeof(MainWindow).GetMethod(name, Flags)!.Invoke(window, a);
        string Sounding()
        {
            for (int block = 0; block < 4; block++) engine.RenderOffline(new float[1024], 512, 48000);
            track.ReadSoundingNotes(out ulong low, out ulong high);
            return string.Join(",", Enumerable.Range(0, 128).Where(p => ((p < 64 ? low >> p : high >> (p - 64)) & 1) != 0));
        }
        void Down(Window w, PhysicalKey key) { w.KeyPressQwerty(key, RawInputModifiers.None); pump(); }
        void Up(Window w, PhysicalKey key) { w.KeyReleaseQwerty(key, RawInputModifiers.None); pump(); }
        // The headless platform does not move activation between windows by itself.
        void Signal(Window w, string name) => ((Action?)w.PlatformImpl!.GetType().GetProperty(name)!.GetValue(w.PlatformImpl))?.Invoke();
        void Leave(Window from, Window? to = null)
        {
            Signal(from, "Deactivated");
            if (to is not null) Signal(to, "Activated");
            pump();
        }
        void Back(Window to) { Signal(to, "Activated"); pump(); }

        // ---- focus loss, in the main window and in one that sends its keys there
        Leave(other, window);
        foreach (var (from, to, name) in new (Window, Window, string)[] { (window, other, "the main window"), (other, window, "a floating window") })
        {
            Leave(to, from);
            Down(from, PhysicalKey.A);
            Down(from, PhysicalKey.D);
            Check(Sounding() == "60,64", $"{name}: two keys hold two notes ({Sounding()})");
            Leave(from);
            Check(Sounding() == "", $"{name}: going to another app ends them ({Sounding()})");
            Back(from);
            Down(from, PhysicalKey.A);
            Check(Sounding() == "60", $"{name}: back again, the first press plays ({Sounding()})");
            Up(from, PhysicalKey.D);
            Check(Sounding() == "60", $"{name}: a late release of another key ends nothing ({Sounding()})");
            Up(from, PhysicalKey.A);
            Check(Sounding() == "", $"{name}: its release ends it ({Sounding()})");

            Down(from, PhysicalKey.A);
            Leave(from, to);
            Check(Sounding() == "", $"{name}: going to another Nota window ends the note too ({Sounding()})");
            Down(to, PhysicalKey.A);
            Check(Sounding() == "", $"{name}: the key's auto-repeat there is not a new press ({Sounding()})");
            Up(to, PhysicalKey.A);
            Down(to, PhysicalKey.A);
            Check(Sounding() == "60", $"{name}: the next press there is ({Sounding()})");
            Up(to, PhysicalKey.A);
            Leave(to, from);
        }

        // ---- a floating window closed with a key down
        Leave(window, other);
        Down(other, PhysicalKey.A);
        other.Close();
        pump();
        Back(window);
        Check(Sounding() == "", $"closing the window ends its note ({Sounding()})");
        Down(window, PhysicalKey.A);
        Check(Sounding() == "60", $"and the key plays again ({Sounding()})");
        Up(window, PhysicalKey.A);

        // ---- one in the background closes by itself, as a device window does when its device goes
        var behind = new ModularWindow(window);
        behind.Show();
        pump();
        Leave(behind, window);
        Down(window, PhysicalKey.A);
        behind.Close();
        pump();
        Check(Sounding() == "60", $"a window that closes in the background ends nothing ({Sounding()})");
        Down(window, PhysicalKey.A);
        Up(window, PhysicalKey.A);
        Check(Sounding() == "", $"and the key still ends its note ({Sounding()})");

        // ---- a Gate clip held on the Session's launch key
        var views = typeof(MainWindow).GetNestedType("MainView", Flags)!;
        Call("SetView", Enum.Parse(views, "Session"));
        pump();
        var session = Field<SessionView>("_session");
        typeof(SessionView).GetField("_sel", Flags)!.SetValue(session, new SessionView.Selection(SessionView.SelKind.Slot, track.Id, 0));
        session.Focus();
        pump();
        int Playing() { Sounding(); return engine.Session.GetPlayingSlot(track); }
        Down(window, PhysicalKey.Enter);
        Check(Playing() == 0, $"the launch key plays a Gate clip ({Playing()})");
        Leave(window);
        if (shots is not null) { Playing(); session.Refresh(); pump(); Directory.CreateDirectory(shots); window.CaptureRenderedFrame()?.Save(Path.Combine(shots, "gate.png")); }
        Check(Playing() == -1, $"going to another app stops it ({Playing()})");
        Back(window);
        session.Focus();
        pump();
        Down(window, PhysicalKey.Enter);
        Check(Playing() == 0, $"back again, the first press launches ({Playing()})");
        Up(window, PhysicalKey.Enter);
        Check(Playing() == -1, $"and its release stops it ({Playing()})");
        engine.Transport.Stop();
        Call("SetView", Enum.Parse(views, "Arrangement"));
        window.FocusManager!.Focus(null);
        pump();

        // ---- a key held over a plug-in's own window
        int a = EditorKeyCodes.Of("A");
        void Plugin(bool down) { PluginHost.PushEditorKey(a, down); Field<EditorKeys>("_editorKeys").Drain(); }
        Leave(window);
        Plugin(true);
        Check(Sounding() == "60", $"a key over a plug-in window plays ({Sounding()})");
        Back(window);
        Check(Sounding() == "", $"coming back to Nota ends it ({Sounding()})");
        Plugin(true);
        Check(Sounding() == "60", $"and the next press plays ({Sounding()})");
        Plugin(false);
        Check(Sounding() == "", $"until it is let go ({Sounding()})");
        Leave(window);
        PluginHost.PushEditorKey(a, true);   // not read yet when Nota comes back
        Back(window);
        Field<EditorKeys>("_editorKeys").Drain();
        Check(Sounding() == "", $"a press still queued when Nota comes back does not stay on ({Sounding()})");
        bool floating = vm.Settings.Current.MixerFloating;
        window.ShowMixer();
        window.SetMixerFloating(true);
        pump();
        var mixer = Field<MixerWindow>("_mixerWindow");
        Leave(window);
        Plugin(true);
        string over = Sounding();
        Back(mixer);
        Check(over == "60" && Sounding() == "", $"coming back to the floating Mixer ends it too ({over}, {Sounding()})");
        Plugin(false);
        window.SetMixerFloating(floating);
        pump();
        Back(window);

        // ---- a gamepad button
        void Pad(bool down) => Call("HandleGamepadEdge", new GamepadButtonEdge(down, 1, 0));
        vm.Settings.Current.GamepadEnabled = true;
        Pad(true);
        Check(Sounding() == "60", $"a gamepad button plays ({Sounding()})");
        Leave(window);
        Check(Sounding() == "", $"focus loss ends it ({Sounding()})");
        Back(window);
        Pad(true);
        vm.Settings.Current.GamepadEnabled = false;
        Call("OnGamepadTick", 0.0);
        Check(Sounding() == "", $"switching the gamepad off ends it ({Sounding()})");
        // ... and a clip on a learned button
        vm.Settings.Current.GamepadEnabled = true;
        var learn = Field<MidiLearnService>("_learn");
        learn.SelectForLearn(new MidiBinding(MidiTarget.SessionSlotLaunch(track.Id, 0), "Clip 1"));
        void Learned(bool down) => Call("HandleGamepadEdge", new GamepadButtonEdge(down, 3, 0));
        Learned(true); Learned(false);
        Learned(true);
        int gate = Playing();
        vm.Settings.Current.GamepadEnabled = false;
        Call("OnGamepadTick", 0.0);
        Check(gate == 0 && Playing() == -1, $"and stops the Gate clip its learned button holds ({gate}, {Playing()})");
        learn.Clear();
        engine.Transport.Stop();
        vm.Settings.Current.GamepadEnabled = pad;

        // ---- Space on a switch: its own when Tab reached it, Play when it was only clicked
        var flip = new Nota.App.ToggleSwitch(false);
        flip.TakeKeyboard();
        var body = window.GetVisualDescendants().OfType<Grid>().First(g => g.Name == "BodyGrid");
        body.Children.Add(flip);
        pump();
        foreach (var how in new[] { NavigationMethod.Tab, NavigationMethod.Pointer })
        {
            window.FocusManager!.Focus(null);
            flip.IsOn = false;
            flip.Focus(how);
            Down(window, PhysicalKey.Space);
            Up(window, PhysicalKey.Space);
            Sounding();
            bool plays = engine.Transport.IsPlaying;
            Check(flip.IsFocused && flip.IsOn == !plays && plays == (how == NavigationMethod.Pointer), $"Space on a switch focused by {how}: on {flip.IsOn}, playing {plays}");
            engine.Transport.Stop();
            Sounding();
        }
        body.Children.Remove(flip);
        pump();

        Text(Check, pump, window);
        window.Close();
        return ran;
    }

    // Each kind of text control, in the main window and in a floating one. Bare keys can be bound to commands.
    private static void Text(Action<bool, string> check, Action pump, MainWindow main)
    {
        var floating = new ModularWindow(main);
        floating.Show();
        pump();
        Keys.Bindings.Set("grid.narrower", KeySlot.Primary, Shortcut.None("G"));
        Keys.Bindings.Set("view.palette", KeySlot.Alternative, Shortcut.None("J"));
        var host = main.GetVisualDescendants().OfType<Grid>().First(g => g.Name == "BodyGrid");
        try
        {
            foreach (var window in new Window[] { main, floating })
                foreach (var make in new Func<Control>[] { () => new TextBox { Text = "one" }, () => new NumericUpDown { Value = 1 }, () => new TextEditor { Text = "one", Width = 200, Height = 40 } })
                {
                    var field = make();
                    if (window is ModularWindow m) m.Host.Content = field; else host.Children.Add(field);
                    pump();
                    Control target = field switch { NumericUpDown => field.GetVisualDescendants().OfType<TextBox>().First(), TextEditor t => t.TextArea, _ => field };
                    target.Focus();
                    pump();
                    var taken = new List<PhysicalKey>();
                    bool handled = false;
                    void Seen(object? s, KeyEventArgs e) => handled = e.Handled;
                    window.AddHandler(InputElement.KeyDownEvent, Seen, RoutingStrategies.Bubble, handledEventsToo: true);
                    foreach (var key in new[] { PhysicalKey.A, PhysicalKey.G, PhysicalKey.J, PhysicalKey.M, PhysicalKey.Space })
                    {
                        handled = false;
                        window.KeyPressQwerty(key, RawInputModifiers.None);
                        window.KeyReleaseQwerty(key, RawInputModifiers.None);
                        pump();
                        if (handled) taken.Add(key);
                    }
                    window.RemoveHandler(InputElement.KeyDownEvent, Seen);
                    check(target.IsFocused && taken.Count == 0,
                        $"{field.GetType().Name} in {window.GetType().Name} keeps its letters (taken: {string.Join(" ", taken)}, focused {target.IsFocused})");
                    if (window is ModularWindow f) f.Host.Content = null; else host.Children.Remove(field);
                    pump();
                }
        }
        finally
        {
            Keys.Bindings.Reset("grid.narrower");
            Keys.Bindings.Reset("view.palette");
            floating.Close();
        }
    }
}
