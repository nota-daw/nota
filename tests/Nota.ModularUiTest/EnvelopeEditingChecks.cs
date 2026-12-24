// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Envelope gestures with a real pointer on the real views (--envelope-editing, specs/145): a
// selected automation range moves up and down (#264), a clip's envelope reaches the engine
// while a point is held (#117), and an ADSR stage bends (#319).
// NOTA_EDITOR_SHOTS=<folder> saves a picture of each state.

using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using Nota.App;
using Nota.Application;
using Nota.Application.Editing;
using Nota.Application.Editing.EditTools;
using Nota.Engine;
using EngineTarget = Nota.Engine.AutomationTarget;

internal static class EnvelopeEditingChecks
{
    private const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
    internal static T Prop<T>(object obj, string name) => (T)(obj.GetType().GetProperty(name, Any)?.GetValue(obj) ?? obj.GetType().GetField(name, Any)!.GetValue(obj))!;
    internal static object? Invoke(object obj, string name, params object?[] values)
        => obj.GetType().GetMethods(Any).First(m => m.Name == name && m.GetParameters().Length == values.Length).Invoke(obj, values);

    // Sample or Envelope, as a click on the tab.
    internal static void Tab(Window window, Control editor, int tab, Action pump)
    {
        string name = new[] { Nota.Application.Localization.Loc.T("common.sample"), Nota.Application.Localization.Loc.T("audio_clip_editor.envelope") }[tab];
        var label = editor.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == name && t.IsEffectivelyVisible);
        new Mouse(window, label, pump).Click(new Point(label.Bounds.Width / 2, label.Bounds.Height / 2));
    }

    internal static EnvelopeFrame Frame(Control on)
    {
        var editor = Prop<ClipEnvelopeEditor>(on, "Envelope");
        return ((Func<EnvelopeFrame>)editor.GetType().GetFields(Any).First(f => f.FieldType == typeof(Func<EnvelopeFrame>)).GetValue(editor)!)();
    }

    private static double X(ArrangementView view, double beat) => (double)Invoke(view, "BeatToX", beat)!;

    /// <summary>Runs the cases and returns how many checks ran.</summary>
    internal static int Run(Action<bool, string> check, Action pump)
    {
        int ran = 0;
        void Check(bool ok, string label) { ran++; check(ok, label); }
        string wav = Path.Combine(Path.GetTempPath(), "nota-envelope-" + Guid.NewGuid().ToString("N") + ".wav");
        WriteTone(wav);
        try
        {
            Range(Check, pump);
            RangeOnMaster(Check, pump);
            RangeByLevels(Check, pump);
            AudioEnvelope(Check, pump, wav);
            MidiEnvelope(Check, pump);
            EnvelopeSelectionChecks.Run(Check, pump, wav);
            EditorAdsr(Check, pump, wav);
            LaneAdsr(Check, pump, wav);
        }
        finally { File.Delete(wav); }
        return ran;
    }

    // A pointer on one control of a window, in that control's coordinates.
    internal sealed class Mouse(Window window, Control on, Action pump)
    {
        private Point At(Point p) => on.TranslatePoint(p, window)!.Value;
        public void Over(Point p, RawInputModifiers keys = 0) { window.MouseMove(At(p), keys); pump(); }
        private Point _last = new(-100, -100);
        public void Down(Point p, RawInputModifiers keys = 0, MouseButton button = MouseButton.Left)
        {
            // Two presses close in place and time are a double-click.
            if (Math.Abs(p.X - _last.X) < 12 && Math.Abs(p.Y - _last.Y) < 12) Thread.Sleep(600);
            _last = p;
            window.MouseMove(At(p), keys);
            window.MouseDown(At(p), button, keys);
            pump();
        }
        public void Drag(Point p, RawInputModifiers keys = 0) { window.MouseMove(At(p), keys | RawInputModifiers.LeftMouseButton); pump(); }
        public void Up(Point p, RawInputModifiers keys = 0, MouseButton button = MouseButton.Left) { window.MouseUp(At(p), button, keys); pump(); }
        public void Click(Point p, MouseButton button = MouseButton.Left) { Down(p, 0, button); Up(p, 0, button); }
        public void Click(Point p, RawInputModifiers keys) { Down(p, keys); Up(p, keys); }
        // Nothing runs between the presses: on a slow machine that alone can outlast the double-click time.
        public void DoubleClick(Point p) { HoldDoubleClick(p); Up(p); }
        /// <summary>A double-click whose second press is still down.</summary>
        public void HoldDoubleClick(Point p)
        {
            Thread.Sleep(600);
            _last = p;
            window.MouseMove(At(p), 0);
            window.MouseDown(At(p), MouseButton.Left);
            window.MouseUp(At(p), MouseButton.Left);
            window.MouseDown(At(p), MouseButton.Left);
            pump();
        }
    }

    // ---- #264 ----
    private static void Range(Action<bool, string> check, Action pump)
    {
        using var engine = new Engine();
        engine.Audio.Stop();
        var track = engine.Tracks.AddInstrument();
        int lane = track.Automation.Add(EngineTarget.Pan);
        AutomationPoint[] start = [new(0, -0.6f), new(4, 0.2f), new(8, -0.2f), new(12, 0.4f)];
        track.Automation.SetPoints(lane, start);
        var view = new ArrangementView(engine);
        var window = new Window { Width = 1300, Height = 500, Content = view };
        window.Show();
        view.AutoShown.Toggle(track.Id);
        view.Refresh();
        pump();
        var row = view.Tracks.Single(t => t.Id == track.Id);
        int index = view.Tracks.ToList().IndexOf(row);
        var lanes = Prop<Control>(view, "_lanes");
        var mouse = new Mouse(window, lanes, pump);
        double height = view.RowTop(index + 1) - view.RowTop(index);
        Point P(double beat, double part) => new(X(view, beat), view.RowTop(index) + height * part);
        AutomationPoint[] Points() => track.Automation.GetPoints(lane);
        double At(double beat) => AutomationRangeShift.ValueAt(Points(), beat, 0);
        void Select(double from, double to)
        {
            row = view.Tracks.Single(t => t.Id == track.Id);
            Invoke(view, "SetAutoSelection", row, from, to);
            pump();
        }
        void Reset() { track.Automation.SetPoints(lane, start); view.Refresh(); pump(); engine.History.Clear(); }

        Reset();
        Select(3, 9);
        mouse.Over(P(6, 0.8));
        Shot(window, "264-hover.png");
        mouse.Down(P(6, 0.8));
        mouse.Drag(P(6, 0.7));
        mouse.Drag(P(6, 0.6));
        double moved = At(6) - 0;
        check(moved > 0.1 && Math.Abs(At(4) - 0.2 - moved) < 0.01 && Math.Abs(At(8) + 0.2 - moved) < 0.01 && Math.Abs(At(1) + 0.4) < 0.01 && Math.Abs(At(12) - 0.4) < 0.01,
            $"#264 the held range is written live, the rest stays ({moved:F3})");
        Shot(window, "264-drag.png");
        mouse.Up(P(6, 0.6));
        check(Math.Abs(At(6) - moved) < 1e-6 && engine.History.Undo() && Points().SequenceEqual(start) && !engine.History.CanUndo, "#264 the drag is one undo step");

        view.Refresh(); pump();
        Select(3, 9);
        mouse.Down(P(6, 0.8));
        mouse.Drag(P(6, 0.5));
        check(Prop<bool>(Prop<object>(lanes, "_auto"), "IsActive"), "#264 the range is held while the pointer is down");
        Invoke(lanes, "CancelGesture");
        pump();
        check(Points().SequenceEqual(start) && !engine.History.CanUndo && engine.History.CanRedo,
            $"#264 Esc puts the lane back, with no undo step ({string.Join(", ", Points().Select(p => p.Value))}; {engine.History.CanUndo}, {engine.History.CanRedo})");
        mouse.Up(P(6, 0.5));

        Reset();
        Select(3, 9);
        mouse.Down(P(4, 1 - (0.2 + 1) / 2));   // on a point inside the range
        mouse.Drag(P(4, 0.2));
        double all = At(8) + 0.2;
        mouse.Up(P(4, 0.2));
        check(all > 0.1 && Math.Abs(At(4) - 0.2 - all) < 0.01, $"#264 a point inside the range moves the whole range ({all:F3})");

        Reset();
        Select(3, 9);
        mouse.Down(P(6, 0.9));
        mouse.Drag(P(6, 0.9) + new Point(0, -2000));
        double top = Points().Max(p => p.Value), gap = At(4) - At(8);
        mouse.Up(P(6, 0.9));
        check(Math.Abs(top - 1) < 1e-4 && Math.Abs(gap - 0.4) < 0.01, $"#264 the range stops as a whole at the top ({top:F3}, {gap:F3})");

        Reset();
        Select(3, 9);
        mouse.Click(P(6, 0.8));
        check(!view.HasAutoSelection && Points().SequenceEqual(start) && !engine.History.CanUndo && Math.Abs(view.PlayheadBeats - 6) < 0.3,
            $"#264 a click clears the range and moves the playhead ({view.PlayheadBeats:F2})");

        Reset();
        mouse.Down(P(2, 0.5), RawInputModifiers.Shift);
        mouse.Drag(P(7, 0.5), RawInputModifiers.Shift);
        mouse.Up(P(7, 0.5), RawInputModifiers.Shift);
        check(view.HasAutoSelection && Points().SequenceEqual(start), "#264 Shift-drag still selects a range");

        // Another control is written during the drag, and the row shows its lane.
        int volume = track.Automation.Add(EngineTarget.Volume);
        track.Automation.SetPoints(volume, [new(0, 0.5f), new(8, 0.7f)]);
        foreach (bool esc in new[] { false, true })
        {
            Reset();
            Invoke(view, "SetAutoTarget", view.Tracks.Single(t => t.Id == track.Id), EngineTarget.Pan, -1, -1);
            Select(3, 9);
            mouse.Down(P(6, 0.8));
            mouse.Drag(P(6, 0.6));
            var pan = Points();
            engine.Automation.BeginWrite(track, EngineTarget.Volume, -1, -1, "");
            pump();
            var written = track.Automation.GetPoints(volume);
            if (esc) Invoke(lanes, "CancelGesture");
            mouse.Drag(P(6, 0.3));
            mouse.Up(P(6, 0.3));
            row = view.Tracks.Single(t => t.Id == track.Id);
            bool alone = track.Automation.GetPoints(volume).SequenceEqual(written) && row.AutoPoints.Count == written.Length;
            check(row.AutoTarget == EngineTarget.Volume && alone && !pan.SequenceEqual(start) && Points().SequenceEqual(pan),
                $"#264 a range drag ends when its row shows another lane{(esc ? ", on Esc too" : "")} ({row.AutoTarget}, {alone})");
            engine.Automation.EndWrite(track, EngineTarget.Volume, -1, -1, "");
        }
        window.Close();
    }

    // The pinned rows under the tracks have a lane control of their own.
    private static void RangeOnMaster(Action<bool, string> check, Action pump)
    {
        using var engine = new Engine();
        engine.Audio.Stop();
        engine.Tracks.AddAudio();
        var master = engine.Tracks.Master;
        int lane = master.Automation.Add(EngineTarget.Pan);
        AutomationPoint[] start = [new(0, 0.3f), new(4, 0.5f), new(8, 0.4f)];
        master.Automation.SetPoints(lane, start);
        var view = new ArrangementView(engine);
        var window = new Window { Width = 1300, Height = 500, Content = view };
        window.Show();
        view.AutoShown.Toggle(master.Id);
        view.Refresh();
        Invoke(view, "SetAutoTarget", Prop<object>(view, "_masterVm"), EngineTarget.Pan, -1, -1);
        pump();
        Invoke(view, "SetAutoSelection", Prop<object>(view, "_masterVm"), 2.0, 6.0);
        pump();
        engine.History.Clear();
        var footer = Prop<Control>(view, "_footerLanes");
        double top = (double)Invoke(view, "FooterRowTop", 0)!, height = (double)Invoke(view, "FooterRowHeight", 0)!;
        var mouse = new Mouse(window, footer, pump);
        Point P(double part) => new(X(view, 4), top + height * part);
        mouse.Down(P(0.8));
        mouse.Drag(P(0.6));
        var moved = master.Automation.GetPoints(lane);
        double by = AutomationRangeShift.ValueAt(moved, 4, 0) - 0.5;
        mouse.Up(P(0.6));
        check(by > 0.05 && Math.Abs(moved[^1].Value - 0.4) < 1e-6 && engine.History.Undo() && master.Automation.GetPoints(lane).SequenceEqual(start) && !engine.History.CanUndo,
            $"#264 the master's range moves live, in one undo step ({by:F3})");
        window.Close();
    }

    private static void RangeByLevels(Action<bool, string> check, Action pump)
    {
        const int sustain = 64;   // an on/off controller
        using var engine = new Engine();
        engine.Audio.Stop();
        var track = engine.Tracks.AddInstrument();
        int lane = track.Automation.Add(EngineTarget.MidiController, parameterIndex: sustain);
        track.Automation.SetPoints(lane, [new(0, 0), new(8, 0)]);
        var view = new ArrangementView(engine);
        var window = new Window { Width = 1300, Height = 500, Content = view };
        window.Show();
        view.AutoShown.Toggle(track.Id);
        view.Refresh();
        var row = view.Tracks.Single(t => t.Id == track.Id);
        Invoke(view, "SetAutoTarget", row, EngineTarget.MidiController, -1, sustain);
        Invoke(view, "SetAutoSelection", row, 2.0, 6.0);
        pump();
        double top = view.RowTop(0), height = view.RowTop(1) - top;
        var mouse = new Mouse(window, Prop<Control>(view, "_lanes"), pump);
        Point P(double part) => new(X(view, 4), top + height * part);
        double Value() => AutomationRangeShift.ValueAt(track.Automation.GetPoints(lane), 4, 0);
        mouse.Down(P(0.8));
        mouse.Drag(P(0.7));
        double little = Value();
        mouse.Drag(P(0.3));
        double far = Value();
        string says = (string)Invoke(Prop<object>(Prop<object>(Prop<Control>(view, "_lanes"), "_auto"), "_range"), "ShiftText")!;
        Shot(window, "264-levels.png");
        mouse.Up(P(0.3));
        check(little == 0 && far == 1 && says == "+1 level", $"#264 a switch moves by a whole level ({little}, {far}, {says})");
        window.Close();
    }

    // ---- #117 ----
    private static void AudioEnvelope(Action<bool, string> check, Action pump, string wav)
    {
        using var engine = new Engine();
        engine.Audio.Stop();
        engine.Transport.SetBpm(120);
        var track = engine.Tracks.AddAudio();
        int clip = track.Clips.AddAudio(wav, 0);
        AutomationPoint[] start = [new(0, 0.8f), new(1, 0.6f), new(3, 0.6f)];
        track.Clips.SetVolumeEnvelope(clip, start);
        ClipToolPrefs.State.SetPrimary(EditTool.Select);
        int edits = 0;
        var editor = new AudioClipEditorView(engine, track, clip, NotaPalette.Accent, () => edits++);
        var window = new Window { Width = 1300, Height = 420, Content = editor };
        window.Show();
        pump();
        Tab(window, editor, 1, pump);
        var wave = Prop<Control>(editor, "_wave");
        Point P(double beat, double value) => Frame(wave).At(new(beat, (float)value));
        Envelope(check, pump, "audio", engine, window, wave, P, () => track.Clips.GetVolumeEnvelope(clip), start, () => editor.CancelGesture(), "117-audio.png");
        check(edits > 0, $"#117 audio: the project hears of the edit ({edits})");

        Tab(window, editor, 0, pump);
        Shot(window, "117-sample-tab.png");
        window.Close();
    }

    private static void MidiEnvelope(Action<bool, string> check, Action pump)
    {
        using var engine = new Engine();
        engine.Audio.Stop();
        var track = engine.Tracks.AddInstrument();
        int clip = track.Clips.AddMidi(0, 4);
        track.Clips.SetNotes(clip, [new MidiNote(60, 0, 1, 0.8f)]);
        AutomationPoint[] start = [new(0, 0.8f), new(1, 0.6f), new(3, 0.6f)];
        track.Clips.SetMidiEnvelope(clip, MidiEnvelopeKind.Velocity, start);
        var roll = new PianoRollView();
        roll.SetClips(ClipSet.Single(track.Id, clip, 0, 4), [new ClipNotes(track.Id, clip, track.Clips.GetNotes(clip))], _ => NotaPalette.Accent);
        ClipToolPrefs.State.SetPrimary(EditTool.Select);
        var editor = new ClipEditorView(roll, "Clip", 0, engine.Tracks, track.Id, clip, history: engine.History);
        var window = new Window { Width = 1300, Height = 560, Content = editor };
        window.Show();
        pump();
        Prop<Action<int>>(editor, "_setTab")(1);
        Invoke(editor, "ShowTab", true);
        pump();
        var canvas = Prop<Control>(Prop<object>(editor, "_envOverlay"), "_canvas");
        Point P(double beat, double value) => Frame(canvas).At(new(beat, (float)value));
        Envelope(check, pump, "MIDI", engine, window, canvas, P, () => track.Clips.GetMidiEnvelope(clip, MidiEnvelopeKind.Velocity), start,
            () => editor.CancelGesture(), "117-midi.png");
        window.Close();
    }

    // The same gestures on either clip editor.
    private static void Envelope(Action<bool, string> check, Action pump, string kind, Engine engine, Window window, Control on,
        Func<double, double, Point> p, Func<AutomationPoint[]> read, AutomationPoint[] start, Func<bool> cancel, string shot)
    {
        var mouse = new Mouse(window, on, pump);
        engine.History.Clear();

        mouse.Down(p(1, 0.6));
        mouse.Drag(p(1, 0.4));
        float half = read()[1].Value;
        mouse.Drag(p(1, 0.2));
        float low = read()[1].Value;
        check(Math.Abs(half - 0.4) < 0.02 && Math.Abs(low - 0.2) < 0.02, $"#117 {kind}: a held point reaches the engine as it moves ({half:F2}, {low:F2})");
        Shot(window, shot);
        mouse.Up(p(1, 0.2));
        check(engine.History.Undo() && read().SequenceEqual(start) && !engine.History.CanUndo, $"#117 {kind}: the drag is one undo step");
        engine.History.Redo();
        Prop<ClipEnvelopeEditor>(on, "Envelope").Load(read());

        mouse.Down(p(1, 0.2));
        mouse.Drag(p(1, 0.9));
        bool cancelled = cancel();
        pump();
        check(cancelled && Math.Abs(read()[1].Value - 0.2) < 0.02, $"#117 {kind}: Esc puts sound and picture back");
        mouse.Up(p(1, 0.9));
        check(engine.History.Undo() && !engine.History.CanUndo && read().SequenceEqual(start), $"#117 {kind}: a cancelled drag adds no undo step");
        Prop<ClipEnvelopeEditor>(on, "Envelope").Load(read());

        mouse.Click(p(3, 0.6));
        check(!engine.History.CanUndo && read().SequenceEqual(start), $"#117 {kind}: a click on a point changes nothing");

        Prop<ClipEnvelopeEditor>(on, "Envelope").ClearSelection();
        mouse.Down(p(2, 0.6));   // a level segment has nothing to bend: this adds a point
        mouse.Up(p(2, 0.6));
        int withPoint = read().Length;
        mouse.Click(p(2, 0.6), MouseButton.Right);
        check(withPoint == 4 && read().Length == 3, $"#117 {kind}: a point is added and removed ({withPoint} → {read().Length})");

        double mid = AutomationRangeShift.ValueAt(read(), 0.5);
        mouse.Down(p(0.5, mid));
        mouse.Drag(p(0.5, mid - 0.06));
        float curve = read()[0].Curve;
        mouse.Up(p(0.5, mid - 0.06));
        check(curve != 0 && read()[0].Curve == curve, $"#117 {kind}: a bend is heard while it is held ({curve:F2})");
    }

    // ---- #319 ----
    private static readonly ClipAdsrSettings Shape = new(1, 1, 1, 0.4f);

    private static void EditorAdsr(Action<bool, string> check, Action pump, string wav)
    {
        using var engine = new Engine();
        engine.Audio.Stop();
        engine.Transport.SetBpm(120);
        var track = engine.Tracks.AddAudio();
        int clip = track.Clips.AddAudio(wav, 0);
        track.Clips.SetAdsr(clip, Shape);
        var editor = new AudioClipEditorView(engine, track, clip, NotaPalette.Accent, () => { });
        var window = new Window { Width = 1300, Height = 420, Content = editor };
        window.Show();
        pump();
        Tab(window, editor, 1, pump);
        Invoke(editor, "SetMode", 2);
        pump();
        var wave = Prop<Control>(editor, "_wave");
        AdsrFrame Frame() => (AdsrFrame)Invoke(wave, "AdsrFrameNow", wave.Bounds.Width, wave.Bounds.Height)!;
        Bend(check, engine, window, new Mouse(window, wave, pump), Frame, () => track.Clips.GetAdsr(clip), "editor", "319-editor.png",
            () => editor.CancelGesture());

        // The playhead on a stage's line yields to the bend, and only to it.
        track.Clips.SetAdsr(clip, Shape);
        Invoke(editor, "Reload");
        Invoke(editor, "SetMode", 2);
        pump();
        int seeks = 0;
        editor.Seek = _ => seeks++;
        var over = new Point(Frame().X(0.5), Frame().Y(0.5));
        Invoke(wave, "SetPlayhead", over.X / wave.Bounds.Width);
        var onLine = new Mouse(window, wave, pump);
        onLine.Down(over);
        onLine.Up(over);
        int plain = seeks;
        Invoke(wave, "SetPlayhead", over.X / wave.Bounds.Width);
        onLine.Down(over, RawInputModifiers.Alt);
        onLine.Drag(over - new Point(0, 40), RawInputModifiers.Alt);
        onLine.Up(over - new Point(0, 40), RawInputModifiers.Alt);
        check(plain > 0 && seeks == plain && track.Clips.GetAdsr(clip).AttackCurve > 0,
            $"#319 Alt-drag bends a line under the playhead, a plain press seeks ({plain}, {seeks})");
        editor.Seek = null;

        // A stage slid to nothing loses its bend, on screen as in the engine.
        track.Clips.SetAdsr(clip, Shape with { AttackCurve = 0.5f });
        Invoke(editor, "Reload");
        Invoke(Prop<object>(editor, "_adsrPanel"), "Drag", AdsrHandle.Attack, 0.0, 0.0);
        float gone = Prop<ClipAdsrSettings>(editor, "_adsr").AttackCurve;
        Invoke(Prop<object>(editor, "_adsrPanel"), "Drag", AdsrHandle.Attack, 1.0, 0.0);
        check(gone == 0 && track.Clips.GetAdsr(clip) is { AttackBeats: > 0, AttackCurve: 0 }, $"#319 a stage without length forgets its bend ({gone:F2})");

        // The Curve column.
        track.Clips.SetAdsr(clip, Shape);
        Invoke(editor, "Reload");
        Invoke(editor, "SetMode", 2);
        pump();
        engine.History.Clear();
        var cells = editor.GetVisualDescendants().OfType<CurveCell>().ToList();
        check(cells.Count == 3, $"#319 Attack, Decay and Release have a curve ({cells.Count})");
        var cell = new Mouse(window, cells[1], pump);
        var c = new Point(20, 10);
        cell.Down(c);
        cell.Drag(c - new Point(0, 35));
        check(track.Clips.GetAdsr(clip).DecayCurve == 0, "#319 a curve cell writes on release");
        Shot(window, "319-cell.png");
        cell.Up(c - new Point(0, 35));
        check(Math.Abs(track.Clips.GetAdsr(clip).DecayCurve - 0.5) < 0.01 && engine.History.Undo() && track.Clips.GetAdsr(clip) == Shape && !engine.History.CanUndo,
            "#319 half its travel is +50 %, in one undo step");
        window.Close();
    }

    private static void LaneAdsr(Action<bool, string> check, Action pump, string wav)
    {
        using var engine = new Engine();
        engine.Audio.Stop();
        engine.Transport.SetBpm(120);
        var track = engine.Tracks.AddAudio();
        int clip = track.Clips.AddAudio(wav, 0);
        track.Clips.SetAdsr(clip, Shape);
        var view = new ArrangementView(engine);
        var window = new Window { Width = 1300, Height = 500, Content = view };
        window.Show();
        pump();
        while (X(view, 4) - X(view, 0) < 400) { view.ZoomAtBeat(1.3, 0); pump(); }
        var lanes = Prop<Control>(view, "_lanes");
        AdsrFrame Frame() => (AdsrFrame)Invoke(lanes, "AdsrFrameOf", view.Tracks[0].Clips[0], 0)!;
        Bend(check, engine, window, new Mouse(window, lanes, pump), Frame, () => track.Clips.GetAdsr(clip), "lane", "319-lane.png",
            () => (bool)Invoke(lanes, "CancelGesture")!);

        // Without Alt the line is still the clip: a drag moves it.
        track.Clips.SetAdsr(clip, Shape);
        view.Refresh();
        pump();
        var mouse = new Mouse(window, lanes, pump);
        var on = new Point(Frame().X(0.5), Frame().Y(0.5));
        mouse.Down(on);
        mouse.Drag(on + new Point(60, 0));
        mouse.Drag(on + new Point(120, 0));
        mouse.Up(on + new Point(120, 0));
        check(track.Clips.GetAdsr(clip) == Shape && track.Clips.TryGetSnapshot(clip, out var moved) && moved.StartBeat > 0,
            "#319 lane: a plain drag on the line moves the clip");
        window.Close();
    }

    private static void Bend(Action<bool, string> check, Engine engine, Window window, Mouse mouse, Func<AdsrFrame> frame,
        Func<ClipAdsrSettings> read, string where, string shot, Func<bool> cancel)
    {
        const RawInputModifiers alt = RawInputModifiers.Alt;
        Point On(double beat, double level) => new(frame().X(beat), frame().Y(level));
        engine.History.Clear();

        mouse.Over(On(0.5, 0.5), alt);
        Shot(window, "hover-" + shot);
        mouse.Down(On(0.5, 0.5), alt);
        mouse.Drag(On(0.5, 0.8), alt);
        check(read() == Shape, $"#319 {where}: a bend is written on release");
        Shot(window, shot);
        mouse.Up(On(0.5, 0.8), alt);
        var bent = read();
        check(bent.AttackCurve > 0 && Math.Abs(bent.GainAt(0.5, frame().Len) - 0.8) < 0.02 && bent with { AttackCurve = 0 } == Shape,
            $"#319 {where}: Alt-drag on the attack brings its middle to the pointer ({bent.AttackCurve:F2})");
        check(engine.History.Undo() && read() == Shape && !engine.History.CanUndo, $"#319 {where}: the bend is one undo step");
        engine.History.Redo();

        mouse.Down(On(0.5, 0.8), alt);
        mouse.Drag(On(0.5, 0.3), alt);
        bool cancelled = cancel();
        mouse.Up(On(0.5, 0.3), alt);
        check(cancelled && read() == bent, $"#319 {where}: Esc keeps the shape from before the press");

        mouse.DoubleClick(On(0.5, 0.8));
        check(read() == Shape, $"#319 {where}: a double-click straightens the stage");
    }

    // Two seconds of a 220 Hz tone, 16-bit mono.
    internal static void WriteTone(string path)
    {
        const int rate = 48000, frames = rate * 2;
        using var w = new BinaryWriter(File.Create(path));
        w.Write("RIFF"u8); w.Write(36 + frames * 2); w.Write("WAVEfmt "u8);
        w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
        w.Write("data"u8); w.Write(frames * 2);
        for (int i = 0; i < frames; i++) w.Write((short)(8000 * Math.Sin(2 * Math.PI * 220 * i / rate)));
    }

    internal static void Shot(Window window, string name)
    {
        if (Environment.GetEnvironmentVariable("NOTA_EDITOR_SHOTS") is not { } folder) return;
        Directory.CreateDirectory(folder);
        window.UpdateLayout();
        using var frame = window.CaptureRenderedFrame()!;
        frame.Save(Path.Combine(folder, name), new PngBitmapEncoderOptions());
    }
}
