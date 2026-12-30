// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Small Arrangement and clip editor regressions (--editor-regressions), on the real views:
// the bands above and below the tracks keep the header column's width (#1357), the beat grid
// stays readable on the selected track (#1396), the piano roll's hint names the gestures of
// the mode and place the pointer is in (#1395), and the audio clip's Length − never makes a
// short clip longer (#1295), and the wheel over the rows above the tracks and a drag from below
// them act as over the lanes (#1452). NOTA_EDITOR_SHOTS=<folder> saves a picture of each.

using System.Collections;
using System.Reflection;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Nota.App;
using Nota.Application.Editing;
using Nota.Application.Editing.EditTools;
using Nota.Application.Localization;
using Nota.Engine;

internal static class EditorRegressionChecks
{
    private const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
    private static T Prop<T>(object obj, string name) => (T)(obj.GetType().GetProperty(name, Any)?.GetValue(obj) ?? obj.GetType().GetField(name, Any)!.GetValue(obj))!;
    private static object? Invoke(object obj, string name, params object?[] values) => obj.GetType().GetMethod(name, Any)!.Invoke(obj, values);

    /// <summary>Runs the cases and returns how many checks ran.</summary>
    internal static int Run(Action<bool, string> check, Action pump)
    {
        int ran = 0;
        void Check(bool ok, string label) { ran++; check(ok, label); }
        Bands(Check, pump);
        Grid(Check, pump);
        Hints(Check, pump);
        Length(Check, pump);
        PointerGaps(Check, pump);
        LoopMove(Check, pump);
        return ran;
    }

    // Loop brace on the ruler: dragging its middle moves the loop both ways, keeps its length
    // and its on/off state, snaps to the grid unless Alt is held, and stops at beat 0.
    private static void LoopMove(Action<bool, string> check, Action pump)
    {
        var saved = EditorGrids.Shared.Get(EditorKind.Arrangement);
        try
        {
            EditorGrids.Shared.Set(EditorKind.Arrangement, saved with { Adaptive = false, FixedIndex = 3, SnapOn = true });   // 1 beat
            using var engine = new Engine();
            engine.Audio.Stop();
            engine.Tracks.AddInstrument();
            engine.Transport.SetLoop(true, 8, 12);
            var view = new ArrangementView(engine);
            var window = new Window { Width = 1200, Height = 500, Content = view };
            window.Show();
            view.Refresh();
            view.SetPlayhead(0);
            pump();
            window.UpdateLayout();
            var ruler = Prop<Control>(view, "_ruler");
            double X(double beat) => (double)Invoke(view, "BeatToX", beat)!;
            Point AtBeat(double beat) => ruler.TranslatePoint(new Point(X(beat), ruler.Bounds.Height / 2), window)!.Value;
            bool LoopAt(double s, double e) => engine.Transport.LoopEnabled
                && Math.Abs(engine.Transport.LoopStart - s) < 1e-6 && Math.Abs(engine.Transport.LoopEnd - e) < 1e-6;
            void Reset(double s, double e)
            {
                engine.Transport.SetLoop(true, s, e);
                view.SetPlayhead(0);
                pump();
            }
            void DragBrace(double fromBeat, double toBeat, RawInputModifiers mods = RawInputModifiers.None)
            {
                window.MouseDown(AtBeat(fromBeat), MouseButton.Left, mods);
                window.MouseMove(AtBeat(toBeat), mods | RawInputModifiers.LeftMouseButton);
                pump();
                window.MouseUp(AtBeat(toBeat), MouseButton.Left, mods);
                pump();
            }

            bool fits = X(16) < ruler.Bounds.Width - 20 && X(1) > 20;
            check(fits && LoopAt(8, 12), "loop brace fixture: the loop and its drag targets are on the ruler");
            Reset(8, 12);
            DragBrace(10, 7);
            check(LoopAt(5, 9), $"a snapped brace drag to the left moves the loop left (→ {engine.Transport.LoopStart:0.###}–{engine.Transport.LoopEnd:0.###})");
            Shot(window, "loop-move-left.png");
            Reset(8, 12);
            DragBrace(10.5, 14.5);
            check(LoopAt(12, 16), $"a snapped brace drag to the right still moves the loop right (→ {engine.Transport.LoopStart:0.###}–{engine.Transport.LoopEnd:0.###})");
            Reset(8.5, 12.5);
            DragBrace(11, 9.75);
            check(LoopAt(7, 11), $"a snapped brace drag from an off-grid start snaps its start to the grid (→ {engine.Transport.LoopStart:0.###}–{engine.Transport.LoopEnd:0.###})");
            Reset(8, 12);
            DragBrace(10.25, 8.85, RawInputModifiers.Alt);
            check(LoopAt(6.6, 10.6), $"Alt+brace drag still moves off the grid to the left and keeps the length (→ {engine.Transport.LoopStart:0.###}–{engine.Transport.LoopEnd:0.###})");
            Reset(3, 7);
            DragBrace(5, 1);
            check(LoopAt(0, 4), $"a brace drag past beat 0 stops at 0 without changing length (→ {engine.Transport.LoopStart:0.###}–{engine.Transport.LoopEnd:0.###})");
            window.Close();
        }
        finally { EditorGrids.Shared.Set(EditorKind.Arrangement, saved); }
    }

