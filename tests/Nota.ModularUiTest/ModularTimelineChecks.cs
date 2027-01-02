// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Nota.App;
using Nota.Engine;
using EngineTarget = Nota.Engine.AutomationTarget;

// The selected track's timeline under Modular's graph, and lanes on CV nodes (specs/164).
internal static class ModularTimelineChecks
{
    private const double LaneH = 54;

    internal static void Run(Action<bool, string> check, Action pump, string? shots)
    {
        using var engine = new Engine();
        engine.Audio.Stop();
        var track = engine.Tracks.AddInstrument();
        var other = engine.Tracks.AddAudio();
        track.Clips.SetNotes(track.Clips.AddMidi(0, 16), [new(48, 0, 1, 0.8f), new(51, 2, 1, 0.8f), new(55, 4, 2, 0.8f)]);
        int lfo = track.Modulation.AddId(ModulatorKind.Lfo), macro = track.Modulation.AddId(ModulatorKind.Macro);
        int effect = track.Devices.AddAudioEffectIndex(2);
        AutomationPoint[] start = [new(0, 1), new(4, 8), new(8, 3)];
        int Lane(int node, int field) => new AutomationAddress(track.Id, EngineTarget.ModulatorParameter, node, field, "").FindLane(track.Automation);
        track.Automation.SetPoints(track.Automation.Add(EngineTarget.ModulatorParameter, lfo, ModulatorFields.RateHz), start);

        var arrangement = new ArrangementView(engine);
        var timeline = arrangement.CreateModularTimeline();
        var modular = new ModularView(engine.Tracks, engine.Audio, engine.Midi, engine.Mixer, engine.Transport, engine.History, servicePluginLoads: () => _ = engine.ServicePluginLoads());
        (bool Shown, double Height) saved = (true, 0);
        modular.Lanes.Attach(timeline, true, 0, (shown, height) => saved = (shown, height));
        var hidden = new Window { Width = 900, Height = 500, Content = arrangement };
        var window = new Window { Width = 1240, Height = 820, Content = modular };
        hidden.Show();
        window.Show();
        var navigated = new List<AutomationAddress>();
        var menu = new AutomationContextMenu(engine.Tracks, new Host(a => navigated.Add(a), () => arrangement.Refresh()), engine.Mixer) { ShowNearby = modular.Lanes.ShowAutomation };
        arrangement.AutomationMenu = menu;
        modular.Lanes.AutomationItems = menu.Items;
        menu.ExtendMenu = modular.Lanes.AddModulateItems;
        menu.Attach(window);
        arrangement.Refresh();
        modular.Show(track.Id);
        pump();
        void Shot(string name) { pump(); if (shots is not null) window.CaptureRenderedFrame()?.Save(Path.Combine(shots, name + ".png")); }

        var rows = timeline.Shown;
        check(timeline.IsVisible && rows.Count == 1 && rows[0].AutoAddress.Target == EngineTarget.ModulatorParameter && rows[0].AutoPoints.Count == 3,
            $"the timeline shows the track's automated parameters ({rows.Count} lanes)");
        check(arrangement.AutoRange(rows[0]) == (0.01f, 20f), "a CV lane spans its control's range");

        // Editing: the Arrangement's gestures, on the timeline's own axis.
        var plot = timeline.Plot;
        var mouse = new EnvelopeEditingChecks.Mouse(window, plot, pump);
        var axis = EnvelopeEditingChecks.Prop<object>(timeline, "_axis");
        double X(double beat) => (double)EnvelopeEditingChecks.Invoke(axis, "BeatToX", beat)!;
        Point P(int row, double beat, double norm) => new(X(beat), (row + 1) * LaneH - 8 - norm * (LaneH - 16));
        AutomationPoint[] Points(int node, int field) => Lane(node, field) is var l and >= 0 ? track.Automation.GetPoints(l) : [];
        engine.History.Clear();
        double Norm(float v) => (v - 0.01) / 19.99;
        mouse.Down(P(0, 4, Norm(8)));
        mouse.Drag(P(0, 6, 0.9));
        Shot("drag");
        mouse.Up(P(0, 6, 0.9));
        var moved = Points(lfo, ModulatorFields.RateHz);
        check(moved.Length == 3 && Math.Abs(moved[1].Beat - 6) < 1e-6 && moved[1].Value > 15 && moved[0] == start[0], $"a point drags on a CV lane ({string.Join(", ", moved)})");
        check(engine.History.Undo() && Points(lfo, ModulatorFields.RateHz).SequenceEqual(start) && !engine.History.CanUndo, "the drag is one undo step");
        arrangement.Refresh(); pump();
        mouse.DoubleClick(P(0, 12, 0.5));
        check(Points(lfo, ModulatorFields.RateHz).Length == 4, "a double-click adds a point");

        // The same lane in the Arrangement follows, both ways.
        arrangement.AutoShown.Set(track.Id, true);
        arrangement.Refresh();
        arrangement.SetAutoTarget(arrangement.AutomationRow(track.Id)!, EngineTarget.ModulatorParameter, lfo, ModulatorFields.RateHz);
        pump();
        mouse.Click(P(0, 12, 0.5), MouseButton.Right);
        check(arrangement.AutomationRow(track.Id)!.AutoPoints.Count == 3, "a point removed here is gone from the Arrangement's lane");
        arrangement.AutomationRow(track.Id)!.AutoPoints.RemoveAt(2);
        arrangement.CommitAuto(arrangement.AutomationRow(track.Id)!);
        check(timeline.Shown[0].AutoPoints.Count == 2, "and one removed there is gone from here");

        // Zoom is the timeline's own.
        double before = arrangement.PixelsPerBeat, at = X(8) - X(0);
        window.MouseWheel(plot.TranslatePoint(P(0, 8, 0.5), window)!.Value, new Vector(0, 2), RawInputModifiers.Control);
        pump();
        check(X(8) - X(0) > at * 1.1 && arrangement.PixelsPerBeat == before, "zooming here leaves the Arrangement's zoom alone");
        window.MouseWheel(plot.TranslatePoint(P(0, 8, 0.5), window)!.Value, new Vector(0, -2), RawInputModifiers.Control);
        pump();

        // A range, copied and cleared with the editing keys.
        mouse.Down(P(0, 0, 0.5), RawInputModifiers.Shift);
        mouse.Drag(P(0, 6, 0.5), RawInputModifiers.Shift);
        mouse.Up(P(0, 6, 0.5), RawInputModifiers.Shift);
        check(timeline.HasKeys && arrangement.AutomationKeys && arrangement.HasAutoSelection, "Shift+drag selects a range and the timeline has the keys");
        Shot("range");
        var edit = new MenuItem { Header = "Edit" };
        var elsewhere = new TextBox();
        var bar = new Menu { Items = { edit } };
        DockPanel.SetDock(bar, Dock.Top);
        DockPanel.SetDock(elsewhere, Dock.Top);
        hidden.Content = null;
        hidden.Content = new DockPanel { Children = { bar, elsewhere, arrangement } };
        pump();
        edit.Focus();
        check(AutomationCommands.Run(arrangement, "edit.copy") is not null && AutomationCommands.Run(arrangement, "edit.delete") is not null && Points(lfo, ModulatorFields.RateHz).Length < 2,
            "a command picked in a menu acts on the range");
        arrangement.Refresh(); pump();
        check(timeline.Shown.Count == 1 && arrangement.HasAutoSelection, "a cleared lane stays on show");
        elsewhere.Focus();
        check(AutomationCommands.Run(arrangement, "edit.delete") is null, "but not once the keyboard went elsewhere");
        check(arrangement.PasteAuto() && Points(lfo, ModulatorFields.RateHz).Length == 2, $"paste puts the range back ({Points(lfo, ModulatorFields.RateHz).Length})");
        arrangement.ClearAutoSelection();

        // Zoomed in, a click and a paste land on this timeline's grid, not on the Arrangement's.
        var kept = Points(lfo, ModulatorFields.RateHz);
        void Zoom(int dy)
        {
            for (int i = 0; i < 12; i++) window.MouseWheel(plot.TranslatePoint(P(0, 2, 0.5), window)!.Value, new Vector(0, dy), RawInputModifiers.Control);
            pump();
        }
        Zoom(1);
        double fine = Enumerable.Range(1, 63).Select(i => 2 + i / 32.0).First(b => timeline.Snap(b) == b && Math.Abs(arrangement.Snap(b) - b) > 1e-3);
        mouse.Click(P(0, fine, 0.95));
        check(Math.Abs(arrangement.PlayheadBeats - fine) < 1e-6, $"a click on a lane lands on the grid shown here ({arrangement.PlayheadBeats} for {fine}, the Arrangement has {arrangement.Snap(fine)})");
        check(arrangement.PasteAuto() && Points(lfo, ModulatorFields.RateHz).Any(q => Math.Abs(q.Beat - fine) < 1e-6), "and so does a paste");
        engine.History.Undo();
        arrangement.SeekTo(0);
        var ruler = timeline.GetVisualDescendants().OfType<Control>().First(c => c.GetType().Name == "Ruler");
        var onRuler = ruler.TranslatePoint(new Point(X(fine), ruler.Bounds.Height / 2), window)!.Value;
        window.MouseDown(onRuler, MouseButton.Left); window.MouseUp(onRuler, MouseButton.Left);
        check(Math.Abs(arrangement.PlayheadBeats - fine) < 1e-6, $"and a click on the ruler ({arrangement.PlayheadBeats})");
        Zoom(-1);
        arrangement.ClearAutoSelection();
        arrangement.Refresh(); pump();
        check(Points(lfo, ModulatorFields.RateHz).SequenceEqual(kept), "the paste is one undo step");

        // Show automation on a control in the graph.
        Control Bar(MidiTarget t) => modular.GetVisualDescendants().OfType<Control>().First(b => MidiLearn.GetBinding(b)?.Target == t);
        void ShowLane(MidiTarget t)
        {
            var bar = Bar(t);
            Menus.Clear();
            bar.RaiseEvent(new ContextRequestedEventArgs { RoutedEvent = Control.ContextRequestedEvent, Source = bar });
            pump();
            var open = Menus.SelectMany(m => m.Items).OfType<MenuItem>().Where(m => m.Header as string == "Show automation").ToList();
            check(open.Count == 1, $"a right-click on the control offers Show automation once ({open.Count} in {Menus.Count} menus)");
            var labels = Menus.SelectMany(m => m.Items).OfType<MenuItem>().Select(m => m.Header as string).ToList();
            bool device = t.Kind == MidiTargetKind.DeviceParam;
            check(labels.Count(l => l == "Type value…") == 1 && labels.Count(l => l == "Reset to default") == 1 && labels.Contains("Expose as CV output") == device,
                $"with the value items, and the CV items on a device ({string.Join(" · ", labels)})");
            Shot(device ? "menu-device" : "menu");
            open.First().RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(MenuItem.ClickEvent));
            foreach (var m in Menus)
                if (m is ContextMenu own) own.Close();
                else if (m.Parent is Popup popup) popup.IsOpen = false;
            pump();
        }
        var depth = MidiTarget.ModulatorParam(track.Id, macro, ModulatorFields.Depth);
        ShowLane(depth);
        check(timeline.Shown.Count == 2 && navigated.Count == 0 && timeline.Picked is { } p && p.DeviceIndex == macro, "Show automation opens the control's lane here, not in the Arrangement");
        check(modular.Nodes.Single(n => n.Selected).ModId == macro, "the lane's node is selected");
        check(Bar(depth).GetVisualAncestors().OfType<Grid>().First().Background is not null, "and its control is marked");
        mouse.DoubleClick(P(1, 4, 0.5));
        check(Points(macro, ModulatorFields.Depth).Length == 1, "the new lane takes its first point");
        ShowLane(modular.GetVisualDescendants().OfType<Control>().Select(c => MidiLearn.GetBinding(c)?.Target)
            .First(t => t is { Kind: MidiTargetKind.DeviceParam } d && d.DeviceIndex == effect)!.Value);
        check(timeline.Shown.Count == 3 && ArrangementView.NodeOf(timeline.Picked!.Value) == $"dev{effect}", "a device's parameter gets a lane the same way");
        ShowLane(MidiTarget.ModulatorParam(track.Id, lfo, ModulatorFields.Depth));
        timeline.Show(new(track.Id, EngineTarget.ModulatorParameter, lfo, ModulatorFields.Choice, ""));
        pump();
        check(arrangement.AutoSteps(timeline.Shown[^1]) == 7 && arrangement.AutoStepText(timeline.Shown[^1], 2) == "Saw", "Waveform is a stepped lane with named levels");

