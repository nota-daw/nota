// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// A note edit reaches the notes it was started on (--piano-roll-viewport, #1247 043). The Piano
// Roll reloads its notes while a pointer is down: a recording take lands, an undo runs, an agent
// edits the clip. A drag kept the notes and indices of the press, so it deleted, muted or moved
// whatever note had taken the index, or wrote the clip back without the recorded note.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Nota.App;
using Nota.Application.Editing;
using Nota.Application.Editing.EditTools;
using Nota.Engine;

internal static class NoteOwnerChecks
{
    private static readonly MidiNote Take = new(55, 0, 0.5, 0.6f);
    private static readonly MidiNote Held = new(60, 1, 1, 0.8f);
    private static readonly MidiNote Other = new(64, 2.5, 0.5, 0.7f);

    /// <summary>Runs the cases and returns how many checks ran.</summary>
    internal static int Run(Action<bool, string> check, Action pump)
    {
        int ran = 0;
        void Check(bool ok, string label) { ran++; check(ok, label); }
        bool click = PianoRollView.SingleClickAddsNote;
        try
        {
            Takes(Check, pump);
            Plain(Check, pump);
            Chord(Check, pump);
            Replaced(Check, pump);
            Owners(Check, pump);
            Audition(Check, pump);
        }
        finally
        {
            PianoRollView.SingleClickAddsNote = click;
            ClipToolPrefs.State.SetPrimary(EditTool.Select);
        }
        return ran;
    }

    // A recorded note lands before the others while the button is down.
    private static void Takes(Action<bool, string> check, Action pump)
    {
        void Case(string name, EditTool tool, (double Beat, int Pitch) from, (double Beat, int Pitch) to, Func<Rig, bool> expected)
        {
            using var r = new Rig(pump, [Held, Other]);
            r.Begin(tool, from, to);
            r.Land(Take);
            r.Finish(to);
            check(r.Thrown is null && expected(r), $"{name}: a take that lands meanwhile is kept, and only the held note is edited ({r})");
        }
        bool Kept(Rig r) => r.Notes.Contains(Take) && r.Notes.Contains(Other);
        Case("Erase", EditTool.Erase, (1.5, 60), (1.6, 60), r => Kept(r) && r.Notes.Length == 2);
        Case("Mute", EditTool.Mute, (1.5, 60), (1.6, 60), r => Kept(r) && r.Notes.Single(n => n.Pitch == 60).IsMuted);
        Case("Paint", EditTool.Paint, (3, 67), (3.4, 67), r => Kept(r) && r.Notes.Contains(Held) && r.Notes.Any(n => n.Pitch == 67));
        Case("Line", EditTool.Line, (3, 67), (3.9, 69), r => Kept(r) && r.Notes.Contains(Held) && r.Notes.Any(n => n.Pitch == 67));
        // A move or a trim ends when the number of notes changes (#617), back where it started.
        Case("Move", EditTool.Select, (1.5, 60), (1.5, 62), r => Kept(r) && r.Notes.Contains(Held) && r.Notes.Length == 3);
        Case("Trim", EditTool.Select, (1.98, 60), (2.25, 60), r => Kept(r) && r.Notes.Contains(Held) && r.Notes.Length == 3);
        bool Drawn(Rig r) => Kept(r) && r.Notes.Contains(Held) && r.Notes.Any(n => n.Pitch == 67 && n.StartBeat == 3) && r.Notes.Length == 4;
        Case("Draw", EditTool.Draw, (3, 67), (3.5, 67), Drawn);
        using var early = new Rig(pump, [Held, Other]);
        early.Begin(EditTool.Draw, (3, 67), null);
        early.Land(Take);
        early.Finish((3.5, 67));
        check(early.Thrown is null && Drawn(early), $"Draw: a take that lands before the pointer moves is kept, and so is the new note ({early})");
        early.Undo();
        check(early.Notes.SequenceEqual([Take, Held, Other]), $"Undo takes back the drawn note only ({early})");
    }

