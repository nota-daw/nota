// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Selecting envelope points, moving them together and resetting an envelope (specs/146, #116),
// with a real pointer and keyboard on both clip editors. Part of --envelope-editing.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Nota.App;
using Nota.Application.Editing;
using Nota.Application.Editing.EditTools;
using Nota.Application.Localization;
using Nota.Engine;
using static EnvelopeEditingChecks;
using Ui = EnvelopeEditingChecks;

internal static class EnvelopeSelectionChecks
{
    // A clip editor showing one envelope, and the clip's other envelope beside it.
    private sealed record Host(string Name, Engine Engine, Window Window, Control On, ClipStatusLine Status,
        Func<AutomationPoint[]> Read, Action<AutomationPoint[]> Write, Func<AutomationPoint[]> Other, Action<AutomationPoint[]> WriteOther,
        Action<double> Playhead)
    {
        public ClipEnvelopeEditor Editor => Ui.Prop<ClipEnvelopeEditor>(On, "Envelope");
        // A height on the scale, 0 to 1, so the same cases run on Volume and Pan.
        public float V(double part) => (float)(Editor.Kind.Min + part * (Editor.Kind.Max - Editor.Kind.Min));
        public double Part(float value) => (value - Editor.Kind.Min) / (Editor.Kind.Max - Editor.Kind.Min);
        public Point P(double beat, double part) => Frame(On).At(new(beat, V(part)));
        public int Selected => Editor.SelectedCount;
    }

    internal static void Run(Action<bool, string> check, Action pump, string wav)
    {
        Audio(check, pump, wav, kind: 0);
        Audio(check, pump, wav, kind: 1);
        Midi(check, pump);
    }

    private static void Audio(Action<bool, string> check, Action pump, string wav, int kind)
    {
        using var engine = new Engine();
        engine.Audio.Stop();
        engine.Transport.SetBpm(120);
        var track = engine.Tracks.AddAudio();
        int clip = track.Clips.AddAudio(wav, 0);
        ClipToolPrefs.State.SetPrimary(EditTool.Select);
        var editor = new AudioClipEditorView(engine, track, clip, NotaPalette.Accent, () => { });
        var window = new Window { Width = 1300, Height = 420, Content = editor };
        window.Show();
        pump();
        Tab(window, editor, 1, pump);
        var wave = Ui.Prop<Control>(editor, "_wave");
        Ui.Prop<ClipEnvelopeEditor>(wave, "Envelope").Pick(kind);
        (Func<AutomationPoint[]> Read, Action<AutomationPoint[]> Write) volume = (() => track.Clips.GetVolumeEnvelope(clip), p => track.Clips.SetVolumeEnvelope(clip, p));
        (Func<AutomationPoint[]> Read, Action<AutomationPoint[]> Write) pan = (() => track.Clips.GetPanEnvelope(clip), p => track.Clips.SetPanEnvelope(clip, p));
        var (mine, other) = kind == 0 ? (volume, pan) : (pan, volume);
        Cases(check, pump, new(kind == 0 ? "volume" : "pan", engine, window, wave, Ui.Prop<ClipStatusLine>(editor, "_status"), mine.Read, mine.Write, other.Read, other.Write,
            beat => editor.OnPlayhead(beat, false)));
        window.Close();
    }

    private static void Midi(Action<bool, string> check, Action pump)
    {
        using var engine = new Engine();
        engine.Audio.Stop();
        var track = engine.Tracks.AddInstrument();
        int clip = track.Clips.AddMidi(0, 4);
        MidiNote[] notes = [new(60, 0, 1, 0.8f)];
        track.Clips.SetNotes(clip, notes);
        var roll = new PianoRollView();
        roll.SetClips(ClipSet.Single(track.Id, clip, 0, 4), [new ClipNotes(track.Id, clip, track.Clips.GetNotes(clip))], _ => NotaPalette.Accent);
        ClipToolPrefs.State.SetPrimary(EditTool.Select);
        var editor = new ClipEditorView(roll, "Clip", 0, engine.Tracks, track.Id, clip, history: engine.History);
        var window = new Window { Width = 1300, Height = 560, Content = editor };
        window.Show();
        pump();
        Ui.Prop<Action<int>>(editor, "_setTab")(1);
        Ui.Invoke(editor, "ShowTab", true);
        pump();
        var canvas = Ui.Prop<Control>(Ui.Prop<object>(editor, "_envOverlay"), "_canvas");
        Cases(check, pump, new("velocity", engine, window, canvas, Ui.Prop<ClipStatusLine>(editor, "_status"),
            () => track.Clips.GetMidiEnvelope(clip, MidiEnvelopeKind.Velocity), p => track.Clips.SetMidiEnvelope(clip, MidiEnvelopeKind.Velocity, p),
            () => track.Clips.GetMidiEnvelope(clip, MidiEnvelopeKind.Volume), p => track.Clips.SetMidiEnvelope(clip, MidiEnvelopeKind.Volume, p),
            beat => roll.SetPlayhead(beat, true)));
        check(track.Clips.GetNotes(clip).SequenceEqual(notes), "#116 velocity: no key reached the notes");

        // The tools of the note grid select here; an undo from the window shows at once.
        var env = Ui.Prop<ClipEnvelopeEditor>(canvas, "Envelope");
        track.Clips.SetMidiEnvelope(clip, MidiEnvelopeKind.Velocity, [new(1, 0.5f)]);
        editor.ReloadEnvelope();
        env.SelectAll();
        env.Nudge(0, 5);
        engine.History.Undo();
        editor.ReloadEnvelope();
        env.SelectAll();
        env.Nudge(0, 5);
        check(Math.Abs(track.Clips.GetMidiEnvelope(clip, MidiEnvelopeKind.Velocity)[0].Value - 0.6) < 0.001, "#116 velocity: an edit after an undo starts from what the clip has");

        // A shorter clip hides its last points: they are not selected, and Delete leaves them.
        AutomationPoint[] four = [new(0.5, 0.5f), new(1, 0.6f), new(3, 0.7f), new(3.5, 0.8f)];
        track.Clips.SetMidiEnvelope(clip, MidiEnvelopeKind.Velocity, four);
        editor.ReloadEnvelope();
        env.SelectAll();
        track.Clips.Trim(clip, 0, 2);
        editor.SetClipBounds(0, 2);
        int left = env.SelectedCount;
        env.DeleteSelected();
        var hidden = track.Clips.GetMidiEnvelope(clip, MidiEnvelopeKind.Velocity);
        check(left == 2 && hidden.SequenceEqual(four[2..]), $"#116 velocity: points past the end of a shortened clip are let go ({left} selected, {hidden.Length} kept)");
        window.Close();
    }

    private static void Cases(Action<bool, string> check, Action pump, Host h)
    {
        AutomationPoint[] start = [new(0.5, h.V(0.5)), new(1, h.V(0.7), 0.4f), new(1.5, h.V(0.4)), new(2.5, h.V(0.6))];
        AutomationPoint[] beside = [new(0, 0.25f), new(2, 0.75f)];
        h.WriteOther(beside);
        void Reset()
        {
            h.Editor.Cancel();
            h.Editor.ClearSelection();
            h.Write(start);
            h.Editor.Reload();
            h.Engine.History.Clear();
            pump();
        }
        void Check(bool ok, string label) => check(ok, $"#116 {h.Name}: {label}");
        Reset();
        Selecting(Check, pump, h, start, Reset);
        Moving(Check, pump, h, start, Reset);
        FromTheKeyboard(Check, pump, h, start, Reset);
        ToolsAndMenus(Check, pump, h, start, Reset);
        Handles(Check, pump, h, start, Reset);
        Exactly(Check, pump, h, start, Reset);
        FromThePanel(Check, pump, h, start, Reset);
        Shapes(Check, pump, h, start, Reset);
        CleaningUp(Check, pump, h, Reset);
        Range(Check, pump, h, start, Reset);
        Copying(Check, pump, h, start, Reset);
        Check(h.Other().SequenceEqual(beside), "the clip's other envelope is as it was");
        Resetting(Check, pump, h, start, beside);
    }

    // The two middle points, framed from empty space.
    private static void FrameMiddle(Host h, Mouse mouse, RawInputModifiers keys = 0)
    {
        mouse.Down(h.P(0.75, 0.85), keys);
        mouse.Drag(h.P(1.2, 0.6), keys);
        mouse.Drag(h.P(1.9, 0.2), keys);
        mouse.Up(h.P(1.9, 0.2), keys);
    }