        // A choice, picked by hand and by its lane.
        int wave = timeline.Shown.Count - 1;
        timeline.Plot.BringIntoView(new Rect(0, wave * LaneH, 10, LaneH)); pump();
        mouse.DoubleClick(P(wave, 2, 0.35));
        check(Points(lfo, ModulatorFields.Choice) is [{ Value: 2 }], $"a point on it lands on a level ({string.Join(", ", Points(lfo, ModulatorFields.Choice))})");
        Shot("crowded");

        // The Node filter.
        timeline.FilterByNode(true);
        check(timeline.Shown.Count == 3 && timeline.Shown.All(r => r.AutoDeviceIndex == lfo), $"Node shows the selected node's lanes only ({timeline.Shown.Count})");
        timeline.Show(new(track.Id, EngineTarget.ModulatorParameter, macro, ModulatorFields.Depth, ""));
        check(timeline.Shown.Count == 5, "a lane asked for on another node is not filtered away");

        // A node's control moved by hand takes its lane over.
        engine.Automation.BeginWrite(track, EngineTarget.ModulatorParameter, macro, ModulatorFields.Depth, "");
        engine.Automation.EndWrite(track, EngineTarget.ModulatorParameter, macro, ModulatorFields.Depth, "");
        var markers = new AutomationMarkers(engine.Tracks, engine.Automation, engine.Mixer);
        markers.Tick(now: true);
        timeline.Tick();
        check(track.Automation.IsOverridden(Lane(macro, ModulatorFields.Depth)) && AutomationMarker.GetState(Bar(depth)) == AutomationState.Overridden, "a hand move overrides the lane");
        Shot("overridden");
        menu.Reenable(new(track.Id, EngineTarget.ModulatorParameter, macro, ModulatorFields.Depth, ""));
        markers.Tick(now: true);
        check(!track.Automation.IsOverridden(Lane(macro, ModulatorFields.Depth)), "Re-enable gives it back");

