// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Piano Roll note stretch across clips (--piano-roll-stretch, #1247 010): the real NoteGrid
// stretches notes that two clips own with Alt and pointer presses, and the host writes one
// undo group per commit the way MainWindow does.

using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Nota.App;
using Nota.Application.Editing;
using Nota.Application.Editing.EditTools;
using Nota.Engine;

internal static class StretchChecks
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
        var first = engine.Tracks.AddInstrument();
        var second = engine.Tracks.AddInstrument();
        int a = first.Clips.AddMidi(0, 4);
        int b = second.Clips.AddMidi(4, 4);
        MidiNote[] firstNotes = [new(60, 1, 1, 0.8f), new(62, 2, 1, 0.8f)];
        MidiNote[] secondNotes = [new(64, 1, 1, 0.8f)];   // beat 5 in the editor
        first.Clips.SetNotes(a, firstNotes);
        second.Clips.SetNotes(b, secondNotes);
        engine.History.Clear();

        int commits = 0;
        var set = new ClipSet([new OpenClip(first.Id, a, 0, 4), new OpenClip(second.Id, b, 4, 4)], first.Id, a);
        var roll = new PianoRollView
        {
            CommitClips = (changed, _) =>
            {
                commits++;
                engine.History.BeginGroup();
                try
                {
                    foreach (var clip in changed)
                        engine.Tracks.FindById(clip.TrackId)!.Clips.SetNotes(clip.ClipIndex, clip.Notes.ToArray());
                }
                finally { engine.History.EndGroup(); }
            },
        };
        void Load(ClipSet clips) => roll.SetClips(clips, clips.Clips.Select(c =>
            new ClipNotes(c.TrackId, c.ClipIndex, engine.Tracks.FindById(c.TrackId)?.Clips.GetNotes(c.ClipIndex) ?? [])).ToArray(),
            _ => Avalonia.Media.Brushes.SteelBlue);
        Load(set);
        var other = new TextBox();
        var host = new Window { Width = 1200, Height = 700, Content = new DockPanel { Children = { other, roll } } };
        DockPanel.SetDock(other, Dock.Top);
        host.Show();
        pump();
        var grid = Prop<Control>(roll, "_gridControl");
        Point At(double beat, int pitch, double dx = 0)
            => grid.TranslatePoint(new Point((double)Invoke(grid, "BeatToX", beat)! + dx, (double)Invoke(grid, "PitchToY", pitch)! + 3), host)!.Value;
        var notes = () => Prop<List<MidiNote>>(roll, "_notes");
        var owners = () => Prop<List<int>>(roll, "_owner");
        string Shape() => string.Join(" ", notes().Select((n, i) => FormattableString.Invariant($"{n.Pitch}@{n.StartBeat:0.###}+{n.LengthBeats:0.###}/{owners()[i]}")));
        // Hover the real grid, including tool changes with a stationary pointer.
        var tools = ClipToolPrefs.State;
        bool Shows(EditIcon icon) => ReferenceEquals(grid.Cursor, grid.EditCursor(icon));
        host.MouseMove(At(1.5, 60));
        pump();
        tools.SetPrimary(EditTool.Split);
        Check(Shows(EditIcon.Scissors), "split inside a note");
        tools.SetPrimary(EditTool.Mute);
        Check(Shows(EditIcon.Mute), "switch to mute without moving");
        tools.SetPrimary(EditTool.Erase);
        Check(Shows(EditIcon.Eraser), "erase over a note");
        host.MouseMove(At(0.5, 60));
        pump();
        Check(!Shows(EditIcon.Eraser), "empty grid cannot erase");
        tools.Hold(true);
        Check(Shows(EditIcon.Pencil), "held secondary draws on empty grid");
        tools.Hold(false);
        Check(!Shows(EditIcon.Pencil), "release restores primary");
        tools.SetPrimary(EditTool.Select);
        grid.Focus();
        host.MouseMove(At(2, 60, -1));
        host.KeyPressQwerty(PhysicalKey.AltLeft, RawInputModifiers.Alt);
        pump();
        Check(Shows(EditIcon.Stretch), "Alt edge stretches");
        host.KeyReleaseQwerty(PhysicalKey.AltLeft, RawInputModifiers.None);
        pump();
        Check(!Shows(EditIcon.Stretch), "ordinary edge trims");
        using (var image = EditCursors.Render(EditIcon.Scissors, 64, out var hot))
            Check(hot == new PixelPoint(32, 26), "2x cut hotspot follows the pivot");
        Check(EditCursors.PixelSize(2, pointSized: true) == 32, "a Retina cursor stays 32 points");
        Check(EditCursors.PixelSize(2, pointSized: false) == 64, "a cursor measured in pixels follows the display scale");
        string original = Shape();
        void SelectAll() { var sel = Prop<HashSet<int>>(roll, "_selection"); sel.Clear(); for (int i = 0; i < notes().Count; i++) sel.Add(i); }
        // The last note's right edge, pressed with Alt: a stretch anchored at the first note-on.
        // Consecutive presses alternate between two points inside the edge zone, so the next
        // press never reads as the second click of a double-click (which deletes the note).
        int presses = 0;
        var edge = At(6, 64, -1);
        var alt = RawInputModifiers.Alt;
        void Press() { edge = At(6, 64, presses++ % 2 == 0 ? -1 : -4); SelectAll(); host.MouseDown(edge, MouseButton.Left, alt); pump(); }
        string Move(double beats, RawInputModifiers mods = RawInputModifiers.None)
        {
            host.MouseMove(edge + new Vector(beats * Prop<double>(roll, "PixelsPerBeat"), 0), mods | alt | RawInputModifiers.LeftMouseButton);
            pump();
            return Shape();
        }
        void Release(double beats) { host.MouseUp(edge + new Vector(beats * Prop<double>(roll, "PixelsPerBeat"), 0), MouseButton.Left, alt); pump(); }
        string Engine() => string.Join(" ", first.Clips.GetNotes(a).Concat(second.Clips.GetNotes(b))
            .Select(n => FormattableString.Invariant($"{n.Pitch}@{n.StartBeat:0.###}+{n.LengthBeats:0.###}")));
        string engineOriginal = Engine();

        Check(original == "60@1+1/0 62@2+1/0 64@5+1/1", $"G3 fixture: two clips own three notes ({original})");

        // Preview: one beat right scales by (6 - 1) / (5 - 1) from the first note-on.
        Press();
        string preview = Move(1);
        Check(preview == "60@1+1.25/0 62@2.25+1.25/0 64@6+1.25/1",
            $"G3 a snapped stretch scales starts and lengths from the first note-on and keeps each note's clip ({preview})");
        // Past the clip ends the scale stops at the tightest owner: the second clip ends at 8.
        string clamped = Move(6);
        Check(clamped == "60@1+1.375/0 62@2.375+1.375/0 64@6.5+1.375/1",
            $"G3 past the clip end a snapped stretch stops on the last grid line that keeps every note in its clip ({clamped})");
        string freeClamped = Move(6, RawInputModifiers.Shift);
        Check(freeClamped == "60@1+1.4/0 62@2.4+1.4/0 64@6.6+1.4/1",
            $"G3 off the grid it stops exactly where the second clip ends ({freeClamped})");
        string again = Move(1);
        Check(again == preview, $"G3 coming back repeats the first preview, derived from the original notes ({again})");
        string free = Move(0.53, RawInputModifiers.Shift);
        string snapped = Move(0.53);
        Check(free != snapped && free.Contains("64@5.53+", StringComparison.Ordinal) && snapped.Contains("64@5.5+", StringComparison.Ordinal),
            $"G3 Shift stretches off the grid; without it the edge snaps ({free} | {snapped})");
        Move(1);
        Release(1);
        Check(commits == 1 && Shape() == preview, $"G3 release commits the last preview once ({commits} commit, {Shape()})");
        Check(Engine() == "60@1+1.25 62@2.25+1.25 64@2+1.25", $"G3 both clips hold the stretched notes in their own beats ({Engine()})");
        Check(engine.History.Undo() && Engine() == engineOriginal && !engine.History.CanUndo,
            "G3 one undo restores both clips");
        Load(set);
        pump();

        // Esc cancels.
        commits = 0;
        Press();
        Move(1);
        host.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        pump();
        Release(1);
        Check(commits == 0 && Shape() == original && !engine.History.CanUndo,
            $"G3 Esc restores positions, lengths and owners and commits nothing ({Shape()})");

        // Focus loss cancels.
        Press();
        string beforeFocus = Shape();
        Move(1);
        other.Focus();
        pump();
        string afterFocus = Shape();
        Release(1);
        Check(commits == 0 && Shape() == original && !engine.History.CanUndo,
            $"G3 focus loss restores positions, lengths and owners and commits nothing (press {beforeFocus} | focus {afterFocus} | release {Shape()} | commits {commits} | engine {Engine()})");

        // Losing the pointer mid-drag (the window deactivates, another control captures it)
        // cancels; the normal release order (release, then capture loss) committed above.
        IPointer? pointer = null;
        void Grab(object? _, PointerEventArgs e) => pointer = e.Pointer;
        grid.AddHandler(InputElement.PointerMovedEvent, Grab, handledEventsToo: true);
        Press();
        Move(1);
        grid.RemoveHandler(InputElement.PointerMovedEvent, Grab);
        pointer?.Capture(null);
        pump();
        string afterLoss = Shape();
        Release(1);
        Check(pointer is not null && afterLoss == original && commits == 0 && Shape() == original && !engine.History.CanUndo,
            $"G3 losing pointer capture before release restores the notes and commits nothing ({afterLoss})");

        // A different project replaces the editor's clips during the stretch.
        using var replacement = new Engine();
        replacement.Audio.Stop();
        var other1 = replacement.Tracks.AddInstrument();
        int oc = other1.Clips.AddMidi(0, 4);
        other1.Clips.SetNotes(oc, [new MidiNote(48, 0, 2, 0.5f)]);
        Press();
        Move(1);
        var foreign = ClipSet.Single(other1.Id + 100, oc, 0, 4);
        roll.SetClips(foreign, [new ClipNotes(other1.Id + 100, oc, other1.Clips.GetNotes(oc))], _ => Avalonia.Media.Brushes.SteelBlue);
        pump();
        Release(1);
        Check(commits == 0 && Shape() == "48@0+2/0" && Engine() == engineOriginal && !engine.History.CanUndo,
            $"G3 replacing the project mid-stretch drops the stretch and commits nothing ({Shape()} | commits {commits} | engine {Engine()} | undo {engine.History.CanUndo})");

        host.Close();
        return ran;
    }
}
