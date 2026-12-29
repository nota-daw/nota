// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The Session grid's launch, selection and drags (#1247, 047): each press changes one of them, once,
// and a grid that is rebuilt under a held button neither leaves a clip playing nor a drag open.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Nota.App;
using Nota.App.Input;
using Nota.Application.Localization;
using Nota.Engine;

internal static class SessionGridChecks
{
    /// <summary>Runs the cases and returns how many checks ran.</summary>
    internal static int Run(Action<bool, string> check, Action pump)
    {
        int ran = 0;
        void Check(bool ok, string label) { ran++; check(ok, label); }
        Presses(Check, pump);
        Holds(Check, pump);
        Drags(Check, pump);
        LostFirst(Check, pump);
        Attach(Check, pump);
        RefusedRecord(Check, pump);
        return ran;
    }

    private static void Presses(Action<bool, string> check, Action pump)
    {
        foreach (var (name, scene, launch, clicks, want) in new[]
        {
            ("a clip's launch button", 1, true, 1, "launched 1; plays 1; selected 0"),
            ("a clip", 1, false, 1, "chosen 1; plays -1; selected 1"),
            ("a clip that is selected", 0, false, 1, "chosen 0; plays -1; selected 0"),
            ("an empty slot", 3, false, 1, "chosen 3; plays -1; selected 3"),
            ("the middle of an empty slot", 3, true, 1, "plays -1; selected 0"),
        })
        {
            using var r = new Rig(pump);
            r.Click(scene, launch);
            check(r.ToString() == want, $"a click on {name}: {want} ({r})");
        }
        using var twice = new Rig(pump);
        twice.DoubleClick(1);
        check(twice.ToString() == "chosen 1 edited 1; plays -1; selected 1",
            $"a double-click selects the clip and opens it once ({twice})");
    }

    // A Gate clip plays while the button is down, whatever happens to the grid meanwhile.
    private static void Holds(Action<bool, string> check, Action pump)
    {
        foreach (var (name, meanwhile, scene) in new (string, Action<Rig>, int)[]
        {
            ("nothing", _ => { }, 1),
            ("a rebuild of the grid", r => r.View.Refresh(), 1),
            ("an edit of its slot", r => r.Rows("SlotLengthSet", r.Track.Id, 1), 1),
            ("a scene inserted above it", r => r.InsertScene(0), 2),
            ("the grid hidden", r => r.Show(false), 1),
        })
        {
            using var r = new Rig(pump, SessionLaunchMode.Gate);
            r.Down(1, launch: true);
            r.Render();
            int during = r.Playing;
            meanwhile(r);
            pump();
            int still = r.Playing;
            r.Up();
            r.Render();
            bool hidden = name.EndsWith("hidden");
            check(during == 1 && (hidden || still == scene) && r.Playing == -1, $"a held Gate clip over {name} plays until the button goes up ({during}, {still}, {r.Playing})");
        }
        foreach (bool rebuilt in new[] { false, true })
        {
            using var g = new Rig(pump, SessionLaunchMode.Gate, grouped: true);
            g.DownGroup(1);
            g.Render();
            int during = g.Playing;
            if (rebuilt) g.View.Refresh();
            g.Up();
            g.Render();
            check(during == 1 && g.Playing == -1, $"a group's launch button holds its Gate clips as Return does, rebuilt {rebuilt} ({during}, {g.Playing})");
        }
        using var gone = new Rig(pump, SessionLaunchMode.Gate);
        gone.Down(1, launch: true);
        gone.Render();
        gone.Launch(2, other: true);
        gone.Render();
        gone.Up();
        gone.Render();
        check(gone.PlayingOn(gone.Other) == 2, $"letting go stops only the clip it launched ({gone.PlayingOn(gone.Other)})");
    }

    private static void Drags(Action<bool, string> check, Action pump)
    {
        foreach (var (name, meanwhile, want) in new (string, Action<Rig>, string)[]
        {
            ("nothing", _ => { }, "60,-,62,61"),
            ("a rebuild of the grid", r => r.View.Refresh(), "60,61,62"),
            ("a scene inserted above it", r => r.InsertScene(0), "-,60,61,62"),
        })
        {
            using var r = new Rig(pump);
            r.Down(1, launch: false);
            r.Move(3);
            bool shown = r.DragTarget;
            meanwhile(r);
            pump();
            r.Up(3);
            check(shown && !r.DragTarget && r.Clips == want, $"a clip dragged over {name}: {want}, no target left ({shown}, {r.DragTarget}, {r.Clips})");
        }
        foreach (var (name, meanwhile, want) in new (string, Action<Rig>, string)[]
        {
            ("nothing", _ => { }, "61,62,60"),
            ("a rebuild of the grid", r => r.View.Refresh(), "60,61,62"),
        })
        {
            using var r = new Rig(pump);
            r.DownScene(0);
            r.MoveScene(2);
            bool shown = r.SceneTarget;
            meanwhile(r);
            pump();
            r.UpScene(2);
            check(shown && !r.SceneTarget && r.Clips == want, $"a scene dragged over {name}: {want}, no target left ({shown}, {r.SceneTarget}, {r.Clips})");
        }
    }