    private static void Selecting(Action<bool, string> check, Action pump, Host h, AutomationPoint[] start, Action reset)
    {
        var mouse = new Mouse(h.Window, h.On, pump);
        mouse.Down(h.P(0.75, 0.85));
        mouse.Drag(h.P(1.9, 0.2));
        Shot(h.Window, $"116-{h.Name}-frame.png");
        mouse.Up(h.P(1.9, 0.2));
        check(h.Selected == 2 && h.Read().SequenceEqual(start) && !h.Engine.History.CanUndo, $"a frame selects and edits nothing ({h.Selected})");
        check(h.Status.Info == Loc.Plural("clip_envelope.selected", 2) + " · " + ClipEditorKit.Duration(0.5), $"the status line counts them ({h.Status.Info})");
        Shot(h.Window, $"116-{h.Name}-selected.png");

        mouse.Click(h.P(0.5, 0.5), RawInputModifiers.Shift);
        int added = h.Selected;
        mouse.Click(h.P(1, 0.7), RawInputModifiers.Control);
        int toggled = h.Selected;
        FrameMiddle(h, mouse, RawInputModifiers.Control);
        check((added, toggled, h.Selected) == (3, 2, 2), $"Shift adds, Ctrl switches, a Ctrl frame switches ({added}, {toggled}, {h.Selected})");
        mouse.Click(h.P(3.2, 0.2), RawInputModifiers.Control);
        check(h.Selected == 2 && h.Read().SequenceEqual(start), "a Ctrl-click on empty space does nothing");

        mouse.Click(h.P(3.2, 0.2));
        int cleared = h.Selected;
        bool untouched = h.Read().SequenceEqual(start);
        mouse.Click(h.P(3.2, 0.2));
        check(cleared == 0 && untouched && h.Read().Length == 5 && h.Selected == 0, $"a click clears the selection, the next one adds a point ({cleared}, {h.Read().Length})");
        reset();

        h.Editor.SelectAll();
        mouse.Click(h.P(1.5, 0.4));
        check(h.Selected == 1 && !h.Engine.History.CanUndo, $"a click on a point of the group picks that point ({h.Selected})");
        mouse.Down(h.P(0.2, 0.85));
        mouse.Drag(h.P(2.8, 0.1));
        int held = h.Selected;
        bool cancelled = h.Editor.Cancel();
        mouse.Up(h.P(2.8, 0.1));
        check(cancelled && held == 4 && h.Selected == 1, $"Esc during a frame brings the earlier selection back ({held}, {h.Selected})");
        reset();
    }

    private static void Moving(Action<bool, string> check, Action pump, Host h, AutomationPoint[] start, Action reset)
    {
        var mouse = new Mouse(h.Window, h.On, pump);
        double step = h.Editor.GridStep();
        FrameMiddle(h, mouse);
        mouse.Down(h.P(1, 0.7));
        mouse.Drag(h.P(1 + step / 2, 0.75));
        mouse.Drag(h.P(1 + step * 1.1, 0.8));
        var live = h.Read();
        Shot(h.Window, $"116-{h.Name}-move.png");
        mouse.Up(h.P(1 + step * 1.1, 0.8));
        var now = h.Read();
        check(now.SequenceEqual(live) && Math.Abs(now[1].Beat - 1 - step) < 1e-6 && Math.Abs(h.Part(now[1].Value) - 0.8) < 0.01 && now[1].Curve == 0.4f,
            $"the held point lands on the grid and is heard as it goes ({now[1].Beat:F3}, {h.Part(now[1].Value):F2})");
        check(Math.Abs(now[2].Beat - now[1].Beat - 0.5) < 1e-6 && Math.Abs(h.Part(now[1].Value) - h.Part(now[2].Value) - 0.3) < 0.001 && now[0] == start[0] && now[3] == start[3],
            "the group keeps its shape, the rest stays");
        check(h.Selected == 2 && h.Engine.History.Undo() && h.Read().SequenceEqual(start) && !h.Engine.History.CanUndo, "the move is one undo step and keeps the selection");
        reset();

        FrameMiddle(h, mouse);
        mouse.Down(h.P(1.5, 0.4));
        mouse.Drag(h.P(1.5, 0.4) + new Point(3000, -3000));
        now = h.Read();
        Shot(h.Window, $"116-{h.Name}-limit.png");
        double end = Frame(h.On).ClipBeats;
        check(now.Length == 4 && Math.Abs(h.Part(now.Max(p => p.Value)) - 1) < 0.001 && Math.Abs(now[^1].Beat - end) < 1e-6 && Math.Abs(now[^1].Beat - now[^2].Beat - 0.5) < 1e-6,
            $"the group stops as a whole at the edges, passing a point removes nothing ({now[^1].Beat:F2} of {end:F2})");
        bool cancelled = h.Editor.Cancel();
        mouse.Up(h.P(1.5, 0.4));
        check(cancelled && h.Read().SequenceEqual(start) && !h.Engine.History.CanUndo && h.Selected == 2, "Esc puts the group back, still selected");

        mouse.Down(h.P(1, 0.7));
        mouse.Drag(h.P(1, 0.7) + new Point(4, -40), RawInputModifiers.Shift);
        mouse.Up(h.P(1, 0.7) + new Point(4, -40), RawInputModifiers.Shift);
        now = h.Read();
        check(now[1].Beat == 1 && now[1].Value > start[1].Value, $"Shift holds one direction ({now[1].Beat:F3})");
        reset();

        FrameMiddle(h, mouse);
        mouse.Down(h.P(1, 0.7));
        mouse.Drag(h.P(1, 0.5), RawInputModifiers.Control);
        mouse.Up(h.P(1, 0.5), RawInputModifiers.Control);
        double fine = h.Part(h.Read()[1].Value);
        check(Math.Abs(fine - 0.65) < 0.01, $"Ctrl moves a quarter as far ({fine:F3})");
        reset();

        mouse.Down(h.P(1, 0.7));
        mouse.Drag(h.P(1 + step * 0.4, 0.7), RawInputModifiers.Alt);
        mouse.Up(h.P(1 + step * 0.4, 0.7), RawInputModifiers.Alt);
        check(Math.Abs(h.Read()[1].Beat - 1 - step * 0.4) < 0.02 && h.Selected == 1, $"Alt leaves the grid; a drag on a lone point selects it ({h.Read()[1].Beat:F3})");
        reset();
    }

    private static void FromTheKeyboard(Action<bool, string> check, Action pump, Host h, AutomationPoint[] start, Action reset)
    {
        var mouse = new Mouse(h.Window, h.On, pump);
        int passed = 0;   // keys that got past the envelope
        void Past(object? s, KeyEventArgs e) { if (!e.Handled) passed++; }
        h.Window.KeyDown += Past;
        void Key(PhysicalKey key, RawInputModifiers keys = 0) { h.Window.KeyPressQwerty(key, keys); h.Window.KeyReleaseQwerty(key, keys); pump(); }
        double step = h.Editor.GridStep();
        FrameMiddle(h, mouse);
        check(h.Editor.HasFocus && EnvelopeKeys.Focused == h.Editor, "a press gives the envelope the keyboard");
        Key(PhysicalKey.ArrowRight);
        Key(PhysicalKey.ArrowUp);
        var now = h.Read();
        check(Math.Abs(now[1].Beat - 1 - step) < 1e-6 && Math.Abs(h.Part(now[1].Value) - 0.72) < 0.001 && h.Selected == 2, $"arrows move by the grid and by 2 % ({now[1].Beat:F3}, {h.Part(now[1].Value):F3})");
        Key(PhysicalKey.ArrowDown, RawInputModifiers.Shift);
        check(Math.Abs(h.Part(h.Read()[1].Value) - 0.715) < 0.001, "with Shift a quarter of that");
        for (int i = 0; i < 3; i++) h.Engine.History.Undo();
        check(h.Read().SequenceEqual(start) && !h.Engine.History.CanUndo, "each key is one undo step");
        reset();

        Key(PhysicalKey.Delete);
        check(h.Read().SequenceEqual(start) && passed == 0, "Delete with nothing selected goes no further");
        Key(PhysicalKey.A, OperatingSystem.IsMacOS() ? RawInputModifiers.Meta : RawInputModifiers.Control);
        int all = h.Selected;
        Key(PhysicalKey.Escape);
        check(all == 4 && h.Selected == 0 && passed == 0, $"Select all, and Esc clears it ({all}, {h.Selected})");
        Key(PhysicalKey.Escape);
        check(passed == 1, $"Esc with nothing to drop goes on to the window ({passed})");
        FrameMiddle(h, mouse);
        bool toClip = false;
        EnvelopeKeys.Run("edit.delete", new Nota.Application.Palette.PaletteContext { Envelope = EnvelopeKeys.Focused }, () => toClip = true);
        check(!toClip && h.Read().SequenceEqual([start[0], start[3]]), "the window's Delete command acts on the points");
        check(h.Engine.History.Undo() && !h.Engine.History.CanUndo, "deleting is one undo step");
        h.Window.KeyDown -= Past;
        reset();
    }

    private static void ToolsAndMenus(Action<bool, string> check, Action pump, Host h, AutomationPoint[] start, Action reset)
    {
        var mouse = new Mouse(h.Window, h.On, pump);
        ClipToolPrefs.State.SetPrimary(EditTool.Draw);
        mouse.Down(h.P(3, 0.3));
        mouse.Drag(h.P(3, 0.8));
        mouse.Up(h.P(3, 0.8));
        ClipToolPrefs.State.SetPrimary(EditTool.Select);
        var now = h.Read();
        check(now.Length == 5 && Math.Abs(h.Part(now[^1].Value) - 0.8) < 0.01 && h.Engine.History.Undo() && !h.Engine.History.CanUndo, $"Draw adds a point and drags it, in one undo step ({now.Length})");
        reset();

        mouse.Click(h.P(1.5, 0.4), MouseButton.Right);
        check(h.Read().Length == 3, "a right-click deletes a point outside the selection");
        reset();
        FrameMiddle(h, mouse);
        mouse.Click(h.P(1.5, 0.4), MouseButton.Right);
        Shot(h.Window, $"116-{h.Name}-menu.png");
        check(h.Read().SequenceEqual(start) && h.Selected == 2, "a right-click on the selection opens the menu and deletes nothing");
        var items = EnvelopeMenus.Commands(h.Editor).Items.OfType<MenuItem>().ToList();
        MenuItem Item(string key) => items.Single(i => (string?)i.Header == Loc.T(key));
        bool Pastes(MenuItem i) => (string?)i.Header == Loc.T("common.paste") || (string?)i.Header == Loc.T("clip_envelope.paste_between");
        check(items.All(i => i.IsEnabled || Pastes(i)) && items.Count(Pastes) == 2 && items.Where(Pastes).All(i => i.IsEnabled == EnvelopeCopies.CanPaste),
            $"with a selection the whole menu is available, pasting once something was copied ({EnvelopeCopies.CanPaste})");
        Pick(Item("clip_envelope.invert_selection"));
        check(h.Selected == 2 && !Ui.Prop<EnvelopeItem[]>(h.Editor, "_items")[1].Selected, "Invert selection");
        Pick(Item("clip_envelope.delete_points"));
        check(h.Read().SequenceEqual([start[1], start[2]]), "Delete points");
        mouse.Click(h.P(3.5, 0.1));   // closes the menu when it is still open
        reset();
    }

