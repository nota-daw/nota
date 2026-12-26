// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Nota.App;
using Nota.Engine;

/// <summary>The MIDI effects' graphs and the rack's bars, on the real cards: what sounds is what is lit, nothing
/// stays lit without data, Esc takes back a drag, and a card at rest is not drawn again.</summary>
internal static class MidiViewChecks
{
    private const int Arp = 0, Chord = 1, Scale = 2, Length = 3, Velocity = 4, Random = 5;
    private static readonly string[] Names = ["Arp", "Chord", "Scale", "Length", "Velocity", "Random"];

    public static void Run(Action<bool, string> check, Action pump)
    {
        Lit(check, pump);
        Dragged(check, pump);
        Racks(check, pump);
        Resting(check, pump);
        Remembered(check, pump);
    }

    private sealed class Card : IDisposable
    {
        public readonly Window Window = new() { Width = 780, Height = 300 };
        public readonly Track Track;
        public Control Body = null!;
        private readonly Engine _engine;
        private readonly Action _pump;
        private readonly Func<DeviceCardContext, Control> _build;
        private readonly Func<EffectRack?>? _nested;
        private readonly List<Action> _ticks = [];
        private bool _again;

        public Card(Engine engine, Track track, Action pump, Func<DeviceCardContext, Control> build, Func<EffectRack?>? nested = null)
        {
            (_engine, Track, _pump, _build, _nested) = (engine, track, pump, build, nested);
            Build();
            Window.Show();
            pump();
            Tick();
        }

        public void Build()
        {
            _again = false;
            _ticks.Clear();
            Body = _build(new DeviceCardContext(Track.Id, _ticks.Add, () => { }, (_, _, _, _) => { }, _ => { }, _ => { }, () => 0, _ => { },
                _ticks.Add, () => { }, () => _again = true, _ => { }, () => { }, targetTrack: Track, nestedDrumRack: _nested?.Invoke(), tracks: _engine.Tracks, midi: _engine.Midi,
                transport: _engine.Transport, audio: _engine.Audio, mixer: _engine.Mixer, history: _engine.History));
            Window.Content = new Border { Width = 700, Height = 240, Margin = new Thickness(20), Child = Body };
        }

        public void Tick()
        {
            foreach (var tick in _ticks.ToArray()) tick();
            _pump();
            if (!_again) return;
            Build();
            _pump();
        }

        public T Find<T>(Func<T, bool>? which = null) where T : Control =>
            Body.GetVisualDescendants().OfType<T>().First(c => c.IsEffectivelyVisible && (which is null || which(c)));

        public string[] Dirtied()
        {
            using (Window.CaptureRenderedFrame()) { }
            var renderer = typeof(TopLevel).GetProperty("Renderer", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(Window)!;
            var dirty = (System.Collections.IEnumerable)renderer.GetType().GetField("_dirty", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(renderer)!;
            foreach (var tick in _ticks.ToArray()) tick();
            var found = dirty.Cast<Visual>().Select(v => v.GetType().Name).ToArray();
            _pump();
            return found;
        }

        public Point At(Control c, double x, double y) => c.TranslatePoint(new Point(c.Bounds.Width * x, c.Bounds.Height * y), Window)!.Value;
        public void Press(Point at) { Thread.Sleep(550); Window.MouseDown(at, MouseButton.Left); _pump(); }
        public void Move(Point at) { Window.MouseMove(at, RawInputModifiers.LeftMouseButton); _pump(); }
        public void Release(Point at) { Window.MouseUp(at, MouseButton.Left); _pump(); Tick(); }
        public void Esc() { Window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None); Window.KeyReleaseQwerty(PhysicalKey.Escape, RawInputModifiers.None); _pump(); }
        public void Click(string text)
        {
            // A tab or a button, not a caption of the same name.
            var title = Body.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Text == text && t.IsEffectivelyVisible)
                .OrderBy(t => t.GetVisualAncestors().OfType<Border>().FirstOrDefault()?.Cursor is null).First();
            var at = At(title, 0.5, 0.5);
            Window.MouseDown(at, MouseButton.Left); Window.MouseUp(at, MouseButton.Left);
            Window.MouseMove(new Point(2, 2), RawInputModifiers.None);
            _pump();
            Tick();
        }
        public void Dispose() { Window.Close(); _pump(); }
    }