    // ---- #1452 ----
    private static void PointerGaps(Action<bool, string> check, Action pump)
    {
        using var engine = new Engine();
        engine.Audio.Stop();
        var track = engine.Tracks.AddInstrument();
        int clip = track.Clips.AddMidi(4, 4);
        var view = new ArrangementView(engine) { ShowMeterTrack = true };
        var window = new Window { Width = 1200, Height = 700, Content = view };
        window.Show();
        pump();
        window.UpdateLayout();
        var lanes = Prop<Control>(view, "_lanes");
        double X(double beat) => (double)Invoke(view, "BeatToX", beat)!;
        double BeatAt(double x) => (double)Invoke(view, "XToBeat", x)!;
        bool Selected() => (bool)Invoke(view, "IsSelected", track.Id, clip)!;
        Point At(Control c, double x, double y) => c.TranslatePoint(new Point(x, y), window)!.Value;

        var primary = OperatingSystem.IsMacOS() ? RawInputModifiers.Meta : RawInputModifiers.Control;
        foreach (string name in new[] { "_ruler", "_meterLane" })
        {
            var strip = Prop<Control>(view, name);
            double x = X(6), scale = view.PixelsPerBeat, beat = BeatAt(x);
            var at = At(strip, x, strip.Bounds.Height / 2);
            window.MouseWheel(at, new Vector(0, 1), primary);
            pump();
            check(view.PixelsPerBeat > scale && Math.Abs(BeatAt(x) - beat) < 0.05,
                $"#1452 primary+wheel over {name} zooms in toward the pointer");
            if (name == "_ruler") Shot(window, "1452-zoom.png");
            double scroll = view.ScrollBeats;
            window.MouseWheel(at, new Vector(0, -1));
            pump();
            check(view.ScrollBeats > scroll, $"#1452 a plain wheel over {name} scrolls the timeline");
            window.MouseWheel(at, new Vector(0, 1));
            window.MouseWheel(at, new Vector(0, -1), primary);
            pump();
        }

        // From well below the only track, up and left across its clip.
        double below = lanes.Bounds.Height + 120;
        Point from = At(lanes, X(9), below), to = At(lanes, X(5), lanes.Bounds.Height / 2);
        int Pixel(Point p)
        {
            using var frame = window.CaptureRenderedFrame()!;
            return (int)Math.Round(Luminance(frame, (int)p.X, (int)p.Y) * 1000);
        }
        var inside = At(lanes, X(7), below - 60);
        int ground = Pixel(inside);
        window.MouseDown(from, MouseButton.Left);
        window.MouseMove(to, RawInputModifiers.LeftMouseButton);
        pump();
        check(Pixel(inside) != ground, "#1452 the marquee is drawn in the empty area below the tracks");
        Shot(window, "1452-marquee.png");
        window.MouseUp(to, MouseButton.Left);
        pump();
        check(Selected(), "#1452 a drag from below the tracks selects the clips it crosses");
        check(Pixel(inside) == ground, "#1452 the marquee goes away on release");

        engine.Transport.Seek(0);
        window.MouseDown(from, MouseButton.Left);
        window.MouseUp(from, MouseButton.Left);
        pump();
        check(!Selected(), "#1452 a click below the tracks clears the selection");

        window.MouseDown(from, MouseButton.Left, RawInputModifiers.Shift);
        window.MouseMove(to, RawInputModifiers.Shift | RawInputModifiers.LeftMouseButton);
        window.MouseUp(to, MouseButton.Left, RawInputModifiers.Shift);
        pump();
        check(Prop<bool>(view, "HasTimeSelection"), "#1452 a Shift-drag from below the tracks selects a time range");

        foreach (bool right in new[] { false, true })
        {
            view.HeadersOnRight = right;
            pump();
            window.UpdateLayout();
            Invoke(view, "SetSelection", (object)new[] { (track.Id, clip) });
            var header = At(Prop<Control>(view, "_headers"), 40, below);
            window.MouseDown(header, MouseButton.Left);
            bool armed = Prop<bool>(Prop<object>(lanes, "Band"), "Armed");
            window.MouseUp(header, MouseButton.Left);
            pump();
            check(!armed && Selected(), $"#1452 a press below the headers on the {(right ? "right" : "left")} starts no marquee and keeps the selection");
        }
        window.Close();
    }

