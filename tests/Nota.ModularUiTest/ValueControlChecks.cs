// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The knobs, faders and bars under the hand (#1247, 054): a drag ends once however it ends, Esc puts
// the value back and lets go, only the left button drags, and typing what a drag shows sets the same.

using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Nota.App;
using Nota.Application.Editing;
using Nota.Engine;
using Nota.Presentation;

internal static class ValueControlChecks
{
    // One control under test: its value now, and what it told its owner.
    private sealed class Probe(string name, Control control, Func<double> value, Vector drag)
    {
        public readonly string Name = name;
        public readonly Control Control = control;
        public readonly Func<double> Value = value;
        public readonly Vector Drag = drag;
        public ValueField? Field;
        public Func<bool>? Dragging;
        public int Began, Ended;
        public double Told = double.NaN;
        public Probe Hook(Action<Action> begin, Action<Action> end) { begin(() => Began++); end(() => Ended++); return this; }
        public string Gestures => $"{Began}/{Ended}";
    }

    private static readonly Vector Up = new(0, -21), Right = new(21, 0);

    private static IEnumerable<Func<Probe>> Controls()
    {
        static string Pct(double n) => Math.Round(n * 100).ToString(CultureInfo.InvariantCulture) + " %";
        yield return () => { var c = new Knob(0.5) { Format = Pct }; var p = new Probe("Knob", c, () => c.Value, Up).Hook(h => c.GestureBegin += h, h => c.GestureEnd += h); c.ValueChanged += v => p.Told = v; p.Dragging = () => c.Dragging; p.Field = c.EntryField("v"); return p; };
        yield return () => { var c = new DragNumber(120, 20, 300, 0.5, "0.00", dragSnap: 1) { Width = 60 }; var p = new Probe("DragNumber", c, () => c.Value, Up).Hook(h => c.GestureBegin += h, h => c.GestureEnd += h); c.ValueChanged += v => p.Told = v; return p; };
        yield return () => { var c = new MiniFader(0.5, 1) { Width = 100 }; var p = new Probe("MiniFader", c, () => c.Value, Right).Hook(h => c.GestureBegin += h, h => c.GestureEnd += h); c.ValueChanged += v => p.Told = v; p.Dragging = () => c.Dragging; p.Field = c.EntryField("v", Pct); return p; };
        yield return () => { var c = new VFader(0.5, Brushes.White) { Height = 140 }; var p = new Probe("VFader", c, () => c.Value, Up).Hook(h => c.GestureBegin += h, h => c.GestureEnd += h); c.ValueChanged += v => p.Told = v; p.Dragging = () => c.Dragging; p.Field = c.EntryField("v", Pct, 1); return p; };
        yield return () => { var c = new MeterFader(0.5) { Height = 140 }; var p = new Probe("MeterFader", c, () => c.Value, Up).Hook(h => c.GestureBegin += h, h => c.GestureEnd += h); c.ValueChanged += v => p.Told = v; p.Dragging = () => c.Dragging; p.Field = c.EntryField("v", Pct, 1); return p; };
        yield return () => { var c = new PanBar(0.2); var p = new Probe("PanBar", c, () => c.Pan, Up).Hook(h => c.GestureBegin += h, h => c.GestureEnd += h); c.PanChanged += v => p.Told = v; p.Dragging = () => c.Dragging; p.Field = c.EntryField("v"); return p; };
        yield return () => { var c = new PanKnob(0.2); var p = new Probe("PanKnob", c, () => c.Pan, Up).Hook(h => c.GestureBegin += h, h => c.GestureEnd += h); c.PanChanged += v => p.Told = v; p.Dragging = () => c.Dragging; p.Field = c.EntryField("v", Pct); return p; };
        yield return () => { var c = new SliderTrack { Norm = 0.5, Width = 100 }; var p = new Probe("SliderTrack", c, () => c.Norm, Right).Hook(h => c.GestureBegin += h, h => c.GestureEnd += h); c.Changed += v => p.Told = v; p.Dragging = () => c.Dragging; return p; };
        yield return () => { var c = new RangeSliderTrack { Lo = 0.4, Hi = 0.9, Width = 100 }; var p = new Probe("RangeSliderTrack", c, () => c.Lo, Right).Hook(h => c.GestureBegin += _ => h(), h => c.GestureEnd += _ => h()); c.Changed += (k, v) => { p.Told = v; if (k == 0) c.Lo = v; else c.Hi = v; }; p.Dragging = () => c.Dragging; return p; };
        yield return () => { double db = 1.234; var c = new LvGainFader { Height = 100, Value = () => db }; c.Set(db, 12, manual: true, on: true); var p = new Probe("LvGainFader", c, () => db, Up).Hook(h => c.GestureBegin += h, h => c.GestureEnd += h); c.Changed += v => { p.Told = db = v; c.Set(v, 12, true, true); }; p.Dragging = () => c.Dragging; return p; };
        yield return () => { var c = new ValueBar(0.5, Pct) { Width = 80, Default = 0.25 }; var p = new Probe("ValueBar", c, () => c.Value, Up).Hook(h => c.GestureBegin += h, h => c.GestureEnd += h); c.ValueChanged += v => p.Told = v; p.Dragging = () => c.Dragging; return p; };
        yield return () => { var c = new PerformWheel { Norm = 0.5, Height = 100 }; var p = new Probe("PerformWheel", c, () => c.Norm, Up).Hook(h => c.GestureBegin += h, h => c.GestureEnd += h); c.ValueChanged += v => p.Told = v; p.Dragging = () => c.Dragging; p.Field = c.EntryField("v", Pct); return p; };
        // The handles of two graphs. Told where they are by their owner, as the cards do.
        yield return () =>
        {
            double low = 0.6;
            var c = new ReverbToneView { Width = 300, Height = 100 };
            void Set() => c.Set(2, 0.5, 0.6, 0, false, 20 * Math.Pow(50, low), 20000, true, [], 0, false, 48000);
            typeof(CutHandleGraph).GetProperty("Value")?.SetValue(c, (Func<int, double>)(_ => low));
            Set();
            var p = new Probe("ReverbToneView", c, () => low, Right).Hook(h => c.GestureBegin += _ => h(), h => c.GestureEnd += _ => h());
            c.Changed += (_, v) => { p.Told = low = v; Set(); }; p.Dragging = () => c.Dragging; return p;
        };
        yield return () =>
        {
            double target = 0.6;
            var c = new LvHistoryView { Width = 300, Height = 100, Value = () => target };
            var p = new Probe("LvHistoryView", c, () => target, Up).Hook(h => c.GestureBegin += h, h => c.GestureEnd += h);
            c.Changed += v => p.Told = target = v; p.Dragging = () => c.Dragging; return p;
        };
        yield return () => { double cut = 0.4; var c = new AutoFilterCurve { Width = 300, Height = 100 }; c.Set(cut, 0.3, 0, 0, false); var p = new Probe("AutoFilterCurve", c, () => cut, Right).Hook(h => c.GestureBegin += h, h => c.GestureEnd += h); c.CutoffChanged += v => p.Told = cut = v; p.Dragging = () => c.Dragging; return p; };
        yield return () => { double amount = 0.4; var c = new AfEnvView { Width = 300, Height = 100, StartV = () => amount }; var p = new Probe("AfEnvView", c, () => amount, Up).Hook(h => c.GestureBegin += h, h => c.GestureEnd += h); c.DragV += v => p.Told = amount = v; p.Dragging = () => c.Dragging; return p; };
        yield return () => { double threshold = -18; var c = new CompTransferView { Width = 100, Height = 100 }; c.Set(threshold, 3, 6, 48, double.NaN); var p = new Probe("CompTransferView", c, () => threshold, Right).Hook(h => c.GestureBegin += h, h => c.GestureEnd += h); c.Changed += (v, _) => p.Told = threshold = v; p.Dragging = () => c.Dragging; return p; };
        yield return () => { double hz = 250; var c = new CompKeyView { Width = 300, Height = 100 }; c.SetFilter(hz, 19000, 1, false); var p = new Probe("CompKeyView", c, () => hz, Right).Hook(h => c.GestureBegin += _ => h(), h => c.GestureEnd += _ => h()); c.FreqChanged += (_, v) => p.Told = hz = v; p.Dragging = () => c.Dragging; return p; };
        yield return () => { double db = 1.5; var c = new Eq3Fader { Width = 40, Height = 100 }; c.Set(db, false, 6, -24, Brushes.White); var p = new Probe("Eq3Fader", c, () => db, Up).Hook(h => c.GestureBegin += h, h => c.GestureEnd += h); c.Changed += v => p.Told = db = v; p.Dragging = () => c.Dragging; return p; };
        yield return () => { double db = 1.5; var c = new Eq3Graph { Width = 300, Height = 100 }; c.Set(0, db, 0, false, false, false, 100, 8000, false, false); var p = new Probe("Eq3Graph", c, () => db, Up).Hook(h => c.GainBegin += _ => h(), h => c.GainEnd += _ => h()); c.GainChanged += (_, v) => p.Told = db = v; return p; };
        yield return () => { double hz = 640; var c = new VocoderGraph { Width = 300, Height = 100 }; c.Set(new float[100], 100, hz, 15000, true, true); var p = new Probe("VocoderGraph", c, () => hz, Right).Hook(h => c.GestureBegin += _ => h(), h => c.GestureEnd += _ => h()); c.EdgeChanged += (_, v) => p.Told = hz = v; return p; };
    }