    private static Card Device(Engine engine, int kind, Action pump, Track? track = null)
    {
        track ??= engine.Tracks.AddInstrument(InstrumentKind.BassSynth);
        int index = track.Devices.MidiEffectCount == 0 ? track.Devices.AddMidiEffect(kind) : 0;
        return new Card(engine, track, pump, ctx => new MidiDeviceCardFactory().Resolve(kind).Build(ctx, index));
    }

    private static Engine Quiet()
    {
        var engine = new Engine();
        engine.Audio.Stop();
        return engine;
    }

    private static float[] Values(Track track) =>
        [.. Enumerable.Range(0, track.Devices.GetMidiEffectParameterCount(0)).Select(p => track.Devices.GetMidiEffectParameter(0, p))];

    private static object? Field(object from, string name) => from.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(from);

    // Cases 1 and 2: the engine plays, and the graph lights what it plays and nothing once it is gone.
    private static void Lit(Action<bool, string> check, Action pump)
    {
        var buffer = new float[1024];
        using var engine = Quiet();
        void Render(double seconds) { for (int i = 0; i < seconds * 48000 / 512; i++) engine.RenderOffline(buffer, 512, 48000); }

        using (var card = Device(engine, Arp, pump))
        {
            var grid = card.Find<ArpGrid>();
            check(grid.Position == -1 && !grid.Running && grid.Chord.Count == 0, $"Arp: nothing is lit before a note ({grid.Position}, {grid.Chord.Count})");
            var scope = new float[40];
            engine.Midi.NoteOn(card.Track, 60, 0.8f); engine.Midi.NoteOn(card.Track, 64, 0.8f);
            bool same = true;
            var steps = new HashSet<int>();
            for (int i = 0; i < 20; i++)
            {
                Render(0.05);
                card.Tick();
                card.Track.Devices.ReadMidiEffectScope(0, scope);
                same &= grid.Position == (int)scope[0];
                steps.Add(grid.Position);
            }
            check(same && steps.Count > 2 && grid.Chord.SequenceEqual([60, 64]), $"Arp: the step that sounds is the one lit ({steps.Count} steps, {string.Join(" ", grid.Chord)})");
            engine.Midi.NoteOff(card.Track, 60); engine.Midi.NoteOff(card.Track, 64);
            Render(0.5);
            card.Tick();
            check(grid.Position == -1 && !grid.Running, $"Arp: let go, none is ({grid.Position})");
            // The card is still there for a moment when its device is taken away.
            engine.Midi.NoteOn(card.Track, 60, 0.8f);
            Render(0.2);
            card.Tick();
            int lit = grid.Position;
            card.Track.Devices.RemoveMidiEffect(0);
            card.Tick();
            check(lit >= 0 && grid.Position == -1 && grid.Chord.Count == 0, $"Arp: without its device nothing stays lit ({lit} -> {grid.Position}, {grid.Chord.Count})");
            engine.Midi.NoteOff(card.Track, 60);
        }

        using (var card = Device(engine, Chord, pump))
        {
            engine.Midi.NoteOn(card.Track, 60, 0.8f);
            Render(0.6);
            card.Tick();
            var keys = card.Find<ChordKeysViz>();
            var lit = (Dictionary<int, bool>)Field(keys, "_lit")!;
            var scope = new float[18];
            card.Track.Devices.ReadMidiEffectScope(0, scope);
            int[] sounding = [.. Enumerable.Range(0, (int)scope[2]).Select(i => (int)scope[4 + i]).Order()];
            check(sounding.Length > 1 && lit.Keys.Order().SequenceEqual(sounding), $"Chord: the keys lit are the notes that sound ({string.Join(" ", lit.Keys.Order())} of {string.Join(" ", sounding)})");
            engine.Midi.NoteOff(card.Track, 60);
        }

        using (var card = Device(engine, Scale, pump))
        {
            var map = card.Find<ScaleNoteMap>();
            double[] In() => (double[])Field(map, "_in")!;
            engine.Midi.NoteOn(card.Track, 61, 0.8f);
            Render(0.1);
            card.Tick();
            int[] lit = [.. Enumerable.Range(0, 12).Where(pc => In()[pc] > 0.9)];
            check(lit.SequenceEqual([1]), $"Scale: the key played is the one lit ({string.Join(" ", lit)})");
            engine.Midi.NoteOff(card.Track, 61);
            Render(0.1);
            for (int i = 0; i < 12; i++) { Thread.Sleep(40); card.Tick(); }
            check(In().All(v => v == 0), $"Scale: and goes out ({In().Max():0.00})");
        }

        // The transfer curve reaches both ends of the range it was given.
        var curve = new VelocityTransferViz { Width = 200, Height = 100 };
        curve.Set(x => 0.2 + 0.6 * x, 0.2, 0.8, (0, 0), [(0, 0.2), (1, 0.8)], 2, false);
        var shape = (double[])Field(curve, "_curve")!;
        check(shape[0] == 0.2 && Math.Abs(shape[^1] - 0.8) < 1e-9, $"Velocity: the curve starts and ends at the range's limits ({shape[0]:0.###}, {shape[^1]:0.###})");
    }

