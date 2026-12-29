// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The browser's MIDI Map tab (specs/154): grouping and names, editing a range with the mouse and
// the keyboard, the three widths, and the empty tab. The real view over a real engine.

using System.Reflection;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Nota.App;
using Nota.App.Controllers;
using Nota.Application;
using Nota.Application.Editing;
using Nota.Engine;
using Nota.Application.Remote;
using Track = Nota.Engine.Track;
using ToggleSwitch = Nota.App.ToggleSwitch;

internal static class MidiMapChecks
{
    private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;
    private const int Filter = 7;

    internal static void Run(Action<bool, string> check, Action pump, string? shots)
    {
        Contents(check, pump);
        Live(check, pump);
        Editing(check, pump);
        Keyboard(check, pump);
        Widths(check, pump);
        Empty(check, pump);
        if (shots is not null) Shots(pump, shots);
    }

    private sealed class Rig : IDisposable
    {
        internal readonly Engine Engine = new();
        internal readonly MidiLearnService Learn;
        internal readonly MidiMapView View;
        internal readonly Window Window;
        internal bool Suspended;
        private readonly Border _frame;
        private readonly Action _pump;

        internal Rig(Action pump, double width = 304, double height = 620)
        {
            _pump = pump;
            Engine.Audio.Stop();
            Learn = new MidiLearnService(Engine.Tracks, Engine.Midi, Engine.Session, new ControlApplier(Engine));
            View = new MidiMapView(Learn, Engine.Tracks, () => Suspended);
            _frame = new Border { Width = width, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left, Background = NotaPalette.Panel, Child = View };
            Window = new Window { Width = 420, Height = height, Content = _frame };
            Window.Show();
            pump();
        }

        internal double Width { set { _frame.Width = value; _pump(); } }

        internal MidiMapping Map(MidiTarget target, string name, MidiSourceKind kind, int number, int channel = 0, int scope = 0)
        {
            typeof(MidiLearnService).GetMethod("Bind", Private)!.Invoke(Learn, [new MidiBinding(target, name), kind, channel, number, scope]);
            _pump();
            return Learn.Mappings[^1];
        }

        // What the timer does four times a second.
        internal void Tick() { typeof(MidiMapView).GetMethod("Refresh", Private)!.Invoke(View, null); _pump(); }

        internal List<MidiMapGroupView> Groups => View.GetVisualDescendants().OfType<MidiMapGroupView>().ToList();
        internal List<MidiMapRow> Rows => View.GetVisualDescendants().OfType<MidiMapRow>().ToList();
        internal MidiMapRow Row(MidiMapping m) => Rows.First(r => r.Shown!.Mapping == m);
        internal string Headings => string.Join(", ", Groups.Select(g => $"{g.Heading} {g.CountText}"));
        internal string Texts => string.Join("|", View.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text ?? t.Inlines?.Text));

        internal Point At(Control c, double fx = 0.5, double fy = 0.5) => c.TranslatePoint(new Point(c.Bounds.Width * fx, c.Bounds.Height * fy), Window)!.Value;

        internal void Click(Point p) { Window.MouseDown(p, MouseButton.Left); Window.MouseUp(p, MouseButton.Left); _pump(); }

        internal void Drag(Point from, Point to, RawInputModifiers keys = RawInputModifiers.None)
        {
            Window.MouseDown(from, MouseButton.Left, keys);
            Window.MouseMove(to, keys | RawInputModifiers.LeftMouseButton);
            Window.MouseUp(to, MouseButton.Left, keys);
            _pump();
        }