    public static void Run(Action<bool, string> check, Action pump, string? shots)
    {
        foreach (var make in Controls())
        {
            Cancelled(make(), check, pump);
            Released(make(), check, pump);
            Removed(make(), check, pump);
            OtherButtons(make(), check, pump);
            Typed(make, check, pump);
        }
        Undo(check, pump);
        BarReset(check, pump);
        NearCentre(check, pump);
        KeyboardGone(check, pump);
        Recorded(check, pump);
        if (shots is not null) Shoot(pump, shots);
    }

    private sealed class Stage : IDisposable
    {
        public readonly Window Window;
        public readonly StackPanel Panel;
        public readonly Probe Probe;
        public readonly List<Key> Keys = [];   // the keys that got as far as the window
        private readonly Point _from;
        private readonly Action _pump;

        public Stage(Probe probe, Action pump)
        {
            (Probe, _pump) = (probe, pump);
            probe.Control.HorizontalAlignment = HorizontalAlignment.Left;
            Panel = new StackPanel { Margin = new Thickness(60), Children = { probe.Control, new TextBox { Width = 80 } } };
            Window = new Window { Width = 360, Height = 360, Content = Panel };
            Window.KeyDown += (_, e) => Keys.Add(e.Key);
            Window.Show();
            pump();
            _from = probe.Control.TranslatePoint(new Point(probe.Control.Bounds.Width * 0.5, probe.Control.Bounds.Height / 2), Window)!.Value;
        }