    // ---- #1357 ----
    private static void Bands(Action<bool, string> check, Action pump)
    {
        using var engine = new Engine();
        engine.Audio.Stop();
        engine.Tracks.AddInstrument();
        foreach (bool right in new[] { false, true })
        {
            var view = new ArrangementView(engine) { HeadersOnRight = right };
            var window = new Window { Width = 1500, Height = 700, Content = view };
            window.Show();
            pump();
            void Aligned(string when)
            {
                window.UpdateLayout();
                var off = new List<string>();
                foreach (object row in Prop<IEnumerable>(view, "_sideRows"))
                {
                    var grid = (Grid)row.GetType().GetField("Item1")!.GetValue(row)!;
                    var header = (Control)row.GetType().GetField("Item2")!.GetValue(row)!;
                    if (!grid.IsEffectivelyVisible) continue;
                    double column = grid.ColumnDefinitions[right ? 1 : 0].ActualWidth;
                    double x = header.Bounds.X - (right ? grid.Bounds.Width - column : 0);
                    if (Math.Abs(column - view.HeaderColumnWidth) > 0.5 || Math.Abs(x) > 0.5)
                        off.Add($"column {column}, header at {x}");
                }
                check(off.Count == 0, $"#1357 headers {(right ? "right" : "left")}, {when}: every band's column is {view.HeaderColumnWidth} wide{(off.Count == 0 ? "" : " — " + string.Join("; ", off))}");
            }
            Aligned("at first");
            view.SetHeaderWidth(265, final: false);
            Aligned("wider");
            view.ShowMeterTrack = true;
            view.SetHeaderWidth(239, final: false);
            if (!right) Shot(window, "1357-bands.png");
            Aligned("narrower as the Meter row opens");
            view.ShowOverview = view.ShowSections = false;
            window.UpdateLayout();
            view.SetHeaderWidth(280, final: false);
            view.ShowOverview = view.ShowSections = true;
            Aligned("wider as Overview and Sections return");
            window.Close();
        }
    }

    // ---- #1396 ----
    private static void Grid(Action<bool, string> check, Action pump)
    {
        using var engine = new Engine();
        engine.Audio.Stop();
        var first = engine.Tracks.AddInstrument();
        engine.Tracks.AddInstrument();
        var view = new ArrangementView(engine);
        var window = new Window { Width = 1200, Height = 500, Content = view };
        window.Show();
        pump();
        var lanes = Prop<Control>(view, "_lanes");
        double Contrast(int row)
        {
            pump();
            window.UpdateLayout();
            using var frame = window.CaptureRenderedFrame()!;
            double y = ((double)Invoke(view, "RowTop", row)! + (double)Invoke(view, "RowTop", row + 1)!) / 2;
            double Lum(double beat, int dx)
            {
                var p = lanes.TranslatePoint(new Point((double)Invoke(view, "BeatToX", beat)!, y), window)!.Value;
                return Luminance(frame, (int)p.X + dx, (int)p.Y);
            }
            // Beat 5 is a beat line, not a bar; the ground is read just beside it.
            double ground = Lum(5, 4);
            return Enumerable.Range(-1, 3).Max(dx => Math.Abs(Lum(5, dx) - ground));
        }
        view.Select(-1, -1);
        double plain0 = Contrast(0), plain1 = Contrast(1);
        view.Select(first.Id, -1);
        double picked0 = Contrast(0);
        Shot(window, "1396-grid.png");
        check(plain0 > 3 && plain1 > 3, $"#1396 fixture: a beat line shows on both lanes ({plain0:0.0}, {plain1:0.0})");
        check(picked0 >= plain0 * 0.8, $"#1396 the beat line keeps its contrast on the selected track ({plain0:0.0} → {picked0:0.0})");
        window.Close();
    }

    private static double Luminance(WriteableBitmap frame, int x, int y)
    {
        using var locked = frame.Lock();
        int pixel = Marshal.ReadInt32(locked.Address, y * locked.RowBytes + x * 4);
        // The two colour orders differ only in which end is red; the greys here read the same.
        return ((pixel & 0xFF) + ((pixel >> 8) & 0xFF) + ((pixel >> 16) & 0xFF)) / 3.0;
    }

