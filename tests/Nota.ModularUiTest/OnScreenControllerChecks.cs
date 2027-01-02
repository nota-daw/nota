// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The on-screen controller (specs/151) in the main window: showing and hiding it, playing its keys
// with the mouse and the computer keyboard, and which track the notes go to.

using System.Numerics;
using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Nota.App;
using Nota.App.OnScreenController;
using Nota.Engine;
using Track = Nota.Engine.Track;
using Nota.Presentation;
using Nota.Presentation.OnScreenController;

internal static class OnScreenControllerChecks
{
    internal static void Run(Action<bool, string> check, Action pump, string? shots)
    {
        var vm = App.Services.GetRequiredService<MainWindowViewModel>();
        var settings = vm.Settings.Current;
        var saved = (settings.ControllerShown, settings.ControllerHeight, settings.ControllerMode, settings.ControllerKeyLetters, settings.ControllerFollow);
        (settings.ControllerShown, settings.ControllerHeight, settings.ControllerMode, settings.ControllerKeyLetters, settings.ControllerFollow) = (false, 390, "keys", true, true);
        var place = (settings.ControllerFloating, settings.ControllerTab, settings.ControllerWindowWidth, settings.ControllerWindowHeight, settings.ControllerWindowX, settings.ControllerWindowY);
        (settings.ControllerFloating, settings.ControllerTab, settings.ControllerWindowX) = (false, "", null);
        var engine = vm.Engine;
        engine.Audio.Stop();
        var bass = engine.Tracks.AddInstrument();
        var lead = engine.Tracks.AddInstrument();
        var audio = engine.Tracks.AddAudio();
        bass.SetArmed(true);
        var window = new MainWindow { DataContext = vm, Width = 1280, Height = 900 };
        window.Show();
        pump();
        var host = typeof(MainWindow).GetProperty("OnScreen", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(window)!;
        var dock = (ControllerDock)host.GetType().GetProperty("Dock")!.GetValue(host)!;
        T Named<T>(string name) where T : Control => window.FindControl<T>(name)!;
        void Shot(string name) { pump(); if (shots is not null) { Directory.CreateDirectory(shots); window.CaptureRenderedFrame()?.Save(Path.Combine(shots, name + ".png")); } }
        var toggle = Named<ToggleButton>("ControllerToggle");
        var panel = Named<Border>("ControllerPanel");
        var timeline = Named<ArrangementView>("Timeline");
        string Held(Track track)
        {
            for (int block = 0; block < 4; block++) engine.RenderOffline(new float[1024], 512, 48000);
            track.ReadSoundingNotes(out ulong low, out ulong high);
            return string.Join(",", Enumerable.Range(0, 128).Where(p => ((p < 64 ? low >> p : high >> (p - 64)) & 1) != 0));
        }
        void Type(PhysicalKey key) { window.KeyPressQwerty(key, RawInputModifiers.None); pump(); }
        void LetGo(PhysicalKey key) { window.KeyReleaseQwerty(key, RawInputModifiers.None); pump(); }

        // ---- hidden: as before the feature
        check(!panel.IsVisible && toggle.IsChecked == false, "C1 A new user sees no controller");
        timeline.SelectTrackFromOutside(lead.Id);
        pump();
        Type(PhysicalKey.A);
        check(Held(bass) == "60" && Held(lead) == "", $"C1 Hidden, a typed note plays the armed track, not the selected one (armed {Held(bass)}, selected {Held(lead)})");
        LetGo(PhysicalKey.A);

        // ---- shown
        toggle.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        pump();
        var surface = window.GetVisualDescendants().OfType<KeyboardSurface>().FirstOrDefault();
        check(panel.IsVisible && toggle.IsChecked == true && settings.ControllerShown && surface is not null, "C2 The toolbar button shows it, reads as on, and it is remembered");
        if (surface is null) return;
        Shot("keys");
        check(Math.Abs(panel.Bounds.Height - 390) < 1.5, $"C2 It is as high as it was left ({panel.Bounds.Height:0})");
        Point At(int pitch)
        {
            var key = surface.Keys.Keys.First(k => k.Pitches[0] == pitch).Area;
            return surface.TranslatePoint(new Point(key.X + key.Width / 2, key.Bottom - 6), window)!.Value;
        }

        void Pick(string mode)
        {
            pump();
            var word = surface.FindAncestorOfType<ControllerView>()!.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == mode && t.IsEffectivelyVisible);
            var at = word.TranslatePoint(new Point(word.Bounds.Width / 2, word.Bounds.Height / 2), window)!.Value;
            window.MouseDown(at, MouseButton.Left);
            window.MouseUp(at, MouseButton.Left);
            pump();
        }

        // ---- the mouse
        window.MouseDown(At(60), MouseButton.Left);
        pump();
        check(Held(lead) == "60" && Held(bass) == "", $"C3 A pressed key plays the shown track only (shown {Held(lead)}, armed {Held(bass)})");
        Shot("pressed");
        window.MouseMove(At(64));
        pump();
        check(Held(lead) == "64", $"C3 Sliding plays the next key ({Held(lead)})");
        window.MouseUp(At(64), MouseButton.Left);
        pump();
        check(Held(lead) == "", $"C3 Letting go ends it ({Held(lead)})");

        // ---- typed notes
        Type(PhysicalKey.A);
        check(Held(lead) == "60" && Held(bass) == "", $"C4 Shown, a typed note plays its track, not the armed one (shown {Held(lead)}, armed {Held(bass)})");
        Type(PhysicalKey.X);
        check(Held(lead) == "", $"C4 Changing the octave ends a held note ({Held(lead)})");
        LetGo(PhysicalKey.X);
        LetGo(PhysicalKey.A);
        Type(PhysicalKey.A);
        check(Held(lead) == "72", $"C4 The next one is an octave up ({Held(lead)})");
        Shot("octave-up");

        // ---- following the selection
        timeline.SelectTrackFromOutside(bass.Id);
        pump();
        check(Held(lead) == "", $"C5 Another track ends what was held ({Held(lead)})");
        LetGo(PhysicalKey.A);
        Type(PhysicalKey.Z);
        LetGo(PhysicalKey.Z);
        window.MouseDown(At(60), MouseButton.Left);
        pump();
        check(Held(bass) == "60" && Held(lead) == "", $"C5 It follows the selected track ({Held(bass)})");
        window.MouseUp(At(60), MouseButton.Left);

        // ---- a track without an instrument
        timeline.SelectTrackFromOutside(audio.Id);
        pump();
        Shot("audio");
        var middle = surface.TranslatePoint(new Point(surface.Bounds.Width / 2, surface.Bounds.Height / 2), window)!.Value;
        window.MouseDown(middle, MouseButton.Left);
        Type(PhysicalKey.A);
        check(Held(bass) == "" && Held(lead) == "", "C6 An audio track plays nothing, and its typed notes reach no other track");
        LetGo(PhysicalKey.A);
        window.MouseUp(middle, MouseButton.Left);

        // ---- scale and chords
        timeline.SelectTrackFromOutside(lead.Id);
        Pick("Scale");
        check(settings.ControllerMode == "scale", $"C7 Scale is picked with its button ({settings.ControllerMode})");
        Shot("scale");
        Pick("Chords");
        window.MouseDown(At(60), MouseButton.Left);
        pump();
        check(Held(lead) == "60,64,67", $"C7 A chord cell plays its three notes ({Held(lead)})");
        Shot("chords");

        window.MouseUp(At(60), MouseButton.Left);
        settings.ControllerMode = "keys";
        surface.InvalidateVisual();
        pump();

        // ---- several fingers
        var session = dock.View.Session;
        var down = new Dictionary<int, IHeadlessTouchPointer>();
        void Begin(int id, Point at) { if (!down.ContainsKey(id)) down[id] = window.TouchBegin(at); }
        void Move(int id, Point at) { if (down.TryGetValue(id, out var finger)) window.TouchMove(finger, at); }
        void End(int id, Point at) { if (down.Remove(id, out var finger)) window.TouchEnd(finger, at); }
        Begin(1, At(60));
        Begin(2, At(64));
        Begin(3, At(67));
        pump();
        string three = Held(lead);
        Move(3, At(60));
        pump();
        string shared = Held(lead);
        End(1, At(60));
        pump();
        string left = Held(lead);
        End(3, At(60));
        End(2, At(64));
        pump();
        check(three == "60,64,67" && shared == "60,64" && left == "60,64" && Held(lead) == "",
            $"C9 Three fingers play three keys, and a key two of them hold ends with the last ({three} → {shared} → {left} → {Held(lead)})");

        // ---- the computer keyboard on the surface
        surface.Focus(NavigationMethod.Tab);
        pump();
        Type(PhysicalKey.ArrowRight);
        LetGo(PhysicalKey.ArrowRight);
        Type(PhysicalKey.Space);
        string walked = Held(lead);
        Shot("walked");
        LetGo(PhysicalKey.Space);
        check(walked == "61" && Held(lead) == "" && !engine.Transport.IsPlaying && Avalonia.Automation.AutomationProperties.GetName(surface) == "Keyboard, C#4",
            $"C10 Arrows walk the keys and Space plays the one reached ({walked}, {Avalonia.Automation.AutomationProperties.GetName(surface)})");
        window.MouseDown(At(60), MouseButton.Left);
        window.MouseUp(At(60), MouseButton.Left);
        Type(PhysicalKey.Space);
        LetGo(PhysicalKey.Space);
        string silent = Held(lead);
        check(silent == "" && engine.Transport.IsPlaying, $"C10 After the mouse, Space is the transport's again ({silent}, playing {engine.Transport.IsPlaying})");
        engine.Transport.Stop();
        engine.RenderOffline(new float[1024], 512, 48000);

        Type(PhysicalKey.ArrowRight);
        LetGo(PhysicalKey.ArrowRight);
        Type(PhysicalKey.Space);
        window.MouseDown(At(64), MouseButton.Left);
        window.MouseUp(At(64), MouseButton.Left);
        Type(PhysicalKey.Space);   // the held key repeats
        engine.RenderOffline(new float[1024], 512, 48000);
        string held = Held(lead);
        LetGo(PhysicalKey.Space);
        check(held != "" && Held(lead) == "" && !engine.Transport.IsPlaying, $"C10 A click while Space holds a note leaves it to Space, and letting go ends it ({held} → {Held(lead)}, playing {engine.Transport.IsPlaying})");

        Type(PhysicalKey.ArrowRight);
        LetGo(PhysicalKey.ArrowRight);
        engine.Transport.Play();
        engine.RenderOffline(new float[1024], 512, 48000);
        bool before = engine.Transport.IsPlaying;
        window.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.Shift);
        window.KeyReleaseQwerty(PhysicalKey.Space, RawInputModifiers.Shift);
        pump();
        engine.RenderOffline(new float[1024], 512, 48000);
        check(before && !engine.Transport.IsPlaying && Held(lead) == "", $"C10 On a walked key Shift+Space still pauses ({before} → {engine.Transport.IsPlaying})");
        engine.Transport.Stop();