        public void Press(MouseButton button = MouseButton.Left) { Window.MouseDown(_from, button); _pump(); }
        public void Move(double by = 1, RawInputModifiers held = RawInputModifiers.LeftMouseButton) { Window.MouseMove(_from + Probe.Drag * by, held); _pump(); }
        public void Release(double by = 1, MouseButton button = MouseButton.Left) { Window.MouseUp(_from + Probe.Drag * by, button); _pump(); }
        public void Down(PhysicalKey key) { Window.KeyPressQwerty(key, RawInputModifiers.None); _pump(); }
        public void Up(PhysicalKey key) { Window.KeyReleaseQwerty(key, RawInputModifiers.None); _pump(); }
        public void Dispose() { Window.Close(); _pump(); }
    }

    private static void Cancelled(Probe p, Action<bool, string> check, Action pump)
    {
        using var s = new Stage(p, pump);
        double start = p.Value();
        s.Press();
        s.Move();
        double moved = p.Value();
        s.Down(PhysicalKey.Escape);
        check(moved != start && p.Value() == start && p.Told == start, $"{p.Name}: Esc puts the value back ({start:0.###} -> {moved:0.###} -> {p.Value():0.###}, told {p.Told:0.###})");
        check(p.Gestures == "1/1" && p.Dragging?.Invoke() is null or false, $"{p.Name}: and ends the drag once ({p.Gestures})");
        s.Move(2);
        check(p.Value() == start, $"{p.Name}: the pointer, still down, moves nothing more ({p.Value():0.###})");
        s.Down(PhysicalKey.Escape);
        check(s.Keys.Count == 0, $"{p.Name}: Esc held down goes no further ({s.Keys.Count})");
        s.Up(PhysicalKey.Escape);
        s.Release(2);
        check(p.Gestures == "1/1", $"{p.Name}: letting go of the button after it ends nothing again ({p.Gestures})");
        s.Down(PhysicalKey.Escape);
        s.Up(PhysicalKey.Escape);
        check(s.Keys is [Key.Escape], $"{p.Name}: the next Esc is the window's ({s.Keys.Count})");
        Thread.Sleep(600);   // or it is a double-click
        s.Press(); s.Move(); s.Release();
        check(p.Value() != start && p.Gestures == "2/2", $"{p.Name}: and the control drags again ({p.Value():0.###}, {p.Gestures})");
    }

