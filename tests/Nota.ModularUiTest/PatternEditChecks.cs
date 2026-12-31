// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// A step edit reaches the clip and the row it was started on (--pattern-edits, #1247 045). The
// clip, the pads and the clip's length can change while a step is painted or a row is renamed:
// a take is recorded, an undo runs, an agent edits the clip.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Nota.App;
using Nota.App.Pattern;
using Nota.Application.Localization;
using Nota.Engine;
using Nota.Presentation.Pattern;

internal static class PatternEditChecks
{
    private static readonly MidiNote Held = new(36, 0, 0.25, 0.8f), Other = new(40, 2, 0.25, 0.7f), Take = new(38, 1, 0.25, 0.6f);

    /// <summary>Runs the cases and returns how many checks ran.</summary>
    internal static int Run(Action<bool, string> check, Action pump)
    {
        int ran = 0;
        void Check(bool ok, string label) { ran++; check(ok, label); }
        Gestures(Check, pump);
        Takes(Check, pump);
        Replaced(Check, pump);
        Wheel(Check, pump);
        Rows(Check, pump);
        Resolution(Check, pump);
        return ran;
    }

    // Row 0 is C2 (36), row 2 D2 (38), row 4 E2 (40): the seeded octave. One note on beat 0 reads as 1/4 steps.
    private static readonly (string Name, KeyModifiers Keys, (int Row, double Beat, double V) From, (int Row, double Beat, double V) To, Func<MidiNote[], bool> Done)[] Drags =
    [
        ("Paint", KeyModifiers.None, (0, 1, 0.8), (0, 3, 0.8), n => n.Count(x => x.Pitch == 36) == 4),
        ("Clear", KeyModifiers.None, (0, 0, 0.8), (0, 1, 0.8), n => n.All(x => x.Pitch != 36)),
        ("Velocity", KeyModifiers.Shift, (0, 0, 0.8), (0, 0, 0.3), n => n.Any(x => x.Pitch == 36 && x.Velocity < 0.5f)),
        ("Brush", KeyModifiers.Shift, (0, 0, 0.3), (0, 1, 0.3), n => n.Any(x => x.Pitch == 36 && x.Velocity < 0.5f)),
    ];

    private static void Gestures(Action<bool, string> check, Action pump)
    {
        foreach (var d in Drags)
        {
            using var r = new Rig(pump, Held, Other);
            r.Press(d.From, d.Keys);
            r.Move(d.To, d.Keys);
            r.Echo();
            r.Release(d.To, d.Keys);
            check(r.Thrown is null && d.Done(r.Notes) && r.Notes.Contains(Other), $"{d.Name} edits its row ({r})");
            r.Undo();
            check(r.Notes.SequenceEqual([Held, Other]) && !r.Engine.History.CanUndo, $"{d.Name} is one undo step ({r})");
        }
    }

    // A recorded note lands while the button is down.
    private static void Takes(Action<bool, string> check, Action pump)
    {
        foreach (var d in Drags)
        {
            using var r = new Rig(pump, Held, Other);
            r.Press(d.From, d.Keys);
            r.Move(((d.From.Row, d.From.Beat, (d.From.V + d.To.V) / 2)), d.Keys);
            r.Land(Take);
            r.Move(d.To, d.Keys);
            r.Release(d.To, d.Keys);
            check(r.Thrown is null && r.Notes.Contains(Take) && r.Notes.Contains(Other) && d.Done(r.Notes) && r.Shows(Take),
                $"{d.Name}: a take that lands meanwhile is kept and shown ({r})");
            if (d.Name == "Clear") continue;   // its only write came before the take
            r.Undo();
            check(r.Notes.Contains(Take) && r.Notes.Contains(Other), $"{d.Name}: the first Undo keeps the take ({r})");
        }
        // Crossing an empty step writes nothing, so the next note cleared still takes the undo step.
        var next = Held with { StartBeat = 2 };
        using var gap = new Rig(pump, Held, next, Other);
        gap.Press((0, 0, 0.8));
        gap.Land(Take);
        gap.Move((0, 1, 0.8));
        gap.Move((0, 2, 0.8));
        gap.Release((0, 2, 0.8));
        bool cleared = gap.Notes.All(n => n.Pitch != Held.Pitch);
        gap.Undo();
        check(gap.Thrown is null && cleared && gap.Notes.Contains(Take) && gap.Notes.Contains(next),
            $"Clear over an empty step after a take: the first Undo keeps the take ({gap})");
        using var late = new Rig(pump, Held, Other);
        late.Press((0, 1, 0.8));
        late.Land(Take);
        late.Release((0, 1, 0.8));
        check(late.Thrown is null && late.Notes.Contains(Take) && late.Shows(Take), $"a take that lands before the release is shown after it ({late})");
    }