        public void Dispose() { Window.Close(); Engine.Dispose(); }
    }

    private static T Part<T>(MidiMapRow row, int index = 0) where T : Control => row.GetVisualDescendants().OfType<T>().ElementAt(index);
    private static bool Near(double a, double b, double by = 0.006) => Math.Abs(a - b) <= by;

    // ---- groups, names and sources ----------------------------------------------------------

    private static void Contents(Action<bool, string> check, Action pump)
    {
        using var r = new Rig(pump);
        Track bass = r.Engine.Tracks.AddAudio(), pads = r.Engine.Tracks.AddAudio();
        bass.Name = "Bass";
        pads.Name = "Pads";
        bass.Devices.AddAudioEffectIndex(Filter);
        pads.Devices.AddAudioEffectIndex(Filter);

        // Learned out of order on purpose.
        var tool = r.Map(MidiTarget.UserTool(Guid.NewGuid()), "Humanise", MidiSourceKind.Cc, 90);
        var scene = r.Map(MidiTarget.SessionSceneLaunch(0), "Launch", MidiSourceKind.Gamepad, (int)GamepadButton.DpadUp);
        var padsCut = r.Map(MidiTarget.DeviceParam(pads.Id, 0, 0), "Cutoff", MidiSourceKind.Cc, 74, 2);
        var bassCut = r.Map(MidiTarget.DeviceParam(bass.Id, 0, 0), "Cutoff", MidiSourceKind.Cc, 74);
        var mute = r.Map(MidiTarget.TrackMute(bass.Id), "Mute", MidiSourceKind.Note, 36, 9);
        var pan = r.Map(MidiTarget.TrackPan(bass.Id), "Track Pan", MidiSourceKind.Phone, PhoneControls.XyX, 0, bass.Id);
        var play = r.Map(MidiTarget.TransportPlay, "Play", MidiSourceKind.Note, 94);
        var cue = r.Map(MidiTarget.CueVolume, "Cue level", MidiSourceKind.Cc, 8);

        check(r.Headings == "Transport and master 2, Bass 3, Pads 1, Session 1, User tools 1", $"M1 Groups follow the project, not the learning order ({r.Headings})");
        check(r.Learn.Mappings.SequenceEqual([tool, scene, padsCut, bassCut, mute, pan, play, cue]), "M1 The saved order is untouched");
        check(r.Groups[1].Rows.Children.Cast<MidiMapRow>().Select(x => x.Shown!.Mapping).SequenceEqual([bassCut, mute, pan]), "M1 Learned order inside a group");
        check(r.Texts.EndsWith("|8 mappings") || r.Texts.Contains("8 mappings"), "M1 The footer counts them");

        string device = bass.Devices.GetAudioEffectName(0).Replace("Nota ", "");
        var a = r.Row(bassCut).Shown!;
        check(a is { Source: "CC 74", Channel: "ch1", Target: "Cutoff" } && a.Device == device && device.Length > 0, $"M2 A device parameter shows its source, name and device ({a.Source} {a.Channel} {a.Target} {a.Device})");
        check(r.Row(mute).Shown is { Source: "Note 36", Channel: "ch10", Device: "" }, "M2 A note shows its channel");
        check(r.Row(scene).Shown is { Source: "D-pad ↑", Channel: "" }, "M2 A gamepad control has no channel");
        check(r.Row(pan).Shown!.Source.EndsWith("· Bass"), $"M2 A phone control tied to a track names it ({r.Row(pan).Shown!.Source})");
        check(r.Row(play).Shown!.Device == "Transport", "M2 A transport button says so");
        var kinds = new[] { bassCut, mute, scene, pan }.Select(m => r.Row(m).Shown!).ToList();
        check(kinds.Select(k => k.Icon).Distinct().Count() == 4 && kinds.Select(k => k.SourceTip.Split(':')[0]).Distinct().Count() == 4, "M2 Four source types, four icons, four names in the tooltip");

        bool Ranged(MidiMapping m) => r.Row(m).GetVisualDescendants().OfType<RangeSliderTrack>().Any();
        check(!Ranged(mute) && !Ranged(play) && !Ranged(scene) && Ranged(bassCut) && Ranged(tool) && Ranged(cue), "M3 Only targets with a range have one");
        check(Near(r.Row(mute).Bounds.Height, 33, 2) && Near(r.Row(bassCut).Bounds.Height, 55, 2), $"M3 One line or two ({r.Row(mute).Bounds.Height:0}, {r.Row(bassCut).Bounds.Height:0})");

        r.Engine.Tracks.Remove(pads);
        r.Tick();
        check(r.Headings.EndsWith("User tools 1, Missing track 1") && r.Row(padsCut).Shown is { Target: "Cutoff", Device: "" }, $"M4 A deleted track's mapping goes to the end ({r.Headings})");
        r.Learn.RemoveMapping(padsCut);
        pump();
        check(!r.Headings.Contains("Missing"), "M4 and can be deleted");
    }

    // ---- following the project --------------------------------------------------------------

    private static void Live(Action<bool, string> check, Action pump)
    {
        using var r = new Rig(pump);
        var track = r.Engine.Tracks.AddAudio();
        track.Name = "Bass";
        var cut = r.Map(MidiTarget.DeviceParam(track.Id, 0, 0), "Cutoff", MidiSourceKind.Cc, 1);
        var row = r.Row(cut);
        track.Name = "Sub";
        track.Devices.AddAudioEffectIndex(Filter);
        r.Tick();
        check(r.Headings == "Sub 1" && r.Row(cut).Shown!.Device.Length > 0 && ReferenceEquals(row, r.Row(cut)), $"M5 A new track name and device are picked up in the same row ({r.Headings})");

        var scene = r.Map(MidiTarget.SessionSceneLaunch(0), "Launch", MidiSourceKind.Note, 2);
        while (r.Engine.Session.SceneCount < 1) r.Engine.Session.AddScene();
        r.Engine.Session.SetSceneName(0, "Chorus");
        r.Tick();
        check(r.Row(scene).Shown!.Target.Contains("Chorus"), $"M5 So is a scene's ({r.Row(scene).Shown!.Target})");

        r.Suspended = true;
        track.Name = "Later";
        r.Tick();
        bool waited = r.Headings.StartsWith("Sub");
        r.Suspended = false;
        r.Tick();
        check(waited && r.Headings.StartsWith("Later"), "M5 Nothing is read while the engine is suspended");

        for (int i = 0; i < 20; i++) r.Map(MidiTarget.TrackSend(track.Id, i), $"Send {i}", MidiSourceKind.Cc, 20 + i);
        var scroll = r.View.GetVisualDescendants().OfType<ScrollViewer>().First();
        scroll.Offset = new Vector(0, 300);
        pump();
        var last = r.Learn.Mappings[^1];
        r.Learn.RemoveMapping(r.Learn.Mappings[^2]);
        r.Learn.SetMappingRange(3, 0.1, 0.2, true);
        r.Map(MidiTarget.TrackVolume(track.Id), "Track Volume", MidiSourceKind.Cc, 70);
        check(Near(scroll.Offset.Y, 300, 0.5), $"M6 The list stays where it was scrolled ({scroll.Offset.Y:0})");
        var heading = r.Groups[0].Children[0];
        check(Near(r.At(heading, 0, 0).Y, r.At(scroll, 0, 0).Y, 1), "M6 The heading stays in view above its rows");

        // Something else is learned while a range is being dragged.
        var bar = Part<RangeSliderTrack>(r.Row(last));
        bar.BringIntoView();
        pump();
        Point from = r.At(bar, 0.9), mid = r.At(bar, 0.7), to = r.At(bar, 0.5);
        r.Window.MouseDown(from, MouseButton.Left);
        r.Window.MouseMove(mid, RawInputModifiers.LeftMouseButton);
        r.Map(MidiTarget.MasterVolume, "Master Volume", MidiSourceKind.Cc, 71);
        r.Window.MouseMove(to, RawInputModifiers.LeftMouseButton);
        double during = last.RangeMax;
        bool held = !r.Headings.Contains("Transport and master");
        r.Window.MouseUp(to, MouseButton.Left);
        pump();
        check(held && Near(during, 0.6, 0.02), $"M6 A drag goes on while another mapping is added ({during:0.00})");
        check(r.Headings.StartsWith("Transport and master 1"), "M6 and the new one appears when it ends");
    }

    // ---- editing ------------------------------------------------------------------------------

    private static void Editing(Action<bool, string> check, Action pump)
    {
        using var r = new Rig(pump);
        var track = r.Engine.Tracks.AddAudio();
        int trigger = GamepadControls.AxisId(GamepadAxis.RightTrigger);
        var m = r.Map(MidiTarget.TrackVolume(track.Id), "Track Volume", MidiSourceKind.Gamepad, trigger);
        var other = r.Map(MidiTarget.TrackPan(track.Id), "Track Pan", MidiSourceKind.Cc, 7);
        var row = r.Row(m);
        var bar = Part<RangeSliderTrack>(row);
        PercentValue min = Part<PercentValue>(row), max = Part<PercentValue>(row, 1);
        double Volume() { r.Engine.RenderOffline(new float[1024], 512, 48000); return track.TryGetSnapshot(out var s) ? s.Volume : -1; }
        void Turn(double to) { r.Learn.HandleGamepadAxis(trigger, (int)Math.Round(to * 127)); }

        Turn(1);
        double full = Volume();
        r.Click(r.At(bar, 0.5));
        check(m is { RangeMin: 0, RangeMax: 1 }, "M7 A click on the bar changes nothing");
        r.Drag(r.At(bar, 0.98), r.At(bar, 0.58));
        check(Near(m.RangeMax, 0.6, 0.01) && m.RangeMin == 0 && max.Number == "60", $"M7 Its right end follows the pointer ({m.RangeMax:0.00}, shows {max.Number})");
        check(Near(Volume(), full), "M7 and the target stays where it is");
        Turn(1);
        check(Volume() < full - 0.01, $"M7 until the control moves: full travel now stops there ({Volume():0.00} of {full:0.00})");
        r.Drag(r.At(bar, 0.58), r.At(bar, 0.98), RawInputModifiers.Shift);
        check(Near(m.RangeMax, 0.64, 0.01), $"M7 Shift is fine ({m.RangeMax:0.00})");
        r.Drag(r.At(max), r.At(max) + new Vector(0, 14));
        check(Near(m.RangeMax, 0.54, 0.01), $"M7 The number drags like a knob ({m.RangeMax:0.00})");

        foreach (var (from, to, what) in new[] { (r.At(max), r.At(max) + new Vector(0, 14), "number"), (r.At(bar, 0.52), r.At(bar, 0.2), "bar") })
        {
            System.Threading.Thread.Sleep(600);   // past the double-click time
            double was = m.RangeMax;
            r.Window.MouseDown(from, MouseButton.Left);
            r.Window.MouseMove(to, RawInputModifiers.LeftMouseButton);
            pump();
            double moved = m.RangeMax;
            r.Window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            r.Window.KeyReleaseQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            pump();
            check(Math.Abs(moved - was) > 0.05 && m.RangeMax == was && !row.Setting, $"M7 Esc takes back a drag of the {what} ({was:0.00} -> {moved:0.00} -> {m.RangeMax:0.00})");
            r.Window.MouseUp(to, MouseButton.Left);
            pump();
        }
        System.Threading.Thread.Sleep(600);   // past the double-click time

        void DoubleClick(Point p) { r.Window.MouseDown(p, MouseButton.Left); r.Window.MouseUp(p, MouseButton.Left); r.Window.MouseDown(p, MouseButton.Left); r.Window.MouseUp(p, MouseButton.Left); pump(); }
        void Type(string text) { r.Window.KeyTextInput(text); r.Window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None); pump(); }
        DoubleClick(r.At(min));
        Type("85");
        check(min.Number == "85" && Near(m.RangeMin, 0.85), $"M8 A value is typed, and may pass the other end ({m.RangeMin:0.000}, {m.RangeMax:0.00})");
        check(!bar.Reversed && bar.Lo > bar.Hi, "M8 The bar runs the other way then");
        Turn(0);
        double high = Volume();
        Turn(1);
        check(Volume() < high, "M8 as the target does");
        System.Threading.Thread.Sleep(600);   // past the double-click time
        DoubleClick(r.At(bar, 0.86));
        check(m.RangeMin == 0 && Near(m.RangeMax, 0.54, 0.01), $"M8 A double-click on an end resets that end alone ({m.RangeMin:0.00}, {m.RangeMax:0.00})");

        var invert = Part<ToggleSwitch>(row);
        r.Click(r.At(invert));
        check(m.Invert && invert.IsOn && bar.Reversed && Near(m.RangeMax, 0.54, 0.01), "M9 Invert turns the slope and keeps the values");
        r.Click(r.At(invert) + new Vector(25, 0));
        check(!m.Invert && !invert.IsOn, "M9 Its word is a target too");
        m.RangeMin = m.RangeMax = 0;
        r.Learn.SetMappingRange(0, 0, 0, false);
        pump();
        r.Drag(r.At(bar, 0.01), r.At(bar, 0.41));
        check(Near(m.RangeMax, 0.4, 0.02) && m.RangeMin == 0, $"M9 Two ends in one place come apart ({m.RangeMin:0.00}, {m.RangeMax:0.00})");
        r.Learn.SetMappingRange(0, 0.2, 0.85, true);
        pump();
        check(min.Number == "20" && max.Number == "85" && invert.IsOn, "M9 A change through MCP shows at once");

        r.Click(r.At(row.GetVisualDescendants().OfType<Button>().First()));
        check(r.Learn.Mappings.SequenceEqual([other]) && r.Rows.Count == 1, "M10 Delete removes that mapping at once");
        double before = Volume();
        Turn(0.3);
        check(Near(Volume(), before), "M10 and its control does nothing");
    }

    // ---- the keyboard ---------------------------------------------------------------------------

    private static void Keyboard(Action<bool, string> check, Action pump)
    {
        using var r = new Rig(pump, height: 260);
        var track = r.Engine.Tracks.AddAudio();
        var first = r.Map(MidiTarget.TrackVolume(track.Id), "Track Volume", MidiSourceKind.Cc, 1);
        for (int i = 0; i < 8; i++) r.Map(MidiTarget.TrackSend(track.Id, i), $"Send {i}", MidiSourceKind.Cc, 20 + i);
        var last = r.Learn.Mappings[^1];
        // As the main window: Space plays unless the control that has the keyboard owns it.
        int played = 0;
        r.Window.AddHandler(InputElement.KeyDownEvent, (_, e) =>
        {
            if (e.Key != Key.Space || ToggleSwitch.OwnsKey(e)) return;
            played++;
            e.Handled = true;
        }, RoutingStrategies.Tunnel);
        void Press(PhysicalKey key, RawInputModifiers with = RawInputModifiers.None) { r.Window.KeyPressQwerty(key, with); r.Window.KeyReleaseQwerty(key, with); pump(); pump(); }
        TextBox? Box() => r.Window.FocusManager?.GetFocusedElement() as TextBox;

        foreach (double width in new[] { 304.0, 200 })
        {
            r.Width = width;
            r.Learn.SetMappingRange(0, 0, 1, false);
            pump();
            var row = r.Row(first);
            ValueEntry.Open(Part<PercentValue>(row), (ValueField)typeof(PercentValue).GetField("_field", Private)!.GetValue(Part<PercentValue>(row))!);
            pump();
            r.Window.KeyTextInput("20");
            Press(PhysicalKey.Tab);
            string second = Box()?.Text ?? "closed";
            r.Window.KeyTextInput("70");
            Press(PhysicalKey.Tab);
            check(Near(first.RangeMin, 0.2) && Near(first.RangeMax, 0.7) && second == "100", $"M13 {width} wide: Tab goes from the minimum to the maximum ({second}; {first.RangeMin:0.00}, {first.RangeMax:0.00})");
            r.Window.KeyTextInput("10");
            Press(PhysicalKey.Tab, RawInputModifiers.Shift);
            check(Near(r.Learn.Mappings[1].RangeMin, 0.1) && Box()?.Text == "70", $"M13 {width} wide: then to the next mapping, and Shift+Tab back ({r.Learn.Mappings[1].RangeMin:0.00}, {Box()?.Text ?? "closed"})");
            Press(PhysicalKey.Tab, RawInputModifiers.Shift);
            Press(PhysicalKey.Tab, RawInputModifiers.Shift);
            r.Window.KeyTextInput("90");
            Press(PhysicalKey.Tab, RawInputModifiers.Shift);
            check(Near(last.RangeMax, 0.9), $"M13 {width} wide: from the first value it goes round to the last ({last.RangeMax:0.00})");
            for (int i = 0; i < 6; i++) Press(PhysicalKey.Tab, RawInputModifiers.Shift);
            var scroll = r.View.GetVisualDescendants().OfType<ScrollViewer>().First();
            double top = Box() is { } box ? r.At(box, 0, 0).Y - r.At(scroll, 0, 0).Y : -1;
            check(top >= MidiMapGroupView.HeadingH - 2, $"M13 {width} wide: a value scrolled into view is not behind the heading ({top:0})");
            Press(PhysicalKey.Escape);
            r.Learn.SetMappingRange(1, 0, 1, false);
        }
        r.Width = 304;

        var invert = Part<ToggleSwitch>(r.Row(first));
        invert.BringIntoView();
        pump();
        r.Click(r.At(invert));
        r.Click(r.At(invert));
        Press(PhysicalKey.Space);
        check(played == 1 && !first.Invert, "M14 After a click on Invert, Space still plays");
        r.Window.FocusManager?.Focus(null);
        var stops = new List<object?>();
        for (int i = 0; i < 40 && !ReferenceEquals(r.Window.FocusManager?.GetFocusedElement(), invert); i++)
        {
            Press(PhysicalKey.Tab);
            stops.Add(r.Window.FocusManager?.GetFocusedElement());
        }
        check(invert.IsFocused, $"M14 Tab reaches Invert ({stops.Count} stops)");
        r.Window.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None);
        r.Window.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None);   // held
        pump();
        bool on = first.Invert && invert.IsOn && Part<RangeSliderTrack>(r.Row(first)).Reversed;
        r.Window.KeyReleaseQwerty(PhysicalKey.Space, RawInputModifiers.None);
        var peer = ControlAutomationPeer.CreatePeerForElement(invert);
        var state = peer.GetProvider<IToggleProvider>();
        check(on && played == 1, "M14 Space turns it once, held or not, and does not play");
        check(peer.GetName() == "Invert" && state?.ToggleState == ToggleState.On, $"M14 A screen reader gets its name and state ({peer.GetName()}, {state?.ToggleState})");
        Press(PhysicalKey.Space);
        check(!first.Invert && state?.ToggleState == ToggleState.Off, "M14 and Space turns it back");
    }

    // ---- widths and text sizes ------------------------------------------------------------------

    private static void Widths(Action<bool, string> check, Action pump)
    {
        using var r = new Rig(pump, height: 900);
        Fill(r);
        try
        {
            foreach (int step in new[] { 0, 2 })
            {
                NotaTextSize.Set(step);
                NotaTextSize.Reapply(r.Window);
                foreach (double width in new[] { 304.0, 251, 250, 200, 191, 190, 120 })
                {
                    r.Width = width;
                    var bad = new List<string>();
                    foreach (var row in r.Rows)
                    {
                        var parts = row.Children.Where(c => c.IsVisible && c.Bounds.Width > 0).ToList();
                        foreach (var c in parts)
                        {
                            if (c.Bounds.X < 0 || c.Bounds.Right > width + 0.5 || c.Bounds.Bottom > row.Bounds.Height + 0.5) bad.Add($"{c.GetType().Name} leaves '{row.Shown!.Target}'");
                            foreach (var d in parts)
                                if (c != d && c.Bounds.Intersect(d.Bounds) is { Width: > 0.5, Height: > 1.5 }) bad.Add($"{c.GetType().Name} {c.Bounds} over {d.GetType().Name} {d.Bounds} in '{row.Shown!.Target}'");
                        }
                        foreach (var v in parts.OfType<PercentValue>())
                            if (v.Child!.DesiredSize.Width > v.Bounds.Width + 0.5) bad.Add($"{v.Number} is cut");
                        if (parts.OfType<RangeSliderTrack>().Any(b => b.Bounds.Width < 36)) bad.Add("the bar is too short");
                    }
                    check(bad.Count == 0, $"M11 {width} wide, text {step:+0;-0;0}: every part fits ({string.Join("; ", bad.Distinct().Take(3))})");
                }
            }
        }
        finally { NotaTextSize.Set(0); NotaTextSize.Reapply(r.Window); }

        r.Width = 304;
        double eight = r.Rows.Where(x => x.Children.OfType<RangeSliderTrack>().Any()).Take(10).Sum(x => x.Bounds.Height) + 3 * 28;
        check(eight <= 8 * 81, $"M11 Ten ranges in three groups take no more than eight did ({eight:0} of {8 * 81})");
    }

    // ---- the empty tab ------------------------------------------------------------------------------

    private static void Empty(Action<bool, string> check, Action pump)
    {
        using var r = new Rig(pump);
        bool Steps() => r.Texts.Contains("No mappings yet") && r.Texts.Contains("Turn on MIDI at the top right.") && r.Texts.Contains("No mappings");
        check(Steps() && r.Rows.Count == 0, $"M12 The empty tab says how to start ({r.Texts})");
        var m = r.Map(MidiTarget.MasterVolume, "Master Volume", MidiSourceKind.Cc, 7);
        check(!Steps() && r.Rows.Count == 1 && r.Texts.Contains("1 mapping"), "M12 The first mapping takes its place");
        r.Learn.RemoveMapping(m);
        pump();
        check(Steps(), "M12 and it returns after the last");
    }

    // ---- pictures ---------------------------------------------------------------------------------------

    private static void Fill(Rig r)
    {
        Track bass = r.Engine.Tracks.AddAudio(), pads = r.Engine.Tracks.AddAudio(), vocal = r.Engine.Tracks.AddAudio();
        (bass.Name, pads.Name, vocal.Name) = ("Bass", "Pads", "Lead vocal with a very long track name");
        foreach (var t in new[] { bass, pads, vocal }) t.Devices.AddAudioEffectIndex(Filter);
        void Range(MidiMapping m, double lo, double hi, bool invert = false) => r.Learn.SetMappingRange(r.Learn.Mappings.ToList().IndexOf(m), lo, hi, invert);
        r.Map(MidiTarget.TransportPlay, "Play", MidiSourceKind.Note, 94);
        r.Map(MidiTarget.TransportRecord, "Record", MidiSourceKind.Note, 95);
        Range(r.Map(MidiTarget.MasterVolume, "Master Volume", MidiSourceKind.Cc, 7, 15), 0, 0.8);
        Range(r.Map(MidiTarget.DeviceParam(bass.Id, 0, 0), "Cutoff", MidiSourceKind.Cc, 74), 0.2, 0.85);
        Range(r.Map(MidiTarget.DeviceParam(bass.Id, 0, 1), "Resonance", MidiSourceKind.Cc, 71), 0, 0.6, true);
        r.Map(MidiTarget.TrackSend(bass.Id, 0), "Send A", MidiSourceKind.Phone, PhoneControls.XyX, 0, bass.Id);
        r.Map(MidiTarget.TrackMute(bass.Id), "Mute", MidiSourceKind.Note, 36, 9);
        Range(r.Map(MidiTarget.DeviceParam(pads.Id, 0, 2), "Dry/wet", MidiSourceKind.Gamepad, GamepadControls.AxisId(GamepadAxis.RightTrigger)), 0, 0.45);
        Range(r.Map(MidiTarget.TrackPan(pads.Id), "Track Pan", MidiSourceKind.Gamepad, GamepadControls.AxisId(GamepadAxis.LeftX)), 0.25, 0.75);
        r.Map(MidiTarget.TrackSend(pads.Id, 0), "Send A", MidiSourceKind.Phone, PhoneControls.Macro1);
        r.Map(MidiTarget.SessionSceneLaunch(0), "Launch", MidiSourceKind.Gamepad, (int)GamepadButton.DpadUp);
        Range(r.Map(MidiTarget.DeviceParam(vocal.Id, 0, 3), "Formant shift amount, upper voice", MidiSourceKind.Cc, 102, 15), 0.4, 0.6);
        r.Map(MidiTarget.TrackVolume(vocal.Id), "Track Volume", MidiSourceKind.Phone, PhoneControls.TiltY, 0, vocal.Id);
        r.Map(MidiTarget.TrackPan(vocal.Id), "Track Pan", MidiSourceKind.Note, 127, 15);
    }

    private static void Shots(Action pump, string folder)
    {
        Directory.CreateDirectory(folder);
        using var r = new Rig(pump, height: 660);
        void Shot(string name) { pump(); r.Window.CaptureRenderedFrame()?.Save(Path.Combine(folder, name + ".png")); }
        Shot("empty");
        Fill(r);
        foreach (string theme in new[] { "studio-light", "ember-graphite", "ember-paper", "studio-dark" })
        {
            NotaThemeService.Set(new AppearanceChoice(false, theme, theme, theme));
            Shot(theme);
        }
        var bar = Part<RangeSliderTrack>(r.Rows.First(x => x.Shown!.Target == "Cutoff"));
        r.Window.MouseDown(r.At(bar, 0.84), MouseButton.Left);
        r.Window.MouseMove(r.At(bar, 0.7), RawInputModifiers.LeftMouseButton);
        Shot("drag");
        r.Window.MouseUp(r.At(bar, 0.7), MouseButton.Left);
        r.Window.MouseMove(new Point(400, 10));
        Part<ToggleSwitch>(r.Rows.First(x => x.Shown!.Target == "Cutoff")).Focus(NavigationMethod.Tab);
        Shot("keyboard");
        r.Window.FocusManager?.Focus(null);
        r.Width = 200;
        Shot("width-240");
        r.Width = 120;
        Shot("width-160");
    }
}