    private static void Released(Probe p, Action<bool, string> check, Action pump)
    {
        using var s = new Stage(p, pump);
        s.Press(); s.Move();
        double moved = p.Value();
        s.Release();
        check(p.Value() == moved && p.Gestures == "1/1", $"{p.Name}: a release keeps the value and ends the drag once ({p.Gestures})");
    }

    private static void Removed(Probe p, Action<bool, string> check, Action pump)
    {
        using var s = new Stage(p, pump);
        s.Press(); s.Move();
        s.Panel.Children.Remove(p.Control);
        pump();
        s.Move(2);
        s.Release(2);
        check(p.Gestures == "1/1", $"{p.Name}: removed under the hand, the drag ends once ({p.Gestures})");
    }

    private static void OtherButtons(Probe p, Action<bool, string> check, Action pump)
    {
        using var s = new Stage(p, pump);
        double start = p.Value();
        s.Press(MouseButton.Right); s.Move(1, RawInputModifiers.RightMouseButton); s.Release(1, MouseButton.Right);
        check(p.Value() == start && p.Gestures == "0/0", $"{p.Name}: the right button drags nothing ({p.Value():0.###}, {p.Gestures})");
        s.Down(PhysicalKey.Escape); s.Up(PhysicalKey.Escape);   // a menu it may have opened
        s.Press(); s.Move(); s.Press(MouseButton.Right); s.Release(1, MouseButton.Right); s.Release();
        check(p.Began == p.Ended, $"{p.Name}: the right button during a drag leaves no gesture open ({p.Gestures})");
    }

    // Case 1: the text a drag leaves on the read-out, typed into another copy, sets what the read-out shows.
    private static void Typed(Func<Probe> make, Action<bool, string> check, Action pump)
    {
        var dragged = make();
        if (dragged.Field is not { } from) return;
        using (var s = new Stage(dragged, pump)) { s.Press(); s.Move(); s.Release(); }
        string shown = from.TextAt(from.Get());
        var typed = make();
        ValueEntry.Commit(typed.Field!, shown);
        string now = typed.Field!.TextAt(typed.Field.Get());
        check(now == shown && typed.Gestures == "1/1", $"{typed.Name}: typing \"{shown}\" shows \"{now}\", as one gesture ({typed.Gestures})");
    }

