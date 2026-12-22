// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// A Session slot's length and its open clip editor (#315), run in the main window by
// --detail-selection: the ruler shows a loop shorter than a beat where it ends, follows the slot
// menu's Double / Halve length, and a drag past either limit stops at it.

using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Nota.App;
using Nota.Application.Editing;
using Nota.Application.Localization;
using Nota.Engine;

internal static class SessionClipLengthChecks
{
    private const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;

    /// <summary>Runs on the MIDI slot whose editor is open in <paramref name="window"/>.</summary>
    internal static void Run(Action<bool, string> check, MainWindow window, SessionView view, Nota.Engine.Engine engine, Track track, int scene)
    {
        T Field<T>(string name) => (T)typeof(MainWindow).GetField(name, Any)!.GetValue(window)!;
        PianoRollView Roll() => Field<PianoRollView>("_editorRoll");
        double Slot() => engine.Session.GetSlotLength(track, scene);
        void Menu(string key) => SessionClipLengthControls.MenuItems(engine.Session, track, scene, instrument: true,
                () => typeof(SessionView).GetMethod("SlotLengthSet", Any)!.Invoke(view, [track.Id, scene]))
            .OfType<MenuItem>().Single(i => Equals(i.Header, Loc.T(key))).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));

        double original = Slot();
        Menu("session.grid.double_length");
        check(Slot() == original * 2 && Roll().ActiveLengthBeats == original * 2,
            $"Double length moves the open editor's end with the slot ({original} → {Slot()}, editor {Roll().ActiveLengthBeats})");

        engine.Session.SetSlotLength(track, scene, 1);
        Menu("session.grid.halve_length");
        check(Slot() == 0.5 && Roll().ActiveLengthBeats == 0.5 && Roll().LengthBeats == 1,
            $"A half-beat loop ends at half a beat on the ruler, with a beat in view (editor {Roll().ActiveLengthBeats}, span {Roll().LengthBeats})");

        Drag(-3);
        check(Slot() == SessionClipLength.MinBeats && Roll().ActiveLengthBeats == SessionClipLength.MinBeats,
            $"Alt-dragging the end left of the clip's start stops at a quarter beat ({Slot()})");
        engine.Session.SetSlotLength(track, scene, original);
        typeof(MainWindow).GetMethod("ReloadEditorNotes", Any)!.Invoke(window, [false, false, false, false]);

        // Alt-drags the clip's end on the ruler by this many beats.
        void Drag(double beats)
        {
            Dispatcher.UIThread.RunJobs();
            var roll = Roll();
            var ruler = (Control)typeof(PianoRollView).GetField("_ruler", Any)!.GetValue(roll)!;
            double X(double beat) => (double)typeof(PianoRollView).GetMethod("BeatToX", Any)!.Invoke(roll, [beat])!;
            Point At(double beat) => ruler.TranslatePoint(new Point(X(beat), 3), window)!.Value;
            double end = roll.ActiveLengthBeats;
            var to = At(end + beats);
            window.MouseMove(At(end));
            window.MouseDown(At(end), MouseButton.Left, RawInputModifiers.Alt);
            window.MouseMove(to, RawInputModifiers.Alt | RawInputModifiers.LeftMouseButton);
            window.MouseUp(to, MouseButton.Left, RawInputModifiers.Alt);
            Dispatcher.UIThread.RunJobs();
        }
    }
}