    // Another edit replaces the notes under the pointer: the gesture ends and writes nothing over it.
    private static void Replaced(Action<bool, string> check, Action pump)
    {
        MidiNote[] now = [Take, Other];
        foreach (var d in Drags)
        {
            using var r = new Rig(pump, Held, Other);
            r.Press(d.From, d.Keys);
            r.Move(((d.From.Row, d.From.Beat, (d.From.V + d.To.V) / 2)), d.Keys);
            r.Replace(now);
            r.Move(d.To, d.Keys);
            r.Release(d.To, d.Keys);
            check(r.Thrown is null && r.Notes.SequenceEqual(now) && r.Shows(Take), $"{d.Name}: an edit made meanwhile stays as it was made ({r})");
        }
        using (var r = new Rig(pump, Held, Other))
        {
            r.Press((0, 1, 0.8));
            r.Undo();
            r.Move((0, 3, 0.8));
            r.Release((0, 3, 0.8));
            check(r.Thrown is null && r.Notes.SequenceEqual([Held, Other]) && !r.Engine.History.CanUndo, $"Undo during a stroke ends the stroke ({r})");
        }
        using (var r = new Rig(pump, Held, Other))
        {
            r.Press((0, 1, 0.8));
            r.Length = 2;
            r.Reload();
            r.Release((0, 1, 0.8));
            check(r.Thrown is null && EnvelopeEditingChecks.Prop<double>(r.Lane, "ClipLength") == 2, $"a clip shortened during a stroke is drawn at its new length ({r})");
        }
    }

    // Wheel notches within 400 ms are one undo step, but not across another edit.
    private static void Wheel(Action<bool, string> check, Action pump)
    {
        using (var r = new Rig(pump, Held, Other))
        {
            r.Wheel((0, 0, 0.5)); r.Wheel((0, 0, 0.5));
            r.Undo();
            check(r.Notes.SequenceEqual([Held, Other]) && !r.Engine.History.CanUndo, $"two wheel notches are one undo step ({r})");
        }
        using (var r = new Rig(pump, Held, Other))
        {
            r.Wheel((0, 0, 0.5));
            MidiNote[] now = [Held with { Velocity = 0.5f }, Take, Other];
            r.Replace(now);
            r.Wheel((0, 0, 0.5));
            r.Undo();
            check(r.Notes.SequenceEqual(now), $"Undo of a wheel notch does not take another edit with it ({r})");
        }
    }

