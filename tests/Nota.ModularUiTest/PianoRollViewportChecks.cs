// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The Piano Roll keeps its place when docked, detached and reloaded (--piano-roll-viewport).

using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Nota.App;
using Nota.Application;
using Nota.Application.Editing;
using Nota.Engine;
using Nota.Infrastructure;
using Nota.Presentation;

internal static class PianoRollViewportChecks
{
    private static T Prop<T>(object obj, string name) => EnvelopeEditingChecks.Prop<T>(obj, name);
    private static object? Invoke(object obj, string name, params object?[] values) => EnvelopeEditingChecks.Invoke(obj, name, values);

    /// <summary>Runs the scenario and returns how many checks ran.</summary>
    internal static int Run(Action<bool, string> check, Action pump)
    {
        int ran = 0;
        void Check(bool ok, string label) { ran++; check(ok, label); }
        void Pump() => pump();
        var roll = new PianoRollView();
        roll.SetNotes([new MidiNote(60, 1, 1, 0.5f)], 4);
        var editor = new ClipEditorView(roll, "Viewport", 0);
        var dock = new ContentControl { Content = editor };
        var main = new Window { Width = 1000, Height = 500, Content = dock };
        var scroll = Prop<ScrollViewer>(roll, "_bodyScroll");
        var keys = Prop<Control>(roll, "_keys");
        var grid = Prop<Control>(roll, "_gridControl");
        var lane = Prop<Control>(roll, "_laneRow");
        var laneHost = (Control)lane.Parent!;

        static bool Close(double a, double b) => Math.Abs(a - b) < 1e-6;
        void Verify(string mode)
        {
            lane.Height = 85.6;
            Pump();
            Invoke(roll, "SetRowHeightAt", 0.01, scroll.Viewport.Height / 2);
            Pump();
            double h = scroll.Viewport.Height;
            void CheckFit(string state)
            {
                double height = scroll.Viewport.Height;
                var scrollbar = scroll.GetVisualDescendants().OfType<ScrollBar>()
                    .Single(bar => bar.Orientation == Avalonia.Layout.Orientation.Vertical);
                Check(height > 0 && Close(keys.Bounds.Height, height) && Close(grid.Bounds.Height, height)
                    && Close(scroll.Extent.Height, height) && Close(scrollbar.Maximum, 0),
                    $"{mode}, {state}: pitch surfaces and scrollbar fit the viewport");
                Check((int)Invoke(grid, "YToPitch", 0.0)! == 127
                    && (int)Invoke(grid, "YToPitch", height - 0.001)! == 0,
                    $"{mode}, {state}: hit-testing reaches both pitch extremes");
            }
            CheckFit("visible lane");
            Check(Close(laneHost.TranslatePoint(default, scroll)!.Value.Y, h),
                $"{mode}: pitch viewport ends at the Event Lane");
            lane.Height = 50.4;
            Pump();
            CheckFit("shorter lane");
            Check(scroll.Viewport.Height > h, $"{mode}: shorter lane enlarges the pitch viewport");
            laneHost.IsVisible = false;
            Pump();
            CheckFit("hidden lane");
            laneHost.IsVisible = true;
            Pump();
            CheckFit("lane restored");
            double laneHeight = lane.Bounds.Height;
            Invoke(roll, "SetRowHeightAt", 18.0, scroll.Viewport.Height / 2);
            Pump();
            Check(Close(lane.Bounds.Height, laneHeight), $"{mode}: vertical zoom leaves lane height alone");
            scroll.Offset = new Vector(0, (scroll.Extent.Height - scroll.Viewport.Height) / 2);
            Pump();
            double focus = scroll.Offset.Y + scroll.Viewport.Height / 2;
            lane.Height = 100.8;
            Pump();
            Check(Close(scroll.Offset.Y + scroll.Viewport.Height / 2, focus),
                $"{mode}: resizing the lane preserves the pitch at the viewport center");
            scroll.Offset = new Vector(0, -1000);
            Pump();
            Check(Close(scroll.Offset.Y, 0), $"{mode}: scroll clamps at the highest pitch");
            scroll.Offset = new Vector(0, 99999);
            Pump();
            Check(Close(scroll.Offset.Y + scroll.Viewport.Height, keys.Bounds.Height)
                && Close(keys.TranslatePoint(default, scroll)!.Value.Y, grid.TranslatePoint(default, scroll)!.Value.Y),
                $"{mode}: scroll clamps at the lowest pitch and both surfaces move together");
            roll.FoldPads = () => new Dictionary<int, string> { [36] = "Kick", [38] = "Snare", [60] = "Pad" };
            roll.SetFold(true);
            Pump();
            Check(Close(scroll.Extent.Height, scroll.Viewport.Height)
                && Close(keys.Bounds.Height, grid.Bounds.Height),
                $"{mode}: a fitted drum rack fills the shared pitch viewport");
            double fittedPadHeight = Prop<double>(roll, "RowH");
            Invoke(roll, "ZoomRowsAt", 1.25, scroll.Viewport.Height / 2);
            Pump();
            Check(fittedPadHeight > 36 && Close(Prop<double>(roll, "RowH"), fittedPadHeight * 1.25)
                && scroll.Extent.Height > scroll.Viewport.Height
                && Close(keys.Bounds.Height, grid.Bounds.Height),
                $"{mode}: a small folded rack zooms in above its fitted height");
            Invoke(roll, "ZoomRowsAt", 10.0, scroll.Viewport.Height / 2);
            Pump();
            double zoomedPadHeight = Prop<double>(roll, "RowH");
            lane.Height += scroll.Viewport.Height / 2;
            Pump();
            Check(Prop<double>(roll, "MaximumRowH") < zoomedPadHeight,
                $"{mode}: narrowing the viewport lowers the zoom ceiling below the current height");
            Invoke(roll, "ZoomRowsAt", 1.25, scroll.Viewport.Height / 2);
            Pump();
            Check(Close(Prop<double>(roll, "RowH"), zoomedPadHeight),
                $"{mode}: zoom-in never shrinks a folded rack after resizing");
            Invoke(roll, "ZoomRowsAt", 0.9, scroll.Viewport.Height / 2);
            Pump();
            Check(Close(Prop<double>(roll, "RowH"), zoomedPadHeight * 0.9),
                $"{mode}: zoom-out steps down from above the new ceiling");

            Invoke(roll, "ZoomRowsAt", 0.01, scroll.Viewport.Height / 2);
            Pump();
            Check(Close(scroll.Extent.Height, scroll.Viewport.Height),
                $"{mode}: the small folded rack zooms back to its fit");
            roll.SetFold(false);
            Pump();
            Check(Close(Prop<double>(roll, "RowH"), 18),
                $"{mode}: unfolding a rack restores the previous keyboard zoom");

            // Full MIDI range (0..127), note names at extremes, and clamping on transpose.
            Check(PianoRollView.NoteName(0) == "C\u22121" && PianoRollView.NoteName(127) == "G9",
                $"{mode}: MIDI extremes are labelled C−1 and G9");
            Check(ClipPropsView.ParseNoteValue(PianoRollView.NoteField.Pitch, "C-1") == 0
                && ClipPropsView.ParseNoteValue(PianoRollView.NoteField.Pitch, "C\u22121") == 0
                && ClipPropsView.ParseNoteValue(PianoRollView.NoteField.Pitch, "G9") == 127,
                $"{mode}: clip inspector parses ASCII and Unicode negative octaves and G9");
            MidiNote[]? moved = null;
            roll.Commit = notes => moved = notes.ToArray();
            roll.SetNotes([new MidiNote(12, 0, 1, 0.8f)], 4);
            roll.SelectPitch(12, add: false);
            Check(roll.MoveSelection(-12, 0) && moved is [{ Pitch: 0 }],
                $"{mode}: octave transpose down reaches MIDI 0");
            Check(!roll.MoveSelection(-1, 0),
                $"{mode}: semitone transpose down clamps at MIDI 0");
            roll.SetNotes([new MidiNote(115, 0, 1, 0.8f)], 4);
            roll.SelectPitch(115, add: false);
            Check(roll.MoveSelection(12, 0) && moved is [{ Pitch: 127 }],
                $"{mode}: octave transpose up reaches MIDI 127");
            Check(!roll.MoveSelection(1, 0),
                $"{mode}: semitone transpose up clamps at MIDI 127");
            roll.Commit = null;
            roll.SetNotes([new MidiNote(60, 1, 1, 0.5f)], 4);
            Pump();
        }

        main.SetRenderScaling(1.25);
        main.Show();
        Verify("docked");
        dock.Content = null;
        var detachedType = typeof(PianoRollView).Assembly.GetType("Nota.App.DetailWindow")!;
        // The owner supplies transport key routing. The viewport check needs only the ClipHost.
        var detached = (Window)Activator.CreateInstance(detachedType, new MainWindow(), new SettingsService())!;
        Prop<ContentControl>(detached, "ClipHost").Content = editor;
        detached.SetRenderScaling(1.25);
        detached.Show(main);
        Verify("detached");
        detached.Close();
        main.Close();
        return ran;
    }
}
