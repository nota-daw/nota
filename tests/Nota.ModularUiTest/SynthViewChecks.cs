// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Reflection;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Nota.App;
using Nota.Engine;

/// <summary>The graphs on the instrument cards, on the real cards: Esc takes back a drag on any of them, one
/// instrument's change repaints no other, and a card that was rebuilt leaves nothing behind.</summary>
internal static class SynthViewChecks
{
    private static readonly InstrumentKind[] Kinds =
    [
        InstrumentKind.Synth, InstrumentKind.VoltSynth, InstrumentKind.WavetableSynth, InstrumentKind.OperatorSynth, InstrumentKind.BassSynth,
        InstrumentKind.PhysicalSynth, InstrumentKind.GrainSynth, InstrumentKind.FluxSynth, InstrumentKind.RhythmMachine, InstrumentKind.Monolith,
        InstrumentKind.Pentad, InstrumentKind.Consort, InstrumentKind.Keys, InstrumentKind.Twin, InstrumentKind.PendulumSynth,
    ];

    private static readonly string[] Tabs =
        ["Osc", "Osc · Mix", "Filter", "Filters", "Env", "LFO", "LFO · Delay", "Matrix", "Mod", "FX", "Seq", "Patch", "Cables", "Voice", "Voices", "Signal", "Modifiers", "Operators", "Algorithm"];

    // Every graph a hand can drag, by the names of its classes.
    private static readonly string[] Dragged =
    [
        "ConsortFilterCurve", "ConsortStepGrid", "ConsortPitchLane", "ConsortPatchMatrix", "FluxVectorPad", "GrainWaveViz", "KeysPickupView",
        "MonolithFilterCurve", "PentadFilterCurve", "RhythmHitView", "RhythmStepStrip", "SynthViz", "TwinExpressionPad", "TwinWaveView",
        "TwinFilterView", "TwinPatchMatrix", "VoltEnv", "VoltFilter", "VoltMatrix",
    ];
    // A cable is loose until it is dropped, and a step's height is written on release.
    private static readonly string[] Loose = ["ConsortJackField", "OperatorRoutingViz", "TwinStepGrid"];

    public static void Run(Action<bool, string> check, Action pump)
    {
        Cables(check, pump);
        if (Environment.GetCommandLineArgs().Contains("--cables")) return;
        Cancelled(check, pump);
        Repainted(check, pump);
        Shown(check, pump, one: Environment.GetCommandLineArgs().Contains("--every"));
        Rebuilt(check, pump);
        Remembered(check, pump);
    }

    private sealed class Card : IDisposable
    {
        public readonly Track Track;
        public readonly InstrumentCardEditing Edit;
        public readonly Window Window;
        public Control Body = null!;
        private readonly List<Action> _refreshers = [];
        private Action? _live;
        private bool _again;   // the card asked to be built again
        private readonly Action _pump;
        private readonly Engine _engine;

        public Card(Engine engine, InstrumentKind kind, Action pump, Track? track = null)
        {
            (_engine, _pump) = (engine, pump);
            Track = track ?? engine.Tracks.AddInstrument();
            if (track is null) Track.Devices.SetInstrument((int)kind);
            Window = new Window { Width = 780, Height = 300 };
            Edit = Build();
            Window.Show();
            pump();
            Tick();
        }

        public InstrumentCardEditing Build()
        {
            _refreshers.Clear();
            _live = null;
            var ctx = new DeviceCardContext(Track.Id, _refreshers.Add, () => { }, (_, _, _, _) => { }, live => _live = live, _ => { }, () => 0, _ => { },
                _refreshers.Add, () => { }, () => _again = true, _ => { }, () => { }, targetTrack: Track, tracks: _engine.Tracks, midi: _engine.Midi,
                transport: _engine.Transport, audio: _engine.Audio, mixer: _engine.Mixer, history: _engine.History);
            Body = new InstrumentCardFactory().Resolve(Track.Devices.InstrumentKind, true).Build(ctx);
            Window.Content = new Border { Width = 700, Height = 230, Margin = new Thickness(20), Child = Body };
            return ctx.EditInstrument();
        }