    // Pads come and go under an open rename field, and a row's menu names the row it was opened on.
    private static void Rows(Action<bool, string> check, Action pump)
    {
        foreach (bool typed in new[] { false, true })
        {
            using var r = new Rig(pump, rack: true, Held, Other);
            var box = r.Rename(1, typed ? "Clap" : null);   // the pad on 40
            r.AddPad(38);                                   // lands between 36 and 40
            r.Reload();
            check(r.Thrown is null && r.Name(40) == (typed ? "Clap" : r.DefaultName(40)) && r.Name(38) == r.DefaultName(38) && r.Name(36) == r.DefaultName(36),
                $"a name typed for a pad stays on that pad when another one is added, typed {typed} ({r.Names})");
            check(r.HeaderCount == 3 && r.Pitches.SequenceEqual([36, 38, 40]), $"the grid lists every pad once ({r.HeaderCount} rows)");
        }
        using (var r = new Rig(pump, Held, Other))
        {
            r.Rename(4, "Snare");
            r.Length = 8;
            r.Reload();
            check(r.Thrown is null && r.Name(40) == "Snare" && r.HeaderCount == 12, $"a name being typed survives a longer clip ({r.Name(40)}, {r.HeaderCount} rows)");
        }
        using (var r = new Rig(pump, Held, Other))
        {
            r.Rename(4, "Snare", KeyModifiers.None, Key.Escape);
            check(r.Name(40) == "E2", $"Esc puts the old name back ({r.Name(40)})");
            r.Rename(4, "Snare", KeyModifiers.None, Key.Enter);
            check(r.Name(40) == "Snare", $"Enter keeps the new one ({r.Name(40)})");
            r.Rename(2, null, KeyModifiers.None, Key.Enter);
            check(r.Name(38) == "D2" && !r.HasCustomName(38), "a name left as it was is still the note's own");
        }
        using (var r = new Rig(pump, rack: true, Held, Other))
        {
            var clear = r.Menu(1, "pattern.clear_row");
            r.AddPad(38);
            r.Reload();
            r.Pick(clear);
            check(r.Thrown is null && (r.Notes.Contains(Held) && !r.Notes.Contains(Other) || r.Notes.SequenceEqual([Held, Other])),
                $"a row's menu clears no other row after the pads change ({r})");
        }
    }

    // A step size is a way to look at the notes: changing it moves no note and keeps the place.
    private static void Resolution(Action<bool, string> check, Action pump)
    {
        MidiNote[] notes = [Held, new(36, 0.3, 0.2, 0.7f), new(36, 1.0 / 3, 0.2, 0.7f), Other];
        using (var r = new Rig(pump, notes))
        {
            var before = r.Notes;
            foreach (var res in StepResolution.DetectOrder) r.SetAll(res);
            check(r.Commits == 0 && r.Notes.SequenceEqual(before), $"no step size moves a note ({r})");
            r.SetAll(StepResolution.EighthT);
            r.Press((2, 1.0 / 3 + 0.01, 0.8)); r.Release((2, 1.0 / 3 + 0.01, 0.8));
            var hit = r.Notes.Single(n => n.Pitch == 38);
            check(Math.Abs(hit.StartBeat - 1.0 / 3) < 1e-5 && Math.Abs(hit.LengthBeats - 1.0 / 3) < 1e-5, $"a step lands on the new grid ({r})");
            r.SetAll(StepResolution.Quarter);
            check(r.Notes.Contains(hit), $"and keeps its time on a coarser one ({r})");
        }
        using (var r = new Rig(pump, Held) { Length = 64 })
        {
            r.Reload();
            r.SetAll(StepResolution.ThirtySecond);
            r.Page(3);
            double was = r.PageStart, beats = r.PageBeats;
            r.SetAll(StepResolution.Eighth);
            check(was > 0 && r.PageBeats > beats && r.PageStart <= was && was < r.PageStart + r.PageBeats,
                $"a coarser step size keeps the bar on screen ({was}+{beats} → {r.PageStart}+{r.PageBeats})");
            r.SetAll(StepResolution.ThirtySecond);
            check(r.PageStart <= was && r.PageStart >= 0, $"and the finer one shows the page start again ({r.PageStart}+{r.PageBeats})");
        }
    }

