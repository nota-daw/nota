// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The on-screen controller's pads, wheels, sustain and Perform tab (specs/151 US5). Runs after
// OnScreenControllerPartsChecks, with the panel docked.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.VisualTree;
using Nota.App;
using Nota.App.OnScreenController;
using Nota.Engine;
using Nota.Presentation;
using Nota.Presentation.OnScreenController;
using Track = Nota.Engine.Track;

internal sealed class OnScreenControllerPlayChecks(Action<bool, string> check, Action pump, MainWindow window, ControllerDock dock, MainWindowViewModel vm,
    Track lead, Track other, Track audio, string? shots)
{
    private ControllerView View => dock.View;
    private ControllerSession Session => dock.View.Session;
    private TopLevel Top => TopLevel.GetTopLevel(View)!;

    public void Run()
    {
        dock.SetFloating(true);
        Tick();
        var own = dock.Window!;
        Size(own, 1400, 390);
        Pads();
        Wheels();
        Sustain();
        Perform(own);
        Interrupted();
        Keyboard();
        dock.SetFloating(false);
        pump();
    }

    private void Tick(int times = 9)
    {
        for (int block = 0; block < 4; block++) vm.Engine.RenderOffline(new float[1024], 512, 48000);
        for (int i = 0; i < times; i++) View.Tick();
        pump();
    }

    private void Select(Track track)
    {
        window.FindControl<ArrangementView>("Timeline")!.SelectTrackFromOutside(track.Id);
        Tick();
    }

    private void Size(Window own, double w, double h)
    {
        own.Width = w;
        own.Height = h + (own.Height - View.Bounds.Height);
        Tick();
        own.Height += h - View.Bounds.Height;
        Tick();
    }

    private T Named<T>(string name) where T : Control =>
        View.GetVisualDescendants().OfType<T>().First(c => c.IsEffectivelyVisible && AutomationProperties.GetName(c) == name);

    private Point Middle(Control c) => c.TranslatePoint(new Point(c.Bounds.Width / 2, c.Bounds.Height / 2), Top)!.Value;

    private void Shot(string name)
    {
        pump();
        if (shots is not null) Top.CaptureRenderedFrame()?.Save(Path.Combine(shots, name + ".png"));
    }

    private static string Held(Track t)
    {
        t.ReadSoundingNotes(out ulong low, out ulong high);
        return string.Join(",", Enumerable.Range(0, 128).Where(p => ((p < 64 ? low >> p : high >> (p - 64)) & 1) != 0));
    }

    private double Heard(Track t, int controller) => vm.Engine.Midi.GetDeliveredController(t.Id, controller) is var v && float.IsNaN(v) ? 0 : Math.Round(v, 2);

    private void Pads()
    {
        var drums = vm.Engine.Tracks.AddInstrument(InstrumentKind.DrumRack);
        foreach (var (note, name) in new[] { (36, "Kick"), (38, "Snare"), (42, "Closed hat") })
        {
            int chain = drums.Rack.AddChain((int)InstrumentKind.Synth);
            drums.Rack.SetChainTriggerNote(chain, note);
            drums.Rack.SetChainName(chain, name);
        }
        Select(drums);
        var pads = View.Pads;
        var keys = pads.Keys.Keys;
        check(keys.Count == 16 && keys[0] is { Label: "Kick", Kind: SurfaceKeyKind.Pad, Area.X: 0 } low && Math.Abs(low.Area.Bottom - pads.Bounds.Height) < 0.5
              && keys[2].Label == "Snare" && keys[6].Label == "Closed hat" && keys[1].Kind == SurfaceKeyKind.EmptyPad,
            $"D1 The pads have the kit's names, the lowest at the bottom left ({string.Join(", ", keys.Take(7).Select(k => k.Label))})");
        Point At(int pad) => pads.TranslatePoint(new Point(keys[pad].Area.X + keys[pad].Area.Width / 2, keys[pad].Area.Y + keys[pad].Area.Height / 2), Top)!.Value;
        Top.MouseDown(At(0), MouseButton.Left);
        Tick(1);
        check(Held(drums) == "36", $"D2 A pressed pad plays its sound ({Held(drums)})");
        Shot("pads-pressed");
        Top.MouseMove(At(2));
        Tick(1);
        check(Held(drums) == "38", $"D2 Sliding plays the next ({Held(drums)})");
        drums.Rack.SetChainName(1, "Rim");
        Tick();
        check(Held(drums) == "38" && pads.Keys.Keys[2].Label == "Rim", $"D2 A new name does not cut a held pad ({Held(drums)}, {pads.Keys.Keys[2].Label})");
        Top.MouseUp(At(2), MouseButton.Left);
        Tick(1);
        check(Held(drums) == "", $"D2 Letting go ends it ({Held(drums)})");
        drums.Rack.SetChainName(0, "Boom");
        Tick();
        check(pads.Keys.Keys[0].Label == "Boom", $"D3 A renamed sound renames its pad ({pads.Keys.Keys[0].Label})");
        Select(lead);
        check(pads.Keys.Keys[0] is { Label: "C2", Kind: SurfaceKeyKind.Pad }, $"D3 On another instrument the pads have their notes ({pads.Keys.Keys[0].Label})");
    }

    private void Wheels()
    {
        const int bend = PlayExpression.PitchWheel, mod = PlayExpression.Modulation;
        void Drag(string name, double by, Action held)
        {
            var from = Middle(Named<PerformWheel>(name));
            Top.MouseDown(from, MouseButton.Left);
            for (int i = 1; i <= 4; i++) Top.MouseMove(from + new Point(0, by * i / 4));
            Tick(1);
            held();
            Top.MouseUp(from + new Point(0, by), MouseButton.Left);
            Tick(1);
        }

        double pitched = 0, modulated = 0;
        Drag("Pitch wheel", -40, () => { pitched = Heard(lead, bend); Shot("pitch-held"); });
        check(pitched > 0.1 && Heard(lead, bend) == 0 && Named<PerformWheel>("Pitch wheel").Norm == 0.5, $"D4 The pitch wheel bends and springs back ({pitched} → {Heard(lead, bend)})");
        // The tip of the wheel that was just used may still be open: it must not lie over the other one.
        ToolTip.SetIsOpen(Named<PerformWheel>("Pitch wheel"), true);
        for (int i = 0; i < 8; i++) { Thread.Sleep(30); pump(); }   // it is there once it is drawn
        check(ToolTip.GetIsOpen(Named<PerformWheel>("Pitch wheel")) && Top.InputHitTest(Middle(Named<PerformWheel>("Mod wheel"))) is PerformWheel, "D4 The open tip of the pitch wheel leaves the mod wheel free");
        Drag("Mod wheel", -40, () => modulated = Heard(lead, mod));
        check(modulated > 0.1 && Heard(lead, mod) == modulated, $"D4 The mod wheel stays where it is left ({modulated} → {Heard(lead, mod)})");
        Select(other);
        check(Named<PerformWheel>("Mod wheel").Norm == 0 && Heard(other, mod) == 0, $"D4 Another track has its own ({Named<PerformWheel>("Mod wheel").Norm:0.00})");
        Select(lead);
        check(Math.Abs(Named<PerformWheel>("Mod wheel").Norm - modulated) < 0.01 && Heard(lead, mod) == modulated, "D4 And the first one is as it was left");

        // The track changes while the wheel is held.
        var at = Middle(Named<PerformWheel>("Pitch wheel"));
        Top.MouseDown(at, MouseButton.Left);
        Top.MouseMove(at - new Point(0, 40));
        Tick(1);
        double before = Heard(lead, bend);
        Select(other);
        check(before > 0.1 && Heard(lead, bend) == 0, $"D5 Leaving a track centres its pitch wheel ({before} → {Heard(lead, bend)})");
        Top.MouseMove(at - new Point(0, 60));
        Tick(1);
        check(Heard(other, bend) == 0, $"D5 Moving on, the hand does not bend the next one ({Heard(other, bend)})");
        Top.MouseUp(at - new Point(0, 60), MouseButton.Left);
        Tick(1);
        check(Heard(other, bend) == 0, $"D5 Nothing is left bent on the next one ({Heard(other, bend)})");
        Select(lead);
    }

    private void Sustain()
    {
        void Click(string name)
        {
            var at = Middle(Named<Button>(name));
            Top.MouseDown(at, MouseButton.Left);
            Top.MouseUp(at, MouseButton.Left);
            Tick();
        }

        IBrush? Ink() => Named<Button>("Sustain").GetVisualDescendants().OfType<TextBlock>().First().Foreground;
        var ready = Ink();
        Select(audio);
        check(!Named<Button>("Sustain").IsEffectivelyEnabled && Ink() == NotaPalette.TextDisabled && ready == NotaPalette.TextStrong, "D6 On a track with nothing to play it is dimmed");
        Select(lead);
        Click("Sustain");
        check(Heard(lead, PlayExpression.Pedal) == 1 && Session.Expression.Sustain, $"D6 Sustain goes down ({Heard(lead, PlayExpression.Pedal)})");
        Shot("sustain-on");
        Session.ReleaseAll();
        Tick();
        check(Heard(lead, PlayExpression.Pedal) == 1, "D6 It stays down until it is pressed again");
        Select(other);
        check(Heard(lead, PlayExpression.Pedal) == 0 && !Session.Expression.Sustain, "D6 Leaving the track lifts it");
        Select(lead);
        Click("Sustain");
        Click("Sustain");
        check(Heard(lead, PlayExpression.Pedal) == 0, "D6 Pressed again, it lets the notes go");
        Click("Sustain");
        dock.Show(false);
        Tick();
        check(Heard(lead, PlayExpression.Pedal) == 0, "D6 Hiding the controller lifts it too");
        dock.Show(true);
        Tick();
    }

    private void Perform(Window own)
    {
        own = dock.Window!;
        Size(own, 420, 640);
        Top.MouseDown(Middle(View.Tabs.Button(ControllerTab.Perform)), MouseButton.Left);
        Top.MouseUp(Middle(View.Tabs.Button(ControllerTab.Perform)), MouseButton.Left);
        Tick();
        int octave = Session.Typed.Octave;
        Named<Button>("Octave up").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Tick();
        check(View.Plan!.ActiveTab == ControllerTab.Perform && Session.Typed.Octave == octave + 1, $"D7 Perform changes the same octave as the keys ({octave} → {Session.Typed.Octave})");
        Named<Button>("Octave down").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var wheel = Named<PerformWheel>("Mod wheel");
        check(Math.Abs(wheel.Norm - Session.Expression.Mod) < 0.01 && wheel.Bounds.Height > 40, $"D7 Its wheels are the same wheels ({wheel.Norm:0.00}, {wheel.Bounds.Height:0} high)");
        Size(own, 1400, 390);
        check(!View.Tabs.Tabs.Contains(ControllerTab.Perform), "D7 With room for everything there is no Perform");
    }

    // Knobs and wheels without a mouse (FR-028).
    private void Keyboard()
    {
        const int bend = PlayExpression.PitchWheel;
        void Down(PhysicalKey key) { Top.KeyPressQwerty(key, RawInputModifiers.None); Tick(); }
        void Up(PhysicalKey key) { Top.KeyReleaseQwerty(key, RawInputModifiers.None); Tick(); }
        Size(dock.Window!, 1400, 390);
        var knob = View.Knobs.Knob(0);
        knob.Dial.Focus(NavigationMethod.Tab);
        double before = knob.Dial.Value;
        var way = before < 0.5 ? PhysicalKey.ArrowUp : PhysicalKey.ArrowDown;
        Down(way);
        Up(way);
        double turned = knob.Dial.Value;
        Shot("knob-focused");
        check(knob.Dial.IsFocused && Math.Abs(Math.Abs(turned - before) - 0.02) < 0.005, $"D9 An arrow turns the knob that has the focus ({before:0.000} → {turned:0.000})");
        vm.Engine.History.Undo();
        Tick();
        check(Math.Abs(knob.Dial.Value - before) < 1e-3, $"D9 And one Undo takes it back ({knob.Dial.Value:0.000})");
        var pitch = Named<PerformWheel>("Pitch wheel");
        pitch.Focus(NavigationMethod.Tab);
        Down(PhysicalKey.ArrowUp);
        double bent = Heard(lead, bend);
        Up(PhysicalKey.ArrowUp);
        check(bent > 0.1 && Heard(lead, bend) == 0, $"D9 An arrow bends while it is held ({bent} → {Heard(lead, bend)})");
        var mod = Named<PerformWheel>("Mod wheel");
        mod.Focus(NavigationMethod.Tab);
        Down(PhysicalKey.ArrowUp);
        Up(PhysicalKey.ArrowUp);
        double raised = Session.Expression.Mod;
        Down(PhysicalKey.Delete);
        Up(PhysicalKey.Delete);
        check(raised > 0 && Session.Expression.Mod == 0, $"D9 Delete brings the mod wheel back ({raised:0.00} → {Session.Expression.Mod:0.00})");
        pitch.Focus(NavigationMethod.Tab);
        Top.KeyPressQwerty(PhysicalKey.ArrowUp, RawInputModifiers.Shift);
        Tick();
        double fine = Heard(lead, bend);
        Top.KeyReleaseQwerty(PhysicalKey.ArrowUp, RawInputModifiers.Shift);
        Tick();
        check(fine is > 0 and < 0.1, $"D9 With Shift it bends in a fine step ({fine})");
        Down(PhysicalKey.ArrowUp);
        Select(other);
        Down(PhysicalKey.ArrowUp);
        check(Heard(lead, bend) == 0 && Heard(other, bend) == 0, "D9 A key held over a change of track bends neither");
        Up(PhysicalKey.ArrowUp);
        Select(lead);
        pitch.Focus(NavigationMethod.Tab);
        int tracks = vm.Engine.Tracks.Count;
        Down(PhysicalKey.Delete);
        Up(PhysicalKey.Delete);
        Down(PhysicalKey.Backspace);
        Up(PhysicalKey.Backspace);
        check(vm.Engine.Tracks.Count == tracks && vm.Engine.Tracks.FindById(lead.Id) is not null, $"D9 On the pitch wheel Delete deletes nothing in the song ({tracks} tracks)");
    }

    // The control goes, or moves, from under the hand (spec § Edge cases).
    private void Interrupted()
    {
        const int bend = PlayExpression.PitchWheel;
        foreach (var (name, floating, act) in new (string, bool, Action)[]
        {
            ("made small", true, () => Size(dock.Window!, 420, 640)),
            ("docked", true, () => dock.SetFloating(false)),
            ("put in its window", false, () => dock.SetFloating(true)),
            ("hidden", true, () => dock.Show(false)),
        })
            foreach (bool pad in new[] { false, true })
            {
                dock.Show(true);
                dock.SetFloating(floating);
                pump();
                if (dock.Window is { } own) Size(own, 1400, 390);
                Tick();
                var top = Top;
                Point at = pad ? Middle(View.Pads) + new Point(8, 8) : Middle(Named<PerformWheel>("Pitch wheel"));
                top.MouseDown(at, MouseButton.Left);
                if (!pad) top.MouseMove(at - new Point(0, 40));
                Tick(1);
                string held = Held(lead);
                double bent = Heard(lead, bend);
                act();
                Tick();
                if (pad) check(held != "" && Held(lead) == "", $"D8 A pad is held while the controller is {name}: its note ends ({held} → {Held(lead)})");
                else check(bent > 0.1 && Heard(lead, bend) == 0, $"D8 The wheel is held while the controller is {name}: it goes to the centre ({bent} → {Heard(lead, bend)})");
                if (top != window && dock.Window != top) continue;   // its window is closed
                top.MouseUp(at, MouseButton.Left);
                Tick(1);
                check(Held(lead) == "" && Heard(lead, bend) == 0, $"D8 Letting go after it was {name} changes nothing");
            }
        dock.Show(true);
        dock.SetFloating(true);
        pump();
    }
}