        /// <summary>What one tick of the clock asks to be drawn again.</summary>
        public Visual[] Dirtied(Action? before = null)
        {
            for (int i = 0; i < 3; i++) Tick();
            using (Window.CaptureRenderedFrame()) { }
            var renderer = typeof(TopLevel).GetProperty("Renderer", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(Window)!;
            var dirty = (System.Collections.IEnumerable)renderer.GetType().GetField("_dirty", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(renderer)!;
            before?.Invoke();
            _live?.Invoke();
            foreach (var refresh in _refreshers.ToArray()) refresh();
            var found = dirty.Cast<Visual>().ToArray();
            _pump();
            return found;
        }

        public void Tick() { _live?.Invoke(); foreach (var refresh in _refreshers.ToArray()) refresh(); _pump(); }

        public IEnumerable<Control> Graphs(string[] names) => Body.GetVisualDescendants().OfType<Control>()
            .Where(c => names.Contains(c.GetType().Name) && c.IsEffectivelyVisible && c.Bounds.Width > 30 && c.Bounds.Height > 14);

        /// <summary>Open a tab by its title. False when the card has none of that name.</summary>
        public bool Open(string tab)
        {
            var title = Body.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Text == tab && t.IsEffectivelyVisible)
                .OrderBy(t => t.GetVisualAncestors().OfType<Border>().FirstOrDefault()?.Cursor is null).FirstOrDefault();
            if (title is null) return false;
            var at = title.TranslatePoint(new Point(title.Bounds.Width / 2, title.Bounds.Height / 2), Window)!.Value;
            Window.MouseDown(at, MouseButton.Left); Window.MouseUp(at, MouseButton.Left);
            Window.MouseMove(new Point(2, 2), RawInputModifiers.None);   // no tooltip over the graphs
            if (_again) Build();
            _again = false;
            _pump();
            Tick();
            return true;
        }

        /// <summary>Every parameter, and what the instrument saves besides them.</summary>
        public string Sound() => string.Join(" ", Enumerable.Range(0, Edit.Count).Select(i => Edit.Get(i).ToString("R")))
            + " " + Convert.ToHexString(SHA256.HashData(Edit.Instrument!.CaptureState()));

        public void Esc() { Window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None); Window.KeyReleaseQwerty(PhysicalKey.Escape, RawInputModifiers.None); _pump(); }
        public void Dispose() { Window.Close(); _pump(); }
    }

    private static void Cancelled(Action<bool, string> check, Action pump)
    {
        var seen = new HashSet<string>();
        foreach (var kind in Kinds)
        {
            using var engine = new Engine();
            engine.Audio.Stop();
            using var card = new Card(engine, kind, pump);
            foreach (string tab in Tabs.Prepend(""))
            {
                if (tab.Length > 0 && !card.Open(tab)) continue;
                foreach (string name in Dragged.Concat(Loose))
                {
                    if (!seen.Contains($"{kind} {name}") && card.Graphs([name]).FirstOrDefault() is { } graph && Drag(card, engine, graph, kind, check, pump))
                        seen.Add($"{kind} {name}");
                }
            }
        }
        var missed = Dragged.Concat(Loose).Where(n => !seen.Any(s => s.EndsWith(" " + n))).ToArray();
        check(missed.Length == 0, $"every kind of graph was dragged on a card ({seen.Count}; not {string.Join(", ", missed)})");
    }