    private static bool Near(double a, double b, double by = 0.01) => Math.Abs(a - b) < by;

    private static void Handles(Action<bool, string> check, Action pump, Host h, AutomationPoint[] start, Action reset)
    {
        var mouse = new Mouse(h.Window, h.On, pump);
        double step = h.Editor.GridStep();
        Point At(EnvelopeHandle handle)
        {
            var area = Ui.Prop<Rect>(h.Editor, "_area");
            return EnvelopeHandles.At(handle, EnvelopeHandles.Frame(Frame(h.On), Ui.Prop<EnvelopeItem[]>(h.Editor, "_items"), area)!.Value, area);
        }
        // Drags a handle of the two middle points, looks, lets go, and checks the undo.
        void Drag(EnvelopeHandle handle, double beats, double parts, Func<AutomationPoint[], bool> right, string label, RawInputModifiers keys = 0)
        {
            FrameMiddle(h, mouse);
            var from = At(handle);
            var to = from + (h.P(1 + beats, 0.5 + parts) - h.P(1, 0.5));
            mouse.Down(from, keys);
            mouse.Drag(from + (to - from) / 2, keys);
            mouse.Drag(to, keys);
            var live = h.Read();
            if (keys == 0) Shot(h.Window, $"116-{h.Name}-{handle}.png");
            mouse.Up(to, keys);
            var now = h.Read();
            check(right(now) && now.SequenceEqual(live) && now.Length == 4 && now[0] == start[0] && now[3] == start[3] && now[1].Curve == 0.4f && h.Selected == 2,
                $"{label} ({string.Join(", ", now.Select(p => $"{p.Beat:F3}:{h.Part(p.Value):F3}"))})");
            check(h.Engine.History.Undo() && h.Read().SequenceEqual(start) && !h.Engine.History.CanUndo, $"{handle} is one undo step");
            reset();
        }
        Drag(EnvelopeHandle.Right, step * 2.1, 0, p => p[1] == start[1] && Near(p[2].Beat, 1.5 + step * 2, 1e-6) && p[2].Value == start[2].Value, "the right side stretches time to the grid");
        Drag(EnvelopeHandle.Left, -step * 1.1, 0, p => Near(p[1].Beat, 1 - step, 1e-6) && Near(p[2].Beat, 1.5, 1e-6), "the left side stretches from the last point");
        Drag(EnvelopeHandle.Right, step * 0.4, 0, p => Near(p[2].Beat, 1.5 + step * 0.4, 0.02) && !Near(p[2].Beat, 1.5, 1e-3), "Alt leaves the grid", RawInputModifiers.Alt);
        Drag(EnvelopeHandle.Top, 0, 0.2, p => Near(h.Part(p[1].Value), 0.9) && Near(h.Part(p[2].Value), 0.4) && p[1].Beat == 1, "the top scales values from the lowest");
        Drag(EnvelopeHandle.Bottom, 0, -0.2, p => Near(h.Part(p[1].Value), 0.7) && Near(h.Part(p[2].Value), 0.2), "the bottom scales values from the highest");
        Drag(EnvelopeHandle.TiltRight, 0, 0.2, p => Near(h.Part(p[1].Value), 0.7) && Near(h.Part(p[2].Value), 0.6), "the right corner tilts, the left side stays");
        Drag(EnvelopeHandle.TiltLeft, 0, 0.2, p => Near(h.Part(p[1].Value), 0.9) && Near(h.Part(p[2].Value), 0.4), "the left corner tilts, the right side stays");
        Drag(EnvelopeHandle.Top, 0, 0.2, p => Near(h.Part(p[1].Value), 0.75) && Near(h.Part(p[2].Value), 0.4), "Ctrl scales a quarter as far", RawInputModifiers.Control);

        FrameMiddle(h, mouse);
        var side = At(EnvelopeHandle.Top);
        mouse.Down(side);
        mouse.Drag(side - new Point(0, 2000));
        double top = h.Part(h.Read()[1].Value);
        string says = Ui.Prop<string>(h.Editor, "_says");
        bool cancelled = h.Editor.Cancel();
        mouse.Up(side);
        check(Near(top, 1) && says.EndsWith(Loc.T("clip_envelope.at_the_limit")) && cancelled && h.Read().SequenceEqual(start) && !h.Engine.History.CanUndo && h.Selected == 2,
            $"a handle stops at the limit and says so; Esc puts it back ({top:F2}, {says})");

        // The whole envelope, its first point on the clip's start: every handle stays in view.
        h.Write([new(0, h.V(1)), new(Frame(h.On).ClipBeats, h.V(0))]);
        h.Editor.Reload();
        h.Editor.SelectAll();
        pump();
        var view = Ui.Prop<Rect>(h.Editor, "_area");
        check(Enum.GetValues<EnvelopeHandle>().Skip(1).All(g => view.Contains(At(g)) || !view.Contains(new Point(Frame(h.On).X(Frame(h.On).ClipBeats) - 1, view.Center.Y))), "at the clip's edges the handles stay in view");
        Shot(h.Window, $"116-{h.Name}-edges.png");
        reset();
    }

    private static void Exactly(Action<bool, string> check, Action pump, Host h, AutomationPoint[] start, Action reset)
    {
        var mouse = new Mouse(h.Window, h.On, pump);
        var panel = h.Window.GetVisualDescendants().OfType<ClipSidePanel>().Single();
        check(panel.Picked.Id == Nota.Application.ClipPanelSections.Points && panel.IsShown(panel.Picked.Id) && !panel.Picked.Body.IsEffectivelyEnabled,
            $"the envelope opens the Points section, off without a selection ({panel.Picked.Id})");
        var fields = panel.GetVisualDescendants().OfType<EnvelopeReadingField>().ToArray();
        var (position, value, curve) = (fields[0], fields[1], fields[2]);
        string[] names = [Loc.T("clip_envelope.straight"), Loc.T("clip_envelope.curve"), Loc.T("clip_envelope.step")];
        var lines = panel.Picked.Body.GetVisualDescendants().OfType<ToggleButton>().Where(b => names.Contains(b.Content as string)).ToArray();
        string Lit() => string.Join(",", lines.Where(b => b.IsChecked == true).Select(b => (string)b.Content!));
        void Line(int i) { lines[i].RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); pump(); }
        bool OneStep() => h.Engine.History.Undo() && h.Read().SequenceEqual(start) && !h.Engine.History.CanUndo;
        void Type(EnvelopeReadingField field, string text)
        {
            new Mouse(h.Window, field, pump).DoubleClick(new Point(field.Bounds.Width / 2, 12));
            h.Window.KeyTextInput(text);
            h.Window.KeyPressQwerty(PhysicalKey.Enter, 0);
            h.Window.KeyReleaseQwerty(PhysicalKey.Enter, 0);
            pump();
        }
        void Pull(EnvelopeReadingField field, double up, RawInputModifiers keys = 0)
        {
            var on = new Mouse(h.Window, field, pump);
            on.Down(new Point(20, 10));
            on.Drag(new Point(20, 10 - up / 2), keys);
            on.Drag(new Point(20, 10 - up), keys);
            Shot(h.Window, $"116-{h.Name}-points-{Array.IndexOf(fields, field)}.png");
            on.Up(new Point(20, 10 - up), keys);
        }
        var kind = h.Editor.Kind;
        string Says(int i) => kind.Text(start[i].Value);
        bool pan = kind.Min < 0;

        // Reading.
        check(position.Text == "–" && value.Text == "–" && curve.Text == "–" && Lit() == "", $"nothing to read without a selection ({position.Text}, {value.Text}, {curve.Text}, {Lit()})");
        mouse.Click(h.P(1, 0.7));
        Shot(h.Window, $"116-{h.Name}-points.png");
        check(position.Text == ClipEditorKit.Position(1) && value.Text == Says(1) && curve.Text == EnvelopeHandles.Signed(0.4) && Lit() == names[1],
            $"one point: its position, its value and the line after it ({position.Text}, {value.Text}, {curve.Text}, {Lit()})");
        FrameMiddle(h, mouse);
        check(position.Text == ClipEditorKit.Position(1) + " – " + ClipEditorKit.Position(1.5) && value.Text == Says(2) + " – " + Says(1), $"several: from the lowest to the highest ({position.Text}, {value.Text})");
        h.Editor.SelectAll();
        pump();
        Shot(h.Window, $"116-{h.Name}-points-mixed.png");
        check(curve.Text == Loc.T("clip_envelope.mixed") && Lit() == "", $"different lines read as Mixed ({curve.Text}, {Lit()})");
        reset();

