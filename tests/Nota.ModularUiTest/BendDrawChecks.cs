// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Freehand Bend lane strokes that go back over the beats they already drew (--piano-roll-bend-draw,
// #1329): the return pass replaces the values it passes instead of stacking a second value on
// the same beats, so the committed curve keeps one value per beat with no zigzag hatching.
// The inline bend drawn in the note grid shares the stroke and is checked the same way.

using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Nota.App;
using Nota.Application.Editing;
using Nota.Application.Editing.EditTools;
using Nota.Engine;

internal static class BendDrawChecks
{
    private const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
    private static object? Invoke(object obj, string name, params object?[] values) => obj.GetType().GetMethod(name, Any)!.Invoke(obj, values);
    private static T Prop<T>(object obj, string name) => (T)(obj.GetType().GetProperty(name, Any)?.GetValue(obj) ?? obj.GetType().GetField(name, Any)!.GetValue(obj))!;

    /// <summary>Runs the cases and returns how many checks ran.</summary>
    internal static int Run(Action<bool, string> check, Action pump)
    {
        int ran = 0;
        void Check(bool ok, string label) { ran++; check(ok, label); }

        using var engine = new Engine();
        engine.Audio.Stop();
        var inst = engine.Tracks.AddInstrument();
        int clip = inst.Clips.AddMidi(0, 4);
        inst.Clips.SetNotes(clip, [new MidiNote(60, 0, 4, 0.8f)]);
        engine.History.Clear();

        int commits = 0;
        var roll = new PianoRollView
        {
            Bpm = () => 120,
            ExpressionOf = id => engine.Midi.GetNoteExpression(id),
            CreateExpression = pts => engine.Midi.CreateNoteExpression(pts),
            CommitClips = (changed, _) =>
            {
                commits++;
                engine.History.BeginGroup();
                try
                {
                    foreach (var c in changed)
                        engine.Tracks.FindById(c.TrackId)!.Clips.SetNotes(c.ClipIndex, c.Notes.ToArray());
                }
                finally { engine.History.EndGroup(); }
            },
        };
        var set = new ClipSet([new OpenClip(inst.Id, clip, 0, 4)], inst.Id, clip);
        roll.SetClips(set, set.Clips.Select(c => new ClipNotes(c.TrackId, c.ClipIndex,
            engine.Tracks.FindById(c.TrackId)?.Clips.GetNotes(c.ClipIndex) ?? [])).ToArray(),
            _ => Avalonia.Media.Brushes.SteelBlue);
        var host = new Window { Width = 1200, Height = 700, Content = roll };
        host.Show();
        pump();
        roll.SetLaneMode(PianoRollView.LaneMode.Bend);
        pump();

        var lane = Prop<Control>(roll, "_expr");
        var grid = Prop<Control>(roll, "_gridControl");
        Point LaneAt(double beat, float bend) => lane.TranslatePoint(new Point(
            (double)Invoke(roll, "BeatToX", beat)!,
            (double)Invoke(lane, "ValueToY", bend)!), host)!.Value;

        double rowH = Prop<double>(roll, "RowH");
        // A hand never retraces the exact same x: the return pass sits half a pixel off.
        double back = 0.5 / roll.PixelsPerBeat;
        Point GridAt(double beat, double st) => grid.TranslatePoint(new Point(
            (double)Invoke(roll, "BeatToX", beat)!,
            (double)Invoke(grid, "PitchToY", 60)! + rowH * 0.5 - st * rowH), host)!.Value;

        List<(float Beat, float Value)> Curve()
        {
            var n = inst.Clips.GetNotes(clip)[0];
            return engine.Midi.GetNoteExpression(n.ExpressionId)
                .Where(p => p.Dimension == (int)ExpressionDimension.Bend)
                .Select(p => (p.Beat, p.Value)).OrderBy(p => p.Beat).ToList();
        }
        double ValueAt(double beat)
        {
            var c = Curve();
            if (c.Count == 0) return double.NaN;
            if (beat <= c[0].Beat) return c[0].Value;
            for (int i = 1; i < c.Count; i++)
                if (beat <= c[i].Beat)
                {
                    var (b0, v0) = c[i - 1]; var (b1, v1) = c[i];
                    return b1 > b0 ? v0 + (v1 - v0) * (beat - b0) / (b1 - b0) : v1;
                }
            return c[^1].Value;
        }
        string Shape() => string.Join(" ", Curve().Select(p => FormattableString.Invariant($"{p.Beat:0.###}:{p.Value:0.###}")));
        bool Monotonic() { var c = Curve(); for (int i = 1; i < c.Count; i++) if (c[i].Beat <= c[i - 1].Beat) return false; return true; }
        // Near-vertical hatch: consecutive points almost on the same beat with a big value jump.
        bool Hatched(double from, double to)
        {
            var c = Curve();
            for (int i = 1; i < c.Count; i++)
                if (c[i - 1].Beat >= from && c[i].Beat <= to && c[i].Beat - c[i - 1].Beat < 0.05
                    && Math.Abs(c[i].Value - c[i - 1].Value) > 0.25) return true;
            return false;
        }
        List<ExpressionPoint> Expr() => engine.Midi.GetNoteExpression(inst.Clips.GetNotes(clip)[0].ExpressionId).ToList();
        List<(int Channel, int Range, int Controller)> Routes() => Expr()
            .Where(p => p.Dimension == (int)ExpressionDimension.BendRoute)
            .Select(p => NoteBendRoute.Decode(p.Value)).ToList();

        ClipToolPrefs.State.SetPrimary(EditTool.Draw);

        // 1. Lane stroke: right at +1 st, then back left over the same beats at -1 st.
        host.MouseDown(LaneAt(0.5, 0f), MouseButton.Left);
        pump();
        foreach (double b in new[] { 1.0, 1.5, 2.0, 2.5 })
        {
            host.MouseMove(LaneAt(b, 1f), RawInputModifiers.LeftMouseButton);
            pump();
        }
        foreach (double b in new[] { 2.0, 1.5, 1.0, 0.5 })
        {
            host.MouseMove(LaneAt(b + back, -1f), RawInputModifiers.LeftMouseButton);
            pump();
        }
        host.MouseUp(LaneAt(0.5 + back, -1f), MouseButton.Left);
        pump();
        string laneShape = Shape();
        Check(commits == 1, $"Bend draw commits the stroke once ({commits} commit)");
        Check(Monotonic(), $"a lane stroke that comes back keeps one value per beat — beats rise strictly ({laneShape})");
        Check(Math.Abs(ValueAt(0.75) + 1) < 0.15 && Math.Abs(ValueAt(1.25) + 1) < 0.15 && Math.Abs(ValueAt(1.75) + 1) < 0.15,
            $"the return pass replaces the stretch it goes back over ({laneShape})");
        Check(!Hatched(0.6, 2.4), $"the overlapped stretch holds no zigzag hatch ({laneShape})");
        Check(Math.Abs(ValueAt(2.5) - 1) < 0.15, $"the turn at the far end stays on the curve ({laneShape})");
        var drawnRoutes = Routes();
        var routeBeat = Expr().Single(p => p.Dimension == (int)ExpressionDimension.BendRoute).Beat;
        Check(drawnRoutes.Count == 1 && drawnRoutes[0] == (1, 2, -1) && routeBeat == 0,
            $"a drawn bend stores the standard MIDI route: channel 1, pitch wheel, ±2 st (beat {routeBeat})");

        // 2. Starting leftwards and coming back: the same rule mirrored.
        commits = 0;
        host.MouseDown(LaneAt(2.5, 0f), MouseButton.Left);
        pump();
        foreach (double b in new[] { 2.0, 1.5, 1.0, 0.5 })
        {
            host.MouseMove(LaneAt(b, 1f), RawInputModifiers.LeftMouseButton);
            pump();
        }
        foreach (double b in new[] { 1.0, 1.5, 2.0, 2.5 })
        {
            host.MouseMove(LaneAt(b + back, -1f), RawInputModifiers.LeftMouseButton);
            pump();
        }
        host.MouseUp(LaneAt(2.5 + back, -1f), MouseButton.Left);
        pump();
        string backward = Shape();
        Check(commits == 1 && Monotonic() && !Hatched(0.6, 2.4),
            $"a stroke drawn left first and back right also keeps one value per beat ({backward})");
        Check(Math.Abs(ValueAt(1.25) + 1) < 0.15 && Math.Abs(ValueAt(1.75) + 1) < 0.15 && Math.Abs(ValueAt(2.25) + 1) < 0.15,
            $"the rightward return replaces the leftward pass ({backward})");
        Check(Math.Abs(ValueAt(0.5) - 1) < 0.15, $"the turn at the near end stays on the curve ({backward})");

        // 3. Inline bend in the note grid: right at +0.5 semitones, back left at -0.5.
        commits = 0;
        host.MouseDown(GridAt(1.2, 0), MouseButton.Left);
        pump();
        foreach (double b in new[] { 1.6, 2.0, 2.4 })
        {
            host.MouseMove(GridAt(b, 0.5), RawInputModifiers.LeftMouseButton);
            pump();
        }
        foreach (double b in new[] { 2.0, 1.6, 1.2 })
        {
            host.MouseMove(GridAt(b + back, -0.5), RawInputModifiers.LeftMouseButton);
            pump();
        }
        host.MouseUp(GridAt(1.2 + back, -0.5), MouseButton.Left);
        pump();
        string inlineShape = Shape();
        Check(commits == 1 && Monotonic() && !Hatched(1.3, 2.3),
            $"an inline bend stroke that comes back keeps one value per beat ({inlineShape})");
        Check(Math.Abs(ValueAt(1.4) + 0.5) < 0.15 && Math.Abs(ValueAt(1.8) + 0.5) < 0.15,
            $"the inline return pass replaces the stretch it goes back over ({inlineShape})");
        Check(Math.Abs(ValueAt(2.4) - 0.5) < 0.15, $"the inline turn at the far end stays on the curve ({inlineShape})");

        // 4. Alt straight line dragged leftwards keeps the pressed end.
        commits = 0;
        host.MouseDown(LaneAt(3.0, 1f), MouseButton.Left, RawInputModifiers.Alt);
        pump();
        host.MouseMove(LaneAt(2.0, 0f), RawInputModifiers.Alt | RawInputModifiers.LeftMouseButton);
        pump();
        host.MouseMove(LaneAt(1.0, -1f), RawInputModifiers.Alt | RawInputModifiers.LeftMouseButton);
        pump();
        host.MouseUp(LaneAt(1.0, -1f), MouseButton.Left);
        pump();
        string straight = Shape();
        Check(commits == 1 && Monotonic(), $"a straight stroke dragged leftwards commits in beat order ({straight})");
        Check(Math.Abs(ValueAt(3.0) - 1) < 0.15 && Math.Abs(ValueAt(1.0) + 1) < 0.15 && Math.Abs(ValueAt(2.0)) < 0.15,
            $"a straight stroke dragged leftwards keeps its pressed end at beat 3 ({straight})");

        // 5. The same leftward straight drag inline over a note.
        commits = 0;
        host.MouseDown(GridAt(3.0, 0), MouseButton.Left, RawInputModifiers.Alt);
        pump();
        host.MouseMove(GridAt(2.0, 0.5), RawInputModifiers.Alt | RawInputModifiers.LeftMouseButton);
        pump();
        host.MouseMove(GridAt(1.0, -0.5), RawInputModifiers.Alt | RawInputModifiers.LeftMouseButton);
        pump();
        host.MouseUp(GridAt(1.0, -0.5), MouseButton.Left);
        pump();
        string inlineStraight = Shape();
        Check(commits == 1 && Monotonic(), $"an inline straight bend dragged leftwards commits in beat order ({inlineStraight})");
        Check(Math.Abs(ValueAt(3.0)) < 0.15 && Math.Abs(ValueAt(1.0) + 0.5) < 0.15 && Math.Abs(ValueAt(2.0) + 0.25) < 0.15,
            $"an inline straight bend dragged leftwards keeps its pressed end at beat 3 ({inlineStraight})");

        // 6. A note that already carries a route (LILT's MPE) keeps it when a bend is drawn.
        int mpe = engine.Midi.CreateNoteExpression([
            new ExpressionPoint((int)ExpressionDimension.BendRoute, 0, NoteBendRoute.Encode(0, 48))]);
        inst.Clips.SetNotes(clip, [new MidiNote(60, 0, 4, 0.8f) { ExpressionId = mpe }]);
        roll.SetClips(set, set.Clips.Select(c => new ClipNotes(c.TrackId, c.ClipIndex,
            engine.Tracks.FindById(c.TrackId)?.Clips.GetNotes(c.ClipIndex) ?? [])).ToArray(),
            _ => Avalonia.Media.Brushes.SteelBlue);
        pump();
        commits = 0;
        host.MouseDown(LaneAt(0.5, 0f), MouseButton.Left);
        pump();
        host.MouseMove(LaneAt(1.5, 1f), RawInputModifiers.LeftMouseButton);
        pump();
        host.MouseUp(LaneAt(1.5, 1f), MouseButton.Left);
        pump();
        var keptRoute = Routes();
        Check(commits == 1 && Curve().Count > 0 && keptRoute.Count == 1 && keptRoute[0] == (0, 48, -1),
            $"a note with its own route (MPE) keeps it when a bend is drawn ({string.Join("; ", keptRoute)})");

        // 7. Erase removes the bend and its route with it.
        ClipToolPrefs.State.SetPrimary(EditTool.Erase);
        host.MouseDown(LaneAt(0.4, 0f), MouseButton.Left);
        pump();
        host.MouseMove(LaneAt(0.5, 0f), RawInputModifiers.LeftMouseButton);
        pump();
        foreach (var (b, v) in new[] { (0.75, 0.25), (1.0, 0.5), (1.25, 0.75), (1.5, 1.0) })
        {
            host.MouseMove(LaneAt(b, (float)v), RawInputModifiers.LeftMouseButton);
            pump();
        }
        host.MouseUp(LaneAt(1.5, 1f), MouseButton.Left);
        pump();
        Check(Curve().Count == 0 && Routes().Count == 0 && inst.Clips.GetNotes(clip)[0].ExpressionId == 0,
            $"erasing the bend drops its route too ({inst.Clips.GetNotes(clip)[0].ExpressionId})");

        // 8. Manual vibrato writes a Bend curve: it gets the standard MIDI route as well.
        Prop<HashSet<int>>(roll, "_selection").Add(0);
        string vibrato = roll.GenerateVibrato(25, 6, 0, .1, .1, -1, false);
        var vibratoRoutes = Routes();
        Check(vibrato == "" && Curve().Count > 2 && vibratoRoutes.Count == 1 && vibratoRoutes[0] == (1, 2, -1),
            $"manual vibrato stores the standard MIDI bend route ({vibrato}, {string.Join("; ", vibratoRoutes)})");

        ClipToolPrefs.State.SetPrimary(EditTool.Select);
        return ran;
    }
}