    // macOS: the pointer is lost first, and the button-up follows in the same turn.
    private static void LostFirst(Action<bool, string> check, Action pump)
    {
        foreach (bool scene in new[] { false, true })
        {
            using var r = new Rig(pump);
            if (scene) { r.DownScene(0); r.MoveScene(2); } else { r.Down(1, launch: false); r.Move(3); }
            r.LoseThenRelease(scene ? 0 : 1, scene);
            string want = scene ? "61,62,60" : "60,-,62,61";
            check(!r.DragTarget && !r.SceneTarget && r.Clips == want, $"a {(scene ? "scene" : "clip")} lands when the pointer is lost just before the release: {want} ({r.Clips})");
        }
    }

    // Showing and hiding the view again and again leaves one subscription, and none when hidden.
    private static void Attach(Action<bool, string> check, Action pump)
    {
        using var r = new Rig(pump);
        int Listeners() => (EnvelopeEditingChecks.Prop<Delegate?>(Keys.Bindings, "Changed")?.GetInvocationList() ?? []).Count(d => ReferenceEquals(d.Target, r.View));
        int shown = Listeners();
        for (int i = 0; i < 3; i++) { r.Show(false); r.Show(true); }
        int again = Listeners();
        r.Show(false);
        check(shown == 1 && again == 1 && Listeners() == 0, $"three detaches leave one key-binding listener ({shown}, {again}, {Listeners()})");
        r.Show(true);
        string before = r.ToString();
        for (int i = 0; i < 20; i++) r.View.UpdateStates();
        check(r.ToString() == before, $"polling an empty selection raises nothing ({r})");
    }

    /// <summary>A shown grid: clips 60, 61 and 62 on scenes 0–2 of the first of two tracks.</summary>
    // An armed empty slot pressed while the Arrangement records audio: nothing starts, and the
    // status line says why (#1026).
    private static void RefusedRecord(Action<bool, string> check, Action pump)
    {
        using var engine = new Engine();
        engine.Audio.Stop();
        engine.Transport.SetCountIn(0);
        var source = engine.Tracks.AddInstrument();
        Track first = engine.Tracks.AddAudio(), second = engine.Tracks.AddAudio();
        first.RecordInputSource = second.RecordInputSource = source.Id;   // no capture device needed
        first.SetArmed(true);
        engine.Recorder.Start();
        second.SetArmed(true);
        var view = new SessionView(engine);
        string said = "";
        view.Status += text => said = text;
        view.Refresh();
        pump();
        view.SelectSlot(second.Id, 0);
        view.LaunchSelection();
        check(said == Loc.T("session.record_refused_arrangement_take") && engine.Recorder.GetRecordingTrackIds() is [var id] && id == first.Id,
            $"recording into a slot during an Arrangement audio take is refused with a reason ({said})");
        engine.Recorder.Stop();
        first.SetArmed(false);
        second.SetArmed(false);
        said = "";
        EnvelopeEditingChecks.Invoke(view, "SessionRec");
        check(said == Loc.T("session.toolbar.arm_a_track_with_an"), $"with the take over, Session rec asks for an armed track ({said})");
    }

    private sealed class Rig : IDisposable
    {
        private readonly Engine _engine = new();
        private readonly Window _host;
        private readonly Panel _panel = new();
        private readonly Action _pump;
        private readonly List<string> _events = [];
        private Point _at;
        private IPointer? _pointer;
        private readonly Track? _group;
        internal readonly Track Track, Other;
        internal readonly SessionView View;

        internal Rig(Action pump, SessionLaunchMode mode = SessionLaunchMode.Trigger, bool grouped = false)
        {
            _pump = pump;
            _engine.Audio.Stop();
            Track = _engine.Tracks.AddInstrument();
            Other = _engine.Tracks.AddInstrument();
            if (grouped) _engine.Tracks.SetGroup(Track, _group = _engine.Tracks.AddGroup());
            _engine.Session.SetLaunchQuantization(0);
            while (_engine.Session.SceneCount < 6) _engine.Session.AddScene();
            for (int s = 0; s < 3; s++)
                foreach (var track in new[] { Track, Other })
                {
                    _engine.Session.AddMidiClip(track, s);
                    _engine.Session.SetNotes(track, s, [new MidiNote(60 + s, 0, 1, 0.8f)]);
                    if (track == Track && _engine.Session.TryGetClipProps(track, s, out var p)) _engine.Session.SetClipProps(track, s, p with { LaunchMode = (int)mode });
                }
            View = new SessionView(_engine);
            View.SlotSelected += (_, s) => _events.Add("chosen " + s);
            View.SlotLaunched += (_, s) => _events.Add("launched " + s);
            View.SlotEditRequested += (_, s) => _events.Add("edited " + s);
            View.Refresh();
            View.SelectSlot(Track.Id, 0);
            View.AddHandler(InputElement.PointerPressedEvent, (_, e) => _pointer = e.Pointer, Avalonia.Interactivity.RoutingStrategies.Tunnel, handledEventsToo: true);
            _panel.Children.Add(View);
            _host = new Window { Width = 1300, Height = 900, Content = _panel };
            _host.Show();
            pump();
            _events.Clear();
        }