        // The value.
        FrameMiddle(h, mouse);
        string typed = pan ? "30L" : kind.InDecibels ? "-6" : "40";
        double wanted = pan ? -0.3 : kind.InDecibels ? Math.Pow(10, -6 / 20.0) : 0.4;
        Type(value, typed);
        check(Near(h.Read()[1].Value, wanted, 1e-5) && Near(h.Read()[2].Value, wanted, 1e-5) && h.Read()[0] == start[0] && h.Read()[3] == start[3] && h.Read()[1].Curve == 0.4f && value.Text == kind.Text(wanted) && h.Selected == 2 && OneStep(),
            $"a typed value is taken by all ({h.Read()[1].Value:F4}, {value.Text})");
        reset();
        FrameMiddle(h, mouse);
        Type(value, "+-2");
        double After(int i) => kind.InDecibels ? start[i].Value * Math.Pow(10, -0.1) : start[i].Value - 0.02;
        check(Near(h.Read()[1].Value, After(1), 1e-5) && Near(h.Read()[2].Value, After(2), 1e-5) && OneStep(), $"a number after a plus shifts them ({h.Read()[1].Value:F4})");
        reset();
        FrameMiddle(h, mouse);
        Type(value, value.Text);
        Type(value, "abc");
        check(h.Read().SequenceEqual(start) && !h.Engine.History.CanUndo, "the text left as it was, or one that is no number, changes nothing");
        Type(value, "900");
        check(Near(h.Read()[1].Value, kind.Max, 1e-6) && OneStep(), "a value past the range is held to the limit");
        reset();
        FrameMiddle(h, mouse);
        Pull(value, 14);
        check(Near(h.Part(h.Read()[1].Value), 0.8) && Near(h.Part(h.Read()[2].Value), 0.5) && Near(h.Read()[1].Beat, 1, 1e-9) && OneStep(), $"dragging it shifts all of them ({h.Part(h.Read()[1].Value):F3})");
        reset();

        // The position.
        FrameMiddle(h, mouse);
        Type(position, ClipEditorKit.Position(2));
        check(h.Read().Select(p => p.Beat).SequenceEqual([0.5, 2, 2.5, 2.5]) && h.Selected == 2 && OneStep(), $"a typed position moves the first point there and the rest along ({string.Join(" ", h.Read().Select(p => p.Beat))})");
        reset();
        FrameMiddle(h, mouse);
        Type(position, "+0.0.1");
        check(Near(h.Read()[1].Beat, 1.25, 1e-9) && Near(h.Read()[2].Beat, 1.75, 1e-9) && OneStep(), $"a length after a plus shifts them ({h.Read()[1].Beat})");
        reset();
        FrameMiddle(h, mouse);
        Type(position, "9");
        check(Near(h.Read()[^1].Beat, Frame(h.On).ClipBeats, 1e-9) && Near(h.Read()[^2].Beat, Frame(h.On).ClipBeats - 0.5, 1e-9) && OneStep(), "past the clip's end the group stops at the end");
        reset();
        FrameMiddle(h, mouse);
        Pull(position, 35);
        check(Near(h.Read()[^1].Beat, 3.5, 1e-9) && Near(h.Read()[^2].Beat, 3, 1e-9) && OneStep(), $"dragging it goes along the grid ({h.Read()[^2].Beat})");
        reset();
        FrameMiddle(h, mouse);
        RulerDisplay.Set(true);
        pump();
        bool timed = h.Editor.Ruler().Bpm > 0;
        double bpm = timed ? h.Editor.Ruler().Bpm : 120;
        string read = position.Text;
        if (timed) Type(position, RulerLabels.Time(RulerLabels.Seconds(2, bpm), 0.001, NotaNum.Culture));
        bool moved = Near(h.Read()[1].Beat, 2, 0.002);
        RulerDisplay.Set(false);
        pump();
        check(!timed || (read.Contains(':') && moved && !position.Text.Contains(':')), $"with a time ruler it reads and takes a time ({read}; {position.Text})");
        reset();

        // The line.
        h.Editor.SelectAll();
        Line(2);
        Shot(h.Window, $"116-{h.Name}-points-step.png");
        var steps = h.Read();
        check(steps.Length == 7 && Lit() == names[2] && curve.Text == "–" && !curve.IsEffectivelyEnabled && Near(h.Part((float)AutomationRangeShift.ValueAt(steps, 1.49)), 0.7) && Near(h.Part((float)AutomationRangeShift.ValueAt(steps, 1.5)), 0.4),
            $"Step holds each value until the next point ({steps.Length}, {Lit()})");
        Line(2);
        check(h.Read().SequenceEqual(steps) && Lit() == names[2], "choosing it again changes nothing");
        Line(1);
        check(h.Read().Select(p => p.Curve).SequenceEqual([0.4f, 0.4f, 0.4f, 0]) && Lit() == names[1], $"Curve makes one segment of each again ({string.Join(" ", h.Read().Select(p => p.Curve))})");
        Line(0);
        check(h.Read().SequenceEqual(start.Select(p => p with { Curve = 0 })) && Lit() == names[0] && curve.Text == EnvelopeHandles.Signed(0), "Straight takes the bends");
        check(h.Engine.History.Undo() && h.Engine.History.Undo() && OneStep(), "each is one undo step");
        reset();
        mouse.Click(h.P(1.5, 0.4));
        Line(2);
        check(h.Read().Length == 5 && h.Selected == 1 && Lit() == names[2] && h.Read()[1] == start[1] && OneStep(), $"with one point selected, the line after it ({h.Read().Length}, {h.Selected})");
        reset();
        mouse.Click(h.P(2.5, 0.6));
        check(!lines[0].IsEffectivelyEnabled && curve.Text == "–" && value.IsEffectivelyEnabled, "the last point has no line after it");
        reset();

        // The bend.
        h.Editor.SelectAll();
        pump();
        Pull(curve, 14);
        check(h.Read().Select(p => MathF.Round(p.Curve, 3)).SequenceEqual([0.2f, 0.6f, 0.2f, 0]) && curve.Text == Loc.T("clip_envelope.mixed") && OneStep(), $"dragging Curve shifts each bend ({string.Join(" ", h.Read().Select(p => p.Curve))})");
        reset();
        h.Editor.SelectAll();
        pump();
        Type(curve, "+30");
        check(h.Read().Select(p => MathF.Round(p.Curve, 3)).SequenceEqual([0.3f, 0.3f, 0.3f, 0]) && curve.Text == EnvelopeHandles.Signed(0.3) && OneStep(), $"a typed one is taken by all ({string.Join(" ", h.Read().Select(p => p.Curve))}, {curve.Text})");
        reset();
        h.Editor.SelectAll();
        pump();
        var held = h.P(2, h.Part((float)AutomationRangeShift.ValueAt(start, 2)));
        mouse.Down(held);
        mouse.Drag(held + new Point(0, 12));
        mouse.Up(held + new Point(0, 12));
        var bent = h.Read();
        check(bent[0].Curve == bent[1].Curve && bent[1].Curve == bent[2].Curve && bent[2].Curve != 0 && bent[3].Curve == 0 && h.Selected == 4 && OneStep(), $"on the canvas a selected segment bends the others along ({string.Join(" ", bent.Select(p => p.Curve))})");
        reset();
        mouse.Down(held);
        mouse.Drag(held + new Point(0, 12));
        mouse.Up(held + new Point(0, 12));
        check(h.Read()[0] == start[0] && h.Read()[1] == start[1] && h.Read()[2].Curve != 0, "and alone when it is not selected");
        reset();

