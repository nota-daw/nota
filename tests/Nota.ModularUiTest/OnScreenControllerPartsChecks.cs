// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The on-screen controller's display, knobs, transport, tabs and window (specs/151 US2 to US4). Runs
// inside OnScreenControllerChecks, with its window open and the panel docked.

using System.Reflection;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Nota.App;
using Nota.App.OnScreenController;
using Nota.Application;
using Nota.Application.Controllers;
using Nota.Presentation;
using Nota.Presentation.OnScreenController;
using Track = Nota.Engine.Track;

internal sealed class OnScreenControllerPartsChecks(Action<bool, string> check, Action pump, MainWindow window, ControllerDock dock, MainWindowViewModel vm,
    Track lead, Track other, Track audio, string? shots)
{
    // The agreed mockup's sizes.
    private static readonly (string Name, double W, double H)[] Sizes =
        [("full", 1400, 390), ("wide", 980, 420), ("medium", 760, 400), ("small", 560, 380), ("tall", 420, 640), ("tiny", 360, 300), ("low", 1100, 190)];

    private ControllerView View => dock.View;
    private ControllerSession Session => dock.View.Session;
    private ArrangementView Timeline => window.FindControl<ArrangementView>("Timeline")!;

    private void Tick(int times = 9)
    {
        vm.Engine.RenderOffline(new float[1024], 512, 48000);   // Play and Stop reach the engine with a block
        for (int i = 0; i < times; i++) View.Tick();
        pump();
    }

    private static T? Named<T>(Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().FirstOrDefault(c => c.IsEffectivelyVisible && AutomationProperties.GetName(c) == name);

    private void Press(Control c)
    {
        var top = TopLevel.GetTopLevel(c)!;
        var at = c.TranslatePoint(new Point(c.Bounds.Width / 2, c.Bounds.Height / 2), top)!.Value;
        top.MouseDown(at, MouseButton.Left);
        top.MouseUp(at, MouseButton.Left);
        pump();
    }

    private void ShowCards(bool shown)
    {
        const BindingFlags hidden = BindingFlags.NonPublic | BindingFlags.Instance;
        if (shown) typeof(MainWindow).GetMethod("ShowDevices", hidden)!.Invoke(window, [lead.Id, true, false]);
        else typeof(MainWindow).GetMethod("CloseDetail", hidden)!.Invoke(window, []);
    }

    private void Shot(string name)
    {
        pump();
        if (shots is null) return;
        Directory.CreateDirectory(shots);
        TopLevel.GetTopLevel(View)!.CaptureRenderedFrame()?.Save(Path.Combine(shots, name + ".png"));
    }

    public void Run()
    {
        DisplayAndKnobs();
        Following();
        Pages();
        Transport();
        OwnWindow();
        LowScreen();
        new OnScreenControllerPlayChecks(check, pump, window, dock, vm, lead, other, audio, shots).Run();
    }

    private void DisplayAndKnobs()
    {
        var reverb = DevicePageCatalog.Known.First(k => k.TypeKey.Contains("reverb", StringComparison.OrdinalIgnoreCase));
        int at = lead.Devices.AddAudioEffectIndex(reverb.Kind);
        Tick();
        Named<Button>(View, "Next device")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Tick();
        check(Session.Device?.Address == new DeviceAddress(lead.Id, FocusSection.Audio, at) && Named<Button>(View, "Next device") is { IsEffectivelyEnabled: false },
            $"P1 The stepper reaches the next device and stops at the last ({Session.Device?.Name})");
        check(View.Led.Frame.Dots.Any(d => d > 0), "P1 The display shows its page");

        var knob = View.Knobs.Knob(0);
        var param = Session.Device!.Pages[Session.Focus.Page].Knobs[0]!;
        double Value() => ControlParams.Get(lead, param);
        double before = Value();
        int painted = View.Led.Paints;
        var from = knob.Dial.TranslatePoint(new Point(knob.Dial.Bounds.Width / 2, knob.Dial.Bounds.Height / 2), window)!.Value;
        int up = before > 0.5 ? 1 : -1;
        window.MouseDown(from, MouseButton.Left);
        for (int i = 1; i <= 5; i++) { window.MouseMove(from + new Point(0, up * 6 * i)); Tick(2); }
        window.MouseUp(from + new Point(0, up * 30), MouseButton.Left);
        Tick();
        double turned = Value();
        check(Math.Abs(turned - before) > 0.05 && knob.ValueText == ControlParams.Text(lead, param, turned) && knob.NameText == param.Name,
            $"P2 A knob turns its parameter and reads its value ({param.Name}: {before:0.00} → {turned:0.00}, {knob.ValueText})");
        Shot("panel-turned");
        check(View.Led.Paints > painted, "P2 The display follows the knob");
        painted = View.Led.Paints;
        vm.Engine.History.Undo();
        Tick();
        check(Math.Abs(Value() - before) < 1e-4, $"P2 One Undo takes the whole drag back ({Value():0.00})");
        ControlParams.Set(vm.Engine.Automation, lead, param, 0.35);
        Tick();
        check(Math.Abs(knob.Dial.Value - 0.35) < 0.02, $"P2 A value changed elsewhere moves the knob ({knob.Dial.Value:0.00})");

        // The same parameter on its card and here: MIDI Learn knows both by one target (R7).
        ShowCards(true);
        pump();
        var bound = window.GetVisualDescendants().OfType<Control>().Where(c => MidiLearn.GetBinding(c)?.Target == MidiLearn.GetBinding(knob.Dial)?.Target).ToList();
        check(MidiLearn.GetBinding(knob.Dial) is not null && bound.Count == 2, $"P3 MIDI Learn finds a parameter on its card and here ({bound.Count})");
        ShowCards(false);
        pump();

        // The device goes while its knob is held.
        window.MouseDown(from, MouseButton.Left);
        window.MouseMove(from + new Point(0, up * 6));
        lead.Devices.RemoveAudioEffect(at);
        window.MouseMove(from + new Point(0, up * 20));
        Tick();
        window.MouseMove(from + new Point(0, up * 30));
        window.MouseUp(from + new Point(0, up * 30), MouseButton.Left);
        Tick();
        check(Session.Device?.Address.Section == FocusSection.Instrument, $"P4 A device that goes ends the drag; its track's instrument is shown ({Session.Device?.Name})");

        int inRack = lead.Devices.AddAudioEffectIndex(reverb.Kind);
        lead.Devices.WrapInRack(inRack);
        Tick();
        Session.Focus.StepDevice(+1);
        Tick();
        check(Session.Device is { Address: { Section: FocusSection.Audio, Rack: null } } rack && rack.Pages.Count > 0, $"P5 A rack is shown by its macros ({Session.Device?.Name})");
        lead.Devices.RemoveAudioEffect(inRack);
        Tick();

        // specs/163 FR-026: the knob turns what counts as soon as Sync is switched, not when the pages are read again.
        int delay = lead.Devices.AddAudioEffectIndex(DevicePageCatalog.Known.First(k => k.TypeKey == "builtin:fx:delay").Kind);
        int sync = Enumerable.Range(0, lead.Devices.GetAudioEffectParameterCount(delay)).First(i => lead.Devices.GetAudioEffectParameterName(delay, i) == "Sync");
        lead.Devices.SetAudioEffectParameter(delay, sync, 0);
        Tick();
        Session.Focus.StepDevice(+1);
        Tick();
        string free = View.Knobs.Knob(0).NameText;
        lead.Devices.SetAudioEffectParameter(delay, sync, 1);
        Tick();
        check(free == "Time L" && View.Knobs.Knob(0).NameText == "Div L", $"P5 A knob follows its device's Sync at once ({free} → {View.Knobs.Knob(0).NameText})");
        lead.Devices.RemoveAudioEffect(delay);
        Tick();

        Timeline.SelectTrackFromOutside(audio.Id);
        Tick();
        // specs/163: the track itself comes before its devices, so there is always something to turn.
        check(Session.Device?.Address.Section == FocusSection.Track && View.Knobs.Knob(0).Dial.IsEffectivelyVisible && View.Knobs.Knob(0).NameText == "Volume" && View.Led.Frame.Dots.Any(d => d > 0),
            $"P5 A track without devices shows itself, with its volume on the first knob ({View.Knobs.Knob(0).NameText})");
        Shot("panel-no-devices");
        Timeline.SelectTrackFromOutside(lead.Id);
        Tick();
    }

    private void Following()
    {
        Named<Button>(View, "Previous track")?.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Tick();
        int stepped = Session.Focus.TrackId;
        check(stepped != lead.Id && Timeline.SelectedTrackId == stepped, $"P6 A track stepped to here is selected in Nota ({stepped})");
        Press(Named<Button>(View, "Follow")!);
        Timeline.SelectTrackFromOutside(lead.Id);
        Tick();
        check(Session.Focus.TrackId == stepped && !vm.Settings.Current.ControllerFollow, "P6 With Follow off it stays on its track");
        Press(Named<Button>(View, "Follow")!);
        Tick();
        check(Session.Focus.TrackId == lead.Id && vm.Settings.Current.ControllerFollow, "P6 Follow on goes to Nota's track at once");
    }

    // Twelve pages, the last of them with three parameters, as a big plug-in has.
    private void Pages()
    {
        var store = App.Services.GetRequiredService<DevicePagesStore>();
        var device = Session.Device!;
        var names = DevicePageCatalog.Builtin(device.TypeKey)!.SelectMany(p => p.Params).Where(p => p is not null).ToArray();
        string?[] eight = [.. Enumerable.Range(0, 8).Select(i => names[i % names.Length])];
        var pages = Enumerable.Range(1, 12).Select(i => new DevicePage($"Page {i}", i == 12 ? eight[..3] : eight)).ToArray();
        string dir = Directory.CreateTempSubdirectory("nota-pages").FullName;
        try
        {
            File.WriteAllText(Path.Combine(dir, DevicePagesStore.ProjectFileName), DevicePagesFile.Write(new Dictionary<string, IReadOnlyList<DevicePage>> { [device.TypeKey] = pages }));
            store.LoadProject(dir);
            Thread.Sleep(1050);   // the pages are read again within a second
            Tick();
            for (int i = 0; i < 11; i++) Press(Named<Button>(View, "Next page")!);
            Tick();
            bool stops = Named<Button>(View, "Next page") is { IsEffectivelyEnabled: false };
            check(Session.Focus.PageCount == 12 && Session.Focus.Page == 11 && stops, $"P7 Twelve pages step to the last and stop ({Session.Focus.Page + 1}/{Session.Focus.PageCount})");
            check(View.Knobs.Knob(2).Dial.IsEffectivelyVisible && !View.Knobs.Knob(3).Dial.IsEffectivelyVisible && View.Knobs.Knob(3).NameText == "Empty", "P7 A page of three parameters has five empty knobs");
            Shot("panel-twelve-pages");
        }
        finally
        {
            store.LoadProject(null);
            Directory.Delete(dir, recursive: true);
        }
        Thread.Sleep(1050);
        Tick();
        Session.Focus.SetPage(0);
        Tick();
    }

    private void Transport()
    {
        var t = vm.Transport;
        ControllerKey Key(string name) => Named<ControllerKey>(View.Part(ControllerPart.Transport), name)!;
        Press(Key("Loop"));
        Tick(1);
        bool on = t.LoopOn && Key("Loop").Light == KeyLight.On;
        t.LoopOn = false;
        Tick(1);
        check(on && Key("Loop").Light == KeyLight.Off, "P8 Loop follows both ways");
        bool click = t.MetronomeOn;
        Press(Key("Metronome"));
        Tick(1);
        check(t.MetronomeOn != click && (Key("Metronome").Light == KeyLight.On) == t.MetronomeOn, "P8 So does the metronome");
        t.MetronomeOn = click;
        Press(Key("Play"));
        Tick(1);
        bool playing = vm.Engine.Transport.IsPlaying;
        Press(Key("Stop"));
        Tick(1);
        check(playing && !vm.Engine.Transport.IsPlaying, "P8 Play and Stop run the song");
        t.RecordOn = true;
        Tick(1);
        check(Key("Record").Light == KeyLight.Live, "P8 Record on elsewhere is lit here");
        Press(Key("Record"));
        check(!t.RecordOn, "P8 and goes off from here");

        int none = other.Devices.AudioEffectCount;
        other.Devices.AddAudioEffectIndex(DevicePageCatalog.Known.First(k => k.Section == FocusSection.Audio).Kind);
        Press(Key("Undo"));
        int undone = other.Devices.AudioEffectCount;
        Press(Key("Redo"));
        int redone = other.Devices.AudioEffectCount;
        check(undone == none && redone == none + 1, $"P8 Undo and Redo are the song's ({none} → {undone} → {redone})");
        Press(Key("Undo"));
    }

    private void OwnWindow()
    {
        var view = View;
        Session.Focus.StepDevice(-1);
        int track = Session.Focus.TrackId;
        Press(Named<Button>(View, "Open in a window")!);
        Tick();
        var own = dock.Window;
        check(own is { IsVisible: true } && ReferenceEquals(View, view) && TopLevel.GetTopLevel(view) == own && !window.FindControl<Border>("ControllerPanel")!.IsVisible
              && Session.Focus.TrackId == track && window.FindControl<ToggleButton>("ControllerToggle")!.IsChecked == true, "P9 It moves to its own window with what it shows");
        if (own is null) return;

        var transport = vm.Engine.Transport;
        own.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None);
        own.KeyReleaseQwerty(PhysicalKey.Space, RawInputModifiers.None);
        Tick(1);
        bool played = transport.IsPlaying;
        transport.Stop();
        Tick(1);
        own.KeyPressQwerty(PhysicalKey.A, RawInputModifiers.None);
        pump();
        bool sounded = Session.IsHeld(60);
        own.KeyReleaseQwerty(PhysicalKey.A, RawInputModifiers.None);
        pump();
        check(played && sounded && !Session.IsHeld(60), "P9 Its keys are the main window's: Space plays the song, A plays a note");

        lead.Devices.AddAudioEffectIndex(DevicePageCatalog.Known.First(k => k.TypeKey.Contains("reverb", StringComparison.OrdinalIgnoreCase)).Kind);
        Tick();
        Session.Focus.StepDevice(+1);
        foreach (string theme in shots is null ? new[] { "studio-dark" } : ["studio-dark", "studio-light"])
        {
            NotaThemeService.Set(new AppearanceChoice(false, theme, theme, theme));
            foreach (var (name, w, h) in Sizes) AtSize(own, name, w, h, theme);
        }
        if (shots is not null)
        {
            Size(own, 980, 420);
            vm.Settings.Current.ControllerTab = "";
            foreach (string theme in new[] { "ember-graphite", "ember-paper" })
            {
                NotaThemeService.Set(new AppearanceChoice(false, theme, theme, theme));
                Tick();
                Shot($"{theme}-wide");
            }
        }
        NotaThemeService.Set(new AppearanceChoice(false, "studio-dark", "studio-dark", "studio-dark"));

        // Back, and again: the size it was left at.
        Size(own, 700, 350);
        Press(Named<Button>(View, "Dock in the main window")!);
        Tick();
        check(dock is { Docked: true, Window: null } && !own.IsVisible && TopLevel.GetTopLevel(View) == window && vm.Settings.Current.ControllerShown, "P11 It docks again and stays shown");
        dock.SetFloating(true);
        pump();
        check(Math.Abs(View.Bounds.Width - 700) < 2 && Math.Abs(View.Bounds.Height - 350) < 2, $"P11 The window comes back at its size ({View.Bounds.Width:0} × {View.Bounds.Height:0})");
        dock.Window!.Close();
        pump();
        check(!dock.Shown && !vm.Settings.Current.ControllerShown && vm.Settings.Current.ControllerFloating, "P11 Closing the window hides it");
        dock.Show(true);
        pump();
        check(dock.Window is { IsVisible: true }, "P11 Shown again, it opens where it was: in its window");
        dock.SetFloating(false);
        pump();
    }

    private void Size(Window own, double w, double h)
    {
        own.Width = w;
        own.Height = h + (own.Height - View.Bounds.Height);
        Tick();
        own.Height += h - View.Bounds.Height;
        Tick();
    }

    private void AtSize(Window own, string name, double w, double h, string theme)
    {
        vm.Settings.Current.ControllerTab = "";
        Size(own, w, h);
        check(Math.Abs(View.Bounds.Width - w) < 1 && Math.Abs(View.Bounds.Height - h) < 1, $"P10 {name}: {View.Bounds.Width:0} × {View.Bounds.Height:0}");
        Look(name, theme);
        var reached = new HashSet<ControllerPart>(View.Plan!.Parts.Keys);
        foreach (var tab in View.Tabs.Tabs.ToArray())
        {
            if (!View.Tabs.IsEffectivelyVisible) break;
            Press(View.Tabs.Button(tab));
            Tick();
            reached.UnionWith(View.Plan!.Parts.Keys);
            if (View.Plan.ActiveTab != tab) check(false, $"P10 {name}: the tab {tab} is not picked");
            Look($"{name}-{tab}".ToLowerInvariant(), theme);
        }
        ControllerPart[] all = [ControllerPart.Keys, ControllerPart.Transport, ControllerPart.Display, ControllerPart.Knobs, ControllerPart.Pads];
        check(all.All(reached.Contains), $"P10 {name}: every part is one press away ({string.Join(' ', reached.Order())})");
    }

    // Nothing is clipped, the glass has the same bezel on all sides, and what must always be there is.
    private void Look(string name, string theme)
    {
        Shot($"{theme}-{name}");
        var frame = new Rect(View.Bounds.Size).Inflate(0.6);
        var clipped = new List<string>();
        foreach (var c in View.GetVisualDescendants().OfType<Control>())
        {
            if (!c.IsEffectivelyVisible || c is not (Button or Knob or TextBlock or Stepper or LedDisplay or NoteSurface or PerformWheel or DragNumber or Nota.App.OnScreenController.TabStrip or SliderTrack) || c.TranslatePoint(default, View) is not { } at) continue;
            string what = $"{c.GetType().Name} {(c as TextBlock)?.Text ?? AutomationProperties.GetName(c)}";
            var r = new Rect(at, c.Bounds.Size);
            if (!frame.Contains(r)) clipped.Add($"{what} {r} leaves the view");
            else if (c is not TextBlock && (r.Width < 8 || r.Height < 8)) clipped.Add($"{what} {r} is too small");
            // Not outside its own section either.
            else if (c.GetVisualAncestors().OfType<Border>().FirstOrDefault(b => b.Parent == View) is { } section && section.TranslatePoint(default, View) is { } corner
                     && !new Rect(corner, section.Bounds.Size).Inflate(0.6).Contains(r)) clipped.Add($"{what} {r} leaves its section {section.Bounds}");
        }
        check(clipped.Count == 0, $"P10 {name}: nothing is clipped{string.Concat(clipped.Take(4).Select(c => "\n      " + c))}");
        if (View.Led.IsEffectivelyVisible)
        {
            var glass = View.Led.Bounds.Size;
            check(Math.Abs((glass.Width - 12) * 48 / 128 - (glass.Height - 12)) <= 1, $"P10 {name}: no bars on the display ({glass.Width:0.0} × {glass.Height:0.0})");
        }
        string[] always = ["Stop", "Play", "Record", "Previous track", "Next track", "Follow", "Dock in the main window"];
        var missing = always.Where(n => Named<Button>(View, n) is null).ToArray();
        // What shapes the notes is over the keys and beside them, or in Perform.
        string[] shaping = ["Sustain", "Pitch wheel", "Mod wheel"];
        bool Shown(string n) => Named<Control>(View, n) is not null;
        if (View.Plan!.Shows(ControllerPart.Keys) && !View.Plan.Tabs.Contains(ControllerTab.Perform) || View.Plan.Shows(ControllerPart.Perform))
            missing = [.. missing, .. shaping.Where(n => !Shown(n))];
        check(missing.Length == 0, $"P10 {name}: transport, track, Follow, dock and what shapes the notes are in view{(missing.Length > 0 ? ", without " + string.Join(", ", missing) : "")}");
    }

    // A 768 px screen with the Mixer, a clip and the controller.
    private void LowScreen()
    {
        double height = window.Height;
        window.ToggleMixer();
        pump();
        window.Height = 736;
        pump();
        var body = window.FindControl<Grid>("BodyGrid")!;
        var rows = body.RowDefinitions.Sum(r => r.ActualHeight);
        check(rows <= body.Bounds.Height + 1 && window.FindControl<Border>("ControllerPanel")!.Bounds.Bottom <= body.Bounds.Height + 1,
            $"P12 With the Mixer everything stays in a {window.Bounds.Height:0} high window ({rows:0} of {body.Bounds.Height:0})");
        Shot("low-screen-mixer");

        // At 200 % the screen has half the room: the Mixer folds until there is space for it again.
        ShowCards(true);
        NotaUiScale.Set(200);
        pump();
        var mixer = window.FindControl<Border>("MixerPanel")!;
        var toggle = window.FindControl<ToggleButton>("MixerToggle")!;
        rows = body.RowDefinitions.Sum(r => r.ActualHeight);
        check(!mixer.IsVisible && toggle.IsChecked == false && dock.Shown && vm.Settings.Current.MixerShown && rows <= body.Bounds.Height + 1,
            $"P12 On a screen too low for all of them the Mixer folds, and is not hidden ({rows:0} of {body.Bounds.Height:0}, {window.Bounds.Height:0} high)");
        window.ToggleMixer();
        pump();
        check(mixer.IsVisible && !dock.Shown && toggle.IsChecked == true, "P12 Asking for the Mixer then makes room by hiding the controller");
        dock.Show(true);
        pump();
        bool folded = !mixer.IsVisible;
        NotaUiScale.Set(100);
        pump();
        check(folded && mixer.IsVisible && dock.Shown, "P12 With room again the Mixer is back");
        window.HideMixer();
        window.Height = height;
        pump();
    }
}