    // False when there was nothing to drag at that place.
    private static bool Drag(Card card, Engine engine, Control graph, InstrumentKind kind, Action<bool, string> check, Action pump)
    {
        bool loose = Loose.Contains(graph.GetType().Name);
        // A few places: a node, a cell or a jack is not always in the middle.
        foreach (var at in new[] { new Vector(0.5, 0.5), new(0.3, 0.6), new(0.7, 0.35), new(0.12, 0.3), new(0.1, 0.8) })
        {
            var from = graph.TranslatePoint(new Point(graph.Bounds.Width * at.X, graph.Bounds.Height * at.Y), card.Window)!.Value;
            string was = card.Sound();
            engine.History.Clear();
            Thread.Sleep(550);   // or it is a double-click
            // The step grid paints notes, and every step is one: with Alt it takes them out.
            card.Window.MouseDown(from, MouseButton.Left, graph is ConsortStepGrid ? RawInputModifiers.Alt : RawInputModifiers.None); pump();
            card.Window.MouseMove(from + new Vector(24, -16), RawInputModifiers.LeftMouseButton); pump();
            string during = card.Sound();
            bool held = Captured(card.Window, from + new Vector(24, -16)) == graph;
            if (!held || (!loose && during == was)) { card.Window.MouseUp(from + new Vector(24, -16), MouseButton.Left); pump(); card.Esc(); engine.History.Undo(); continue; }
            card.Esc();
            string after = card.Sound();
            card.Window.MouseMove(from + new Vector(40, 12), RawInputModifiers.LeftMouseButton); pump();
            string later = card.Sound();
            card.Window.MouseUp(from + new Vector(40, 12), MouseButton.Left); pump();
            string released = card.Sound();
            string who = $"{kind} {graph.GetType().Name}";
            check(after == was && later == was && released == was, $"{who}: Esc puts everything back ({Changes(was, after)}; then {Changes(was, later)}; released {Changes(was, released)})");
            bool undone = engine.History.CanUndo;
            engine.History.Undo();
            check(!undone && card.Sound() == was, $"{who}: and Undo has nothing of it to take back ({undone}, {Changes(was, card.Sound())})");
            card.Tick();
            // The right button is for the menu: it drags nothing.
            was = card.Sound();   // a failed Esc above is not this check's
            card.Window.MouseDown(from, MouseButton.Right); pump();
            card.Window.MouseMove(from + new Vector(24, -16), RawInputModifiers.RightMouseButton); pump();
            card.Window.MouseUp(from + new Vector(24, -16), MouseButton.Right); pump();
            card.Esc();
            bool menu = card.Sound() == was;
            // Kept, a drag is a step for each value it moves, and a cable with its depth is one.
            engine.History.Clear();
            Thread.Sleep(550);
            card.Window.MouseDown(from, MouseButton.Left, graph is ConsortStepGrid ? RawInputModifiers.Alt : RawInputModifiers.None); pump();
            card.Window.MouseMove(from + new Vector(24, -16), RawInputModifiers.LeftMouseButton); pump();
            card.Window.MouseUp(from + new Vector(24, -16), MouseButton.Left); pump();
            // The pad's pressure falls back by itself after the hand, and the gesture ends with it.
            for (int i = 0; i < 100 && graph is TwinExpressionPad { Dragging: true }; i++) { Thread.Sleep(20); pump(); }
            bool changed = card.Sound() != was, cable = graph.GetType().Name.EndsWith("PatchMatrix", StringComparison.Ordinal);
            int steps = 0;
            while (engine.History.CanUndo) { engine.History.Undo(); steps++; }
            // The steps of a Rhythm's pattern are not in the history.
            bool back = graph is RhythmStepStrip || (card.Sound() == was && steps <= (cable ? 1 : 3));
            check(menu && back && (changed || loose), $"{who}: the right button drags nothing, and Undo takes back a drag that is kept ({menu}, {changed}, {steps} steps; {Changes(was, card.Sound())})");
            card.Tick();
            return true;
        }
        return false;
    }

    // Esc on any cell of a matrix, with a route or without one: the next Undo is for the edit before it.
    private static void Cables(Action<bool, string> check, Action pump)
    {
        string[] matrices = ["TwinPatchMatrix", "VoltMatrix", "ConsortPatchMatrix"];
        foreach (var kind in new[] { InstrumentKind.Twin, InstrumentKind.VoltSynth, InstrumentKind.WavetableSynth, InstrumentKind.Consort })
        {
            using var engine = new Engine();
            engine.Audio.Stop();
            using var card = new Card(engine, kind, pump);
            _ = card.Graphs(matrices).Any() || Tabs.Any(t => card.Open(t) && card.Graphs(matrices).Any());
            if (card.Graphs(matrices).FirstOrDefault() is not { } graph) { check(false, $"{kind}: its matrix is on one of its tabs"); continue; }
            string first = card.Sound();
            int tried = 0;
            var wrong = new List<string>();
            foreach (var at in from y in new[] { 0.35, 0.6, 0.85 } from x in new[] { 0.3, 0.45, 0.6, 0.75, 0.9 } select new Vector(x, y))
            {
                engine.History.Clear();
                card.Track.Clips.AddMidi(0, 4);
                bool edit = engine.History.CanUndo;
                var from = graph.TranslatePoint(new Point(graph.Bounds.Width * at.X, graph.Bounds.Height * at.Y), card.Window)!.Value;
                card.Window.MouseDown(from, MouseButton.Left); pump();
                card.Window.MouseMove(from + new Vector(0, -16), RawInputModifiers.LeftMouseButton); pump();
                if (card.Sound() != first) tried++;
                card.Esc();
                card.Window.MouseUp(from + new Vector(0, -16), MouseButton.Left); pump();
                string left = card.Sound();
                engine.History.Undo();
                if (!edit || left != first || card.Sound() != first || engine.History.CanUndo) wrong.Add($"{at.X:0.##},{at.Y:0.##} (edit {edit}; {Changes(first, left)}; then {Changes(first, card.Sound())}; more {engine.History.CanUndo})");
                card.Tick();
            }
            check(tried > 0 && wrong.Count == 0, $"{kind}: after Esc on a matrix, Undo takes back the edit before it ({tried} cells moved; not {string.Join(", ", wrong.Take(4))})");
        }
    }

