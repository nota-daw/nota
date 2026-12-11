// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Nota.App;
using Nota.Application;
using Nota.Infrastructure;
using Nota.Application.Localization;

static class GlobalSidechainChecks
{
    private static void DetectorActivity(Action<bool, string> check, Action pump)
    {
        using var e = new NotaEngine();
        int source = e.AddInstrumentTrack(), master = e.MasterTrackId;
        int pre = e.AddBuiltinDevice(master, 1), post = e.AddBuiltinDevice(master, 1);
        int rack = e.AddBuiltinDevice(master, 5), color = e.RackDevAddChainDevice(master, rack, 0, 27);
        e.SetTrackVolume(source, 0);
        e.SetRoutingSidechain(master, -1, -1, 1, pre, new(source, -1, true, 0, 1));
        e.SetRoutingSidechain(master, -1, -1, 1, post, new(source, -1, false, 0, 1));
        e.SetRoutingSidechain(master, rack, 0, 1, color, new(source, -1, false, 0, 1));
        var view = new ModularView(e.RawEngine, e);
        var window = new Window { Width = 1000, Height = 650, Content = view };
        window.Show(); view.ShowGlobal(); pump();
        var wires = view.EdgeList.Where(edge => edge.Global?.Kind == GlobalRouteKind.Sidechain).ToArray();
        var preWire = wires.Single(edge => edge.Global!.TapPre);
        var postWire = wires.Single(edge => edge.FromKind == ModularView.PortKind.Audio && !edge.Global!.TapPre);
        var midiWire = wires.Single(edge => edge.FromKind == ModularView.PortKind.Midi);
        var audio = new float[512];
        e.RenderOffline(audio, 256, 48000); view.Tick(true);
        check(wires.All(edge => edge.Activity == 0), "Global detector cables are inactive during silent playback");
        e.TrackNoteOn(source, 67, 0.8f);
        for (int i = 0; i < 4; ++i) e.RenderOffline(audio, 256, 48000);
        view.Tick(false);
        check(!e.IsPlaying && preWire.Activity > 0.001f && postWire.Activity == 0 && midiWire.Activity == 1,
            "Global shows actual pre/post detector audio and a rack MIDI-key event from stopped live input");
        e.TrackNoteOff(source, 67); e.RenderOffline(audio, 256, 48000);
        e.SetDeviceBypassed(master, pre, true);
        e.RenderOffline(audio, 256, 48000); view.Tick(false);
        check(preWire.Activity == 0 && postWire.Activity == 0, "Bypassed detector cables clear their audio activity");
        window.Close(); pump();
    }