    /// <summary>The Pattern tab over a real engine clip, refreshed by its own writes as in the app.</summary>
    private sealed class Rig : IDisposable
    {
        internal readonly Engine Engine = new();
        private readonly Track _track;
        private readonly int _clip;
        private readonly PatternRowStore _store = new();
        private readonly PatternView _view;
        private readonly Window _host;
        private readonly Action _pump;
        internal double Length = 4;
        internal int Commits;
        internal Exception? Thrown;

        internal Control Lane => EnvelopeEditingChecks.Prop<Control>(_view, "_laneCtl");
        internal MidiNote[] Notes => _track.Clips.GetNotes(_clip).OrderBy(n => n.StartBeat).ThenBy(n => n.Pitch).ToArray();
        private List<PatternRow> RowList => EnvelopeEditingChecks.Prop<List<PatternRow>>(_view, "_rows");
        private List<PatternRowHeader> Headers => EnvelopeEditingChecks.Prop<List<PatternRowHeader>>(_view, "_headers");
        internal int HeaderCount => _view.GetVisualDescendants().OfType<PatternRowHeader>().Count();
        internal IEnumerable<int> Pitches => RowList.Select(r => r.Pitch);
        internal string Name(int pitch) => RowList.Single(r => r.Pitch == pitch).Name;
        internal bool HasCustomName(int pitch) => RowList.Single(r => r.Pitch == pitch).HasCustomName;
        internal string DefaultName(int pitch) => RowList.Single(r => r.Pitch == pitch).DefaultName;
        internal string Names => string.Join(", ", RowList.Select(r => $"{r.Pitch}={r.Name}"));
        internal double PageStart => EnvelopeEditingChecks.Prop<double>(Lane, "PageStart");
        internal double PageBeats => EnvelopeEditingChecks.Prop<double>(Lane, "PageBeats");

        internal Rig(Action pump, params MidiNote[] notes) : this(pump, false, notes) { }

        internal Rig(Action pump, bool rack, params MidiNote[] notes)
        {
            _pump = pump;
            Engine.Audio.Stop();
            _track = Engine.Tracks.AddInstrument();
            if (rack) { _track.Devices.SetInstrument((int)InstrumentKind.DrumRack); AddPad(36); AddPad(40); }
            _clip = _track.Clips.AddMidi(0, 4);
            _track.Clips.SetNotes(_clip, notes);
            Engine.History.Clear();
            _view = new PatternView(Engine.Midi, _track, "MIDI", () => _track.Clips.GetNotes(_clip),
                n => { Commits++; _track.Clips.SetNotes(_clip, n); }, () => Length,
                n => _track.Clips.SetNotes(_clip, n, live: true), _store, null, 0);
            _view.Changed += () => _view.Reload();   // the window reloads every open editor of the clip
            _host = new Window { Width = 1000, Height = 560, Content = _view };
            _host.Show();
            pump();
        }

        internal void AddPad(int note)
        {
            int chain = _track.Rack.AddChain((int)InstrumentKind.Sampler);
            _track.Rack.SetChainTriggerNote(chain, note);
            _track.Rack.SetChainName(chain, "Pad " + note);
        }

        private Point At((int Row, double Beat, double V) p)
        {
            double pitch = EnvelopeEditingChecks.Prop<double>(Lane, "RowPitch"), step = EnvelopeEditingChecks.Prop<double>(Lane, "StepHeight");
            return Lane.TranslatePoint(new Point((p.Beat + 0.06 - PageStart) / PageBeats * Lane.Bounds.Width, p.Row * pitch + 1.5 + (1 - p.V) * step), _host)!.Value;
        }

        private void Try(Action act)
        {
            try { act(); _pump(); }
            catch (Exception ex) { Thrown ??= ex.InnerException ?? ex; }
        }

