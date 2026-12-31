// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Nota.App;
using Nota.Engine;
using EngineTarget = Nota.Engine.AutomationTarget;

// A gesture on an automation lane writes only the lane it was pressed on (#1247, 040).
internal static class AutomationLaneChecks
{
    internal static void Run(Action<bool, string> check, Action pump)
    {
        using var engine = new Engine();
        engine.Audio.Stop();
        var track = engine.Tracks.AddInstrument();
        var other = engine.Tracks.AddInstrument();
        AutomationPoint[] start = [new(0, -0.6f), new(4, 0.2f), new(8, -0.2f), new(12, 0.4f)];
        int lane = track.Automation.Add(EngineTarget.Pan), otherLane = other.Automation.Add(EngineTarget.Pan);
        track.Automation.SetPoints(lane, start);
        other.Automation.SetPoints(otherLane, start);
        var view = new ArrangementView(engine);
        var window = new Window { Width = 1300, Height = 600, Content = view };
        window.Show();
        view.AutoShown.Toggle(track.Id);
        view.AutoShown.Toggle(other.Id);
        view.Refresh();
        pump();
        var lanes = EnvelopeEditingChecks.Prop<Control>(view, "_lanes");
        var mouse = new EnvelopeEditingChecks.Mouse(window, lanes, pump);
        ArrangementView.TrackVM Row(Track t) => view.Tracks.Single(r => r.Id == t.Id);
        Point P(double beat, double value)
        {
            int row = view.Tracks.ToList().IndexOf(Row(track));
            double top = view.RowTop(row) + 8, bottom = view.RowTop(row + 1) - 8;
            return new((double)EnvelopeEditingChecks.Invoke(view, "BeatToX", beat)!, bottom - (value + 1) / 2 * (bottom - top));
        }
        AutomationPoint[] Points(Track t, int at) => t.Automation.GetPoints(at);
        void Show(EngineTarget target) { EnvelopeEditingChecks.Invoke(view, "SetAutoTarget", Row(track), target, -1, -1); pump(); }
        void Reset()
        {
            track.Automation.SetPoints(lane, start);
            Show(EngineTarget.Pan);
            view.Refresh();
            pump();
            engine.History.Clear();
        }

        // Alt bends a segment. With Shift too, a press selects a time range, so no bend is offered.
        Reset();
        mouse.Over(P(6, 0), RawInputModifiers.Alt);
        bool bend = ReferenceEquals(lanes.Cursor, lanes.EditCursor(EditIcon.Curve));
        mouse.Over(P(6.1, 0), RawInputModifiers.Alt | RawInputModifiers.Shift);
        check(bend && !ReferenceEquals(lanes.Cursor, lanes.EditCursor(EditIcon.Curve)), $"the curve cursor shows for Alt and not for Alt+Shift (Alt {bend})");

        foreach (var (name, from, to, keys) in new[]
        {
            ("point drag", P(4, 0.2), P(4, 0.7), RawInputModifiers.None),
            ("curve bend", P(6, 0), P(6, 0.15), RawInputModifiers.Alt),
        })
        {
            Reset();
            mouse.Down(from, keys);
            mouse.Drag(to, keys);
            var edited = Points(track, lane);
            mouse.Up(to, keys);
            check(!edited.SequenceEqual(start) && Points(track, lane).SequenceEqual(edited) && Points(other, otherLane).SequenceEqual(start)
                && track.Automation.Count == 1, $"a {name} changes only its own lane");
            check(engine.History.Undo() && Points(track, lane).SequenceEqual(start) && !engine.History.CanUndo, $"a {name} is one undo step");

            // The row shows another lane before the first move, or in the middle of the drag.
            foreach (bool moved in new[] { false, true })
            {
                Reset();
                mouse.Down(from, keys);
                if (moved) mouse.Drag(to, keys);
                var before = Points(track, lane);
                Show(EngineTarget.Volume);
                mouse.Drag(from + new Point(0, 12), keys);
                bool ended = !EnvelopeEditingChecks.Prop<bool>(EnvelopeEditingChecks.Prop<object>(lanes, "_auto"), "IsActive");
                mouse.Up(from + new Point(0, 12), keys);
                int steps = 0;
                bool kept = Points(track, lane).SequenceEqual(before) && track.Automation.Count == 1;
                while (engine.History.Undo()) steps++;
                check(ended && kept && steps == (moved ? 1 : 0) && Points(track, lane).SequenceEqual(start),
                    $"a {name} ends when its row shows another lane {(moved ? "during the drag" : "before the first move")} (ended {ended}, kept {kept}, {steps} undo steps)");
                engine.History.Clear();
            }

            // Another track is selected during the drag.
            Reset();
            mouse.Down(from, keys);
            mouse.Drag(to, keys);
            view.Select(other.Id, -1);
            pump();
            mouse.Drag(from + new Point(0, -6), keys);
            mouse.Up(from + new Point(0, -6), keys);
            check(!Points(track, lane).SequenceEqual(start) && Points(other, otherLane).SequenceEqual(start) && other.Automation.Count == 1,
                $"a {name} stays on its track when another one is selected");
        }

        // A double-click adds a point, and the rows are rebuilt before the button is released.
        Reset();
        mouse.HoldDoubleClick(P(6, 0));
        view.Refresh();
        pump();
        mouse.Up(P(6, 0));
        check(Points(track, lane).Length == start.Length + 1 && track.Automation.Count == 1,
            $"a point added by a double-click is kept when the rows are rebuilt under it ({Points(track, lane).Length} points)");

        // The devices trade places while a point of the second one is dragged.
        Reset();
        track.Devices.AddAudioEffect(4);
        track.Devices.AddAudioEffect(4);
        int device = track.Automation.Add(EngineTarget.DeviceParameter, 1, 0);
        var (low, high) = (0.2f, 0.6f);
        track.Automation.SetPoints(device, [new(0, low), new(4, high), new(8, low)]);
        EnvelopeEditingChecks.Invoke(view, "SetAutoTarget", Row(track), EngineTarget.DeviceParameter, 1, 0);
        view.Refresh();
        pump();
        int count = track.Automation.Count;
        var row = Row(track);
        int index = view.Tracks.ToList().IndexOf(row);
        var editor = EnvelopeEditingChecks.Prop<object>(lanes, "_auto");
        var at = (Point)EnvelopeEditingChecks.Invoke(editor, "PointOf", row, index, row.AutoPoints[1])!;
        mouse.Down(at);
        mouse.Drag(at + new Point(0, 6));
        var dragged = track.Automation.GetPoints(device);
        track.Devices.MoveAudioEffect(1, 0);
        view.RemapAutoTargets(track.Id, midi: false, i => 1 - i);
        view.Refresh();
        pump();
        mouse.Drag(at + new Point(0, 12));
        mouse.Up(at + new Point(0, 12));
        bool moved2 = track.Automation.TryGetInfo(device, out var info) && info.DeviceIndex == 0;
        check(moved2 && Math.Abs(dragged[1].Value - high) > 1e-4 && track.Automation.Count == count && track.Automation.GetPoints(device).SequenceEqual(dragged),
            $"a point drag does not write to the device that took its device's place ({track.Automation.Count} of {count} lanes)");

        // The devices trade back while a point is only held: the release has nothing to write.
        row = Row(track);
        at = (Point)EnvelopeEditingChecks.Invoke(editor, "PointOf", row, index, row.AutoPoints[1])!;
        engine.History.Clear();
        mouse.Down(at);
        track.Devices.MoveAudioEffect(0, 1);
        view.RemapAutoTargets(track.Id, midi: false, i => 1 - i);
        view.Refresh();
        pump();
        mouse.Up(at);
        check(track.Automation.Count == count && track.Automation.GetPoints(device).SequenceEqual(dragged),
            $"a point that is only held does not write to the device that took its device's place ({track.Automation.Count} of {count} lanes)");

        // A Tempo drag holds the time axis still. The master row shows another lane during it, and the
        // button comes up outside the footer.
        var master = engine.MasterTrack.Automation;
        int tempo = master.Add(EngineTarget.Tempo);
        AutomationPoint[] map = [new(0, 100), new(4, 140), new(8, 100)];
        view.AutoShown.Toggle(engine.MasterTrackId);
        var footer = EnvelopeEditingChecks.Prop<Control>(view, "_footerLanes");
        var footerMouse = new EnvelopeEditingChecks.Mouse(window, footer, pump);
        var masterEditor = EnvelopeEditingChecks.Prop<object>(footer, "_auto");
        var masterRow = EnvelopeEditingChecks.Prop<ArrangementView.TrackVM>(view, "_masterVm");
        foreach (bool range in new[] { false, true })
        {
            master.SetPoints(tempo, map);
            EnvelopeEditingChecks.Invoke(view, "SetAutoTarget", masterRow, EngineTarget.Tempo, -1, -1);
            view.Refresh();
            if (range) EnvelopeEditingChecks.Invoke(view, "SetAutoSelection", masterRow, 2.0, 6.0);
            pump();
            var press = (Point)EnvelopeEditingChecks.Invoke(masterEditor, "PointOf", masterRow, 0, masterRow.AutoPoints[1])!;
            footerMouse.Down(press);
            footerMouse.Drag(press + new Point(0, 8));
            bool held = Frozen();
            EnvelopeEditingChecks.Invoke(view, "SetAutoTarget", masterRow, EngineTarget.Pan, -1, -1);
            pump();
            footerMouse.Drag(press + new Point(0, -300));
            footerMouse.Up(press + new Point(0, -300));
            check(held && !Frozen() && !master.GetPoints(tempo).SequenceEqual(map),
                $"a Tempo {(range ? "range move" : "point drag")} that ends early leaves the time axis on the new tempo (held {held}, still held {Frozen()})");
            engine.History.Clear();
        }
        bool Frozen() => view.GetType().GetField("_frozenAxisSeconds", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(view) is not null;
        window.Close();
        pump();
    }
}