    // The same gestures with nothing landing meanwhile, so a case above cannot pass by doing nothing.
    private static void Plain(Action<bool, string> check, Action pump)
    {
        using (var r = new Rig(pump, [Held, Other]))
        {
            r.Begin(EditTool.Draw, (3, 67), (3.5, 67));
            r.Finish((3.5, 67));
            check(r.Thrown is null && r.Notes.Any(n => n.Pitch == 67), $"Draw adds its note ({r})");
        }
        foreach (bool moved in new[] { false, true })
        {
            string[] ends = [.. new[] { false, true }.Select(refresh =>
            {
                using var r = new Rig(pump, [Held, Other]);
                r.Begin(EditTool.Draw, (3, 67), moved ? (3.25, 67) : null);
                if (refresh) { r.Refresh(); r.Refresh(); }
                r.Move((3.5, 67));
                if (refresh) r.Refresh();
                r.Finish((3.9, 67));
                return r.ToString();
            })];
            check(ends[1] == ends[0] && ends[0].Contains("67@3"), $"Draw goes on over refreshes that bring nothing new, moved before {moved} ({string.Join(" / ", ends)})");
        }
        using (var r = new Rig(pump, [Held, Other]))
        {
            r.Begin(EditTool.Select, (1.5, 60), (1.5, 62));
            r.Refresh();
            r.Refresh();
            r.Finish((1.5, 62));
            check(r.Thrown is null && r.Commits == 1 && r.Notes.SequenceEqual([Held with { Pitch = 62 }, Other]), $"a move goes on over refreshes that bring nothing new ({r})");
        }
    }

    // A drawn chord is one held thing: its other notes follow the root, in the engine too.
    private static void Chord(Action<bool, string> check, Action pump)
    {
        var options = ClipToolPrefs.Draw;
        ClipToolPrefs.SetDraw(options with { Chord = "major" });
        try
        {
            foreach (var (name, first, last) in new[] { ("length", (3.5, 67), (3.9, 67)), ("pitch", (3.0, 69), (3.0, 70)) })
            {
                string[] ends = [.. new[] { 0, 1, 2 }.Select(way =>
                {
                    using var r = new Rig(pump, [Held, Other]);
                    r.Begin(EditTool.Draw, (3, 67), null);
                    if (name == "pitch") r.Move((3, 67), RawInputModifiers.Shift);
                    foreach (var at in new[] { first, last, first, last })
                    {
                        r.Move(at, name == "pitch" ? RawInputModifiers.Shift : 0);
                        if (way == 1) r.Refresh();
                    }
                    if (way == 2) r.Land(Take);
                    r.Finish(last, name == "pitch" ? RawInputModifiers.Shift : 0);
                    var drawn = r.Notes.Except([Take, Held, Other]).ToArray();
                    string shape = $"{r.Commits} commits, {drawn.Length} notes, lengths {string.Join(" ", drawn.Select(n => n.LengthBeats).Distinct())}, {string.Join(" ", drawn.Select(n => $"{n.Pitch}@{n.StartBeat}"))}";
                    r.Undo();
                    return shape + $", undone {r.Notes.SequenceEqual(way == 2 ? [Take, Held, Other] : [Held, Other])}{r.Thrown}";
                })];
                check(ends[0].StartsWith("1 commits, 3 notes") && ends[0].Contains("undone True") && ends.Distinct().Count() == 1,
                    $"a drawn chord's {name} drag goes on over refreshes and a take, as one undo step ({string.Join(" / ", ends.Distinct())})");
            }
        }
        finally { ClipToolPrefs.SetDraw(options); }
    }

    // Another edit replaces the notes, their number unchanged: the held index names another note.
    private static void Replaced(Action<bool, string> check, Action pump)
    {
        MidiNote[] now = [Take, Other];
        foreach (var (name, tool, from, to) in new[]
        {
            ("Erase", EditTool.Erase, (1.5, 60), (1.6, 60)), ("Mute", EditTool.Mute, (1.5, 60), (1.6, 60)),
            ("Move", EditTool.Select, (1.5, 60), (1.5, 62)), ("Trim", EditTool.Select, (1.98, 60), (2.25, 60)),
        })
        {
            using var r = new Rig(pump, [Held, Other]);
            r.Begin(tool, from, to);
            r.Replace(now);
            r.Refresh();
            r.Finish(to);
            check(r.Thrown is null && r.Notes.SequenceEqual(now), $"{name}: a drag whose note was replaced edits no other note ({r})");
        }
        // The engine keeps notes in time order, so a move past another note renumbers both.
        using var s = new Rig(pump, [Held, Other]);
        s.Begin(EditTool.Select, (1.5, 60), (3.5, 60));
        s.Refresh();
        s.Finish((3.5, 60));
        check(s.Thrown is null && s.Notes.Contains(Other) && s.Notes.Any(n => n.Pitch == 60 && n.StartBeat == 3),
            $"Move: a refresh during the drag leaves the passed note alone ({s})");
    }