        // Delete with the keys on the timeline never takes the node.
        timeline.Plot.BringIntoView(new Rect(0, 0, 10, LaneH)); pump();
        mouse.Click(P(0, 20, 0.5));
        window.KeyPress(Key.Delete, RawInputModifiers.None, PhysicalKey.Delete, null);
        pump();
        check(track.Modulation.Count == 2, "Delete in the timeline leaves the selected node");

        // A range on one lane is let go when another is picked: the keys act on what is picked.
        arrangement.SetAutoSelection(timeline.Shown[0], 0, 6);
        timeline.Show(new(track.Id, EngineTarget.ModulatorParameter, macro, ModulatorFields.Depth, ""));
        pump();
        check(!arrangement.HasAutoSelection && Points(lfo, ModulatorFields.RateHz).Length == 2, "picking another lane lets the range go");

        // So is one on a lane the Node filter hides.
        arrangement.SetAutoSelection(timeline.Shown[0], 0, 6);
        timeline.FilterByNode(true); pump();
        check(!arrangement.HasAutoSelection && !timeline.Shown.Any(r => r.AutoDeviceIndex == lfo), "and a lane the filter hides lets it go too");
        timeline.FilterByNode(false); pump();

        // Empty lanes stay on their own device as the chain changes, and leave with it.
        int second = track.Devices.AddAudioEffectIndex(4), third = track.Devices.AddAudioEffectIndex(4);
        AutomationAddress On(int device) => new(track.Id, EngineTarget.DeviceParameter, device, 0, "");
        int[] Lanes() => [.. timeline.Shown.Where(r => r.AutoDeviceIndex != effect && r.AutoTarget == EngineTarget.DeviceParameter && r.AutoParamIndex == 0 && r.AutoPoints.Count == 0).Select(r => r.AutoDeviceIndex)];
        timeline.Show(On(second)); timeline.Show(On(third)); pump();
        check(Lanes() is [var l2, var l3] && l2 == second && l3 == third, $"two empty lanes ({string.Join(", ", Lanes())})");
        track.Devices.MoveAudioEffect(third, second); modular.Refresh(); arrangement.Refresh(); pump();
        check(Lanes() is [var m2, var m3] && m2 == third && m3 == second, $"they follow a reorder ({string.Join(", ", Lanes())})");
        track.Devices.RemoveAudioEffect(second); modular.Refresh(); arrangement.Refresh(); pump();
        check(Lanes() is [var left] && left == second, $"a deleted device's empty lane leaves, the next one's follows it ({string.Join(", ", Lanes())})");
        track.Devices.RemoveAudioEffect(second); modular.Refresh(); arrangement.Refresh(); pump();
        check(Lanes().Length == 0, "and the last goes with its device");