        // ---- anything in any order leaves no note behind (SC-004)
        var random = new Random(1483);
        string[] modes = ["keys", "scale", "chords"];
        PhysicalKey[] letters = [PhysicalKey.A, PhysicalKey.S, PhysicalKey.D, PhysicalKey.W, PhysicalKey.K];
        Track[] tracks = [lead, bass, audio];
        for (int i = 0; i < 200; i++)
        {
            Point spot = surface.TranslatePoint(new Point(random.NextDouble() * Math.Max(1, surface.Bounds.Width), random.NextDouble() * Math.Max(1, surface.Bounds.Height)), window) ?? default;
            int finger = random.Next(1, 4);
            switch (random.Next(12))
            {
                case 0 or 1: Begin(finger, spot); break;
                case 2 or 3: Move(finger, spot); break;
                case 4: End(finger, spot); break;
                case 5 or 6: Type(letters[random.Next(letters.Length)]); break;
                case 7: LetGo(letters[random.Next(letters.Length)]); break;
                case 8: session.Typed.ShiftOctave(random.Next(2) * 2 - 1); break;
                case 9: settings.ControllerMode = modes[random.Next(3)]; surface.InvalidateVisual(); break;
                case 10: timeline.SelectTrackFromOutside(tracks[random.Next(3)].Id); break;
                default:
                    if (random.Next(2) == 0) dock.Resize(random.Next(200, 500), finished: false);
                    else { dock.Toggle(); dock.Show(true); }
                    break;
            }
            pump();
            foreach (var t in tracks.Where(t => t.Id != session.Focus.TrackId && Held(t) != ""))
                { check(false, $"C11 After step {i} a note is left on another track ({Held(t)})"); i = 200; }
        }
        for (int finger = 1; finger < 4; finger++) End(finger, new Point(1, 1));
        foreach (var key in letters) LetGo(key);
        pump();
        check(tracks.All(t => Held(t) == ""), $"C11 200 random actions leave no note ({string.Join(" / ", tracks.Select(Held))})");
        session.Typed.ShiftOctave(-session.Typed.Octave);
        settings.ControllerMode = "keys";
        dock.ResetHeight();
        timeline.SelectTrackFromOutside(lead.Id);
        pump();