    // One drag taken back and one kept. What it changed is read by `sound`.
    private static void Drag(Card card, Engine engine, string name, Func<Control> control, Func<string> sound, (double X, double Y) from, Vector by, Action<bool, string> check, int steps = 1)
    {
        engine.History.Clear();
        string was = sound();
        var at = card.At(control(), from.X, from.Y);
        card.Press(at);
        card.Move(at + by);
        string during = sound();
        card.Esc();
        string after = sound();
        card.Move(at + by * 1.5);
        string later = sound();
        card.Release(at + by * 1.5);
        check(during != was && after == was && later == was && sound() == was, $"{name}: Esc puts everything back ({was} -> {during} -> {after}, then {later}, {sound()})");
        bool step = engine.History.CanUndo;
        if (step) engine.History.Undo();
        check(!step && sound() == was, $"{name}: and leaves no undo step ({step}, {sound()})");
        while (engine.History.CanUndo) engine.History.Undo();
        card.Build(); card.Tick();
        engine.History.Clear();
        at = card.At(control(), from.X, from.Y);
        card.Press(at);
        card.Move(at + by);
        card.Release(at + by);
        string kept = sound();
        int taken = 0;
        while (engine.History.CanUndo) { engine.History.Undo(); taken++; }
        check(kept != was && taken == steps && sound() == was, $"{name}: kept, Undo takes it back ({kept} -> {sound()}, {taken} steps)");
        card.Build(); card.Tick();
    }

    private static void Dragged(Action<bool, string> check, Action pump)
    {
        using var engine = Quiet();
        using (var card = Device(engine, Arp, pump))
        {
            card.Click("Groove");
            string Lanes() => string.Join(" ", Values(card.Track).Skip(ArpGrid.LVel).Take(4).Select(v => v.ToString("0.00")));
            Drag(card, engine, "Arp's velocity lane", () => card.Find<ArpGrid>(), Lanes, (0.05, 0.2), new Vector(60, 50), check);
        }
        using (var card = Device(engine, Chord, pump))
        {
            string Shifts() => string.Join(" ", Values(card.Track).Take(6).Concat(Values(card.Track).Skip(ChordMidiBody.On1).Take(6)));
            Drag(card, engine, "A chord's shift", () => card.Find<ChordShiftTrack>(), Shifts, (0.6, 0.5), new Vector(30, 0), check);
            // The last one is off in a chord of four, and a drag switches it on.
            ChordShiftTrack Off() => card.Body.GetVisualDescendants().OfType<ChordShiftTrack>().Last();
            check(!Off().On, "A chord's sixth shift is off");
            Drag(card, engine, "A shift that was off", Off, Shifts, (0.6, 0.5), new Vector(30, 0), check, steps: 2);   // the value and the switch
        }
    }