        // A send lane plays (specs/166), so it is here too, and stays with its return.
        var firstBus = engine.Tracks.AddReturn()!;
        var lastBus = engine.Tracks.AddReturn()!;
        int[] Sends() => [.. timeline.Shown.Where(r => r.AutoTarget == EngineTarget.Send).Select(r => r.AutoDeviceIndex)];
        int sendLane = track.Automation.AddSend(lastBus.Id);
        track.Automation.SetPoints(sendLane, [new(0, 0.2f), new(4, 0.8f)]);
        timeline.Show(new(track.Id, EngineTarget.Send, 0, -1, ""));
        modular.Refresh(); arrangement.Refresh(); pump();
        check(Sends().Order().SequenceEqual([0, 1]) && timeline.Shown.Single(r => r.AutoTarget == EngineTarget.Send && r.AutoDeviceIndex == 1).AutoPoints.Count == 2,
            $"the timeline shows send lanes ({string.Join(", ", Sends())})");
        engine.Tracks.Remove(firstBus); modular.Refresh(); arrangement.Refresh(); pump();
        check(Sends() is [0] && timeline.Shown.Single(r => r.AutoTarget == EngineTarget.Send).AutoPoints.Count == 2, $"a send lane stays with its return ({string.Join(", ", Sends())})");
        engine.Tracks.Remove(lastBus); modular.Refresh(); arrangement.Refresh(); pump();
        check(Sends().Length == 0, "and leaves with it");

