// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The clip editor's tools and the clip they work on (#1247, 046): the envelope tab, Generate and the
// Clip section follow the active clip, and a Session slot on the clipboard stays the clip that was
// cut or copied.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Nota.App;
using Nota.Application;
using Nota.Application.Editing;
using Nota.Application.Editing.EditTools;
using Nota.Application.Midi;
using Nota.Engine;

internal static class ClipToolChecks
{
    /// <summary>Runs the cases and returns how many checks ran.</summary>
    internal static int Run(Action<bool, string> check, Action pump)
    {
        int ran = 0;
        void Check(bool ok, string label) { ran++; check(ok, label); }
        try
        {
            Tools(Check, pump);
            Envelopes(Check, pump);
            Generate(Check, pump);
            Fields(Check, pump);
            Slots(Check, pump);
        }
        finally { ClipToolPrefs.State.SetPrimary(EditTool.Select); }
        return ran;
    }

    private static void Tools(Action<bool, string> check, Action pump)
    {
        using var r = new Rig(pump);
        r.Roll.SetActiveClip(1);
        foreach (var tool in EditTools.OfferedBy(ToolEditor.Midi))
        {
            ClipToolPrefs.State.SetPrimary(tool);
            pump();
            check(r.Roll.Clips.Active == 1 && r.Stored == r.Start, $"{tool} keeps the active clip and its notes ({r})");
        }
        ClipToolPrefs.State.SetPrimary(EditTool.Select);
        ClipToolPrefs.State.SetSecondary(EditTool.Draw);
        int taps = 0;
        var tap = ClipToolKeys.TapHoldKey;
        ClipToolKeys.TapHoldKey = () => taps++;
        try
        {
            foreach (bool gesture in new[] { true, false })
            {
                var hold = new KeyEventArgs { Key = Key.Tab };
                bool took = ClipToolKeys.KeyDown(hold, ToolEditor.Midi);
                var during = PianoRollView.ActiveTool;
                if (gesture) ClipToolKeys.GestureStarted();
                ClipToolKeys.KeyUp(hold);
                check(took && during == EditTool.Draw && PianoRollView.ActiveTool == EditTool.Select && taps == (gesture ? 0 : 1) && r.Roll.Clips.Active == 1,
                    $"the hold key lends the secondary tool, {(gesture ? "and a gesture during it is no tap" : "and a tap cycles the tabs")} ({during}, {taps} taps; {r})");
            }
        }
        finally { ClipToolKeys.TapHoldKey = tap; }
        foreach (bool envelopes in new[] { true, false })
        {
            r.Tab(envelopes);
            check(r.Roll.Clips.Active == 1 && r.Stored == r.Start, $"the {(envelopes ? "Envelopes" : "Notes")} tab keeps the active clip ({r})");
        }
    }

    private static void Envelopes(Action<bool, string> check, Action pump)
    {
        foreach (var (name, change) in new (string, Action<Rig>)[]
        {
            ("a reload", r => r.Reload()),
            ("a take's refresh", r => r.Reload(recording: true)),
            ("another active clip", r => r.Roll.SetActiveClip(1)),
        })
        {
            using var r = new Rig(pump);
            r.Tab(true);
            r.Envelope.Pick(1);
            string picked = r.Envelope.Kind.Name;
            change(r);
            pump();
            check(r.Envelope.Kind.Name == picked, $"the picked envelope stays over {name} ({picked} → {r.Envelope.Kind.Name})");
        }
        using (var r = new Rig(pump))
        {
            r.Tab(true);
            object before = r.Overlay;
            r.Reload(recording: true);
            check(ReferenceEquals(before, r.Overlay), "a take's refresh does not rebuild the envelope of the same clip");
            r.Roll.SetActiveClip(1);
            r.Envelope.Source!.Kind.Write(r.Track.Clips, 1, [new(0, 0.5f)]);
            check(r.Envelope.Source!.Read()?.Points.Length == 1 && r.Track.Clips.GetMidiEnvelope(0, MidiEnvelopeKind.Velocity).Length == 0,
                "the envelope is the active clip's");
        }
    }

