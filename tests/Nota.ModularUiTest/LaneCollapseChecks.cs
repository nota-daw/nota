// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// Piano-roll lane area collapse (--piano-roll-lanes, #1231 4): the real PianoRollView in a
// window — the divider folds the lanes once pulled well past their floor, the collapsed handle
// opens them again by a click or a lift, and the choice is saved with the settings.

using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Microsoft.Extensions.DependencyInjection;
using Nota.App;
using Nota.Application;
using Nota.Application.Editing;
using Nota.Engine;

internal static class LaneCollapseChecks
{
    private const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
    private static T Prop<T>(object obj, string name) => (T)(obj.GetType().GetProperty(name, Any)?.GetValue(obj) ?? obj.GetType().GetField(name, Any)!.GetValue(obj))!;

    /// <summary>Runs the cases and returns how many checks ran.</summary>
    internal static int Run(Action<bool, string> check, Action pump)
    {
        int ran = 0;
        void Check(bool ok, string label) { ran++; check(ok, label); }

        var settings = App.Services.GetRequiredService<ISettingsService>();
        bool savedCollapsed = settings.Current.PianoRollLanesCollapsed;
        var savedHeights = new Dictionary<string, double>(settings.Current.PianoRollLaneHeights);
        try
        {
            settings.Current.PianoRollLanesCollapsed = false;
            settings.Current.PianoRollLaneHeights = new();

            using var engine = new Engine();
            engine.Audio.Stop();
            var track = engine.Tracks.AddInstrument();
            int clip = track.Clips.AddMidi(0, 4);
            track.Clips.SetNotes(clip, [new MidiNote(60, 0, 1, 0.8f)]);
            var roll = new PianoRollView { LaneSettings = settings };
            var set = ClipSet.Single(track.Id, clip, 0, 4);
            roll.SetClips(set, [new ClipNotes(track.Id, clip, track.Clips.GetNotes(clip))], _ => Avalonia.Media.Brushes.SteelBlue);
            var host = new Window { Width = 900, Height = 600, Content = roll };
            host.Show();
            pump();

            var laneRow = Prop<Control>(roll, "_laneRow");
            var controllers = Prop<Control>(roll, "_controllerScroll");
            var divider = Prop<Border>(roll, "_laneDivider");
            var body = Prop<Control>(roll, "_bodyScroll");
            double laneHeight = laneRow.Height, bodyHeight = body.Bounds.Height;

            Check(!roll.LanesCollapsed && laneRow.IsVisible && divider.Bounds.Height == 6 && laneHeight >= 92,
                $"lanes fixture: the lane area opens at its floor, the divider is a 6 px grip (collapsed {roll.LanesCollapsed}, height {laneHeight}, divider {divider.Bounds.Height})");

            // Pull the divider down past the floor: the lanes fold into the handle.
            Point Grip(double y) => divider.TranslatePoint(new Point(120, y), host)!.Value;
            var grip = Grip(3);
            host.MouseDown(grip, MouseButton.Left, RawInputModifiers.None);
            pump();
            host.MouseMove(grip + new Vector(0, 60), RawInputModifiers.LeftMouseButton);
            pump();
            Check(roll.LanesCollapsed && !laneRow.IsVisible && !controllers.IsVisible && divider.Bounds.Height == 12,
                $"dragging the divider well past its floor folds the lanes into a 12 px handle (collapsed {roll.LanesCollapsed}, lane {laneRow.IsVisible}, divider {divider.Bounds.Height})");
            Check(roll.LanesCollapsed && !settings.Current.PianoRollLanesCollapsed,
                "the fold holds in the drag until the pointer is released");
            host.MouseUp(grip + new Vector(0, 60), MouseButton.Left);
            pump();
            Check(roll.LanesCollapsed && settings.Current.PianoRollLanesCollapsed && body.Bounds.Height > bodyHeight,
                $"released folded, the choice is saved and the notes take the lane's room (body {bodyHeight} -> {body.Bounds.Height})");

            // A click on the collapsed handle opens the lanes again at the height they had.
            var handle = Grip(6);
            host.MouseDown(handle, MouseButton.Left, RawInputModifiers.None);
            pump();
            host.MouseUp(handle, MouseButton.Left);
            pump();
            Check(!roll.LanesCollapsed && laneRow.IsVisible && controllers.IsVisible && divider.Bounds.Height == 6 && Math.Abs(laneRow.Height - laneHeight) < 0.01,
                $"a click on the collapsed handle opens the lanes at their last height ({laneRow.Height} vs {laneHeight})");
            Check(!settings.Current.PianoRollLanesCollapsed, "opening the lanes is saved too");

            // Fold again from the header toggle's path, then lift the handle to reopen.
            roll.SetLanesCollapsed(true);
            pump();
            Check(roll.LanesCollapsed && divider.Child is Glyph && !laneRow.IsVisible,
                "the toggle folds the lanes and the handle shows its chevron");
            handle = Grip(6);
            host.MouseDown(handle, MouseButton.Left, RawInputModifiers.None);
            pump();
            host.MouseMove(handle + new Vector(0, -40), RawInputModifiers.LeftMouseButton);
            pump();
            Check(!roll.LanesCollapsed && laneRow.Height >= 92 && laneRow.IsVisible,
                $"lifting the handle opens the lanes and resizes them from there (height {laneRow.Height})");
            host.MouseUp(handle + new Vector(0, -40), MouseButton.Left);
            pump();
            Check(!settings.Current.PianoRollLanesCollapsed && divider.Child is null,
                "reopening by a lift is saved and the handle is a plain grip again");

            // Dragging the divider a little past the floor but not well past it only resizes.
            grip = Grip(3);
            host.MouseDown(grip, MouseButton.Left, RawInputModifiers.None);
            pump();
            host.MouseMove(grip + new Vector(0, 10), RawInputModifiers.LeftMouseButton);
            pump();
            host.MouseUp(grip + new Vector(0, 10), MouseButton.Left);
            pump();
            Check(!roll.LanesCollapsed && Math.Abs(laneRow.Height - 92) < 0.01,
                $"a small pull stops at the smallest usable lane height instead of folding ({laneRow.Height})");

            // A click with a few pixels of hand shake on the folded handle still opens the lanes.
            roll.SetLanesCollapsed(true);
            pump();
            handle = Grip(6);
            host.MouseDown(handle, MouseButton.Left, RawInputModifiers.None);
            pump();
            host.MouseMove(handle + new Vector(0, -3), RawInputModifiers.LeftMouseButton);
            pump();
            host.MouseUp(handle + new Vector(0, -3), MouseButton.Left);
            pump();
            Check(!roll.LanesCollapsed && laneRow.IsVisible,
                "a click on the folded handle still opens the lanes with a few pixels of movement");

            // macOS raises pointer capture loss around a normal button-up, before the release
            // reaches the control: the pending click must survive it and still open the lanes.
            roll.SetLanesCollapsed(true);
            pump();
            handle = Grip(6);
            IPointer? held = null;
            bool lostBeforeRelease = false;
            void Grab(object? _, PointerEventArgs e) => held = e.Pointer;
            void Lost(object? _, PointerCaptureLostEventArgs e) => lostBeforeRelease = true;
            divider.AddHandler(InputElement.PointerPressedEvent, Grab, RoutingStrategies.Bubble, handledEventsToo: true);
            divider.AddHandler(InputElement.PointerCaptureLostEvent, Lost);
            host.MouseDown(handle, MouseButton.Left, RawInputModifiers.None);
            pump();
            // Capture loss and the release land in the same input turn, loss first (macOS).
            held?.Capture(null);
            divider.RaiseEvent(new PointerReleasedEventArgs(divider, held!, host, handle, 0,
                new PointerPointProperties(), KeyModifiers.None, MouseButton.Left));
            pump();
            divider.RemoveHandler(InputElement.PointerPressedEvent, Grab);
            divider.RemoveHandler(InputElement.PointerCaptureLostEvent, Lost);
            Check(held is not null && lostBeforeRelease && !roll.LanesCollapsed && laneRow.IsVisible,
                $"a click on the folded handle opens the lanes when pointer capture is lost before the release (lost first {lostBeforeRelease}, collapsed {roll.LanesCollapsed})");

            // A capture loss with no release in the same turn (alt-tab, another control takes
            // the pointer) still ends the gesture — and a late release does not open the lanes.
            roll.SetLanesCollapsed(true);
            pump();
            handle = Grip(6);
            held = null;
            divider.AddHandler(InputElement.PointerPressedEvent, Grab, RoutingStrategies.Bubble, handledEventsToo: true);
            host.MouseDown(handle, MouseButton.Left, RawInputModifiers.None);
            pump();
            held?.Capture(null);
            pump();
            divider.RemoveHandler(InputElement.PointerPressedEvent, Grab);
            bool foldedAfterLoss = roll.LanesCollapsed;
            host.MouseUp(handle, MouseButton.Left);
            pump();
            Check(held is not null && foldedAfterLoss && roll.LanesCollapsed,
                "a capture loss that outlives the input turn ends the pending click, and the late release does nothing");

            roll.SetLanesCollapsed(false);
            pump();

            // Folding a tall lane through several pointer moves keeps the height it had before the drag.
            grip = Grip(3);
            host.MouseDown(grip, MouseButton.Left, RawInputModifiers.None);
            pump();
            host.MouseMove(grip + new Vector(0, -108), RawInputModifiers.LeftMouseButton);
            pump();
            host.MouseUp(grip + new Vector(0, -108), MouseButton.Left);
            pump();
            double tall = laneRow.Height;
            Check(Math.Abs(tall - 200) < 0.01, $"the lane resizes taller before the fold ({tall})");
            grip = Grip(3);
            host.MouseDown(grip, MouseButton.Left, RawInputModifiers.None);
            pump();
            host.MouseMove(grip + new Vector(0, 40), RawInputModifiers.LeftMouseButton);
            pump();
            host.MouseMove(grip + new Vector(0, 90), RawInputModifiers.LeftMouseButton);
            pump();
            host.MouseMove(grip + new Vector(0, 140), RawInputModifiers.LeftMouseButton);
            pump();
            host.MouseUp(grip + new Vector(0, 140), MouseButton.Left);
            pump();
            Check(roll.LanesCollapsed, "a tall lane folded through several pointer moves stays folded");
            handle = Grip(6);
            host.MouseDown(handle, MouseButton.Left, RawInputModifiers.None);
            pump();
            host.MouseUp(handle, MouseButton.Left);
            pump();
            Check(!roll.LanesCollapsed && Math.Abs(laneRow.Height - tall) < 0.01,
                $"reopened after folding a tall lane, it keeps the height it had ({laneRow.Height} vs {tall})");

            // A roll opened while the settings say folded starts folded.
            roll.SetLanesCollapsed(true);
            var second = new PianoRollView { LaneSettings = settings };
            second.SetClips(set, [new ClipNotes(track.Id, clip, track.Clips.GetNotes(clip))], _ => Avalonia.Media.Brushes.SteelBlue);
            host.Content = second;
            pump();
            Check(second.LanesCollapsed && !Prop<Control>(second, "_laneRow").IsVisible && Prop<Control>(second, "_laneDivider").Bounds.Height == 12,
                "an editor opened with the folded setting starts folded");

            host.Close();
        }
        finally
        {
            settings.Current.PianoRollLanesCollapsed = savedCollapsed;
            settings.Current.PianoRollLaneHeights = savedHeights;
            settings.Save();
        }
        return ran;
    }
}