    private static void Racks(Action<bool, string> check, Action pump)
    {
        using var engine = Quiet();
        var track = engine.Tracks.AddInstrument(InstrumentKind.InstrumentRack);
        track.Rack.AddChain(0); track.Rack.AddChain(0);
        var access = new InstrumentRackAccess(track.Rack);
        access.SetChainZone(0, 24, 96, 10, 120);
        using var card = new Card(engine, track, pump, ctx => new RackCardView(ctx).BuildInstrumentRackBody(out _));
        string Zone() { access.ChainZone(0, out int a, out int b, out int c, out int d); return $"{a}-{b} {c}-{d}"; }
        card.Click("Zones");
        Drag(card, engine, "A key zone", () => card.Find<RackRangeBar>(b => !b.Single && b.Hi == 96), Zone, (24 / 127.0, 0.5), new Vector(40, 0), check);
        Drag(card, engine, "A velocity zone", () => card.Find<RackRangeBar>(b => !b.Single && b.Hi == 120), Zone, (120 / 127.0, 0.5), new Vector(-20, 0), check);

        // A controller mutes the other chain while a zone is held: Esc is not for that.
        foreach (bool counted in new[] { false, true })
        {
            engine.History.Clear();
            string zone = Zone();
            int tracks = engine.Tracks.Count;
            var at = card.At(card.Find<RackRangeBar>(b => !b.Single && b.Hi == 96), 24 / 127.0, 0.5);
            card.Press(at);
            card.Move(at + new Vector(40, 0));
            if (counted) engine.Tracks.AddInstrument(); else access.SetChainMute(1, true);
            card.Move(at + new Vector(50, 0));
            card.Esc();
            card.Release(at + new Vector(50, 0));
            check(Zone() == zone && (counted ? engine.Tracks.Count == tracks + 1 : access.ChainMute(1)),
                $"A key zone: Esc leaves {(counted ? "a track made" : "a mute set")} meanwhile ({zone} -> {Zone()}; {access.ChainMute(1)}, {engine.Tracks.Count - tracks} tracks)");
            while (engine.History.CanUndo) engine.History.Undo();
            access.SetChainMute(1, false);
            card.Build(); card.Tick();
        }

        // A slider of the chain, which shares the bars' undo step.
        string Mix() => $"{access.ChainGain(0):0.000}";
        if (card.Body.GetVisualDescendants().OfType<SliderTrack>().FirstOrDefault(s => s.IsEffectivelyVisible) is not null)
            Drag(card, engine, "The chain's level", () => card.Find<SliderTrack>(), Mix, (0.5, 0.5), new Vector(-20, 0), check);

        access.AddMacroMapping(0, 0, -1, 0, 0.2f, 0.9f);
        card.Build(); card.Tick();
        card.Click("Macros");
        string Map() => access.TryGetMapping(0, out var m) ? $"{m.RangeMin:0.00}-{m.RangeMax:0.00}" : "none";
        Drag(card, engine, "A macro's range", () => card.Find<RackMapRangeBar>(), Map, (0.2, 0.5), new Vector(30, 0), check);

        // A selector stands between two of the bar's 128 places, and a slider's value is rounded on its way back.
        var audio = engine.Tracks.AddInstrument(InstrumentKind.BassSynth);
        audio.Devices.AddAudioEffect(5)!.TryGetIndex(out int at5);
        var effects = new EffectRackAccess(audio.Devices.EffectRackAt(at5), at5);
        effects.AddChain(-1); effects.AddChain(-1);
        effects.SetRackMode(RackKindProfile.Select);
        effects.SetRackVolume(1.1f);
        using var effect = new Card(engine, audio, pump, ctx => new RackCardView(ctx).BuildEffectRackBody(at5));
        string All() => $"{effects.Selector():R} {effects.RackDryWet():R} {effects.RackVolume():R} {effects.ChainGain(0):R} {effects.ChainPan(0):R}";
        foreach (string tab in new[] { "Zones", "Select", "Ranges" })
            if (effect.Body.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == tab && t.IsEffectivelyVisible)) { effect.Click(tab); break; }
        Drag(effect, engine, "A rack's selector", () => effect.Find<RackRangeBar>(b => b.Single), All, (0.5, 0.5), new Vector(40, 0), check);
        int sliders = effect.Body.GetVisualDescendants().OfType<SliderTrack>().Count(s => s.IsEffectivelyVisible);
        for (int i = 0; i < sliders; i++)
        {
            int nth = i;
            Drag(effect, engine, $"The effect rack's slider {i + 1} of {sliders}", () => effect.Body.GetVisualDescendants().OfType<SliderTrack>().Where(s => s.IsEffectivelyVisible).ElementAt(nth), All, (0.5, 0.5), new Vector(-17, 0), check);
        }
    }

    private static void Resting(Action<bool, string> check, Action pump)
    {
        using var engine = Quiet();
        for (int kind = Arp; kind <= Random; kind++)
        {
            using var card = Device(engine, kind, pump);
            // Length and Random walk through a phrase of their own while they are on.
            if (kind is Length or Random) card.Track.Devices.SetMidiEffectBypassed(0, true);
            for (int i = 0; i < 30; i++) card.Tick();
            Thread.Sleep(300);
            card.Tick();
            var idle = card.Dirtied();
            check(idle.Length == 0, $"{Names[kind]}: at rest its card draws nothing again ({string.Join(", ", idle.GroupBy(n => n).Select(g => $"{g.Count()} {g.Key}"))})");
            var values = Values(card.Track);
            string[] drawn = [];
            for (int p = 0; p < values.Length && drawn.Length == 0; p++)
            {
                card.Track.Devices.SetMidiEffectParameter(0, p, values[p] > 0.5f ? 0f : 1f);
                drawn = card.Dirtied();
            }
            check(drawn.Length > 0, $"{Names[kind]}: a change draws it ({string.Join(", ", drawn.Distinct())})");
        }
    }

    // What a card was left on is its own, not the next project's or another rack's.
    private static void Remembered(Action<bool, string> check, Action pump)
    {
        using var engine = Quiet();
        engine.Reset();
        int id;
        bool kept;
        using (var card = Device(engine, Arp, pump))
        {
            id = card.Track.Id;
            card.Click("Groove");
            card.Build();
            kept = card.Find<ArpGrid>().Groove;
        }
        engine.Reset();
        using (var card = Device(engine, Arp, pump))
            check(kept && card.Track.Id == id && !card.Find<ArpGrid>().Groove, $"Arp: Groove stays through a rebuild, and the next project starts on Pattern (track {id}, {card.Track.Id}; {kept})");

        engine.Reset();
        Card Rack() 
        {
            var track = engine.Tracks.AddInstrument(InstrumentKind.InstrumentRack);
            track.Rack.AddChain(0);
            return new Card(engine, track, pump, ctx => new RackCardView(ctx).BuildInstrumentRackBody(out _));
        }
        bool Zones(Card card) => card.Body.GetVisualDescendants().OfType<RackRangeBar>().Any();
        using (var card = Rack())
        {
            id = card.Track.Id;
            card.Click("Zones");
            card.Build();
            pump();
            kept = Zones(card);
        }
        engine.Reset();
        using (var card = Rack())
            check(kept && card.Track.Id == id && !Zones(card), $"Rack: its tab stays through a rebuild, and the next project starts on Chains (track {id}, {card.Track.Id}; {kept})");

        engine.Reset();
        Card Drums()
        {
            var track = engine.Tracks.AddInstrument(InstrumentKind.DrumRack);
            return new Card(engine, track, pump, ctx => new RackCardView(ctx).BuildDrumRackBody(out _));
        }
        int Bank(Card card) => card.Body.GetVisualDescendants().OfType<TextBlock>().Count(t => t.Text?.Contains("C3", StringComparison.Ordinal) == true);
        using (var one = Drums())
        using (var other = Drums())
        {
            int before = Bank(other);
            one.Click("C3");
            one.Build(); other.Build();
            pump();
            check(Bank(one) > before && Bank(other) == before, $"Drum Rack: a bank picked on one stays off the other ({Bank(one)}, {Bank(other)}; was {before})");
        }

        // Two of them in the chains of one rack: the second moves up when the first is removed.
        engine.Reset();
        var host = engine.Tracks.AddInstrument(InstrumentKind.InstrumentRack);
        while (host.Rack.ChainCount > 0 && host.Rack.RemoveChain(0)) { }
        host.Rack.AddChain((int)InstrumentKind.DrumRack);
        host.Rack.AddChain((int)InstrumentKind.DrumRack);
        Card Inside(int chain) => new(engine, host, pump, ctx => new RackCardView(ctx).BuildDrumRackBody(out _), () => host.Rack.GetNestedDrumRack(chain));
        int plain, picked, moved;
        using (var second = Inside(1)) plain = Bank(second);
        using (var first = Inside(0)) { first.Click("C3"); first.Build(); pump(); picked = Bank(first); }
        bool removed = host.Rack.RemoveChain(0);
        using (var second = Inside(0)) moved = Bank(second);
        check(removed && picked > plain && moved == plain, $"Drum Rack: in a rack's chain it keeps its own bank when the one before it is removed ({plain}, {picked}, {moved}; {removed})");
    }
}