    private static void Generate(Action<bool, string> check, Action pump)
    {
        using (var r = new Rig(pump))
        {
            r.PickTool("rhythm");
            string first = r.NotesOf(0);
            check(r.Roll.Previewing && first != r.StartOf(0) && r.NotesOf(1) == r.StartOf(1), $"a tool previews in the active clip ({r})");
            r.Roll.SetActiveClip(1);
            pump();
            r.Reroll(7);
            check(r.NotesOf(0) == r.StartOf(0) && r.NotesOf(1) != r.StartOf(1), $"after another clip became active the tool works on that one ({r})");
            r.Tool("Revert");
            check(r.Stored == r.Start, $"Revert puts both clips back ({r})");
        }
        using (var r = new Rig(pump))
        {
            r.PickTool("rhythm");
            r.Roll.SetActiveClip(1);
            pump();
            string heard = r.NotesOf(0);
            r.Tool("Apply");
            check(r.NotesOf(0) == heard && r.NotesOf(1) == r.StartOf(1) && !r.Roll.Previewing, $"Apply after a switch keeps the result that was heard, in its clip ({r})");
        }
    }

    // Length in the Clip section, dragged up by two beats.
    private static void Fields(Action<bool, string> check, Action pump)
    {
        foreach (var (name, meanwhile, want) in new (string, Action<Rig>, string)[]
        {
            ("nothing", _ => { }, "0:6"),
            ("a repaint", r => r.Reload(), "0:6"),
            ("another active clip", r => r.Roll.SetActiveClip(1), ""),
            ("a new length", r => { r.Lengths[0] = 3; r.Reload(); }, ""),
        })
        {
            using var r = new Rig(pump);
            r.DragLength(meanwhile);
            check(r.Resized == want, $"a Length drag over {name} sets \"{want}\" ({r.Resized})");
        }
    }

    private static void Slots(Action<bool, string> check, Action pump)
    {
        foreach (bool cut in new[] { true, false })
        {
            string how = cut ? "cut" : "copied";
            foreach (var (name, change, at, want) in new (string, Action<Grid>, int, string)[]
            {
                ("nothing", _ => { }, 3, "61"),
                ("a scene above it is deleted", g => g.DeleteScene(0), 3, "61"),
                ("a scene is inserted above it", g => g.InsertScene(0), 4, "61"),
                ("its scene is moved down", g => g.MoveScene(1, 2), 3, "61"),
                ("its scene is deleted", g => g.DeleteScene(1), 3, ""),
                ("it is deleted", g => g.DeleteSlot(1), 3, ""),
                ("its notes are edited", g => g.Edit(1, 65), 3, "65"),
                ("an agent deletes a scene above it", g => g.Outside(s => s.RemoveScene(0)), 3, "61"),
                ("an agent deletes its scene", g => g.Outside(s => s.RemoveScene(1)), 3, ""),
                ("a scene above it is deleted and undone", g => { g.DeleteScene(0); g.Undo(); }, 3, "61"),
                ("it is deleted and another clip put there", g => { g.DeleteSlot(1); g.Put(1, 70); }, 3, ""),
            })
            {
                using var g = new Grid(pump);
                g.Take(1, cut);
                change(g);
                string before = g.ToString();
                g.PasteAt(at);
                int from = g.Find("61");
                check(g.At(at) == want && (want != "" || g.ToString() == before) && g.Count("70") <= 1 && (want == "" || g.Count(want) == (cut ? 1 : 2)),
                    $"a {how} slot after {name} pastes \"{want}\" ({before} → {g}, first at {from})");
            }
        }
        // Scene 3 holds a copy of the clip that was taken.
        foreach (var (name, change, want) in new (string, Action<Grid>, string)[]
        {
            ("its notes are edited", g => g.Edit(1, 65), "65"),
            ("it is deleted", g => g.DeleteSlot(1), ""),
        })
        {
            using var g = new Grid(pump);
            g.Edit(2, 61);
            g.Take(1, cut: true);
            change(g);
            g.PasteAt(3);
            check(g.At(3) == want && g.At(2) == "61", $"with a copy of the clip below it, a cut slot after {name} pastes \"{want}\" ({g})");
        }
        using (var g = new Grid(pump))
        {
            g.Take(1, cut: false);
            g.PasteAt(1);
            g.PasteAt(3);
            check(g.At(3) == "61", $"a copied slot pasted onto itself can be pasted again ({g})");
        }
        using (var g = new Grid(pump))
        {
            var (offered, pasted) = g.TimelinePasteAfterDelete();
            check(!offered && !pasted, $"when the copied slot is gone, the timeline does not paste what was copied there before it ({offered}, {pasted})");
        }
        using (var g = new Grid(pump))
        {
            var other = g.AddTrack();
            g.Take(1, cut: true);
            g.PasteAt(3, other);
            g.PasteAt(4, other);
            check(g.Count("61") == 0 && g.At(3, other) == "61" && g.At(4, other) == "61", $"a clip cut to another track can be pasted again from there ({g}; {g.At(3, other)}, {g.At(4, other)})");
        }
        using (var first = new Grid(pump))
        using (var second = new Grid(pump))
        {
            first.Take(1, cut: true);
            string before = second.ToString();
            second.PasteAt(3);
            check(second.ToString() == before, $"a slot cut in one project is not taken from another ({before} → {second})");
        }
    }