    // A volume dragged and dropped with Esc is not an edit.
    private static void Undo(Action<bool, string> check, Action pump)
    {
        using var engine = new Engine();
        engine.Audio.Stop();
        var track = engine.Tracks.AddInstrument();
        pump();
        float Volume() => track.TryGetSnapshot(out var now) ? now.Volume : -1;
        double was = Volume();
        MiniFader Fader()
        {
            var fader = new MiniFader(Volume()) { Width = 100 };
            var undo = new MixGesture(engine.Mixer, MixGestureTarget.Volume(track.Id));
            fader.GestureBegin += undo.Begin;
            fader.GestureEnd += undo.End;
            fader.ValueChanged += v => undo.Change(v, x => track.SetVolume((float)x));
            return fader;
        }
        engine.History.Clear();
        using (var s = new Stage(new Probe("volume", Fader(), () => Volume(), -Right), pump))
        {
            s.Press(); s.Move();
            double during = Volume();
            s.Down(PhysicalKey.Escape); s.Up(PhysicalKey.Escape); s.Release();
            check(during != was && Math.Abs(Volume() - was) < 1e-6 && !engine.History.CanUndo,
                $"a volume drag dropped with Esc leaves no undo step ({was:0.###} -> {during:0.###} -> {Volume():0.###}, {engine.History.CanUndo})");
            s.Press(); s.Move(); s.Release();
            double kept = Volume();
            check(engine.History.Undo() && Math.Abs(Volume() - was) < 1e-6 && !engine.History.CanUndo, $"one kept is one step ({was:0.###} -> {kept:0.###} -> {Volume():0.###})");
        }
    }

    // A pan inside the drag's centre detent comes back as it was.
    private static void NearCentre(Action<bool, string> check, Action pump)
    {
        var pan = new PanBar(0.02);
        using var s = new Stage(new Probe("PanBar", pan, () => pan.Pan, Up), pump);
        s.Press(); s.Move();
        s.Down(PhysicalKey.Escape); s.Up(PhysicalKey.Escape); s.Release();
        check(pan.Pan == 0.02, $"PanBar: Esc brings back a pan just off the centre ({pan.Pan:0.###})");
    }

    // Esc let go over another app: this window never sees it, and the next Esc is a new press.
    private static void KeyboardGone(Action<bool, string> check, Action pump)
    {
        var knob = new Knob(0.5);
        using var s = new Stage(new Probe("Knob", knob, () => knob.Value, Up), pump);
        s.Press(); s.Move();
        s.Down(PhysicalKey.Escape); s.Release();
        var platform = s.Window.PlatformImpl!;
        ((Action?)platform.GetType().GetProperty("Deactivated")!.GetValue(platform))?.Invoke();
        ((Action?)platform.GetType().GetProperty("Activated")!.GetValue(platform))?.Invoke();
        pump();
        s.Down(PhysicalKey.Escape); s.Up(PhysicalKey.Escape);
        check(s.Keys is [Key.Escape], $"Knob: after another app had the keyboard, Esc is a new press ({s.Keys.Count})");
    }