        // ---- its height, and the clip editor filling the window
        window.MouseDown(EdgePoint(), MouseButton.Left);
        window.MouseMove(EdgePoint() + new Point(0, 100));
        pump();
        window.MouseUp(EdgePoint(), MouseButton.Left);
        pump();
        double dragged = panel.Bounds.Height;
        using (ClickClock.Hold(window))
            for (int press = 0; press < 2; press++)
            {
                window.MouseDown(EdgePoint(), MouseButton.Left);
                window.MouseUp(EdgePoint(), MouseButton.Left);
            }
        pump();
        check(Math.Abs(dragged - 290) < 3 && Math.Abs(panel.Bounds.Height - 390) < 2, $"C12 Its edge sizes it and a double-click restores it ({dragged:0} → {panel.Bounds.Height:0})");
        Point EdgePoint() => panel.TranslatePoint(new Point(400, 0), window)!.Value;

        // ---- display, knobs, transport, tabs and its window
        new OnScreenControllerPartsChecks(check, pump, window, dock, vm, lead, bass, audio, shots).Run();
        surface.InvalidateVisual();
        pump();

        // ---- closing
        window.MouseDown(At(60), MouseButton.Left);
        window.KeyPressQwerty(PhysicalKey.S, RawInputModifiers.None);
        dock.Show(false);
        pump();
        check(Held(lead) == "" && !panel.IsVisible && toggle.IsChecked == false && !settings.ControllerShown, $"C8 Hiding it ends every note ({Held(lead)})");
        LetGo(PhysicalKey.S);
        Type(PhysicalKey.A);
        check(Held(bass) == "60" && Held(lead) == "", $"C8 Typed notes play the armed track again ({Held(bass)})");
        LetGo(PhysicalKey.A);

        (settings.ControllerShown, settings.ControllerHeight, settings.ControllerMode, settings.ControllerKeyLetters, settings.ControllerFollow) = saved;
        (settings.ControllerFloating, settings.ControllerTab, settings.ControllerWindowWidth, settings.ControllerWindowHeight, settings.ControllerWindowX, settings.ControllerWindowY) = place;
        vm.Settings.Save();
        window.Close();
        pump();
    }
}