        internal int Playing => PlayingOn(Track);
        internal int PlayingOn(Track track) => _engine.Session.GetPlayingSlot(track);
        internal bool DragTarget => EnvelopeEditingChecks.Prop<object?>(View, "_dragTarget") is not null;
        internal bool SceneTarget => EnvelopeEditingChecks.Prop<object?>(View, "_sceneDragTarget") is not null;
        internal string Clips => string.Join(",", Enumerable.Range(0, _engine.Session.SceneCount)
            .Select(s => _engine.Session.GetNotes(Track, s) is [var n, ..] ? n.Pitch.ToString() : "-")).TrimEnd(',', '-');

        internal void Render() { _engine.RenderOffline(new float[1024], 512, 48000); View.UpdateStates(); _pump(); }
        internal void Launch(int scene, bool other) => _engine.Session.LaunchSlot(other ? Other : Track, scene);
        internal void InsertScene(int at) { Rows("SceneInserted", _engine.Session.InsertScene(at)); View.Refresh(); }
        internal void Show(bool shown) { if (shown) _panel.Children.Add(View); else _panel.Children.Remove(View); _pump(); }

        internal void Rows(string name, params object?[] args)
            => EnvelopeEditingChecks.Invoke(name == "SceneInserted" ? EnvelopeEditingChecks.Prop<object>(View, "Launches") : View, name, args);

        private Point Center(Control c, bool launch) => c.TranslatePoint(launch ? new Point(12, c is { Bounds.Height: var h } && c.GetType().Name == "SceneCell" ? h / 2 : 12)
            : new Point(c.Bounds.Width - 12, c.Bounds.Height - 10), _host)!.Value;
        private Control Cell(int scene, Track? of = null)
            => ((List<Control>)EnvelopeEditingChecks.Prop<object>(EnvelopeEditingChecks.Invoke(View, "ColumnFor", (of ?? Track).Id)!, "Cells"))[scene];
        private Control Scene(int scene) => ((System.Collections.IList)EnvelopeEditingChecks.Prop<object>(View, "_sceneCells"))[scene] as Control ?? throw new InvalidOperationException();

        internal void LoseThenRelease(int row, bool scene)
        {
            var cell = scene ? Scene(row) : Cell(row);
            _pointer!.Capture(null);
            cell.RaiseEvent(new PointerReleasedEventArgs(cell, _pointer, _host, _at, 0, new PointerPointProperties(), KeyModifiers.None, MouseButton.Left));
            _pump();
        }

        private void Press(Point at) { _at = at; _host.MouseDown(at, MouseButton.Left); _pump(); }
        private void MoveTo(Point at) { _host.MouseMove(_at + (at - _at) / 2, RawInputModifiers.LeftMouseButton); _host.MouseMove(_at = at, RawInputModifiers.LeftMouseButton); _pump(); }

        internal void Down(int scene, bool launch) => Press(launch && Filled(scene) || !launch ? Center(Cell(scene), launch) : Cell(scene).TranslatePoint(new Rect(Cell(scene).Bounds.Size).Center, _host)!.Value);
        private bool Filled(int scene) => _engine.Session.GetSlotState(Track, scene) != SlotState.Empty;
        internal void DownGroup(int scene) => Press(Center(Cell(scene, _group), launch: true));
        internal void DownScene(int scene) => Press(Center(Scene(scene), false));
        internal void Move(int scene) => MoveTo(Center(Cell(scene), false));
        internal void MoveScene(int scene) => MoveTo(Center(Scene(scene), false));
        internal void Up() { _host.MouseUp(_at, MouseButton.Left); _pump(); }
        internal void Up(int scene) { Move(scene); Up(); }
        internal void UpScene(int scene) { MoveScene(scene); Up(); }
        internal void Click(int scene, bool launch) { Down(scene, launch); Up(); Render(); }

        // Nothing runs between the presses: on a slow machine that alone can outlast the double-click time.
        internal void DoubleClick(int scene)
        {
            _at = Center(Cell(scene), launch: false);
            _host.MouseDown(_at, MouseButton.Left);
            _host.MouseUp(_at, MouseButton.Left);
            _host.MouseDown(_at, MouseButton.Left);
            Up();
            Render();
        }

        public override string ToString() => string.Join(" ", _events) + (_events.Count > 0 ? "; " : "") + FormattableString.Invariant($"plays {Playing}; selected {View.SelectedSlot.Scene}");
        public void Dispose() { _host.Close(); _pump(); _engine.Dispose(); }
    }
}