    private static object? Captured(Window window, Point at)
    {
        object? found = null;
        void Seen(object? sender, PointerEventArgs e) => found = e.Pointer.Captured;
        window.AddHandler(InputElement.PointerMovedEvent, Seen, Avalonia.Interactivity.RoutingStrategies.Tunnel, handledEventsToo: true);
        window.MouseMove(at, RawInputModifiers.LeftMouseButton);
        window.RemoveHandler(InputElement.PointerMovedEvent, Seen);
        return found;
    }

    private static string Changes(string was, string now)
    {
        string[] a = was.Split(' '), b = now.Split(' ');
        int n = a.Zip(b).Take(a.Length - 1).Count(p => p.First != p.Second);
        int first = Enumerable.Range(0, a.Length - 1).FirstOrDefault(i => a[i] != b[i]);
        return n > 0 ? $"{n} parameters differ: {first} {a[first]} -> {b[first]}" : a[^1] != b[^1] ? "its data differs" : "the same";
    }

    // Case 1: two of the same instrument, each on its own track.
    private static void Repainted(Action<bool, string> check, Action pump)
    {
        foreach (var kind in Kinds)
        {
            using var engine = new Engine();
            engine.Audio.Stop();
            using var one = new Card(engine, kind, pump);
            using var other = new Card(engine, kind, pump);
            string Names(Visual[] found) => string.Join(", ", found.GroupBy(Name).Select(g => $"{g.Count()} {g.Key}"));
            // On every tab: what does not change is not drawn again.
            var idle = new SortedSet<string>();
            foreach (string tab in Tabs.Prepend(""))
                if (tab.Length == 0 || other.Open(tab))
                    foreach (var v in other.Dirtied()) idle.Add($"{tab}:{Name(v)}");
            check(idle.Count == 0, $"{kind}: at rest its card draws nothing again ({string.Join(", ", idle)})");
            // The first parameter its open tab shows.
            Visual[] own = [], others = [];
            for (int p = 0; p < one.Edit.Count && own.Length == 0; p++)
            {
                own = one.Dirtied(() => one.Edit.Set(p, one.Edit.Get(p) > 0.5f ? 0.2f : 0.8f));
                others = other.Dirtied();
            }
            check(own.Length > 0 && others.Length == 0, $"{kind}: a change on one draws it ({Names(own)}) and nothing on the other ({Names(others)})");
        }
    }

    // Drawing less must not mean showing less: after a few parameters moved, a tick leaves the card as it
    // would be if everything on it were drawn anew. With --every, after each parameter by itself.
    private static void Shown(Action<bool, string> check, Action pump, bool one)
    {
        foreach (var kind in Kinds)
        {
            using var engine = new Engine();
            engine.Audio.Stop();
            using var card = new Card(engine, kind, pump);
            var stale = new List<string>();
            int frames = 0;
            foreach (string tab in Tabs.Prepend(""))
            {
                if (tab.Length > 0 && !card.Open(tab)) continue;
                int step = one ? 1 : 12;
                for (int from = 0; from < card.Edit.Count; from += step)
                {
                    for (int p = from; p < Math.Min(from + step, card.Edit.Count); p++)
                        if (p != card.Edit.ViewIndex) card.Edit.Set(p, card.Edit.Get(p) > 0.5f ? 0.2f : 0.8f);
                    card.Tick(); card.Tick();
                    byte[] ticked = Frame(card.Window);
                    foreach (var v in card.Window.GetVisualDescendants()) v.InvalidateVisual();
                    pump();
                    if (Differs(ticked, Frame(card.Window), (int)card.Window.Width) is { } where) stale.Add($"{tab}:{card.Edit.Id(from)}{(one ? "" : "…")} at {where}");
                    frames++;
                }
            }
            check(stale.Count == 0 && frames > 0, $"{kind}: after a change its card shows what a full redraw would ({frames} frames; not {string.Join(", ", stale.Take(12))})");
        }
    }