        // MIDI Learn on the master's nodes comes back with the project.
        var master = engine.Tracks.Master;
        var knob = MidiTarget.ModulatorParam(master.Id, master.Modulation.AddId(ModulatorKind.Macro), ModulatorFields.Depth);
        var learn = new MidiLearnService(engine.Tracks, engine.Midi, engine.Session, new Nota.App.Controllers.ControlApplier(engine));
        learn.SelectForLearn(new MidiBinding(knob, "Macro"));
        learn.HandleGamepadAxis((int)GamepadAxis.LeftX, 127);
        var saves = Directory.CreateTempSubdirectory("nota-master-mapping-");
        learn.SaveMappings(saves.FullName);
        var reopened = new MidiLearnService(engine.Tracks, engine.Midi, engine.Session, new Nota.App.Controllers.ControlApplier(engine));
        reopened.LoadMappings(saves.FullName);
        saves.Delete(recursive: true);
        check(learn.MappingFor(knob) is not null && reopened.MappingFor(knob) is not null, "a mapping on a node of the master is kept");

        // The node goes, and its lanes with it.
        track.Modulation.RemoveById(macro);
        modular.Refresh(); arrangement.Refresh(); pump();
        check(timeline.Shown.All(r => r.AutoDeviceIndex != macro || r.AutoTarget != EngineTarget.ModulatorParameter), "a deleted node's lanes leave the timeline");

        // Another track, the key, Global.
        modular.Show(other.Id); pump();
        check(timeline.Shown.Count == 0, "another track has its own lanes");
        Shot("empty");
        modular.Show(track.Id); pump();
        modular.Lanes.Show(false); pump();
        check(!timeline.IsVisible && !saved.Shown, "the key puts the timeline away, and that is kept");
        modular.Lanes.Show(true); pump();
        check(timeline.IsVisible && timeline.Shown.Count == 2, "and brings it back, with the lanes that have points");
        Shot("typical");
        modular.ShowGlobal(); pump();
        check(!timeline.IsVisible && !modular.Lanes.Key.IsEnabled, "Global has no timeline");
        window.Close();
        hidden.Close();
    }

    // The menus opened since the list was last cleared, flyouts and context menus alike.
    private static readonly List<MenuBase> Menus = [];

    static ModularTimelineChecks() => Control.LoadedEvent.AddClassHandler<MenuBase>((m, _) => { if (m is not Menu) Menus.Add(m); });

    private sealed class Host(Action<AutomationAddress> show, Action changed) : IAutomationMenuHost
    {
        public void ShowAutomation(AutomationAddress address) => show(address);
        public void AutomationChanged(int trackId) => changed();
    }
}
