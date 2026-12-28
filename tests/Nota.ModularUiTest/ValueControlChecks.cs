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
using Nota.Application;
using Nota.Application.Mosaic;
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
        yield return () => { var c = new MiniFader(0.5) { Volume = true, Width = 100 }; var p = new Probe("MiniFader (volume)", c, () => c.Value, Right).Hook(h => c.GestureBegin += h, h => c.GestureEnd += h); c.ValueChanged += v => p.Told = v; p.Dragging = () => c.Dragging; p.Field = c.EntryField("v", Pct); return p; };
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
        VolumeScale(check, pump);
        ClipTempo(check, pump);
        Programs(check, pump);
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
            Panel = new StackPanel { Margin = new Thickness(60), Children = { probe.Control, new TextBox { Width = 80, Classes = { "field" } } } };
            Window = new Window { Width = 360, Height = 360, Content = Panel };
            Window.KeyDown += (_, e) => Keys.Add(e.Key);
            CardStage.ShowWithoutTips(Window);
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
        CardStage.ShowWithoutTips(window);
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

            // Going round a loop, a controller writes over its points: as many as before, and no edit counted.
            int looped = other.Automation.Add(AutomationTarget.Pan, -1, -1);
            other.Automation.SetPoints(looped, [new(0, 0.2f), new(4, 0.2f)]);
            var written = new AutomationPoint[] { new(0, 0.8f), new(4, 0.8f) };
            engine.History.Clear();
            Thread.Sleep(600);
            s.Press(); s.Move(); Play();
            during = Lane();
            engine.History.Suspend();
            other.Automation.SetPoints(looped, written);
            engine.History.Resume();
            s.Down(PhysicalKey.Escape); s.Up(PhysicalKey.Escape); s.Release();
            pump();
            check(during != was && Lane() == was && other.Automation.GetPoints(looped).SequenceEqual(written),
                $"Esc keeps what a controller wrote over its own points ({string.Join(" ", other.Automation.GetPoints(looped).Select(p => p.Value))})");
            other.Automation.Remove(looped);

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

    // The clip's tempo is written on release. A click and a drag taken back write nothing.
    private static void ClipTempo(Action<bool, string> check, Action pump)
    {
        const System.Reflection.BindingFlags Private = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        string wav = Path.Combine(Path.GetTempPath(), "nota-tempo-" + Guid.NewGuid().ToString("N") + ".wav");
        EditorRegressionChecks.WriteTone(wav);
        try
        {
            using var engine = new Engine();
            engine.Audio.Stop();
            var track = engine.Tracks.AddAudio();
            int clip = track.Clips.AddAudio(wav, 0);
            int edits = 0;
            var editor = new AudioClipEditorView(engine, track, clip, NotaPalette.Accent, () => edits++);
            // As after Detect tempo and Warp off.
            typeof(AudioClipEditorView).GetField("_detectedBpm", Private)!.SetValue(editor, 100.0);
            typeof(AudioClipEditorView).GetMethod("SyncTempo", Private)!.Invoke(editor, null);
            var tempo = (DragNumber)typeof(AudioClipEditorView).GetField("_tempo", Private)!.GetValue(editor)!;
            var window = new Window { Width = 1300, Height = 1000, Content = editor };
            CardStage.ShowWithoutTips(window);
            pump();
            tempo.BringIntoView();
            pump();
            bool Warped() => (bool)typeof(AudioClipEditorView).GetField("_warpEnabled", Private)!.GetValue(editor)!;
            string State() => $"warp {Warped()}, {edits} edits, {tempo.Value:0.##} BPM";
            var at = tempo.TranslatePoint(new Point(tempo.Bounds.Width / 2, tempo.Bounds.Height / 2), window)!.Value;
            window.MouseDown(at, MouseButton.Left);
            window.MouseUp(at, MouseButton.Left);
            pump();
            check(!Warped() && edits == 0, $"clip tempo: a click leaves Warp off ({State()})");
            Thread.Sleep(600);   // not a double click
            window.MouseDown(at, MouseButton.Left);
            window.MouseMove(at - new Vector(0, 30), RawInputModifiers.LeftMouseButton);
            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            window.KeyReleaseQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            window.MouseUp(at, MouseButton.Left);
            pump();
            check(!Warped() && edits == 0 && tempo.Value == 100, $"clip tempo: so does a drag that Esc took back ({State()})");
            Thread.Sleep(600);
            window.MouseDown(at, MouseButton.Left);
            window.MouseMove(at - new Vector(0, 30), RawInputModifiers.LeftMouseButton);
            window.MouseUp(at, MouseButton.Left);
            pump();
            check(Warped() && edits == 1, $"clip tempo: one that is kept turns it on ({State()})");
            window.Close();
            pump();
        }
        finally { File.Delete(wav); }
    }

    // The sampler's slicing and Mosaic's zones are written on release too. A drag taken back leaves the program,
    // with its hand-made cuts, and the undo history alone.
    private static void Programs(Action<bool, string> check, Action pump)
    {
        string wav = Path.Combine(Path.GetTempPath(), "nota-slices-" + Guid.NewGuid().ToString("N") + ".wav");
        EditorRegressionChecks.WriteTone(wav);
        try
        {
            foreach (var (name, tab) in new[] { ("Sampler", 0), ("Mosaic", 0), ("Mosaic", 1), ("Mosaic", 2), ("Mosaic", 3) })
            {
                using var engine = new Engine();
                engine.Audio.Stop();
                Track track;
                if (name == "Sampler")
                {
                    track = engine.Tracks.AddSampler(wav, 60, false);
                    track.SetInstrumentStateUndoable(new SamplerSliceProgram { Enabled = true, Bpm = 120, Cuts = [new(2400, true)] }.Encode());
                }
                else
                {
                    track = engine.Tracks.AddInstrument(InstrumentKind.Mosaic);
                    track.SetMosaicProgram(MosaicProgram.Single(wav, 60, "One zone").Serialize());
                    SpinWait.SpinUntil(() => track.TryGetMosaicStatus(out var status) && status.State == 2, 5000);
                    var ui = MosaicInstrumentCard.Ui(engine.ProjectGeneration, track.Id);
                    (ui.Tab, ui.Zone) = (tab, 0);
                }
                var ticks = new List<Action>();
                var context = new DeviceCardContext(track.Id, ticks.Add, () => { }, (_, _, _, _) => { }, v => ticks.Add(v),
                    _ => { }, () => 0, _ => { }, _ => { }, () => { }, () => { }, _ => { }, () => { },
                    targetTrack: track, tracks: engine.Tracks, audio: engine.Audio, history: engine.History,
                    midi: engine.Midi, transport: engine.Transport, samples: new Nota.Application.Samples.SampleProvenance(engine.Tracks));
                var body = new InstrumentCardFactory().Resolve(track.Devices.InstrumentKind, true).Build(context);
                var window = new Window { Width = 900, Height = 260, Content = body };
                CardStage.ShowWithoutTips(window);
                pump();
                foreach (var tick in ticks) tick();
                pump();
                var faults = new List<string>();
                int tried = 0;
                foreach (var c in body.GetVisualDescendants().OfType<Control>().Where(c => (c is Knob or DragNumber || Number(c) is not null) && c.IsEffectivelyVisible && c.IsEffectivelyEnabled).ToList())
                {
                    var at = c.TranslatePoint(new Point(c.Bounds.Width / 2, c.Bounds.Height / 2), window)!.Value;
                    ulong edits = engine.History.EditCount;
                    string? shown = Number(c)?.Text;
                    window.MouseDown(at, MouseButton.Left);
                    window.MouseMove(at - new Vector(0, 25), RawInputModifiers.LeftMouseButton);
                    window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
                    window.KeyReleaseQwerty(PhysicalKey.Escape, RawInputModifiers.None);
                    window.MouseUp(at, MouseButton.Left);
                    pump(); Thread.Sleep(30); pump();
                    tried++;
                    if (engine.History.EditCount != edits) faults.Add($"{c.GetType().Name} {tried} ({(c is Knob k ? k.Value : c is DragNumber d ? d.Value : 0):0.##})");
                    if (Number(c)?.Text != shown) faults.Add($"{shown} became {Number(c)?.Text}");
                }
                window.Close();
                pump();
                check(tried > 0 && faults.Count == 0, $"{name}{(name == "Mosaic" ? $" tab {tab}" : "")}: Esc during a drag writes nothing ({tried} controls; {string.Join(", ", faults)})");
            }
        }
        finally { File.Delete(wav); }
    }

    // Mosaic's own number boxes.
    private static TextBlock? Number(Control c) => c is Border { Child: TextBlock text, Cursor: { } cursor } && cursor.ToString() == "SizeNorthSouth" ? text : null;

    // Every volume fader puts a level at the same point of its travel, with room for the quiet ones (#452).
    private static void VolumeScale(Action<bool, string> check, Action pump)
    {
        static double Gain(double db) => Math.Pow(10, db / 20);
        string places = string.Join(" ", new[] { -40.0, -20, -10, 0 }.Select(db => FaderScale.Frac(Gain(db)).ToString("0.00", CultureInfo.InvariantCulture)));
        check(places == "0.19 0.41 0.60 0.87", $"−40, −20, −10 and 0 dB stand at {places} of the travel");
        check(Enumerable.Range(0, 1001).All(i => Math.Abs(FaderScale.Frac(FaderScale.Gain(i / 1000.0)) - i / 1000.0) < 1e-9)
            && FaderScale.Gain(0) == 0 && FaderScale.Gain(1) == FaderScale.Max, "a place read back is the same place, silence and the top included");
        check(FaderScale.Moved(0.0009, 0) && FaderScale.Moved(1e-12, 0) && !FaderScale.Moved(1, 1.0001), "a fade is followed down to silence");

        string marks = string.Join(" ", FaderMarks.Places(214, 9).Select(m => $"{m.Text}@{m.Y:0}"));
        check(marks == "0@32 −12@97 −48@179 +3.5@7", $"the Mixer's marks stand level with the cap at their volume ({marks})");
        check(FaderMarks.Places(60, 9).Select(m => m.Text).SequenceEqual(["0", "−12", "−48"]), "and a short fader leaves out the mark that has no room");

        var bar = new MiniFader(Gain(-20)) { Volume = true, Width = 200 };
        var tall = new VFader(Gain(-20), Brushes.White) { Height = 214 };   // 200 of travel under its cap
        double from = FaderScale.Frac(Gain(-20));
        using (var s = new Stage(new Probe("bar", bar, () => bar.Value, new Vector(20, 0)), pump))
        {
            s.Press(); s.Move();
            check(Math.Abs(FaderScale.Frac(bar.Value) - from - 0.1) < 1e-6, "a volume bar's line follows the pointer along it");
            s.Release();
        }
        using (var s = new Stage(new Probe("tall", tall, () => tall.Value, new Vector(0, -20)), pump))
        {
            s.Press(); s.Move();
            check(Math.Abs(FaderScale.Frac(tall.Value) - from - 0.1) < 1e-6, "and the Mixer fader's cap");
            s.Release();
        }
        var quiet = new MiniFader(Gain(-50)) { Volume = true, Width = 200 };
        using (var s = new Stage(new Probe("quiet", quiet, () => quiet.Value, new Vector(-1, 0)), pump))
        {
            s.Press();
            int stuck = 0;
            for (int i = 1; i <= 20; i++)
            {
                double was = quiet.Value;
                s.Move(i, RawInputModifiers.LeftMouseButton | RawInputModifiers.Shift);
                if (quiet.Value >= was) stuck++;
            }
            check(stuck == 0, $"a fine drag at −50 dB moves at every pixel ({stuck} of 20 did not)");
            s.Move(200);
            check(quiet.Value == 0, "and the left end is silence");
            s.Release(200);
        }
        var send = new MiniFader(0.5, 1);
        check(send.EntryField("v", v => $"{v}").Get() == 0.5, "a send stays even in its value");
    }

    // The bar's default is set after its constructor ran: the menu must still know it.
    private static void BarReset(Action<bool, string> check, Action pump)
    {
        var bar = new ValueBar(0.5, v => v.ToString("0.00", CultureInfo.InvariantCulture)) { Width = 80, Default = 0.25 };
        var window = new Window { Width = 200, Height = 100, Content = bar };
        CardStage.ShowWithoutTips(window);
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
        CardStage.ShowWithoutTips(window);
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
