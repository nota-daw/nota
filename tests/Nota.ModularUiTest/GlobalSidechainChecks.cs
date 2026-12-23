// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Nota.App;
using Nota.Application;
using Nota.Engine;
using Nota.Application.Localization;

static class GlobalSidechainChecks
{
    private static void DetectorActivity(Action<bool, string> check, Action pump)
    {
        using var e = new Engine();
        var source = e.Tracks.AddInstrument((InstrumentKind)0);
        var master = e.Tracks.Master;
        int pre = master.Devices.AddAudioEffectIndex(1), post = master.Devices.AddAudioEffectIndex(1);
        int rackIdx = master.Devices.AddAudioEffectIndex(5);
        int color = master.Devices.EffectRackAt(rackIdx).AddAudioEffect(0, 27);
        source.SetVolume(0);
        master.SetRoutingSidechain(-1, -1, 1, pre, new(source.Id, -1, true, 0, 1));
        master.SetRoutingSidechain(-1, -1, 1, post, new(source.Id, -1, false, 0, 1));
        master.SetRoutingSidechain(rackIdx, 0, 1, color, new(source.Id, -1, false, 0, 1));
        var view = new ModularView(e.Tracks, e.Audio, e.Midi, e.Mixer, e.Transport, e.History, servicePluginLoads: () => _ = e.ServicePluginLoads());
        var window = new Window { Width = 1000, Height = 650, Content = view };
        window.Show(); view.ShowGlobal(); pump();
        var wires = view.EdgeList.Where(edge => edge.Global?.Kind == GlobalRouteKind.Sidechain).ToArray();
        var preWire = wires.Single(edge => edge.Global!.TapPre);
        var postWire = wires.Single(edge => edge.FromKind == ModularView.PortKind.Audio && !edge.Global!.TapPre);
        var midiWire = wires.Single(edge => edge.FromKind == ModularView.PortKind.Midi);
        var audio = new float[512];
        e.RenderOffline(audio, 256, 48000); view.Tick(true);
        check(wires.All(edge => edge.Activity == 0), "Global detector cables are inactive during silent playback");
        e.Midi.NoteOn(source, 67, 0.8f);
        for (int i = 0; i < 4; ++i) e.RenderOffline(audio, 256, 48000);
        view.Tick(false);
        check(!e.Transport.IsPlaying && preWire.Activity > 0.001f && postWire.Activity == 0 && midiWire.Activity == 1,
            "Global shows actual pre/post detector audio and a rack MIDI-key event from stopped live input");
        e.Midi.NoteOff(source, 67); e.RenderOffline(audio, 256, 48000);
        master.Devices.SetAudioEffectBypassed(pre, true);
        e.RenderOffline(audio, 256, 48000); view.Tick(false);
        check(preWire.Activity == 0 && postWire.Activity == 0, "Bypassed detector cables clear their audio activity");
        window.Close(); pump();
    }

