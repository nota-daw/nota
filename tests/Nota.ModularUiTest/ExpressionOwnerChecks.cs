// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// An expression edit reaches the notes it was started on (--piano-roll-bend-draw, #1247 042).
// The Piano Roll reloads its notes while a pointer is down or a menu is open: a recording take
// lands, an undo runs, an agent edits the clip. The notes are renumbered by that, so a gesture or
// a menu that kept indices wrote to whatever note had taken the index.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Nota.App;
using Nota.Application.Articulations;
using Nota.Application.Editing;
using Nota.Application.Editing.EditTools;
using Nota.Application.Localization;
using Nota.Engine;
using Nota.Presentation.Piano;

internal static class ExpressionOwnerChecks
{
    private static readonly MidiNote Low = new(48, 0, 1, 0.8f);
    private static readonly MidiNote Held = new(60, 1, 2, 0.8f);
    private static readonly MidiNote High = new(72, 1, 2, 0.8f);

    /// <summary>Runs the cases and returns how many checks ran.</summary>
    internal static int Run(Action<bool, string> check, Action pump)
    {
        int ran = 0;
        void Check(bool ok, string label) { ran++; check(ok, label); }
        try
        {
            Strokes(Check, pump);
            Hovers(Check, pump);
            Extended(Check, pump);
            Boxes(Check, pump);
            Menus(Check, pump);
            Controllers(Check, pump);
        }
        finally { ClipToolPrefs.State.SetPrimary(EditTool.Select); }
        return ran;
    }

    private static void Strokes(Action<bool, string> check, Action pump)
    {
        foreach (var tool in new[] { EditTool.Draw, EditTool.Line, EditTool.Erase, EditTool.Select })
        {
            using var r = new Rig(pump);
            r.Begin(tool);
            r.Reload([Low, r.Start], recording: true);
            r.Finish();
            check(r.Thrown is null && r.Commits == 1 && r.CurveOf(60) != r.Before && r.CurveOf(48).Length == 0,
                $"{tool}: a take that lands an earlier note keeps the edit on its note ({r})");
        }
        foreach (var tool in new[] { EditTool.Draw, EditTool.Line, EditTool.Erase, EditTool.Select })
        {
            using var r = new Rig(pump);
            r.Begin(tool);
            r.Reload([Low], recording: false);
            r.Finish();
            check(r.Thrown is null && r.Commits == 0 && r.CurveOf(48).Length == 0,
                $"{tool}: an edit whose note is gone writes to no other note ({r})");
        }
        using (var r = new Rig(pump))
        {
            r.Begin(EditTool.Draw);
            r.Pointer!.Capture(null);
            pump();
            r.Finish();
            check(r.Thrown is null && r.Commits == 0 && r.CurveOf(60) == r.Before, $"a stroke that loses the pointer writes nothing ({r})");
        }
        // macOS: the pointer is lost first, and the button-up follows in the same turn.
        using (var r = new Rig(pump))
        {
            r.Begin(EditTool.Draw);
            r.Pointer!.Capture(null);
            r.Lane.RaiseEvent(new PointerReleasedEventArgs(r.Lane, r.Pointer, r.Lane, default, 0, new PointerPointProperties(), KeyModifiers.None, MouseButton.Left));
            pump();
            check(r.Thrown is null && r.Commits == 1 && r.CurveOf(60) != r.Before, $"a stroke is written when the pointer is lost just before the release ({r})");
        }
        using (var r = new Rig(pump))
        {
            r.Begin(EditTool.Draw);
            r.Roll.SetLaneMode(PianoRollView.LaneMode.Slide);
            pump();
            r.Finish();
            check(r.Thrown is null && r.CurveOf(60, ExpressionDimension.Slide).Length == 0,
                $"a Bend stroke does not land in the Slide lane when the lane changes under it ({r})");
        }
    }