    // ---- #1395 ----
    private static void Hints(Action<bool, string> check, Action pump)
    {
        using var engine = new Engine();
        engine.Audio.Stop();
        var track = engine.Tracks.AddInstrument();
        int clip = track.Clips.AddMidi(0, 4);
        track.Clips.SetNotes(clip, [new MidiNote(60, 0, 1, 0.8f)]);
        var roll = new PianoRollView();
        roll.SetClips(ClipSet.Single(track.Id, clip, 0, 4), [new ClipNotes(track.Id, clip, track.Clips.GetNotes(clip))], _ => NotaPalette.Accent);
        ClipToolPrefs.State.SetPrimary(EditTool.Select);
        var editor = new ClipEditorView(roll, "Clip", 0, engine.Tracks, track.Id, clip, history: engine.History);
        var window = new Window { Width = 1300, Height = 560, Content = editor };
        window.Show();
        pump();
        string Hint() => Prop<ClipStatusLine>(editor, "_status").Hint;
        string notes = Hint();
        check(notes == Loc.T("clip_props.note_grid_edit_hint") || notes == Loc.T("clip_props.note_grid_edit_hint_double"),
            $"#1395 Notes shows the note grid's gestures ({notes})");
        Prop<Action<int>>(editor, "_setTab")(1);
        Invoke(editor, "ShowTab", true);
        pump();
        Shot(window, "1395-hint.png");
        check(Hint() == MenuKit.Keys(Loc.T("clip_tools.envelope_hint")), $"#1395 Envelopes shows the envelope's gestures ({Hint()})");
        ClipToolPrefs.State.SetPrimary(EditTool.Draw);
        Invoke(editor, "OnToolPrefs");
        check(Hint() == Loc.T("clip_tools.audio_draw_hint"), $"#116 Draw over the envelope says what it draws ({Hint()})");
        ClipToolPrefs.State.SetPrimary(EditTool.Erase);
        Invoke(editor, "OnToolPrefs");
        check(Hint() == MenuKit.Keys(Loc.T("clip_tools.envelope_hint")), "#1395 a tool that acts on notes selects in the envelope, and the hint says so");
        ClipToolPrefs.State.SetPrimary(EditTool.Select);
        Invoke(roll, "SetLaneHover", true);
        check(Hint() == Loc.T("clip_tools.select_lane_hint"), $"#1395 Select over a lane doesn't promise a selection ({Hint()})");
        Invoke(roll, "SetLaneHover", false);
        Prop<Action<int>>(editor, "_setTab")(0);
        Invoke(editor, "ShowTab", false);
        check(Hint() == notes, "#1395 back in Notes the note grid's hint returns");
        window.Close();
    }

    // ---- #1295 ----
    private static void Length(Action<bool, string> check, Action pump)
    {
        string wav = Path.Combine(Path.GetTempPath(), "nota-length-" + Guid.NewGuid().ToString("N") + ".wav");
        WriteTone(wav);
        var saved = EditorGrids.Shared.Get(EditorKind.PianoRoll);
        try
        {
            using var engine = new Engine();
            engine.Audio.Stop();
            engine.Transport.SetBpm(120);
            var track = engine.Tracks.AddAudio();
            int clip = track.Clips.AddAudio(wav, 0);
            track.Clips.Trim(clip, 0, 0.125);
            int edits = 0;
            EditorGrids.Shared.Set(EditorKind.PianoRoll, saved with { Adaptive = true, SnapOn = true });
            var editor = new AudioClipEditorView(engine, track, clip, NotaPalette.Accent, () => edits++);
            var window = new Window { Width = 1300, Height = 420, Content = editor };
            window.Show();
            pump();
            double Beats() => Prop<double>(editor, "_lengthBeats");
            double before = Beats();
            Invoke(editor, "Resize", -1);
            pump();
            Shot(window, "1295-length.png");
            check(Math.Abs(before - 0.125) < 0.01 && Beats() == before && edits == 0, $"#1295 Length − leaves a short clip alone ({before:0.####} → {Beats():0.####})");
            EditorGrids.Shared.Set(EditorKind.PianoRoll, saved with { Adaptive = false, FixedIndex = 1, SnapOn = true });   // 1/16
            track.Clips.Trim(clip, 0, 1);
            Invoke(editor, "Reload");
            for (int i = 0; i < 3; i++) Invoke(editor, "Resize", -1);
            check(Math.Abs(Beats() - 0.25) < 0.01 && edits == 1, $"#1295 Length − stops at the fixed grid's step ({Beats():0.####}, {edits} edit)");
            Invoke(editor, "Resize", 1);
            check(Beats() > 1, $"#1295 Length + still adds a beat ({Beats():0.####})");
            window.Close();
        }
        finally { EditorGrids.Shared.Set(EditorKind.PianoRoll, saved); File.Delete(wav); }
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

    private static void Shot(Window window, string name)
    {
        if (Environment.GetEnvironmentVariable("NOTA_EDITOR_SHOTS") is not { } folder) return;
        Directory.CreateDirectory(folder);
        window.UpdateLayout();
        using var frame = window.CaptureRenderedFrame()!;
        frame.Save(Path.Combine(folder, name), new PngBitmapEncoderOptions());
    }
}