    public static void Run(Action<bool, string> check, Action pump)
    {
        DetectorActivity(check, pump);
        using var e = new Engine();
        var source = e.Tracks.AddInstrument(InstrumentKind.InstrumentRack);
        int part = source.Rack.AddChain(0);
        var other = e.Tracks.AddAudio();
        var target = e.Tracks.AddAudio();
        int comp = target.Devices.AddAudioEffectIndex(1), color = target.Devices.AddAudioEffectIndex(27);
        var rack = e.Tracks.AddInstrument(InstrumentKind.InstrumentRack);
        int outer = rack.Rack.AddChain(4);
        int nested = InstrumentRack.NestedRackAddress(outer);
        var nestedRack = rack.Rack.NestedRack(outer);
        int pad = nestedRack.AddChain(0), child = nestedRack.AddAudioEffect(pad, 1);
        int flux = rack.Rack.AddChain(11);
        source.Name = "Parts"; source.Rack.SetChainName(part, "Layer");
        other.Name = "Other"; target.Name = "Receiver";
        var master = e.Tracks.Master;
        int masterRackIdx = master.Devices.AddAudioEffectIndex(5);
        var masterRack = master.Devices.EffectRackAt(masterRackIdx);
        int masterMidi = master.Devices.AddAudioEffectIndex(27);
        int masterChain = masterRack.AddChain(-1);
        int masterChild = masterRack.AddAudioEffect(masterChain, 1);
        var view = new ModularView(e.Tracks, e.Audio, e.Midi, e.Mixer, e.Transport, e.History, servicePluginLoads: () => _ = e.ServicePluginLoads()); var window = new Window { Width = 1200, Height = 800, Content = view };
        window.Show(); view.ShowGlobal(); pump();
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        ModularView.GNode Output(Track t, bool midi = false) => view.Nodes.Single(n => n.Global?.Address.Track == t.Id && (midi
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
        e.History.Clear(); Drag(Output(source), "audio", Detector(target.Id, comp));
        check(target.Devices.GetAudioEffectSidechainKey(comp) == new SidechainKey(source.Id, -1) && source.GetMainOutput() == -2,
            "dragging a track audio output onto a detector creates a sidechain without replacing main audio");
        check(e.History.Undo() && !e.History.CanUndo && target.Devices.GetAudioEffectSidechainKey(comp) == SidechainKey.None && e.History.Redo(),
            "a sidechain cable drag has one native undo step");
        view.Refresh(); pump(); e.History.Clear();
        var inspector = Inspect(Cable(target.Id, comp));
        var selectors = inspector.Content.Children.OfType<ComboBox>().ToArray();
        selectors[1].SelectedIndex = 1; selectors[2].SelectedIndex = 1;
        inspector.Content.Children.OfType<NumericUpDown>().Single().Value = -6;
        inspector.Content.Children.OfType<Button>().Single(b => Equals(b.Content, Loc.T("modular.global_apply_route")))
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); pump();
        var route = Cable(target.Id, comp).Global!;
        check(target.Devices.GetAudioEffectSidechainKey(comp) == new SidechainKey(source.Id, part) && target.Devices.GetAudioEffectSidechainTapPre(comp)
            && target.Devices.GetAudioEffectSidechainGain(comp) == -6 && route.SourcePart == part && route.TapPre
            && e.History.Undo() && !e.History.CanUndo && target.Devices.GetAudioEffectSidechainKey(comp) == new SidechainKey(source.Id, -1),
            "the sidechain inspector applies source part, pre tap and detector gain in one undoable transaction");
        inspector.Content.Children.OfType<Button>().Single(b => Equals(b.Content, Loc.T("modular.global_disconnect_key")))
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); pump();
        check(!e.History.CanUndo && target.Devices.GetAudioEffectSidechainKey(comp)?.SourceTrackId == source.Id,
            "a closed sidechain inspector cannot delete a connection restored by undo");
        view.Refresh(); pump(); Drag(Output(other), "audio", Detector(target.Id, comp));
        check(target.Devices.GetAudioEffectSidechainKey(comp)?.SourceTrackId == other.Id, "dropping another audio source on a detector replaces its key atomically");
        view.SelectEdge(Cable(target.Id, comp)); view.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Delete }); pump();
        check(target.Devices.GetAudioEffectSidechainKey(comp) == SidechainKey.None && e.History.Undo()
            && target.Devices.GetAudioEffectSidechainKey(comp)?.SourceTrackId == other.Id,
            "Delete removes only the selected sidechain and undo restores its source");
        view.Refresh(); pump(); e.History.Clear();
        var audioFrom = Output(other); var midiTarget = Detector(target.Id, color);
        check(Port(midiTarget, false, "key").Signal == ModularView.PortKind.Midi
            && !view.ConnectGlobalSidechain(audioFrom, Port(audioFrom, true, "audio"), midiTarget, Port(midiTarget, false, "key")) && !e.History.CanUndo,
            "MIDI-key detectors expose square MIDI ports and reject an audio cable without history");
        Drag(Output(source, true), "midi", Detector(target.Id, color), zoom: 0.45);
        check(target.Devices.GetAudioEffectSidechainKey(color) == new SidechainKey(source.Id, -1)
            && Cable(target.Id, color).Global!.From.Ports.Any(p => p.Key == Cable(target.Id, color).Global!.FromPort && p.Signal == ModularView.PortKind.Midi),
            "at 45% zoom a MIDI-key drop chooses the nearest port and uses its actual note-key route/cable type");
        target.Devices.SetAudioEffectSidechainTapPre(color, true); view.Refresh(); pump(); e.History.Clear();
        check(view.DisconnectGlobalSidechain(Cable(target.Id, color)) && target.Devices.GetAudioEffectSidechainKey(color) == SidechainKey.None
            && e.History.Undo() && target.Devices.GetAudioEffectSidechainTapPre(color),
            "legacy tap metadata cannot make a MIDI-key cable undeletable or change its post-effect source semantics");
        view.Refresh(); pump();
        var midiFrom = Output(source, true); var keyedDevice = Detector(target.Id, color);
        check(view.ConnectGlobalSidechain(midiFrom, Port(midiFrom, true, "midi"), keyedDevice, Port(keyedDevice, false, "key")) && !e.History.CanUndo,
            "dropping the same MIDI key preserves ignored legacy metadata and adds no history");
        e.History.Clear(); Drag(Output(source), "audio", Detector(target.Id, comp), cancel: true);
        check(target.Devices.GetAudioEffectSidechainKey(comp)?.SourceTrackId == other.Id && !e.History.CanUndo,
            "Escape cancels a sidechain drag and releases its pointer without altering the key or history");
        Drag(Output(source), "audio", Detector(rack.Id, child, pad, nested));
        check(rack.TryGetRoutingSidechain(nested, pad, 1, child, out var value) && value.Source == source.Id,
            "a Global sidechain drag reaches the addressed detector inside a nested Drum Rack");
        view.Refresh(); pump(); e.History.Clear();
        Drag(Output(source), "audio", Detector(master.Id, masterChild, masterChain, masterRackIdx));
        check(master.TryGetRoutingSidechain(masterRackIdx, masterChain, 1, masterChild, out var masterKey)
            && masterKey.Source == source.Id && Cable(master.Id, masterChild, masterChain).Global!.From.Address.Track == source.Id
            && e.History.Undo() && !e.History.CanUndo,
            "Global patches the actual audio detector inside a Master Audio Effect Rack");
        view.Refresh(); pump(); e.History.Clear();
        Drag(Output(source, true), "midi", Detector(master.Id, masterMidi), zoom: 0.45);
        check(master.Devices.GetAudioEffectSidechainKey(masterMidi) == new SidechainKey(source.Id, -1)
            && Cable(master.Id, masterMidi).FromKind == ModularView.PortKind.Midi
            && e.History.Undo() && !e.History.CanUndo,
            "Global patches a MIDI source into the square Master MIDI-key port");
        check(Detector(rack.Id, -1, flux, -1, true).Global!.Ports.Any(p => p.Key == "key"),
            "a listening instrument inside a rack exposes its real detector port");
        view.Refresh(); pump();
        target.SetRoutingSidechain(-1, -1, 1, comp, new(source.Id, part, true, -6, 1)); view.Refresh(); pump();
        inspector = Inspect(Cable(target.Id, comp));
        if (Environment.GetEnvironmentVariable("NOTA_GLOBAL_SHOTS") is { Length: > 0 } directory)
        { using var frame = window.CaptureRenderedFrame(); frame?.Save(Path.Combine(directory, "sidechain-inspector.png")); }
        target.Devices.SetAudioEffectSidechainGain(comp, 3); e.History.Clear();
        inspector.Content.Children.OfType<NumericUpDown>().Single().Value = -12;
        inspector.Content.Children.OfType<Button>().Single(b => Equals(b.Content, Loc.T("modular.global_apply_route")))
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); pump();
        check(target.Devices.GetAudioEffectSidechainGain(comp) == 3 && !e.History.CanUndo,
            "a sidechain inspector with outdated settings cannot overwrite another control's edit");
        inspector.Flyout.Hide(); source.Rack.RemoveChain(part); view.Refresh(); pump(); e.History.Clear();
        var missing = Cable(target.Id, comp);
        check(missing.Global!.From.Missing && missing.Global.SourcePart == SidechainKey.Missing
            && view.DisconnectGlobalSidechain(missing) && target.Devices.GetAudioEffectSidechainKey(comp) == SidechainKey.None
            && e.History.Undo() && target.Devices.GetAudioEffectSidechainKey(comp)?.Part == SidechainKey.Missing,
            "a missing part cable can be disconnected and undone without retargeting another part");
        view.Refresh(); pump();
        var stale = Detector(target.Id, comp); var sourceNode = Output(other);
        var stalePort = Port(stale, false, "key"); target.Devices.RemoveAudioEffect(comp); e.History.Clear();
        check(!view.ConnectGlobalSidechain(sourceNode, Port(sourceNode, true, "audio"), stale, stalePort)
            && target.Devices.GetAudioEffectSidechainKey(0)?.SourceTrackId == source.Id && !e.History.CanUndo,
            "a deleted detector's old port cannot edit the MIDI device that moved into its slot");
        for (int n = 0; n < 16 && target.Devices.SidechainRoutesFree > 0; ++n)
        {
            var input = e.Tracks.AddAudio(); int detector = target.Devices.AddAudioEffectIndex(1);
            target.Devices.SetAudioEffectSidechainKey(detector, input.Id, -1);
        }
        view.Refresh(); pump(); e.History.Clear();
        Drag(Output(other), "audio", Detector(rack.Id, child, pad, nested));
        check(target.Devices.SidechainRoutesFree == 0 && rack.TryGetRoutingSidechain(nested, pad, 1, child, out value) && value.Source == source.Id && !e.History.CanUndo
            && ((TextBlock)typeof(ModularView).GetField("_status", Private)!.GetValue(view)!).Text == Loc.T("modular.global_key_pool_full"),
            "a full-pool sidechain drop preserves its old shared key and history and reports the capacity rejection");
        window.Close(); pump();
    }
}