    // A drag that records automation: kept, it is one step; dropped with Esc, the lane is as it was.
    private static void Recorded(Action<bool, string> check, Action pump)
    {
        var vm = App.Services.GetRequiredService<MainWindowViewModel>();
        var engine = vm.Engine;
        engine.Audio.Stop();
        var window = new MainWindow { DataContext = vm };
        window.Show();
        pump();
        var track = engine.Tracks.AddInstrument();
        int lane = track.Automation.Add(AutomationTarget.Volume, -1, -1);
        AutomationPoint[] drawn = [new(0, 0.4f), new(64, 0.4f)];
        track.Automation.SetPoints(lane, drawn);
        engine.History.Clear();
        string Lane() => string.Join(" ", track.Automation.GetPoints(lane).Select(p => $"{p.Beat:0.#}:{p.Value:0.##}"));
        string was = Lane();
        Probe Volume()
        {
            var fader = new MiniFader(0.4) { Width = 100 };
            var undo = new MixGesture(engine.Mixer, MixGestureTarget.Volume(track.Id));
            fader.GestureBegin += () => { engine.Automation.BeginWrite(track, AutomationTarget.Volume, -1, -1, ""); undo.Begin(); };
            fader.GestureEnd += () => { engine.Automation.EndWrite(track, AutomationTarget.Volume, -1, -1, ""); undo.End(); };
            fader.ValueChanged += v => undo.Change(v, x => track.SetVolume((float)x));
            return new("volume", fader, () => fader.Value, Right);
        }
        var block = new float[4096];
        void Play() { for (int i = 0; i < 12; i++) { engine.RenderOffline(block, 2048, 48000); engine.Poll(); } pump(); }
        engine.Automation.IsRecording = true;
        engine.Transport.Play();
        Play();
        using (var s = new Stage(Volume(), pump))
        {
            s.Press(); s.Move(); Play();
            string during = Lane();
            s.Down(PhysicalKey.Escape); s.Up(PhysicalKey.Escape); s.Release();
            pump();
            check(during != was && Lane() == was && !engine.History.CanUndo && !engine.History.CanRedo,
                $"Esc takes back the automation a drag recorded ({was} -> {during} -> {Lane()}, undo {engine.History.CanUndo})");
            Thread.Sleep(600);
            s.Press(); s.Move(); Play(); s.Release();
            string kept = Lane();
            check(kept != was && engine.History.Undo() && Lane() == was && !engine.History.CanUndo, $"one kept is one undo step ({kept} -> {Lane()}, undo {engine.History.CanUndo})");
        }
        // What else changed during the drag is not the drag's to take back.
        var other = engine.Tracks.AddInstrument();
        int clip = other.Clips.AddMidi(0, 4);
        engine.History.Clear();
        using (var s = new Stage(Volume(), pump))
        {
            Thread.Sleep(600);
            s.Press(); s.Move(); Play();
            other.Clips.Remove(clip);
            string during = Lane();
            s.Down(PhysicalKey.Escape); s.Up(PhysicalKey.Escape); s.Release();
            pump();
            bool gone = !other.Clips.TryGetSnapshot(0, out _);
            check(during != was && Lane() == was && gone, $"Esc keeps an edit made during the drag ({was} -> {during} -> {Lane()}, clip gone {gone})");
            check(engine.History.Undo() && other.Clips.TryGetSnapshot(0, out _) && Lane() == was, $"and Undo takes that edit back alone ({Lane()})");

            // A knob on a controller keeps writing its own lane, begun before the drag.
            engine.History.Clear();
            engine.Automation.BeginWrite(other, AutomationTarget.Pan, -1, -1, "", latch: true);
            other.SetPan(0.5f);
            Play();
            int Pan() => other.Automation.GetPoints(0).Length;
            int turned = Pan();
            Thread.Sleep(600);
            s.Press(); s.Move(); Play();
            int more = Pan();
            s.Down(PhysicalKey.Escape); s.Up(PhysicalKey.Escape); s.Release();
            pump();
            check(turned > 0 && more > turned && Pan() >= more && Lane() == was, $"and what a controller records meanwhile ({turned} -> {more} -> {Pan()} points)");
        }
        // A node on an EQ graph is three values, so three lanes. The controller above lets go when playback stops.
        engine.Transport.Stop();
        Play();
        engine.Transport.Play();
        Play();
        var mixed = engine.Tracks.AddInstrument();
        mixed.Devices.AddAudioEffect(0)!.TryGetIndex(out int eq);
        var card = new EffectCardEditing(CurveChecks.Card(engine, mixed), eq, null, null);
        for (int band = 0; band < Eq8.Bands; band++) card.Set(Eq8.P(band, 0), 0);
        foreach (var (field, value) in new[] { (0, 1f), (1, EqMath.Bell), (2, (float)EqMath.NToFreq(0.5)), (3, 0f), (4, 2f) }) card.Set(Eq8.P(1, field), value);
        Probe Node() => new("node", new Eq8Curve(card) { Width = 300, Height = 100 }, () => card.Get(Eq8.P(1, 2)), new Vector(21, -21));
        string Eq() => string.Join(" ", Enumerable.Range(2, 3).Select(f => $"{card.Get(Eq8.P(1, f)):0.##}"));
        string Lanes() => string.Join(" ", Enumerable.Range(0, mixed.Automation.Count).Select(i => mixed.Automation.GetPoints(i).Length));
        Thread.Sleep(600);
        engine.History.Clear();
        using (var s = new Stage(Node(), pump))
        {
            string before = Eq();
            s.Press(); s.Move(); Play();
            string during = Lanes(), moved = Eq();
            s.Down(PhysicalKey.Escape); s.Up(PhysicalKey.Escape); s.Release();
            pump();
            check(during.Split(' ').Length == 3 && moved != before && Lanes() == "" && Eq() == before && !engine.History.CanUndo,
                $"Esc takes back every lane a node recorded ({during} points -> {(Lanes() is "" ? "none" : Lanes())}, {before} -> {moved} -> {Eq()}, undo {engine.History.CanUndo})");
            Thread.Sleep(600);
            engine.Automation.BeginWrite(other, AutomationTarget.Pan, -1, -1, "", latch: true);
            Play();
            int Pan() => other.Automation.GetPoints(0).Length;
            int turned = Pan();
            s.Press(); s.Move(); other.SetPan(-0.5f); Play();
            during = Lanes();
            s.Down(PhysicalKey.Escape); s.Up(PhysicalKey.Escape); s.Release();
            pump();
            check(during.Split(' ').Length == 3 && Lanes().Replace("0", "").Trim() == "" && Eq() == before && Pan() > turned, $"and no more than those ({during} -> {(Lanes() is "" ? "none" : Lanes())}, a controller's {turned} -> {Pan()})");
        }
        engine.Transport.Stop();
        engine.Poll();
        int lanes = other.Automation.Count;
        var panner = new MiniFader(0.5) { Width = 100 };
        panner.GestureBegin += () => engine.Automation.BeginWrite(track, AutomationTarget.Pan, -1, -1, "");
        panner.GestureEnd += () => engine.Automation.EndWrite(track, AutomationTarget.Pan, -1, -1, "");
        panner.ValueChanged += v => track.SetPan((float)(v * 2 - 1));
        engine.Transport.Play();
        Play();
        using (var s = new Stage(new Probe("pan", panner, () => panner.Value, Right), pump))
        {
            Thread.Sleep(600);
            s.Press(); s.Move(); Play();
            int made = track.Automation.Count;
            other.Clips.AddMidi(8, 4);
            s.Down(PhysicalKey.Escape); s.Up(PhysicalKey.Escape); s.Release();
            pump();
            check(made == 2 && track.Automation.Count == 1 && other.Automation.Count == lanes, $"and a lane the drag made goes ({made} -> {track.Automation.Count})");
        }
        // A meter fader begins its write once it moves: a controller that began in between keeps its recording.
        engine.Transport.Stop();
        engine.Poll();
        var strip = engine.Tracks.AddInstrument();
        var slow = new MeterFader(0.5) { Height = 100 };
        slow.GestureBegin += () => engine.Automation.BeginWrite(strip, AutomationTarget.Volume, -1, -1, "");
        slow.GestureEnd += () => engine.Automation.EndWrite(strip, AutomationTarget.Volume, -1, -1, "");
        slow.ValueChanged += v => strip.SetVolume((float)v);
        int Points(AutomationTarget target) => Enumerable.Range(0, strip.Automation.Count)
            .Where(i => strip.Automation.TryGetInfo(i, out var l) && l.Target == target).Sum(i => strip.Automation.GetPoints(i).Length);
        engine.Transport.Play();
        Play();
        using (var s = new Stage(new Probe("meter", slow, () => slow.Value, Up), pump))
        {
            Thread.Sleep(600);
            s.Press();
            engine.Automation.BeginWrite(strip, AutomationTarget.Pan, -1, -1, "", latch: true);
            Play();
            s.Move(); Play();
            int wrote = Points(AutomationTarget.Volume);
            s.Down(PhysicalKey.Escape); s.Up(PhysicalKey.Escape); s.Release();
            pump();
            check(wrote > 0 && Points(AutomationTarget.Volume) == 0 && Points(AutomationTarget.Pan) > 0,
                $"a controller that began before the drag wrote keeps its recording ({Points(AutomationTarget.Pan)} points, the drag's {wrote} -> {Points(AutomationTarget.Volume)})");
        }
        // A controller that began on a later lane of the same track goes on recording.
        engine.Transport.Stop();
        engine.Poll();
        var fresh = engine.Tracks.AddInstrument();
        var knob = new MiniFader(0.5) { Width = 100 };
        knob.GestureBegin += () => engine.Automation.BeginWrite(fresh, AutomationTarget.Volume, -1, -1, "");
        knob.GestureEnd += () => engine.Automation.EndWrite(fresh, AutomationTarget.Volume, -1, -1, "");
        knob.ValueChanged += v => fresh.SetVolume((float)v);
        engine.Transport.Play();
        Play();
        using (var s = new Stage(new Probe("volume", knob, () => knob.Value, Right), pump))
        {
            Thread.Sleep(600);
            s.Press(); s.Move(); Play();
            engine.Automation.BeginWrite(fresh, AutomationTarget.Pan, -1, -1, "", latch: true);
            Play();
            s.Down(PhysicalKey.Escape); s.Up(PhysicalKey.Escape); s.Release();
            pump();
            int Turned() => Enumerable.Range(0, fresh.Automation.Count).Where(i => fresh.Automation.TryGetInfo(i, out var l) && l.Target == AutomationTarget.Pan).Sum(i => fresh.Automation.GetPoints(i).Length);
            int volume = Enumerable.Range(0, fresh.Automation.Count).Where(i => fresh.Automation.TryGetInfo(i, out var l) && l.Target == AutomationTarget.Volume).Sum(i => fresh.Automation.GetPoints(i).Length);
            int then = Turned();
            Play();
            check(volume == 0 && then > 0 && Turned() > then, $"a controller on a later lane goes on recording ({then} -> {Turned()} points, {volume} left of the drag)");
        }
        engine.Automation.IsRecording = false;
        engine.Transport.Stop();
        typeof(MainWindow).GetField("_closeConfirmed", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.SetValue(window, true);
        window.Close();
        pump();
    }

    // The bar's default is set after its constructor ran: the menu must still know it.
    private static void BarReset(Action<bool, string> check, Action pump)
    {
        var bar = new ValueBar(0.5, v => v.ToString("0.00", CultureInfo.InvariantCulture)) { Width = 80, Default = 0.25 };
        var window = new Window { Width = 200, Height = 100, Content = bar };
        window.Show();
        pump();
        var reset = ValueEntry.MenuItems(bar).OfType<MenuItem>().Last();
        check(reset.IsEnabled, $"ValueBar: Reset to default is there in the menu ({reset.IsEnabled})");
        window.Close();
    }

    private static void Shoot(Action pump, string shots)
    {
        Directory.CreateDirectory(shots);
        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 24, Margin = new Thickness(20) };
        var knob = new Knob(0.5) { VerticalAlignment = VerticalAlignment.Center };
        var fader = new MiniFader(0.5, 1) { Width = 120, VerticalAlignment = VerticalAlignment.Center };
        row.Children.AddRange([knob, fader]);
        var window = new Window { Width = 260, Height = 90, Content = row };
        window.Show();
        pump();
        void Shot(string name) { pump(); window.CaptureRenderedFrame()?.Save(Path.Combine(shots, name + ".png")); }
        var at = fader.TranslatePoint(new Point(60, 8), window)!.Value;
        Shot("rest");
        window.MouseDown(at, MouseButton.Left);
        window.MouseMove(at + new Vector(40, 0), RawInputModifiers.LeftMouseButton);
        Shot("dragged");
        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Shot("escape");
        window.KeyReleaseQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        window.MouseUp(at, MouseButton.Left);
        window.Close();
        pump();
    }
}