    // Moving over the lane shows the tool's cursor and picks nothing: the press does that.
    private static void Hovers(Action<bool, string> check, Action pump)
    {
        foreach (var tool in new[] { EditTool.Draw, EditTool.Line, EditTool.Paint })
        foreach (var keys in new[] { RawInputModifiers.None, RawInputModifiers.Shift })
        {
            using var r = new Rig(pump);
            var selection = EnvelopeEditingChecks.Prop<HashSet<int>>(r.Roll, "_selection");
            selection.Clear();
            r.Hover(tool, keys);
            bool offered = ReferenceEquals(r.Lane.Cursor, r.Lane.LaneCursor(tool, false));
            check(r.Thrown is null && offered && selection.Count == 0 && r.Commits == 0,
                $"{tool}, {keys}: hovering a note's curve offers the tool and picks no note (cursor {offered}, {selection.Count} selected; {r})");
        }
    }

    // A recording that starts before the clip moves the clip's start, and every beat counts from it.
    private static void Extended(Action<bool, string> check, Action pump)
    {
        foreach (var tool in new[] { EditTool.Draw, EditTool.Line, EditTool.Erase, EditTool.Select })
        {
            string Curve(bool extend, out Rig rig)
            {
                using var r = rig = new Rig(pump);
                r.Begin(tool);
                if (extend) r.ExtendLeft(2);
                r.Finish(extend ? 2 : 0);
                return r.CurveOf(60);
            }
            string plain = Curve(false, out _), moved = Curve(true, out var after);
            check(after.Thrown is null && after.Commits == 1 && plain != after.Before && moved == plain,
                $"{tool}: a clip that grows to the left keeps the curve in its place on the note ({plain} → {moved})");
        }
        foreach (var tool in new[] { EditTool.Draw, EditTool.Line })
        {
            var plain = ControllerCurve(tool, 0, pump);
            var moved = ControllerCurve(tool, 2, pump);
            check(plain.Length > 1 && moved.Length == plain.Length
                  && plain.Zip(moved, (a, b) => Math.Abs(a.Beat + 2 - b.Beat) < 1e-6 && Math.Abs(a.Value - b.Value) < 1e-4f).All(same => same),
                $"{tool}: a clip that grows to the left keeps a controller stroke in its place ({string.Join(" ", plain.Select(q => $"{q.Beat:0.##}"))} → {string.Join(" ", moved.Select(q => $"{q.Beat:0.##}"))})");
        }
    }

    // A box around curve points picks them on the notes it was started over.
    private static void Boxes(Action<bool, string> check, Action pump)
    {
        foreach (var (name, meanwhile, shift, want) in new (string, Action<Rig>, double, string)[]
        {
            ("nothing", _ => { }, 0, "60:0"),
            ("a refresh that brings nothing new", r => r.Reload(r.Notes, recording: true), 0, "60:0"),
            ("a take that lands an earlier note", r => r.Reload([Low, r.Start], recording: true), 0, "60:0"),
            ("a clip that grows to the left", r => r.ExtendLeft(2), 2, "60:0"),
            ("the note's removal", r => r.Reload([Low], recording: false), 0, ""),
        })
        {
            using var r = new Rig(pump);
            r.BeginBox();
            meanwhile(r);
            r.FinishBox(shift);
            check(r.Thrown is null && r.Commits == 0 && r.Picked == want, $"a point box over {name} picks \"{want}\" ({r.Picked}; {r})");
        }
    }

    private static AutomationPoint[] ControllerCurve(EditTool tool, double extend, Action pump)
    {
        AutomationPoint[] stored = [];
        var set = new ClipSet([new OpenClip(1, 0, 4, 4)], 1, 0);
        var roll = new PianoRollView { ControllersInClip = () => [1], GetController = _ => stored, SetController = (_, points) => stored = points };
        void Load(MidiNote note, bool recording) => roll.SetClips(set, [new ClipNotes(1, 0, [note])], _ => Avalonia.Media.Brushes.SteelBlue, recordingRefresh: recording);
        roll.SetClipIdentity(1, 0);
        Load(Held, false);
        var host = new Window { Width = 1200, Height = 900, Content = roll };
        host.Show();
        pump();
        EnvelopeEditingChecks.Invoke(roll, "SelectController", 1);
        pump();
        ClipToolPrefs.State.SetPrimary(tool);
        var lane = EnvelopeEditingChecks.Prop<Control>(roll, "_ctlLane");
        Point At(double beat, double part) => lane.TranslatePoint(new Point(roll.BeatToX(beat), lane.Bounds.Height * part), host)!.Value;
        host.MouseDown(At(1, 0.3), MouseButton.Left);
        pump();
        host.MouseMove(At(1.5, 0.6), RawInputModifiers.LeftMouseButton);
        pump();
        if (extend > 0)
        {
            set.UpdateGeometry(1, 0, 4 - extend, 4 + extend);
            Load(Held with { StartBeat = Held.StartBeat + extend }, true);
            pump();
        }
        host.MouseMove(At(2 + extend, 0.4), RawInputModifiers.LeftMouseButton);
        host.MouseUp(At(2 + extend, 0.4), MouseButton.Left);
        pump();
        host.Close();
        return stored;
    }

    private static void Menus(Action<bool, string> check, Action pump)
    {
        foreach (string key in new[] { "articulation", "piano_roll.mute_notes", "piano_roll.split_note" })
            foreach (bool gone in new[] { false, true })
            {
                using var r = new Rig(pump);
                r.Reload([r.Start, High], recording: false);
                r.OpenMenu(0);
                r.Reload(gone ? [High] : [Low, r.Start, High], recording: false);
                r.Pick(key);
                var notes = r.Notes;
                var others = notes.Where(n => n.Pitch != 60).ToArray();
                var own = notes.Where(n => n.Pitch == 60).ToArray();
                bool applied = key switch
                {
                    "articulation" => own is [{ ArticulationId: 1 }],
                    "piano_roll.mute_notes" => own is [{ IsMuted: true }],
                    _ => own.Length == 2,
                };
                check(r.Thrown is null && others.SequenceEqual(gone ? [High] : [Low, High])
                      && (gone ? own.Length == 0 && r.Commits == 0 : applied && r.Commits == 1),
                    $"{key}: a menu opened on a note changes {(gone ? "nothing once it is gone" : "that note after a reload")} ({r})");
            }
        using (var r = new Rig(pump))
        {
            r.OpenMenu(0);
            r.Pick("articulation");
            check(r.Notes[0].ArticulationId == 1 && r.CurveOf(60) == r.Before, $"an articulation leaves the note's expression alone ({r})");
        }
    }

    // A controller lane writes its own controller of the clip it shows, whatever the other lanes hold.
    private static void Controllers(Action<bool, string> check, Action pump)
    {
        var stored = new Dictionary<int, AutomationPoint[]> { [1] = [new(0, 0.5f)], [11] = [new(0, 0.25f)] };
        var written = new List<int>();
        var roll = new PianoRollView
        {
            ControllersInClip = () => stored.Keys.ToArray(),
            GetController = c => stored.GetValueOrDefault(c) ?? [],
            SetController = (c, points) => { stored[c] = points; written.Add(c); },
        };
        roll.SetClipIdentity(1, 0);
        roll.SetNotes([Held], 4);
        var host = new Window { Width = 1200, Height = 900, Content = roll };
        host.Show();
        pump();
        EnvelopeEditingChecks.Invoke(roll, "SelectController", 1);
        EnvelopeEditingChecks.Invoke(roll, "AddControllerLane");
        pump();
        ClipToolPrefs.State.SetPrimary(EditTool.Draw);
        Control primary = EnvelopeEditingChecks.Prop<Control>(roll, "_ctlLane");
        var lanes = roll.GetVisualDescendants().OfType<Control>().Where(c => c.GetType() == primary.GetType() && c.IsEffectivelyVisible).ToArray();
        check(lanes.Length == 2, $"a second controller lane is open ({lanes.Length} lanes)");
        var extra = lanes.First(l => l != primary);
        Point At(double beat, double part) => extra.TranslatePoint(new Point(roll.BeatToX(beat), extra.Bounds.Height * part), host)!.Value;
        void Draw(Action? meanwhile = null)
        {
            host.MouseDown(At(1, 0.3), MouseButton.Left);
            pump();
            host.MouseMove(At(2, 0.6), RawInputModifiers.LeftMouseButton);
            pump();
            meanwhile?.Invoke();
            host.MouseMove(At(3, 0.4), RawInputModifiers.LeftMouseButton);
            host.MouseUp(At(3, 0.4), MouseButton.Left);
            pump();
        }
        Draw();
        check(written.SequenceEqual([11]) && stored[1].Length == 1 && stored[11].Length > 1,
            $"a stroke in the second lane writes only its controller ({string.Join(", ", written)})");
        written.Clear();
        Draw(() => { roll.SetClipIdentity(1, 1); roll.SetNotes([Low], 4); pump(); });
        check(written.Count == 0, $"a controller stroke does not follow the roll to another clip ({string.Join(", ", written)})");
        host.Close();
    }

    /// <summary>A roll on a real engine clip with one bent note, and one gesture in its Bend lane.</summary>
    private sealed class Rig : IDisposable
    {
        private readonly Engine _engine = new();
        private readonly Track _track;
        private readonly int _clip;
        private readonly ClipSet _set;
        private readonly Window _host;
        private readonly Action _pump;
        private MenuItem[] _menu = [];
        internal readonly PianoRollView Roll;
        internal readonly MidiNote Start;
        internal readonly string Before;
        internal int Commits;
        internal Exception? Thrown;
        internal IPointer? Pointer;
        internal Control Lane => EnvelopeEditingChecks.Prop<Control>(Roll, "_expr");
        internal MidiNote[] Notes => _track.Clips.GetNotes(_clip).OrderBy(n => n.StartBeat).ThenBy(n => n.Pitch).ToArray();

        internal Rig(Action pump)
        {
            _pump = pump;
            _engine.Audio.Stop();
            _track = _engine.Tracks.AddInstrument();
            _clip = _track.Clips.AddMidi(4, 4);
            int curve = _engine.Midi.CreateNoteExpression([
                new((int)ExpressionDimension.Bend, 0.5f, 1), new((int)ExpressionDimension.Bend, 1.5f, 1),
                new((int)ExpressionDimension.BendRoute, 0, BendRouting.StandardMidi)]);
            Start = Held with { ExpressionId = curve };
            _track.Clips.SetNotes(_clip, [Start]);
            _set = new ClipSet([new OpenClip(_track.Id, _clip, 4, 4)], _track.Id, _clip);
            Roll = new PianoRollView
            {
                Bpm = () => 120,
                ExpressionOf = id => _engine.Midi.GetNoteExpression(id),
                CreateExpression = pts => _engine.Midi.CreateNoteExpression(pts),
                ArticulationMapOf = _ => new ArticulationMap { Articulations = [new Articulation { Id = 1, Name = "Long" }] },
                CommitClips = (changed, _) =>
                {
                    Commits++;
                    foreach (var c in changed) _track.Clips.SetNotes(c.ClipIndex, c.Notes.ToArray());
                },
            };
            Load(false);
            _host = new Window { Width = 1200, Height = 700, Content = Roll };
            _host.Show();
            pump();
            Roll.SetLaneMode(PianoRollView.LaneMode.Bend);
            pump();
            Lane.AddHandler(InputElement.PointerPressedEvent, (_, e) => Pointer = e.Pointer, RoutingStrategies.Tunnel);
            Before = CurveOf(60);
        }

        private void Load(bool recording) => Roll.SetClips(_set,
            [new ClipNotes(_track.Id, _clip, _track.Clips.GetNotes(_clip))], _ => Avalonia.Media.Brushes.SteelBlue, recordingRefresh: recording);

        internal void Reload(MidiNote[] notes, bool recording)
        {
            _track.Clips.SetNotes(_clip, notes);
            Load(recording);
            _pump();
        }

        /// <summary>A recording's refresh after the clip got room before its first beat.</summary>
        internal void ExtendLeft(double beats)
        {
            _set.UpdateGeometry(_track.Id, _clip, 4 - beats, 4 + beats);
            Reload(_track.Clips.GetNotes(_clip).Select(n => n with { StartBeat = n.StartBeat + beats }).ToArray(), recording: true);
        }

        internal string CurveOf(int pitch, ExpressionDimension dim = ExpressionDimension.Bend)
            => string.Join(" ", _track.Clips.GetNotes(_clip).Where(n => n.Pitch == pitch)
                .SelectMany(n => _engine.Midi.GetNoteExpression(n.ExpressionId)).Where(p => p.Dimension == (int)dim)
                .Select(p => FormattableString.Invariant($"{p.Beat:0.##}:{p.Value:0.##}")));

        private Point At(double beat, float bend) => Lane.TranslatePoint(new Point(Roll.BeatToX(beat),
            (double)EnvelopeEditingChecks.Invoke(Lane, "ValueToY", bend)!), _host)!.Value;

        private void Try(Action act)
        {
            try { act(); _pump(); }
            catch (Exception ex) { Thrown ??= ex.InnerException ?? ex; }
        }

        /// <summary>Presses in the lane and drags: over the point at beat 1.5 for Select and Erase.</summary>
        internal void Begin(EditTool tool)
        {
            ClipToolPrefs.State.SetPrimary(tool);
            EnvelopeEditingChecks.Prop<HashSet<int>>(Roll, "_selection").Add(0);
            _host.MouseDown(At(1.5, 1), MouseButton.Left);
            _pump();
            _host.MouseMove(At(1.6, 0.5f), RawInputModifiers.LeftMouseButton);
            _pump();
        }

        internal void Hover(EditTool tool, RawInputModifiers keys)
        {
            ClipToolPrefs.State.SetPrimary(tool);
            Try(() => _host.MouseMove(At(1.4, 0.2f), keys));
            Try(() => _host.MouseMove(At(1.6, 0.5f), keys));
        }

        internal void Finish(double shift = 0)
        {
            Try(() => _host.MouseMove(At(1.8 + shift, 0), RawInputModifiers.LeftMouseButton));
            Try(() => _host.MouseUp(At(1.8 + shift, 0), MouseButton.Left));
        }

        /// <summary>A box from the left of the point at beat 1.5 to its right.</summary>
        internal void BeginBox()
        {
            ClipToolPrefs.State.SetPrimary(EditTool.Select);
            EnvelopeEditingChecks.Prop<HashSet<int>>(Roll, "_selection").Add(0);
            Try(() => _host.MouseDown(At(1.2, 1.5f), MouseButton.Left));
            Try(() => _host.MouseMove(At(1.4, 1.2f), RawInputModifiers.LeftMouseButton));
        }

        internal void FinishBox(double shift)
        {
            Try(() => _host.MouseMove(At(1.8 + shift, 0.5f), RawInputModifiers.LeftMouseButton));
            Try(() => _host.MouseUp(At(1.8 + shift, 0.5f), MouseButton.Left));
        }

        /// <summary>The picked points, as pitch:index.</summary>
        internal string Picked => string.Join(" ", EnvelopeEditingChecks.Prop<PickedPoints>(Lane, "_selPts")
            .Select(s => $"{EnvelopeEditingChecks.Prop<List<MidiNote>>(Roll, "_notes")[s.Note].Pitch}:{s.Idx}"));

        internal void OpenMenu(int hit)
        {
            Roll.ShowArticulationMenu(EnvelopeEditingChecks.Prop<Control>(Roll, "_gridControl"), hit, 2);
            _pump();
            _menu = _host.GetVisualDescendants().OfType<MenuItem>().Where(i => i.IsEffectivelyVisible).ToArray();
        }

        internal void Pick(string key)
        {
            var item = key == "articulation"
                ? _menu.SelectMany(m => m.Items.OfType<MenuItem>()).FirstOrDefault(m => m.Header as string == "Long")
                : _menu.FirstOrDefault(m => m.Header as string == Loc.T(key));
            if (item is null) { Thrown = new InvalidOperationException($"no {key} in: {string.Join(", ", _menu.Select(m => m.Header))}"); return; }
            Try(() => item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)));
        }

        public override string ToString() => $"{Commits} commits; {string.Join(", ", Notes.Select(n => $"{n.Pitch}@{n.StartBeat} [{CurveOf(n.Pitch)}]"))}"
            + (Thrown is null ? "" : $"; {Thrown.GetType().Name}: {Thrown.Message}");

        public void Dispose() { _host.Close(); _pump(); _engine.Dispose(); }
    }
}