    /// <summary>A Session grid with a clip on scenes 0–2 whose notes name them: 60, 61 and 62.</summary>
    private sealed class Grid : IDisposable
    {
        private readonly Engine _engine = new();
        private readonly Track _track;
        private readonly SessionView _view;
        private readonly Action _pump;

        internal Grid(Action pump)
        {
            _pump = pump;
            _engine.Audio.Stop();
            _track = _engine.Tracks.AddInstrument();
            while (_engine.Session.SceneCount < 6) _engine.Session.AddScene();
            for (int s = 0; s < 3; s++) Fill(s, 60 + s);
            _view = new SessionView(_engine);
            _view.Refresh();
        }

        private void Fill(int scene, int pitch)
        {
            _engine.Session.AddMidiClip(_track, scene);
            _engine.Session.SetNotes(_track, scene, [new MidiNote(pitch, 0, 1, 0.8f)]);
        }

        internal void Take(int scene, bool cut)
        {
            _view.SelectSlot(_track.Id, scene);
            if (cut) _view.CutSelection(); else _view.CopySelection();
        }

        internal Track AddTrack() { var track = _engine.Tracks.AddInstrument(); _view.Refresh(); return track; }
        internal void PasteAt(int scene, Track? track = null) { _view.SelectSlot((track ?? _track).Id, scene); _view.PasteSelection(); _pump(); }
        internal (bool Offered, bool Pasted) TimelinePasteAfterDelete()
        {
            int clip = _track.Clips.AddMidi(0, 4);
            var timeline = new ArrangementView(_engine);
            timeline.Refresh();
            timeline.Select(_track.Id, clip);
            if (!timeline.CopySelectedClip()) return (true, true);
            Take(1, cut: false);
            DeleteSlot(1);
            return (timeline.HasClipClipboard, timeline.PasteClipboardAt(_track.Id, 8) || _engine.Tracks.TryGetClipSnapshot(_track.Id, 1, out _));
        }
        internal void DeleteSlot(int scene) { _view.SelectSlot(_track.Id, scene); _view.DeleteSelection(); _pump(); }
        internal void Put(int scene, int pitch) { EnvelopeEditingChecks.Invoke(_view, "InsertMidiClip", _track.Id, scene); _engine.Session.SetNotes(_track, scene, [new MidiNote(pitch, 0, 1, 0.8f)]); _pump(); }
        internal void Edit(int scene, int pitch) { _engine.Session.SetNotes(_track, scene, [new MidiNote(pitch, 0, 1, 0.8f)]); _view.Refresh(); _pump(); }
        internal void Outside(Action<Session> edit) { edit(_engine.Session); _view.Refresh(); _pump(); }
        internal void Undo() { _engine.History.Undo(); _view.Refresh(); _pump(); }
        internal void DeleteScene(int scene) { Rows("RemoveScene", scene); }
        internal void MoveScene(int from, int to) { Rows("MoveScene", from, to); }
        internal void InsertScene(int at) { Rows("SceneInserted", _engine.Session.InsertScene(at)); }

        private void Rows(string name, params object?[] args)
        {
            EnvelopeEditingChecks.Invoke(EnvelopeEditingChecks.Prop<object>(_view, "Launches"), name, args);
            _view.Refresh();
            _pump();
        }

        internal string At(int scene, Track? track = null) => string.Join("+", _engine.Session.GetNotes(track ?? _track, scene).Select(n => n.Pitch));
        internal int Count(string clip) => Enumerable.Range(0, _engine.Session.SceneCount).Count(s => At(s) == clip);
        internal int Find(string clip) => Enumerable.Range(0, _engine.Session.SceneCount).FirstOrDefault(s => At(s) == clip, -1);
        public override string ToString() => string.Join(",", Enumerable.Range(0, _engine.Session.SceneCount).Select(s => At(s) is { Length: > 0 } t ? t : "-"));
        public void Dispose() => _engine.Dispose();
    }

    /// <summary>The clip editor on two clips of one track, writing to a real engine.</summary>
    private sealed class Rig : IDisposable
    {
        private readonly Engine _engine = new();
        private readonly ClipSet _set;
        private readonly Window _host;
        private readonly ClipEditorView _editor;
        private readonly Action _pump;
        private readonly List<string> _resized = [];
        internal readonly Track Track;
        internal readonly PianoRollView Roll;
        internal readonly double[] Lengths = [4, 4];
        private readonly string[] _start;