    public static void Run(Action<bool, string> check, Action pump)
    {
        DetectorActivity(check, pump);
        using var e = new NotaEngine();
        int source = e.AddInstrumentRackTrack(), part = e.RackAddChain(source, 0), other = e.AddAudioTrack();
        int target = e.AddAudioTrack(), comp = e.AddBuiltinDevice(target, 1), color = e.AddBuiltinDevice(target, 27);
        int rack = e.AddInstrumentRackTrack(), outer = e.RackAddChain(rack, 4);
        int nested = RackMacroMapping.NestedRackBase - outer, pad = e.RackDevAddChain(rack, nested, 0);
        int child = e.RackDevAddChainDevice(rack, nested, pad, 1), flux = e.RackAddChain(rack, 11);
        e.SetTrackName(source, "Parts"); e.RackSetChainName(source, part, "Layer");
        e.SetTrackName(other, "Other"); e.SetTrackName(target, "Receiver");
        int master = e.MasterTrackId, masterRack = e.AddBuiltinDevice(master, 5);
        int masterMidi = e.AddBuiltinDevice(master, 27);
        int masterChain = e.RackDevAddChain(master, masterRack, -1);
        int masterChild = e.RackDevAddChainDevice(master, masterRack, masterChain, 1);
        var view = new ModularView(e.RawEngine, e); var window = new Window { Width = 1200, Height = 800, Content = view };
        window.Show(); view.ShowGlobal(); pump();
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        ModularView.GNode Output(int id, bool midi = false) => view.Nodes.Single(n => n.Global?.Address.Track == id && (midi
            ? n.Global.Ports.Any(p => p.Output && p.Purpose == GlobalRouteKind.Midi) : n.Global.Address.Kind == GlobalNodeKind.Output));
        ModularView.GNode Detector(int id, int slot, int chain = -1, int host = -1, bool instrument = false)
            => view.Nodes.Single(n => n.Global?.Address is { } a && a.Track == id && a.Slot == slot && a.Chain == chain
                && a.Rack == host && a.Kind == (instrument ? GlobalNodeKind.Instrument : GlobalNodeKind.AudioEffect));
        GlobalPort Port(ModularView.GNode node, bool output, string key) => node.Global!.Ports.Single(p => p.Output == output && p.Key == key);
        ModularView.GEdge Cable(int id, int slot, int chain = -1) => view.EdgeList.Single(edge => edge.Global is { Kind: GlobalRouteKind.Sidechain } route
            && route.To.Address.Track == id && route.To.Address.Slot == slot && route.To.Address.Chain == chain);
        void Drag(ModularView.GNode from, string key, ModularView.GNode to, double zoom = 1.0, bool cancel = false)
        {
            foreach (var n in view.Nodes) n.View.IsVisible = n == from || n == to;
            from.World = new Point(100, 100); to.World = new Point(650, 100);
            foreach (var n in new[] { from, to }) { Canvas.SetLeft(n.View, n.World.X); Canvas.SetTop(n.View, n.World.Y); }
            typeof(ModularView).GetField("_scale", Private)!.SetValue(view, zoom);
            typeof(ModularView).GetField("_pan", Private)!.SetValue(view, new Vector());
            typeof(ModularView).GetMethod("ApplyTransform", Private)!.Invoke(view, null); pump();
            int oi = from.Global!.Ports.Where(p => p.Output).ToList().FindIndex(p => p.Key == key);
            int ii = to.Global!.Ports.Where(p => !p.Output).ToList().FindIndex(p => p.Key == "key");
            var start = from.View.TranslatePoint(new Point(from.NodeWidth - 2, from.PortY(oi)), window)!.Value;
            var end = to.View.TranslatePoint(new Point(2, to.PortY(ii)), window)!.Value;
            window.MouseMove(start); window.MouseDown(start, MouseButton.Left); pump();
            if (cancel) { view.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape }); pump(); }
            window.MouseMove(end); window.MouseUp(end, MouseButton.Left); pump();
        }
        (Flyout Flyout, StackPanel Content) Inspect(ModularView.GEdge edge)
        {
            typeof(ModularView).GetMethod("ShowGlobalSidechainEditor", Private)!.Invoke(view, [edge]); pump();
            var flyout = (Flyout)typeof(ModularView).GetField("_globalRouteInspector", Private)!.GetValue(view)!;
            return (flyout, (StackPanel)flyout.Content!);
        }
        e.ClearUndoHistory(); Drag(Output(source), "audio", Detector(target, comp));
        check(e.DeviceSidechainKey(target, comp) == new SidechainKey(source, -1) && e.GetTrackMainOutput(source) == -2,
            "dragging a track audio output onto a detector creates a sidechain without replacing main audio");
        check(e.Undo() && !e.CanUndo && e.DeviceSidechainKey(target, comp) == SidechainKey.None && e.Redo(),
            "a sidechain cable drag has one native undo step");
        view.Refresh(); pump(); e.ClearUndoHistory();
        var inspector = Inspect(Cable(target, comp));
        var selectors = inspector.Content.Children.OfType<ComboBox>().ToArray();
        selectors[1].SelectedIndex = 1; selectors[2].SelectedIndex = 1;
        inspector.Content.Children.OfType<NumericUpDown>().Single().Value = -6;
        inspector.Content.Children.OfType<Button>().Single(b => Equals(b.Content, Loc.T("modular.global_apply_route")))
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); pump();
        var route = Cable(target, comp).Global!;
        check(e.DeviceSidechainKey(target, comp) == new SidechainKey(source, part) && e.DeviceSidechainTapPre(target, comp)
            && e.DeviceSidechainGain(target, comp) == -6 && route.SourcePart == part && route.TapPre
            && e.Undo() && !e.CanUndo && e.DeviceSidechainKey(target, comp) == new SidechainKey(source, -1),
            "the sidechain inspector applies source part, pre tap and detector gain in one undoable transaction");
        inspector.Content.Children.OfType<Button>().Single(b => Equals(b.Content, Loc.T("modular.global_disconnect_key")))
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); pump();
        check(!e.CanUndo && e.DeviceSidechainKey(target, comp).Source == source,
            "a closed sidechain inspector cannot delete a connection restored by undo");
        view.Refresh(); pump(); Drag(Output(other), "audio", Detector(target, comp));
        check(e.DeviceSidechainKey(target, comp).Source == other, "dropping another audio source on a detector replaces its key atomically");
        view.SelectEdge(Cable(target, comp)); view.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Delete }); pump();
        check(e.DeviceSidechainKey(target, comp) == SidechainKey.None && e.Undo()
            && e.DeviceSidechainKey(target, comp).Source == other,
            "Delete removes only the selected sidechain and undo restores its source");
        view.Refresh(); pump(); e.ClearUndoHistory();
        var audioFrom = Output(other); var midiTarget = Detector(target, color);
        check(Port(midiTarget, false, "key").Signal == ModularView.PortKind.Midi
            && !view.ConnectGlobalSidechain(audioFrom, Port(audioFrom, true, "audio"), midiTarget, Port(midiTarget, false, "key")) && !e.CanUndo,
            "MIDI-key detectors expose square MIDI ports and reject an audio cable without history");
        Drag(Output(source, true), "midi", Detector(target, color), zoom: 0.45);
        check(e.DeviceSidechainKey(target, color) == new SidechainKey(source, -1)
            && Cable(target, color).Global!.From.Ports.Any(p => p.Key == Cable(target, color).Global!.FromPort && p.Signal == ModularView.PortKind.Midi),
            "at 45% zoom a MIDI-key drop chooses the nearest port and uses its actual note-key route/cable type");
        e.SetDeviceSidechainTapPre(target, color, true); view.Refresh(); pump(); e.ClearUndoHistory();
        check(view.DisconnectGlobalSidechain(Cable(target, color)) && e.DeviceSidechainKey(target, color) == SidechainKey.None
            && e.Undo() && e.DeviceSidechainTapPre(target, color),
            "legacy tap metadata cannot make a MIDI-key cable undeletable or change its post-effect source semantics");
        view.Refresh(); pump();
        var midiFrom = Output(source, true); var keyedDevice = Detector(target, color);
        check(view.ConnectGlobalSidechain(midiFrom, Port(midiFrom, true, "midi"), keyedDevice, Port(keyedDevice, false, "key")) && !e.CanUndo,
            "dropping the same MIDI key preserves ignored legacy metadata and adds no history");
        e.ClearUndoHistory(); Drag(Output(source), "audio", Detector(target, comp), cancel: true);
        check(e.DeviceSidechainKey(target, comp).Source == other && !e.CanUndo,
            "Escape cancels a sidechain drag and releases its pointer without altering the key or history");
        Drag(Output(source), "audio", Detector(rack, child, pad, nested));
        check(e.TryGetRoutingSidechain(rack, nested, pad, 1, child, out var value) && value.Source == source,
            "a Global sidechain drag reaches the addressed detector inside a nested Drum Rack");
        view.Refresh(); pump(); e.ClearUndoHistory();
        Drag(Output(source), "audio", Detector(master, masterChild, masterChain, masterRack));
        check(e.TryGetRoutingSidechain(master, masterRack, masterChain, 1, masterChild, out var masterKey)
            && masterKey.Source == source && Cable(master, masterChild, masterChain).Global!.From.Address.Track == source
            && e.Undo() && !e.CanUndo,
            "Global patches the actual audio detector inside a Master Audio Effect Rack");
        view.Refresh(); pump(); e.ClearUndoHistory();
        Drag(Output(source, true), "midi", Detector(master, masterMidi), zoom: 0.45);
        check(e.DeviceSidechainKey(master, masterMidi) == new SidechainKey(source, -1)
            && Cable(master, masterMidi).FromKind == ModularView.PortKind.Midi
            && e.Undo() && !e.CanUndo,
            "Global patches a MIDI source into the square Master MIDI-key port");
        check(Detector(rack, -1, flux, -1, true).Global!.Ports.Any(p => p.Key == "key"),
            "a listening instrument inside a rack exposes its real detector port");
        view.Refresh(); pump();
        e.SetRoutingSidechain(target, -1, -1, 1, comp, new(source, part, true, -6, 1)); view.Refresh(); pump();
        inspector = Inspect(Cable(target, comp));
        if (Environment.GetEnvironmentVariable("NOTA_GLOBAL_SHOTS") is { Length: > 0 } directory)
        { using var frame = window.CaptureRenderedFrame(); frame?.Save(Path.Combine(directory, "sidechain-inspector.png")); }
        e.SetDeviceSidechainGain(target, comp, 3); e.ClearUndoHistory();
        inspector.Content.Children.OfType<NumericUpDown>().Single().Value = -12;
        inspector.Content.Children.OfType<Button>().Single(b => Equals(b.Content, Loc.T("modular.global_apply_route")))
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); pump();
        check(e.DeviceSidechainGain(target, comp) == 3 && !e.CanUndo,
            "a sidechain inspector with outdated settings cannot overwrite another control's edit");
        inspector.Flyout.Hide(); e.RackRemoveChain(source, part); view.Refresh(); pump(); e.ClearUndoHistory();
        var missing = Cable(target, comp);
        check(missing.Global!.From.Missing && missing.Global.SourcePart == SidechainKey.Missing
            && view.DisconnectGlobalSidechain(missing) && e.DeviceSidechainKey(target, comp) == SidechainKey.None
            && e.Undo() && e.DeviceSidechainKey(target, comp).Part == SidechainKey.Missing,
            "a missing part cable can be disconnected and undone without retargeting another part");
        view.Refresh(); pump();
        var stale = Detector(target, comp); var sourceNode = Output(other);
        var stalePort = Port(stale, false, "key"); e.RemoveDevice(target, comp); e.ClearUndoHistory();
        check(!view.ConnectGlobalSidechain(sourceNode, Port(sourceNode, true, "audio"), stale, stalePort)
            && e.DeviceSidechainKey(target, 0).Source == source && !e.CanUndo,
            "a deleted detector's old port cannot edit the MIDI device that moved into its slot");
        for (int n = 0; n < 16 && e.SidechainRoutesFree() > 0; ++n)
        {
            int input = e.AddAudioTrack(), detector = e.AddBuiltinDevice(target, 1);
            e.SetDeviceSidechainKey(target, detector, input, -1);
        }
        view.Refresh(); pump(); e.ClearUndoHistory();
        Drag(Output(other), "audio", Detector(rack, child, pad, nested));
        check(e.SidechainRoutesFree() == 0 && e.TryGetRoutingSidechain(rack, nested, pad, 1, child, out value) && value.Source == source && !e.CanUndo
            && ((TextBlock)typeof(ModularView).GetField("_status", Private)!.GetValue(view)!).Text == Loc.T("modular.global_key_pool_full"),
            "a full-pool sidechain drop preserves its old shared key and history and reports the capacity rejection");
        window.Close(); pump();
    }
}