        // A selected time.
        ShiftDrag(h, mouse, 1, 2);
        check(!position.IsEffectivelyEnabled && position.Text == ClipEditorKit.Position(1) + " – " + ClipEditorKit.Position(2) && value.IsEffectivelyEnabled, $"a selected time keeps its place ({position.Text})");
        Type(value, typed);
        var level = h.Read();
        check(Near(AutomationRangeShift.ValueAt(level, 1.5), wanted, 1e-4) && Near(AutomationRangeShift.ValueAt(level, 1.99), wanted, 1e-4)
            && Near(h.Part((float)AutomationRangeShift.ValueAt(level, 0.9)), h.Part((float)AutomationRangeShift.ValueAt(start, 0.9)), 0.001) && h.Editor.HasRange && OneStep(), "a typed value levels it and leaves the line outside");
        reset();
    }

    private static void FromThePanel(Action<bool, string> check, Action pump, Host h, AutomationPoint[] start, Action reset)
    {
        var mouse = new Mouse(h.Window, h.On, pump);
        var panel = h.Window.GetVisualDescendants().OfType<ClipSidePanel>().Single();
        panel.Pick(Nota.Application.ClipPanelSections.Transform);
        pump();
        check(panel.IsShown(panel.Picked.Id) && !panel.Picked.Body.IsEffectivelyEnabled,
            $"the Transform section is off without a selection ({panel.Picked.Id})");
        var fields = panel.GetVisualDescendants().OfType<EnvelopeAmountField>().ToArray();
        string Text(int i) => fields[i].Text;
        string[] rest = [NotaNum.Pct(1), NotaNum.Pct(0), NotaNum.Pct(1)];
        // Time, Tilt, Values: the middle is the anchor.
        (int Field, double Up, Func<AutomationPoint[], bool> Right, string Label)[] amounts =
        [
            (0, 70, p => Near(p[1].Beat, 0.75) && Near(p[2].Beat, 1.75), "Time doubles around the centre"),
            (1, 28, p => Near(h.Part(p[1].Value), 0.6) && Near(h.Part(p[2].Value), 0.5), "Tilt raises the end and lowers the start"),
            (2, -70, p => h.Part(p[1].Value) < 0.7 && h.Part(p[2].Value) > 0.4 && Near(p[1].Beat, 1, 1e-6), "Values draws them together"),
        ];
        foreach (var (field, up, right, label) in amounts)
        {
            FrameMiddle(h, mouse);
            var on = new Mouse(h.Window, fields[field], pump);
            on.Down(new Point(20, 10));
            on.Drag(new Point(20, 10 - up / 2));
            on.Drag(new Point(20, 10 - up));
            var live = h.Read();
            string during = Text(field);
            Shot(h.Window, $"116-{h.Name}-panel-{field}.png");
            on.Up(new Point(20, 10 - up));
            check(right(h.Read()) && h.Read().SequenceEqual(live) && during != rest[field] && Text(field) == rest[field],
                $"{label}, and reads {rest[field]} again ({during}; {string.Join(", ", h.Read().Select(p => $"{p.Beat:F3}:{h.Part(p.Value):F3}"))})");
            check(h.Engine.History.Undo() && h.Read().SequenceEqual(start) && !h.Engine.History.CanUndo, "and is one undo step");
            reset();
        }

        FrameMiddle(h, mouse);
        var time = new Mouse(h.Window, fields[0], pump);
        time.Down(new Point(20, 10));
        time.Drag(new Point(20, -40));
        bool moved = !h.Read().SequenceEqual(start), cancelled = h.Editor.Cancel();
        time.Drag(new Point(20, -80));
        time.Up(new Point(20, -80));
        check(moved && cancelled && h.Read().SequenceEqual(start) && Text(0) == rest[0] && !h.Engine.History.CanUndo, "Esc during a drag in the panel puts everything back");

        // Undo during the drag takes the points away: the drag ends, and nothing is left to move.
        FrameMiddle(h, mouse);
        h.Editor.DeleteSelected();
        h.Engine.History.Undo();
        h.Editor.Reload();
        FrameMiddle(h, mouse);
        time.Down(new Point(20, 10));
        h.Engine.History.Redo();
        time.Drag(new Point(20, -40));
        time.Up(new Point(20, -40));
        check(h.Read().Length == start.Length - 2 && h.Selected == 0 && !h.Editor.IsDragging, $"an envelope changed during a drag in the panel wins ({h.Read().Length} points)");
        h.Engine.History.Undo();
        reset();
        FrameMiddle(h, mouse);

        time.DoubleClick(new Point(fields[0].Bounds.Width / 2, 10));
        h.Window.KeyTextInput("200");
        h.Window.KeyPressQwerty(PhysicalKey.Enter, 0);
        h.Window.KeyReleaseQwerty(PhysicalKey.Enter, 0);
        pump();
        check(Near(h.Read()[1].Beat, 0.75, 1e-6) && Near(h.Read()[2].Beat, 1.75, 1e-6) && Text(0) == rest[0] && h.Engine.History.Undo() && !h.Engine.History.CanUndo,
            $"a typed amount is one undo step ({h.Read()[1].Beat:F3}, {Text(0)})");
        reset();

        // An anchor of one's own, dragged by its line.
        FrameMiddle(h, mouse);
        ToggleButton Segment(string key) => panel.GetVisualDescendants().OfType<ToggleButton>().First(b => (string?)(b.Content as string) == Loc.T(key));
        void Press(Button b) { b.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); pump(); }
        Press(Segment("clip_envelope.set"));
        var line = new Point(Frame(h.On).X(h.Editor.Options.Set), Frame(h.On).Y(h.V(0.05)));
        double at = h.Editor.Options.Set;
        mouse.Down(line);
        mouse.Drag(new Point(Frame(h.On).X(2), line.Y));
        Shot(h.Window, $"116-{h.Name}-anchor.png");
        mouse.Up(new Point(Frame(h.On).X(2), line.Y));
        check(Near(at, 1.25, 1e-6) && Near(h.Editor.Options.Set, 2, 1e-6) && h.Read().SequenceEqual(start) && !h.Engine.History.CanUndo && h.Selected == 2, $"a set anchor is dragged on the canvas ({at:F2}, {h.Editor.Options.Set:F2})");
        h.Editor.BeginAmount();
        h.Editor.SetAmount(EnvelopeAmount.Time, 0.5);
        h.Editor.EndAmount();
        check(Near(h.Read()[1].Beat, 1.5, 1e-6) && Near(h.Read()[2].Beat, 1.75, 1e-6), "Time stretches around it");
        reset();
        Press(Segment("clip_envelope.centre"));

        h.Editor.SelectAll();
        h.Editor.ReverseTime();
        var now = h.Read();
        check(Near(now[1].Beat, 1.5, 1e-6) && Near(now[1].Curve, -0.4) && Near(now[2].Beat, 2, 1e-6) && h.Editor.SelectedCount == 4 && h.Engine.History.Undo() && !h.Engine.History.CanUndo, "Reverse time mirrors the points in one undo step");
        reset();
        h.Editor.SelectAll();
        h.Editor.FlipValues();
        now = h.Read();
        bool pan = h.Editor.Kind.Min < 0;
        check(Near(h.Part(now[1].Value), pan ? 0.3 : 0.4) && Near(h.Part(now[2].Value), pan ? 0.6 : 0.7), $"Flip values mirrors them, on Pan around the centre ({h.Part(now[1].Value):F2})");
        reset();
    }

    private static void Shapes(Action<bool, string> check, Action pump, Host h, AutomationPoint[] start, Action reset)
    {
        var mouse = new Mouse(h.Window, h.On, pump);
        var panel = h.Window.GetVisualDescendants().OfType<ClipSidePanel>().Single();
        void Open() { panel.Pick(Nota.Application.ClipPanelSections.Shapes); pump(); }
        T[] All<T>() where T : Control => panel.Picked.Body.GetVisualDescendants().OfType<T>().ToArray();
        void Press(Button b) { b.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); pump(); }
        void Key(PhysicalKey key) { h.Window.KeyPressQwerty(key, 0); h.Window.KeyReleaseQwerty(key, 0); pump(); }
        bool Untouched() => h.Read().SequenceEqual(start) && !h.Engine.History.CanUndo;
        string Where() => panel.Picked.Header!.GetVisualDescendants().OfType<TextBlock>().Last().Text!;
        ToggleButton Pickable(int shape) => All<ToggleButton>()[shape];
        ToggleButton Segment(string key) => All<ToggleButton>().First(b => b.Content as string == Loc.T(key));
        Button Insert() => All<Button>().First(b => b.Content as string == Loc.T("clip_envelope.insert"));
        double Shown(double beat) => h.Part((float)AutomationRangeShift.ValueAt(h.Editor.Preview!().Points(), beat));

        Open();
        check(panel.IsShown(Nota.Application.ClipPanelSections.Shapes) && h.Editor.Preview is not null && Untouched() && Where() == Loc.T("clip_envelope.into_clip"),
            "Shapes opens with a preview over the whole clip, and nothing has changed");
        Press(Pickable((int)EnvelopeShape.Triangle));
        check(Near(Shown(0), 0.2) && Near(Shown(1), 0.9) && Near(Shown(2), 0.2) && Near(Shown(3), 0.9) && Untouched(), $"the picked shape is previewed ({Shown(0):F2}, {Shown(1):F2})");
        Shot(h.Window, $"116-{h.Name}-shape-clip.png");
        var cut = All<TextBlock>().Where(t => t.IsEffectivelyVisible && t.TextLayout.TextLines.Any(l => l.HasCollapsed || l.WidthIncludingTrailingWhitespace > t.Bounds.Width + 0.5)).Select(t => t.Text).ToArray();
        check(cut.Length == 0, $"every text of the section fits ({string.Join(", ", cut)})");
        Key(PhysicalKey.Escape);
        check(h.Editor.Preview is null && Untouched(), "Esc drops the preview");

        // Repeats, Low and High: by drag and typed.
        Open();
        var fields = All<EnvelopeOptionField>();
        var repeats = new Mouse(h.Window, fields[0], pump);
        repeats.Down(new Point(20, 10));
        repeats.Drag(new Point(20, 0));
        repeats.Drag(new Point(20, -20));
        repeats.Up(new Point(20, -20));
        int times = int.Parse(fields[0].Text);
        check(times > 2 && h.Editor.Preview!().Length == times * 2 + 1 && Untouched(), $"a drag sets Repeats, and the preview follows ({times})");
        void Type(EnvelopeOptionField field, string text)
        {
            new Mouse(h.Window, field, pump).DoubleClick(new Point(field.Bounds.Width / 2, 10));
            h.Window.KeyTextInput(text);
            Key(PhysicalKey.Enter);
        }
        Type(fields[0], "2");
        check(fields[0].Text == "2" && h.Editor.Preview!().Length == 5, $"Repeats is typed too ({fields[0].Text})");
        string high = h.Editor.Kind.Text(h.V(0.5));
        Type(fields[2], high);
        check(Near(Shown(1), 0.5, 0.02) && fields[2].Text == high, $"High is typed as it is shown ({fields[2].Text}, {Shown(1):F2})");
        Type(fields[1], h.Editor.Kind.Text(h.V(1)));
        check(Shown(0) <= Shown(1) + 0.001, $"Low stops at High ({fields[1].Text})");
        Type(fields[1], h.Editor.Kind.Text(h.V(0.25)));
        Type(fields[2], h.Editor.Kind.Text(h.V(1)));

        // Leaving the section drops the preview; a press on the canvas too.
        panel.Pick(Nota.Application.ClipPanelSections.Points);
        pump();
        check(h.Editor.Preview is null && Untouched(), "leaving the section drops the preview");
        Open();
        ShiftDrag(h, mouse, 1, 3);
        check(h.Editor.Preview is null && h.Editor.HasRange && Where() == Loc.T("clip_envelope.into_range") && Untouched(), $"a press on the envelope drops it ({Where()})");

        // Into the selected time: the line outside stays.
        Press(Pickable((int)EnvelopeShape.Square));
        var preview = h.Editor.Preview!().Points();
        Shot(h.Window, $"116-{h.Name}-shape.png");
        Press(Insert());
        var now = h.Read();
        double At(AutomationPoint[] points, double beat) => AutomationRangeShift.ValueAt(points, beat);
        check(now.SequenceEqual(preview) && h.Editor.Preview is null && h.Editor.HasRange, "Insert puts in what the preview showed and keeps the time selected");
        check(new[] { 0, 0.5, 0.9, 3.1, 4 }.All(b => Near(At(now, b), At(start, b), 0.002)) && Near(h.Part((float)At(now, 1.2)), 1) && Near(h.Part((float)At(now, 1.7)), 0.25, 0.02),
            "the line outside the time stays");
        check(h.Engine.History.Undo() && h.Read().SequenceEqual(start) && !h.Engine.History.CanUndo, "and it is one undo step");
        reset();

        // Combine, into the selection.
        FrameMiddle(h, mouse);
        Open();
        check(Where() == Loc.T("clip_envelope.into_selection"), $"two selected points are a place for a shape ({Where()})");
        Press(Segment("clip_envelope.combine"));
        Press(Pickable((int)EnvelopeShape.Ramp));
        var shape = new EnvelopeShapeOptions(EnvelopeShape.Ramp, 2, 0.25, 1, false);
        var alone = EnvelopeShapes.Line(shape, new(1, 1.5), h.Editor.Bounds);
        double want = h.Editor.Kind.Min < 0 ? Math.Clamp(At([.. alone], 1.1) + At(start, 1.1), -1, 1) : At([.. alone], 1.1) * At(start, 1.1);
        Press(Insert());
        check(Near(At(h.Read(), 1.1), want, 0.02) && Near(At(h.Read(), 0.7), At(start, 0.7), 0.002) && h.Selected > 2,
            $"Combine lays it over the line ({At(h.Read(), 1.1):F3} of {want:F3})");
        reset();
        Press(Segment("clip_envelope.replace"));

        // The right-click menu opens the section, in a hidden panel too.
        panel.Pick(Nota.Application.ClipPanelSections.Points);
        ClipPanelPrefs.SetShown(h.Name == "velocity" ? ClipPanelKind.Midi : ClipPanelKind.Audio, false);
        pump();
        Pick(EnvelopeMenus.Commands(h.Editor).Items.OfType<MenuItem>().First(i => Equals(i.Header, Loc.T("clip_envelope.insert_shape"))));
        pump();
        check(panel.IsVisible && panel.Picked.Id == Nota.Application.ClipPanelSections.Shapes && h.Editor.Preview is not null, "Insert shape in the menu opens the section");
        Type(All<EnvelopeOptionField>()[1], h.Editor.Kind.Text(h.V(0.2)));
        Type(All<EnvelopeOptionField>()[2], h.Editor.Kind.Text(h.V(0.9)));
        panel.Pick(Nota.Application.ClipPanelSections.Points);
        reset();
    }

    private static void CleaningUp(Action<bool, string> check, Action pump, Host h, Action reset)
    {
        var mouse = new Mouse(h.Window, h.On, pump);
        var panel = h.Window.GetVisualDescendants().OfType<ClipSidePanel>().Single();
        void Open() { panel.Pick(Nota.Application.ClipPanelSections.CleanUp); pump(); }
        T[] All<T>() where T : Control => panel.Picked.Body.GetVisualDescendants().OfType<T>().ToArray();
        void Key(PhysicalKey key) { h.Window.KeyPressQwerty(key, 0); h.Window.KeyReleaseQwerty(key, 0); pump(); }
        string Count() => panel.Picked.Header!.GetVisualDescendants().OfType<TextBlock>().Last().Text!;
        void Type(int field, string text)
        {
            var on = All<EnvelopeOptionField>()[field];
            new Mouse(h.Window, on, pump).DoubleClick(new Point(on.Bounds.Width / 2, 10));
            h.Window.KeyTextInput(text);
            Key(PhysicalKey.Enter);
        }
        void Apply() { All<Button>().First(b => b.Content as string == Loc.T("clip_envelope.apply")).RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent)); pump(); }

        // Too few points.
        h.Write([new(1, h.V(0.5)), new(2, h.V(0.6))]);
        h.Editor.Reload();
        Open();
        check(!panel.Picked.Body.IsEffectivelyEnabled, "Clean up is off with two points");

        // A recorded ride with jitter.
        AutomationPoint[] ride = Enumerable.Range(0, 200).Select(i => new AutomationPoint(i * 0.02, h.V(0.5 + 0.3 * Math.Sin(i / 25.0) + (i % 2 == 0 ? 0.015 : -0.015)))).ToArray();
        void Dense() { h.Editor.ClearSelection(); h.Write(ride); h.Editor.Reload(); h.Engine.History.Clear(); pump(); }
        bool Untouched() => h.Read().SequenceEqual(ride) && !h.Engine.History.CanUndo;
        Dense();
        Open();
        check(panel.Picked.Body.IsEffectivelyEnabled && h.Editor.Preview is null && Count() == Loc.T("clip_envelope.the_envelope"), $"without an amount there is no preview ({Count()})");
        var cut = All<TextBlock>().Where(t => t.IsEffectivelyVisible && t.TextLayout.TextLines.Any(l => l.HasCollapsed || l.WidthIncludingTrailingWhitespace > t.Bounds.Width + 0.5)).Select(t => t.Text).ToArray();
        check(cut.Length == 0, $"every text of Clean up fits ({string.Join(", ", cut)})");

        var smooth = new Mouse(h.Window, All<EnvelopeOptionField>()[0], pump);
        smooth.Down(new Point(20, 10));
        smooth.Drag(new Point(20, -20));
        smooth.Drag(new Point(20, -60));
        smooth.Up(new Point(20, -60));
        check(h.Editor.Preview is not null && Count() == Loc.F("clip_envelope.from_to", 200, 200) && Untouched(), $"a drag of Smooth is previewed ({All<EnvelopeOptionField>()[0].Text}, {Count()})");
        Type(1, "10");
        int left = h.Editor.Preview!().Length;
        check(left < 40 && All<EnvelopeOptionField>()[1].Text == NotaNum.Pct(0.1) && Count() == Loc.F("clip_envelope.from_to", 200, left) && Untouched(), $"Simplify is typed, and the header counts ({Count()})");
        Shot(h.Window, $"116-{h.Name}-cleanup.png");
        Key(PhysicalKey.Escape);
        check(h.Editor.Preview is null && Untouched(), "Esc drops the preview of Clean up");
        Open();
        panel.Pick(Nota.Application.ClipPanelSections.Points);
        pump();
        bool dropped = h.Editor.Preview is null;
        Open();
        check(dropped && h.Editor.Preview is not null, "leaving the section drops it, and coming back shows it again");

        var then = h.Editor.Preview!().Points();
        Apply();
        check(h.Read().SequenceEqual(then) && then[0] == ride[0] && then[^1] == ride[^1] && h.Editor.Preview is null && All<EnvelopeOptionField>().All(f => f.Text == NotaNum.Pct(0)),
            $"Apply writes what was shown, keeps both ends and sets the amounts back ({h.Read().Length})");
        check(h.Engine.History.Undo() && h.Read().SequenceEqual(ride) && !h.Engine.History.CanUndo, "and is one undo step");

        // The selected points: left alone, or the only ones.
        Dense();
        ShiftDrag(h, mouse, 1, 3);
        Open();
        Type(1, "50");
        var picked = h.Editor.Items.Where(i => i.Selected).Select(i => i.Point).ToArray();
        Apply();
        check(picked.Length > 50 && picked.All(h.Read().Contains) && h.Read().Length < picked.Length + 30 && h.Editor.HasRange, $"selected points are left alone ({picked.Length} of {h.Read().Length})");
        Dense();
        ShiftDrag(h, mouse, 1, 3);
        Open();
        var leave = All<SwitchTrack>().Single();
        void Toggle() { var m = new Mouse(h.Window, leave, pump); m.Down(new Point(5, 5)); m.Up(new Point(5, 5)); }
        Toggle();
        string where = Count();
        Type(1, "50");
        Apply();
        var outside = ride.Where(p => p.Beat < 0.99 || p.Beat > 3.01).ToArray();
        check(where == Loc.T("clip_envelope.the_range") && outside.All(h.Read().Contains) && h.Read().Length < outside.Length + 20, $"with the switch off only the range is thinned ({where}, {h.Read().Length} of 200)");
        Toggle();

        // The menu opens it.
        Dense();
        panel.Pick(Nota.Application.ClipPanelSections.Points);
        Pick(EnvelopeMenus.Commands(h.Editor).Items.OfType<MenuItem>().First(i => Equals(i.Header, Loc.T("clip_envelope.clean_up_menu"))));
        pump();
        check(panel.Picked.Id == Nota.Application.ClipPanelSections.CleanUp, "Clean up in the menu opens the section");
        panel.Pick(Nota.Application.ClipPanelSections.Points);
        reset();
    }

    private static void ShiftDrag(Host h, Mouse mouse, double from, double to)
    {
        mouse.Down(h.P(from, 0.9), RawInputModifiers.Shift);
        mouse.Drag(h.P((from + to) / 2, 0.8), RawInputModifiers.Shift);
        mouse.Drag(h.P(to, 0.85), RawInputModifiers.Shift);
        mouse.Up(h.P(to, 0.85), RawInputModifiers.Shift);
    }

    private static void Copying(Action<bool, string> check, Action pump, Host h, AutomationPoint[] start, Action reset)
    {
        var mouse = new Mouse(h.Window, h.On, pump);
        int passed = 0;
        void Past(object? s, KeyEventArgs e) { if (!e.Handled) passed++; }
        h.Window.KeyDown += Past;
        var command = OperatingSystem.IsMacOS() ? RawInputModifiers.Meta : RawInputModifiers.Control;
        void Key(PhysicalKey key) { h.Window.KeyPressQwerty(key, command); h.Window.KeyReleaseQwerty(key, command); pump(); }
        void Menu(string key, double at) { Pick(EnvelopeMenus.Commands(h.Editor, at).Items.OfType<MenuItem>().Single(i => (string?)i.Header == Loc.T(key))); pump(); }
        double At(double beat) => h.Part((float)AutomationRangeShift.ValueAt(h.Read(), beat, h.Editor.Kind.Default));
        double Was(double beat) => h.Part((float)AutomationRangeShift.ValueAt(start, beat));
        bool Outside(double from, double to) => Enumerable.Range(0, 400).Select(i => i * 0.01).Where(b => b < from - 0.002 || b > to + 0.002).All(b => Near(At(b), Was(b), 0.001));
        bool OneStep() => h.Engine.History.Undo() && h.Read().SequenceEqual(start) && !h.Engine.History.CanUndo;
        AutomationPoint[] Chosen() => Ui.Prop<EnvelopeItem[]>(h.Editor, "_items").Where(i => i.Selected).Select(i => i.Point).ToArray();
        // The two middle points, their shape kept, from this beat on.
        bool Middle(double at) => Chosen() is [var a, var b] && Near(a.Beat, at, 1e-6) && Near(b.Beat, at + 0.5, 1e-6)
            && Near(a.Value, start[1].Value, 1e-5) && Near(b.Value, start[2].Value, 1e-5) && a.Curve == 0.4f;
        string Pasted(int n, params string[] more) => string.Join(" · ", [Loc.Plural("clip_envelope.pasted", n), .. more]);
        double step = h.Editor.GridStep(), end = Frame(h.On).ClipBeats;

        // What the envelope before this one left: another clip, another kind.
        if (EnvelopeClipboard.Current is { } earlier)
        {
            Menu("common.paste", 3);
            check(h.Status.Info == Pasted(earlier.Points.Count, Loc.F("clip_envelope.converted", earlier.Kind)) && Near(At(3), 0.7) && Near(At(3.5), 0.4) && Outside(3, 3.5) && OneStep(),
                $"points of another clip's envelope keep their height ({h.Status.Info})");
            reset();
        }

        FrameMiddle(h, mouse);
        Key(PhysicalKey.C);
        check(h.Status.Info == Loc.Plural("clip_envelope.copied", 2) && h.Read().SequenceEqual(start) && !h.Engine.History.CanUndo && h.Selected == 2, $"Copy says so and edits nothing ({h.Status.Info})");
        h.Editor.ClearSelection();
        check(h.Status.Info != Loc.Plural("clip_envelope.copied", 2), "the message goes with the next action");
        h.Playhead(3);
        Key(PhysicalKey.V);
        Shot(h.Window, $"116-{h.Name}-paste.png");
        check(Middle(3) && h.Status.Info == Pasted(2) && Outside(3, 3.5) && OneStep(), $"Paste goes to the playhead, the line outside stays ({h.Status.Info})");
        reset();
        h.Playhead(100);
        Key(PhysicalKey.V);
        check(Middle(0) && h.Status.Info == Pasted(2, Loc.F("clip_envelope.replaced", 1)) && OneStep(), $"with the playhead outside to the clip's start, replacing what it covers ({h.Status.Info})");
        reset();
        Menu("clip_envelope.paste_between", 1.25);
        check(h.Read().Length == 6 && Middle(1.25) && start.All(h.Read().Contains) && h.Status.Info == Pasted(2) && OneStep(), $"Paste between points keeps both ({h.Read().Length})");
        reset();
        ShiftDrag(h, mouse, 2, 3);
        Menu("common.paste", 0.25);
        check(Middle(2) && !h.Editor.HasRange && OneStep(), "a selected time is where a paste starts");
        reset();
        Menu("common.paste", end - 0.25);
        check(h.Status.Info == Pasted(1, Loc.F("clip_envelope.left_out", 1)) && Near(h.Read()[^1].Beat, end, 1e-6) && Near(At(end), Was(1.25)) && Outside(end - 0.25, end) && OneStep(),
            $"past the clip's end the line stops where it would be ({h.Status.Info})");
        reset();

        FrameMiddle(h, mouse);
        Key(PhysicalKey.D);
        check(Middle(1.5 + step) && Outside(1.5 + step, 2 + step) && OneStep(), "Duplicate lands one grid step after the points");
        reset();
        ShiftDrag(h, mouse, 1, 1.5);
        Key(PhysicalKey.D);
        Key(PhysicalKey.D);
        Shot(h.Window, $"116-{h.Name}-duplicate.png");
        check(h.Editor.Range is { } r && Near(r.Start, 2, 1e-6) && Near(r.End, 2.5, 1e-6) && Near(At(1.75), Was(1.25)) && Near(At(2.25), Was(1.25)) && Outside(1.5, 2.5),
            $"a selected time repeats right after itself, again and again ({h.Editor.Range})");
        check(h.Engine.History.Undo() && OneStep(), "each one undo step");
        reset();
        ShiftDrag(h, mouse, end - 0.5, end);
        Key(PhysicalKey.D);
        check(h.Status.Info == Loc.T("clip_envelope.no_room") && h.Read().SequenceEqual(start) && !h.Engine.History.CanUndo, $"without room nothing changes, and it says why ({h.Status.Info})");
        reset();

        ShiftDrag(h, mouse, 1.25, 2);
        Key(PhysicalKey.X);
        double rest = h.Part((float)h.Editor.Kind.Default);
        check(Near(At(1.3), rest, 0.001) && Near(At(1.9), rest, 0.001) && Outside(1.25, 2) && EnvelopeClipboard.Current is { IsRange: true, Points.Count: 3 }, "Cut on a time puts it back to the default");
        h.Playhead(3);
        h.Editor.ClearSelection();
        Key(PhysicalKey.V);
        check(Near(At(3.25), Was(1.5)) && Near(At(3.74), Was(1.99)) && h.Editor.HasRange, "and its line, edges included, can be pasted");
        check(h.Engine.History.Undo() && OneStep(), "each one undo step");
        reset();
        FrameMiddle(h, mouse);
        Key(PhysicalKey.X);
        check(h.Read().SequenceEqual([start[0], start[3]]) && h.Status.Info == Loc.Plural("clip_envelope.cut", 2) && OneStep(), $"Cut takes the points ({h.Status.Info})");
        reset();
        var kept = EnvelopeClipboard.Current;
        Key(PhysicalKey.C);
        check(ReferenceEquals(kept, EnvelopeClipboard.Current) && passed == 0, $"with nothing selected the copy stays; no key goes past the envelope ({passed})");
        h.Window.KeyDown -= Past;
        h.Playhead(100);
        reset();
    }

    // A stretch of time between 1.75 and 2.25, on the slope from 1.5 to 2.5: no point of its own.
    private static void Range(Action<bool, string> check, Action pump, Host h, AutomationPoint[] start, Action reset)
    {
        var mouse = new Mouse(h.Window, h.On, pump);
        void PickTime(double from, double to) => ShiftDrag(h, mouse, from, to);
        double At(double beat) => h.Part((float)AutomationRangeShift.ValueAt(h.Read(), beat, h.Editor.Kind.Default));
        double Was(double beat) => h.Part((float)AutomationRangeShift.ValueAt(start, beat));
        bool Outside(double from, double to) => Enumerable.Range(0, 400).Select(i => i * 0.01).Where(b => b < from - 0.002 || b > to + 0.002).All(b => Near(At(b), Was(b), 0.001));
        bool OneStep() => h.Engine.History.Undo() && h.Read().SequenceEqual(start) && !h.Engine.History.CanUndo;
        string says = Loc.F("clip_envelope.range", h.Editor.Position(1.75), h.Editor.Position(2.25));

        // The cursor shows what a press would take: a point inside the range goes up and down with it.
        mouse.Over(h.P(1, 0.7));
        string free = $"{h.On.Cursor}";
        PickTime(0.75, 1.25);
        mouse.Over(h.P(1, 0.7));
        string held = $"{h.On.Cursor}";
        check(free == nameof(StandardCursorType.SizeAll) && held == nameof(StandardCursorType.SizeNorthSouth), $"a point in the selected time shows the range's cursor ({free} -> {held})");
        reset();

        PickTime(1.75, 2.25);
        check(h.Editor.HasRange && h.Selected == 0 && h.Status.Info == says && h.Read().SequenceEqual(start) && !h.Engine.History.CanUndo, $"Shift-drag selects time and edits nothing ({h.Status.Info})");
        check(h.Status.Hint == MenuKit.Keys(Loc.T("clip_tools.envelope_range_hint")), "the hint tells what a range does");
        Shot(h.Window, $"116-{h.Name}-range.png");
        mouse.Down(h.P(2, 0.3));
        mouse.Drag(h.P(2.1, 0.2));
        mouse.Drag(h.P(2.2, 0.1));
        var live = h.Read();
        Shot(h.Window, $"116-{h.Name}-range-move.png");
        mouse.Up(h.P(2.2, 0.1));
        check(h.Read().SequenceEqual(live) && live.Length == 8 && Near(At(2), Was(2) - 0.2) && Near(At(1.76), Was(1.76) - 0.2) && Outside(1.75, 2.25),
            $"a drag inside moves that part, the line outside stays ({live.Length}, {At(2):F3} of {Was(2):F3})");
        mouse.Down(h.P(2, 0.3));
        mouse.Drag(h.P(2, 0.35));
        mouse.Drag(h.P(2, 0.4));
        mouse.Up(h.P(2, 0.4));
        check(h.Read().Length == 8 && Near(At(2), Was(2) - 0.1) && h.Editor.HasRange && Outside(1.75, 2.25), $"moving it again adds no points ({h.Read().Length})");
        check(h.Engine.History.Undo() && OneStep(), "each move is one undo step");
        reset();

        PickTime(1.75, 2.25);
        mouse.Down(h.P(2, 0.3));
        mouse.Drag(h.P(2, 0.5));
        mouse.Drag(h.P(2, 0.3));
        mouse.Up(h.P(2, 0.3));
        check(h.Read().SequenceEqual(start) && !h.Engine.History.CanUndo, "a drag that comes back leaves no points and no undo step");
        mouse.Down(h.P(2, 0.3));
        mouse.Drag(h.P(2, 0.3) + new Point(0, 3000));
        bool limit = Ui.Prop<string>(h.Editor, "_says").EndsWith(Loc.T("clip_envelope.at_the_limit"));
        bool cancelled = h.Editor.Cancel();
        mouse.Up(h.P(2, 0.3));
        check(limit && cancelled && h.Editor.HasRange && h.Read().SequenceEqual(start) && !h.Engine.History.CanUndo, "it stops at the limit, Esc puts it back");

        // From the keyboard and the panel.
        h.Editor.Nudge(1, 0);
        check(h.Read().SequenceEqual(start) && !h.Engine.History.CanUndo, "an arrow to the side does not move a range");
        h.Editor.Nudge(0, 1);
        check(Near(At(2), Was(2) + 0.02, 0.002) && Outside(1.75, 2.25) && OneStep(), "an arrow up moves its values");
        h.Editor.Reload();
        var fields = h.Window.GetVisualDescendants().OfType<EnvelopeAmountField>().ToArray();
        check(!fields[0].IsEffectivelyEnabled && fields[1].IsEffectivelyEnabled && fields[2].IsEffectivelyEnabled, "Time is off for a range, Tilt and Values are on");
        h.Editor.BeginAmount();
        h.Editor.SetAmount(EnvelopeAmount.Tilt, 0.2);
        h.Editor.EndAmount();
        check(Near(At(2.249), Was(2.249) + 0.1) && Near(At(1.751), Was(1.751) - 0.1) && Outside(1.75, 2.25) && OneStep(), "Tilt leaves the line outside");
        h.Editor.Reload();
        h.Editor.FlipValues();
        check(!h.Read().SequenceEqual(start) && Outside(1.75, 2.25) && OneStep(), "so does Flip values");
        reset();

        // With a point inside: the menu, Reset range and Delete.
        double rest = h.Part((float)h.Editor.Kind.Default);
        PickTime(1.25, 2);
        check(h.Selected == 1, $"the points in it are selected ({h.Selected})");
        mouse.Click(h.P(1.5, 0.4), MouseButton.Right);
        Shot(h.Window, $"116-{h.Name}-range-menu.png");
        check(h.Read().SequenceEqual(start) && h.Editor.HasRange, "a right-click on its point opens the menu");
        var menu = EnvelopeMenus.Commands(h.Editor).Items.OfType<MenuItem>().ToList();
        Pick(menu.Single(i => (string?)i.Header == Loc.T("clip_envelope.reset_range")));
        mouse.Click(h.P(3.5, 0.1));   // closes the menu when it is still open
        check(Near(At(1.3), rest, 0.001) && Near(At(1.9), rest, 0.001) && Outside(1.25, 2), $"Reset range holds the default inside only ({At(1.6):F2})");
        check(OneStep(), "and is one undo step");
        reset();
        PickTime(1.25, 2);
        h.Editor.DeleteSelected();
        check(h.Read().Length == 5 && Near(At(1.6), (Was(1.25) + (Was(2) - Was(1.25)) * 0.35 / 0.75)) && Outside(1.25, 2) && OneStep(), "Delete takes its points and leaves the line outside");
        h.Editor.Reload();

        // An anchor set by hand can be dragged inside the range too.
        PickTime(1.25, 2);
        (h.Editor.Options.Time, h.Editor.Options.Set) = (TimeAnchor.Set, 1.625);
        mouse.Down(h.P(1.625, 0.95));
        mouse.Drag(h.P(1.7, 0.9));
        mouse.Drag(h.P(1.875, 0.9));
        mouse.Up(h.P(1.875, 0.9));
        check(Near(h.Editor.Options.Set, 1.875, 1e-6) && h.Editor.HasRange && h.Read().SequenceEqual(start), $"the anchor is dragged, not the range ({h.Editor.Options.Set:F3})");
        h.Editor.Options.Time = TimeAnchor.Centre;
        reset();

        // What ends a range.
        PickTime(1.25, 2);
        mouse.Click(h.P(1.6, 0.9));
        check(!h.Editor.HasRange && h.Selected == 0 && h.Read().SequenceEqual(start), "a click inside drops the range and adds nothing");
        PickTime(1.25, 2);
        mouse.Click(h.P(3.2, 0.2));
        check(!h.Editor.HasRange && h.Read().SequenceEqual(start), "so does a click outside");
        PickTime(1.25, 2);
        mouse.Down(h.P(0.75, 0.85));
        mouse.Drag(h.P(1.2, 0.6));
        bool framing = !h.Editor.HasRange;
        h.Editor.Cancel();
        mouse.Up(h.P(1.2, 0.6));
        check(framing && h.Editor.HasRange && h.Selected == 1, "a frame replaces it, Esc brings it back");
        h.Editor.SelectAll();
        check(!h.Editor.HasRange && h.Selected == 4, "Select all replaces it");
        reset();
    }

    private static void Pick(MenuItem item) => item.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));

    private static void Resetting(Action<bool, string> check, Action pump, Host h, AutomationPoint[] start, AutomationPoint[] beside)
    {
        h.Engine.History.Clear();
        var (mine, other) = (h.Editor.Kind, h.Editor.Source!.Kinds.First(k => k != h.Editor.Kind));
        h.Editor.Reset([mine]);
        pump();
        Shot(h.Window, $"116-{h.Name}-empty.png");
        check(h.Read().Length == 0 && h.Other().SequenceEqual(beside) && h.Editor.IsEmpty, "a reset takes this envelope's points and leaves the other");
        check(!h.Editor.Source.HasPoints(mine) && h.Editor.Source.HasPoints(other), "an empty envelope has nothing to reset");
        check(h.Engine.History.Undo() && h.Read().SequenceEqual(start) && !h.Engine.History.CanUndo, "the reset is one undo step");
        h.Editor.Reload();
        h.Editor.Reset(h.Editor.Source.Kinds);
        bool both = h.Read().Length == 0 && h.Other().Length == 0;
        check(both && h.Engine.History.Undo() && h.Read().SequenceEqual(start) && h.Other().SequenceEqual(beside) && !h.Engine.History.CanUndo, "Reset all takes both, in one undo step");
        h.Editor.Reload();

        // The button beside the picker.
        var label = h.Window.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == Loc.T("audio_clip_editor.reset") && t.IsEffectivelyVisible);
        new Mouse(h.Window, label, pump).Click(new Point(4, 4));
        Shot(h.Window, $"116-{h.Name}-reset-menu.png");
        h.Window.KeyPressQwerty(PhysicalKey.Escape, 0);
        pump();
        check(h.Read().SequenceEqual(start), "opening the Reset menu changes nothing");
    }
}