        internal Rig(Action pump)
        {
            _pump = pump;
            _engine.Audio.Stop();
            Track = _engine.Tracks.AddInstrument();
            for (int i = 0; i < 2; i++)
            {
                Track.Clips.AddMidi(i * 8, 4);
                Track.Clips.SetNotes(i, [new MidiNote(60 + i, 0, 1, 0.8f)]);
            }
            _start = [NotesOf(0), NotesOf(1)];
            _set = new ClipSet([new OpenClip(Track.Id, 0, 0, 4), new OpenClip(Track.Id, 1, 8, 4)], Track.Id, 0);
            void Write(IReadOnlyList<ClipNotes> clips) { foreach (var c in clips) Track.Clips.SetNotes(c.ClipIndex, c.Notes.ToArray(), live: true); }
            Roll = new PianoRollView { Bpm = () => 120, CommitClips = (clips, _) => Write(clips), CommitClipsLive = Write };
            Reload();
            var geometry = new ClipGeometry
            {
                Start = () => Roll.ActiveClip.StartBeat,
                Length = () => Lengths[Roll.Clips.Active],
                Resize = v => { _resized.Add(FormattableString.Invariant($"{Roll.Clips.Active}:{v}")); return true; },
            };
            _editor = new ClipEditorView(Roll, "Clip", 0, _engine.Tracks, Track.Id, 0, geometry: geometry, history: _engine.History);
            _host = new Window { Width = 1300, Height = 900, Content = _editor };
            _host.Show();
            pump();
        }

        internal string Resized => string.Join(" ", _resized);
        internal string Start => _start[0] + " | " + _start[1];
        internal string StartOf(int clip) => _start[clip];
        internal string Stored => NotesOf(0) + " | " + NotesOf(1);
        internal string NotesOf(int clip) => string.Join(" ", Track.Clips.GetNotes(clip).OrderBy(n => n.StartBeat).ThenBy(n => n.Pitch)
            .Select(n => FormattableString.Invariant($"{n.Pitch}@{n.StartBeat:0.##}")));
        internal object Overlay => EnvelopeEditingChecks.Prop<object>(_editor, "_envOverlay");
        internal ClipEnvelopeEditor Envelope => EnvelopeEditingChecks.Prop<ClipEnvelopeEditor>(Overlay, "Envelope");
        private object ToolsView => EnvelopeEditingChecks.Prop<object>(_editor, "_tools");

        internal void Reload(bool recording = false)
        {
            Roll.SetClips(_set, [.. _set.Clips.Select(c => new ClipNotes(c.TrackId, c.ClipIndex, Track.Clips.GetNotes(c.ClipIndex)))],
                _ => NotaPalette.Accent, recordingRefresh: recording);
            _pump();
        }

        internal void Tab(bool envelopes)
        {
            EnvelopeEditingChecks.Prop<Action<int>>(_editor, "_setTab")(envelopes ? 1 : 0);
            EnvelopeEditingChecks.Invoke(_editor, "ShowTab", envelopes);
            _pump();
        }

        internal void PickTool(string id)
        {
            var tool = MidiToolCatalog.Find(id) ?? MidiToolCatalog.Generators.First();
            EnvelopeEditingChecks.Invoke(ToolsView, "SelectTool", tool, true);
            _pump();
        }

        internal void Reroll(int seed) { EnvelopeEditingChecks.Invoke(ToolsView, "SetSeed", seed); _pump(); }
        internal void Tool(string command) { EnvelopeEditingChecks.Invoke(ToolsView, command); _pump(); }

        internal void DragLength(Action<Rig> meanwhile)
        {
            EnvelopeEditingChecks.Prop<ClipSidePanel>(_editor, "_panel").Pick(ClipPanelSections.Clip);
            _pump();
            var field = EnvelopeEditingChecks.Prop<ClipBeatField>(EnvelopeEditingChecks.Prop<object>(_editor, "_props"), "_length").Control;
            Point At(double up) => field.TranslatePoint(new Point(field.Bounds.Width - 4, field.Bounds.Height / 2 - up), _host)!.Value;
            _host.MouseDown(At(0), MouseButton.Left);
            _host.MouseMove(At(6), RawInputModifiers.LeftMouseButton);
            _pump();
            meanwhile(this);
            _pump();
            _host.MouseMove(At(12), RawInputModifiers.LeftMouseButton);
            _host.MouseUp(At(12), MouseButton.Left);
            _pump();
        }

        public override string ToString() => $"active {Roll.Clips.Active}; {Stored}";
        public void Dispose() { _host.Close(); _engine.Dispose(); }
    }
}