    // An edge drawn in two parts may be a shade off; what is stale is off by far more.
    private static string? Differs(byte[] a, byte[] b, int width)
    {
        const int Shade = 40;   // and more than a corner's pixels
        int count = 0, x0 = int.MaxValue, y0 = int.MaxValue, x1 = 0, y1 = 0;
        for (int i = 0; i < a.Length; i++)
        {
            if (Math.Abs(a[i] - b[i]) <= Shade) continue;
            int x = i / 4 % width, y = i / 4 / width;
            (x0, y0, x1, y1) = (Math.Min(x0, x), Math.Min(y0, y), Math.Max(x1, x), Math.Max(y1, y));
            count++;
        }
        return count > 20 ? $"{x0},{y0}-{x1},{y1} ({count})" : null;
    }

    private static byte[] Frame(Window window)
    {
        using var frame = window.CaptureRenderedFrame()!;
        using var pixels = frame.Lock();
        var bytes = new byte[pixels.RowBytes * pixels.Size.Height];
        System.Runtime.InteropServices.Marshal.Copy(pixels.Address, bytes, 0, bytes.Length);
        return bytes;
    }

    private static string Name(Visual v) => v switch
    {
        TextBlock t => $"TextBlock '{t.Text}'",
        Border { Child: { } child } => $"Border({child.GetType().Name}{(child is TextBlock t ? " " + t.Text : "")})",
        _ => v.GetType().Name,
    };

    // Case 2: a card built again and again (a preset, an undo) keeps none of the ones before it.
    private static void Rebuilt(Action<bool, string> check, Action pump)
    {
        foreach (var kind in Kinds)
        {
            using var engine = new Engine();
            engine.Audio.Stop();
            using var card = new Card(engine, kind, pump);
            var old = Rebuild(card, pump);
            for (int i = 0; i < 6; i++) { pump(); GC.Collect(); GC.WaitForPendingFinalizers(); }
            int alive = old.Count(w => w.IsAlive);
            check(alive <= 1, $"{kind}: of 8 cards built before this one, {alive} are still held");
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static List<WeakReference> Rebuild(Card card, Action pump)
    {
        var old = new List<WeakReference>();
        for (int i = 0; i < 8; i++)
        {
            old.Add(new WeakReference(card.Body));
            card.Build();
            pump();
            card.Tick();
        }
        return old;
    }

    // Case 2: the tab a card was left on is its own, not the next project's.
    private static void Remembered(Action<bool, string> check, Action pump)
    {
        foreach (var (kind, tab, mark) in new[] { (InstrumentKind.Twin, "Matrix", "TwinPatchMatrix"), (InstrumentKind.Consort, "Seq", "ConsortStepGrid"), (InstrumentKind.RhythmMachine, "FX", "ScrollViewer") })
        {
            using var engine = new Engine();
            engine.Audio.Stop();
            engine.Reset();   // not the project the checks above left their tabs in
            int id;
            bool opened, kept;
            using (var card = new Card(engine, kind, pump))
            {
                id = card.Track.Id;
                bool before = card.Graphs([mark]).Any();
                card.Open(tab);
                opened = !before && card.Graphs([mark]).Any();
                card.Build(); pump(); card.Tick();
                kept = card.Graphs([mark]).Any();
            }
            engine.Reset();
            using var next = new Card(engine, kind, pump);
            check(opened && kept, $"{kind}: a rebuilt card stays on its tab ({opened}, {kept})");
            check(next.Track.Id == id && !next.Graphs([mark]).Any(), $"{kind}: the same track number in the next project starts on the first tab (track {id}, {next.Track.Id})");
        }
    }
}