    // Two clips side by side: a preview, Esc and a commit keep each note in its clip.
    private static void Owners(Action<bool, string> check, Action pump)
    {
        using (var r = new Rig(pump, [Held], [Other]))
        {
            r.Begin(EditTool.Select, (1.5, 60), (1.5, 62));
            r.LoseFocus();
            r.Finish((1.5, 62));
            check(r.Thrown is null && r.Commits == 0 && r.NotesOf(0).SequenceEqual([Held]) && r.NotesOf(1).SequenceEqual([Other]) && r.Active == 0,
                $"a move that loses focus puts every note back in its clip ({r})");
        }
        using (var r = new Rig(pump, [Held, Other], [Held, Other]))
        {
            r.Begin(EditTool.Select, (1.5, 60), (1.75, 60));
            foreach (double beat in new[] { 2.5, 3.5, 4.5, 5.5, 6.5, 5.5, 4.5, 3.5, 2.5 })
            {
                r.Move((beat, 60));
                r.Refresh();
            }
            r.Move((2.5, 62));
            r.Refresh();
            r.Finish((2.5, 62));
            check(r.Thrown is null && r.Commits == 1 && r.NotesOf(0).SequenceEqual([Held with { Pitch = 62, StartBeat = 2 }, Other]) && r.NotesOf(1).SequenceEqual([Held, Other]),
                $"a note carried into the next clip and back over refreshes stays the one moved ({r})");
        }
        foreach (int refreshes in new[] { 1, 2, 3 })
        {
            // The new note sorts in before notes that were there at the press, in its clip and in the next.
            using var r = new Rig(pump, [Held, Other], [Held, Other]);
            r.Begin(EditTool.Draw, (2, 67), (2.25, 67));
            for (int i = 0; i < refreshes; i++) { r.Refresh(); r.Move((2.25 + i * 0.25, 67)); }
            bool drawn = r.NotesOf(0).Any(n => n.Pitch == 67);
            r.LoseFocus();
            check(r.Thrown is null && drawn && r.NotesOf(0).SequenceEqual([Held, Other]) && r.NotesOf(1).SequenceEqual([Held, Other]),
                $"Draw dropped after {refreshes} refreshes leaves the notes that were there ({r})");
        }
        using (var r = new Rig(pump, [Held], [Other]))
        {
            r.Begin(EditTool.Select, (1.5, 60), (5.5, 60));
            r.Finish((5.5, 60));
            check(r.Thrown is null && r.NotesOf(0).Length == 0 && r.NotesOf(1).Any(n => n.Pitch == 60 && n.StartBeat == 1),
                $"a note moved into the next clip belongs to it ({r})");
            r.Undo();
            check(r.NotesOf(0).SequenceEqual([Held]) && r.NotesOf(1).SequenceEqual([Other]) && r.Active == 0,
                $"Undo returns it to its own clip and keeps the active clip ({r})");
        }
    }

    private static void Audition(Action<bool, string> check, Action pump)
    {
        using var r = new Rig(pump, [Held, Other]);
        r.Begin(EditTool.Select, (1.5, 60), (1.5, 62));
        r.LoseFocus();
        r.Finish((1.5, 62));
        check(r.Sound.SequenceEqual(["+60", "-60", "+62", "-62"]), $"focus loss ends the note heard once ({string.Join(" ", r.Sound)})");
        check(r.Commits == 0 && r.Notes.SequenceEqual([Held, Other]), $"focus loss cancels the preview ({r})");
    }

    /// <summary>A roll on real engine clips, one per note list, four beats each.</summary>
    private sealed class Rig : IDisposable
    {
        private readonly Engine _engine = new();
        private readonly Track _track;
        private readonly int[] _clips;
        private readonly ClipSet _set;
        private readonly Window _host;
        private readonly Border _elsewhere = new() { Focusable = true, Height = 20 };
        private readonly PianoRollView _roll;
        private readonly Action _pump;
        internal readonly List<string> Sound = [];
        internal int Commits;
        internal Exception? Thrown;

        private Control Grid => EnvelopeEditingChecks.Prop<Control>(_roll, "_gridControl");
        internal int Active => _set.Active;
        internal MidiNote[] Notes => NotesOf(0);
        internal MidiNote[] NotesOf(int slot) => _track.Clips.GetNotes(_clips[slot]).OrderBy(n => n.StartBeat).ThenBy(n => n.Pitch).ToArray();