        private static RawInputModifiers Raw(KeyModifiers keys) => keys == KeyModifiers.Shift ? RawInputModifiers.Shift : RawInputModifiers.None;
        internal void Press((int, double, double) p, KeyModifiers keys = KeyModifiers.None) => Try(() => _host.MouseDown(At(p), MouseButton.Left, Raw(keys)));
        internal void Move((int, double, double) p, KeyModifiers keys = KeyModifiers.None) => Try(() => _host.MouseMove(At(p), Raw(keys) | RawInputModifiers.LeftMouseButton));
        internal void Release((int, double, double) p, KeyModifiers keys = KeyModifiers.None) => Try(() => _host.MouseUp(At(p), MouseButton.Left, Raw(keys)));
        internal void Wheel((int, double, double) p) => Try(() => _host.MouseWheel(At(p), new Vector(0, 1), RawInputModifiers.Control));

        internal void Reload(bool recording = false) => Try(() => _view.Reload(recording));
        /// <summary>A refresh that brings nothing new.</summary>
        internal void Echo() => Reload();

        /// <summary>A recorded note lands, as the record poll shows it.</summary>
        internal void Land(MidiNote take)
        {
            _track.Clips.SetNotes(_clip, [take, .. _track.Clips.GetNotes(_clip)], live: true);
            Reload(recording: true);
        }

        internal void Replace(MidiNote[] notes) { _track.Clips.SetNotes(_clip, notes); Reload(); }
        internal void Undo() { Engine.History.Undo(); Reload(); }

        /// <summary>The note's step is drawn lit.</summary>
        internal bool Shows(MidiNote n)
        {
            int row = RowList.FindIndex(r => r.Pitch == n.Pitch);
            var lane = EnvelopeEditingChecks.Prop<System.Collections.IList>(_view, "_lane")[row]!;
            var res = EnvelopeEditingChecks.Prop<StepResolution>(lane, "Res");
            return EnvelopeEditingChecks.Prop<StepCell[]>(lane, "Cells")[res.StepOf(n.StartBeat)].On;
        }

        internal TextBox? Rename(int row, string? text, KeyModifiers keys = KeyModifiers.None, Key? end = null)
        {
            var header = Headers[row];
            var p = header.TranslatePoint(new Point(60, header.Bounds.Height / 2), _host)!.Value;
            using (ClickClock.Hold(_host))
                Try(() => { for (int i = 1; i <= 2; i++) { _host.MouseDown(p, MouseButton.Left); _host.MouseUp(p, MouseButton.Left); } });
            var box = header.GetVisualDescendants().OfType<TextBox>().FirstOrDefault();
            if (box is null) { Thrown ??= new InvalidOperationException("no rename field"); return null; }
            if (text is not null) box.Text = text;
            if (end is { } key) Try(() => _host.KeyPress(key, RawInputModifiers.None, PhysicalKey.None, null));
            return box;
        }

        internal MenuItem? Menu(int row, string label)
        {
            var header = Headers[row];
            var p = header.TranslatePoint(new Point(60, header.Bounds.Height / 2), _host)!.Value;
            Try(() => { _host.MouseDown(p, MouseButton.Right); _host.MouseUp(p, MouseButton.Right); });
            return _host.GetVisualDescendants().OfType<MenuItem>().FirstOrDefault(i => (string?)i.Header == Loc.T(label));
        }

        internal void Pick(MenuItem? item)
        {
            if (item is null) { Thrown ??= new InvalidOperationException("no menu item"); return; }
            Try(() => item.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent)));
        }

        internal void SetAll(StepResolution res) => Try(() => EnvelopeEditingChecks.Invoke(_view, "SetAllResolutions", res));
        internal void Page(int page) => Try(() => EnvelopeEditingChecks.Invoke(_view, "SetPage", page));

        public override string ToString() => $"{Commits} commits; " + string.Join(", ",
            Notes.Select(n => FormattableString.Invariant($"{n.Pitch}@{n.StartBeat:0.##}v{n.Velocity:0.##}"))) + (Thrown is null ? "" : $"; {Thrown.GetType().Name}: {Thrown.Message}");

        public void Dispose() { _host.Close(); _pump(); Engine.Dispose(); }
    }
}