        internal Rig(Action pump, params MidiNote[][] clips)
        {
            _pump = pump;
            _engine.Audio.Stop();
            _track = _engine.Tracks.AddInstrument();
            _clips = clips.Select((_, i) => _track.Clips.AddMidi(i * 4, 4)).ToArray();
            for (int i = 0; i < clips.Length; i++) _track.Clips.SetNotes(_clips[i], clips[i]);
            _set = new ClipSet(_clips.Select((c, i) => new OpenClip(_track.Id, c, i * 4, 4)).ToArray(), _track.Id, _clips[0]);
            _roll = new PianoRollView
            {
                Bpm = () => 120,
                AuditionOn = (pitch, _) => Sound.Add("+" + pitch),
                AuditionOff = pitch => Sound.Add("-" + pitch),
                CommitClips = (changed, before) =>
                {
                    Commits++;
                    _engine.History.BeginGroup();
                    foreach (var c in changed) _track.Clips.SetNotes(c.ClipIndex, c.Notes.ToArray());
                    _engine.History.EndGroup();
                },
                CommitClipsLive = changed => { foreach (var c in changed) _track.Clips.SetNotes(c.ClipIndex, c.Notes.ToArray(), live: true); },
            };
            Load(false);
            var panel = new DockPanel { Children = { _elsewhere, _roll } };
            DockPanel.SetDock(_elsewhere, Dock.Top);
            _host = new Window { Width = 1200, Height = 700, Content = panel };
            _host.Show();
            pump();
        }

        private void Load(bool recording) => _roll.SetClips(_set,
            _clips.Select(c => new ClipNotes(_track.Id, c, _track.Clips.GetNotes(c))).ToArray(), _ => Avalonia.Media.Brushes.SteelBlue, recordingRefresh: recording);

        /// <summary>The next refresh of a recording: the clip as the engine holds it.</summary>
        internal void Refresh() => Try(() => Load(true));

        internal void Land(MidiNote take)
        {
            _track.Clips.SetNotes(_clips[0], [take, .. _track.Clips.GetNotes(_clips[0])], live: true);
            Refresh();
        }

        internal void Replace(MidiNote[] notes)
        {
            _track.Clips.SetNotes(_clips[0], notes);
            Load(false);
            _pump();
        }

        internal void Undo() { _engine.History.Undo(); Load(false); _pump(); }

        private Point At((double Beat, int Pitch) p) => Grid.TranslatePoint(
            new Point(_roll.BeatToX(p.Beat), (double)EnvelopeEditingChecks.Invoke(_roll, "PitchY", p.Pitch)! + _roll.RowH / 2), _host)!.Value;

        private void Try(Action act)
        {
            try { act(); _pump(); }
            catch (Exception ex) { Thrown ??= ex.InnerException ?? ex; }
        }

        internal void Begin(EditTool tool, (double, int) from, (double, int)? to)
        {
            ClipToolPrefs.State.SetPrimary(tool);
            Try(() => _host.MouseDown(At(from), MouseButton.Left));
            if (to is { } at) Try(() => _host.MouseMove(At(at), RawInputModifiers.LeftMouseButton));
        }

        internal void Move((double, int) to, RawInputModifiers keys = 0) => Try(() => _host.MouseMove(At(to), RawInputModifiers.LeftMouseButton | keys));

        internal void Finish((double, int) to, RawInputModifiers keys = 0)
        {
            Try(() => _host.MouseMove(At(to) + new Vector(1, 0), RawInputModifiers.LeftMouseButton | keys));
            Try(() => _host.MouseUp(At(to) + new Vector(1, 0), MouseButton.Left));
        }

        internal void LoseFocus() => Try(() => _elsewhere.Focus());

        public override string ToString() => $"{Commits} commits; " + string.Join(" | ", _clips.Select((_, i) =>
            string.Join(", ", NotesOf(i).Select(n => FormattableString.Invariant($"{n.Pitch}@{n.StartBeat:0.##}+{n.LengthBeats:0.##}{(n.IsMuted ? "m" : "")}")))))
            + (Thrown is null ? "" : $"; {Thrown.GetType().Name}: {Thrown.Message}");

        public void Dispose() { _host.Close(); _pump(); _engine.Dispose(); }
    }
}
