// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
// One deterministic project for the parent/branch Global captures and real routing checks.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Nota.App;
using Nota.Application;
using Nota.Infrastructure;
using Nota.Application.Localization;

static class GlobalRoutingChecks
{
    private static void MultipleMidiSources(Action<bool, string> check, Action pump)
    {
        using var engine = new NotaEngine();
        int a = engine.AddInstrumentTrack(), b = engine.AddInstrumentTrack(), receiver = engine.AddInstrumentTrack();
        engine.SetTrackName(a, "Alpha"); engine.SetTrackName(b, "Beta"); engine.SetTrackName(receiver, "Receiver");
        engine.MidiTestPortAdd("Keys");
        ushort channels = MidiInputRoute.Mask(new[] { 2, 7 });
        engine.SetTrackMidiInputs(receiver, new MidiInputList(false, MidiInputRoute.AllChannels,
            [new MidiInputRoute("test:Keys", channels, "Keys")]));
        engine.SetTrackMidiSources(receiver, [a, b]); engine.ClearUndoHistory();
        var graph = ModularGlobalGraph.Build(engine);
        check(graph.Edges.Where(e => e.Kind == GlobalRouteKind.Midi && e.To.Address.Track == receiver)
            .Select(e => e.From.Address.Track).Order().SequenceEqual(new[] { a, b }),
            "Global projects every source in a MIDI fan-in list as a separate instrument cable");
        check(graph.Nodes.Any(n => n.Title == Loc.T("midi_input.all_inputs") && n.Address.Kind == GlobalNodeKind.Endpoint)
            && graph.Nodes.Any(n => n.Title == Loc.T("modular.global_midi_source") && n.Address.Kind == GlobalNodeKind.Input),
            "Global distinguishes the all-hardware source from each track's MIDI input");
        var pick = MidiInputPick.Compact(engine.RawEngine, receiver, new[] { (a, "Alpha"), (b, "Beta"), (receiver, "Receiver") });
        var current = pick.Items[pick.Current];
        check(current.FromTrack == MidiInputPick.KeepInternalSources && current.Label.Contains("Alpha") && current.Label.Contains("Beta"),
            "compact MIDI In selectors show the complete source list rather than selecting only its first track");
        MidiInputPick.Apply(engine.RawEngine, receiver, current);
        check(engine.GetTrackMidiSources(receiver).SequenceEqual(new[] { a, b }) && !engine.CanUndo
            && engine.GetTrackMidiInputs(receiver).Routes is [{ Uid: "test:Keys", Channels: var mask }] && mask == channels,
            "selecting the current multi-source entry preserves all internal routes and hardware ports/channels without history");
        MidiInputPick.Apply(engine.RawEngine, receiver, pick.Items.Single(i => i.FromTrack == b));
        check(engine.GetTrackMidiSources(receiver).SequenceEqual(new[] { b }) && engine.Undo()
            && engine.GetTrackMidiSources(receiver).SequenceEqual(new[] { a, b }),
            "a legacy single-source pick still replaces the list atomically and undo restores every source");
        var panel = new MidiRoutesPanel(engine);
        var window = new Window { Width = 340, Height = 460, Content = panel };
        window.Show(); pump(); panel.Refresh(true); pump();
        var type = typeof(MidiRoutesPanel);
        const System.Reflection.BindingFlags fields = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var source = (ComboBox)type.GetField("_source", fields)!.GetValue(panel)!;
        var keys = (List<string?>)type.GetField("_sourceKeys", fields)!.GetValue(panel)!;
        source.SelectedIndex = keys.IndexOf("track:" + b); pump();
        var labels = panel.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToArray();
        check(labels.Contains("Receiver") && labels.Contains("Alpha") && labels.Contains("Beta"),
            "filtering MIDI routes by a nonprimary source shows the receiver with both source lines");
        if (Environment.GetEnvironmentVariable("NOTA_GLOBAL_SHOTS") is { Length: > 0 } directory)
        {
            Directory.CreateDirectory(directory);
            using var frame = window.CaptureRenderedFrame(); frame?.Save(Path.Combine(directory, "midi-multiple-sources.png"));
        }
        var timeline = new ArrangementView(engine.RawEngine, engine);
        var inspector = new TrackInspectorView(engine.RawEngine, engine, timeline, _ => Array.Empty<FreezeEntry>(), () => false);
        window.Content = inspector; window.Height = 700; inspector.Show(receiver); pump();
        var chip = inspector.GetVisualDescendants().OfType<Button>()
            .Single(button => button.Content is TextBlock { Text: "Alpha, Beta" });
        Popup? popup = null;
        using (Popup.IsOpenProperty.Changed.AddClassHandler<Popup>((p, _) => { if (p.IsOpen) popup = p; }))
        {
            chip.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); pump();
            var summary = popup?.Child?.GetVisualDescendants().OfType<MenuItem>()
                .SingleOrDefault(item => item.Header is string text && text == "Alpha, Beta");
            check(summary?.IsChecked == true, "the Track inspector shows a selected complete MIDI source list in its actual picker");
            engine.ClearUndoHistory(); summary?.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)); pump();
            check(engine.GetTrackMidiSources(receiver).SequenceEqual(new[] { a, b }) && !engine.CanUndo,
                "choosing the inspector's current multi-source row cannot clear its routes");
            if (popup is not null) popup.IsOpen = false; pump();
        }
        var context = timeline.BuildTrackMenu(chip, receiver)!;
        var midiMenu = context.Items.OfType<MenuItem>().Single(item => item.Items.OfType<MenuItem>()
            .Any(child => child.Header is string text && text == "Alpha, Beta"));
        var currentMenu = midiMenu.Items.OfType<MenuItem>().Single(item => item.Header is string text && text == "Alpha, Beta");
        currentMenu.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        check(currentMenu.IsChecked && engine.GetTrackMidiSources(receiver).SequenceEqual(new[] { a, b }) && !engine.CanUndo,
            "the Arrangement context menu shows and preserves the current multi-source routing");
        midiMenu.Items.OfType<MenuItem>().Single(item => item.Header is string text && text == "Beta")
            .RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        check(engine.GetTrackMidiSources(receiver).SequenceEqual(new[] { b }) && engine.Undo()
            && engine.GetTrackMidiSources(receiver).SequenceEqual(new[] { a, b }),
            "a source chosen in the Arrangement menu replaces the list in one undoable step");
        timeline.AttachEngine(null, null);
        window.Content = panel; window.Height = 460; panel.Refresh(true); pump();
        engine.RemoveTrack(b); engine.ClearUndoHistory(); panel.Refresh(true); pump();
        var missingPick = MidiInputPick.Compact(engine.RawEngine, receiver, new[] { (a, "Alpha"), (receiver, "Receiver") });
        var missingGraph = ModularGlobalGraph.Build(engine);
        check(missingPick.Items[missingPick.Current].FromTrack == MidiInputPick.KeepInternalSources
            && missingPick.Items[missingPick.Current].Label.Contains(Loc.T("midi_input.from_removed_track")),
            "compact selectors retain a missing secondary MIDI source in the current list");
        check(missingGraph.Edges.Any(e => e.Kind == GlobalRouteKind.Midi && e.To.Address.Track == receiver && e.From.Missing),
            "Global shows a missing secondary MIDI source at the disconnected source endpoint");
        check(panel.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text?.Contains(Loc.T("midi_input.from_removed_track")) == true)
            && source.SelectedItem is string selected && selected.Contains(Loc.T("midi_input.from_removed_track")),
            "MIDI routes refreshes a missing secondary source while filtered by that source");
        check(!engine.CanUndo, "reading a missing MIDI source in selectors and routes leaves history unchanged");
        window.Close(); pump();
    }

    private static void BoundaryActivity(Action<bool, string> check, Action pump)
    {
        using var engine = new NotaEngine();
        int source = engine.AddInstrumentTrack(), receiver = engine.AddAudioTrack(), bus = engine.AddReturnTrack();
        engine.SetTrackMainOutput(source, receiver);
        int send = engine.TrackReturnIndex(bus); engine.SetTrackSend(source, send, 0.5f);
        var view = new ModularView(engine.RawEngine, engine);
        var window = new Window { Width = 1000, Height = 650, Content = view };
        window.Show(); view.ShowGlobal(); pump();
        void CaptureActivity(string state)
        {
            if (Environment.GetEnvironmentVariable("NOTA_GLOBAL_SHOTS") is not { Length: > 0 } shots) return;
            Directory.CreateDirectory(shots); pump();
            using var frame = window.CaptureRenderedFrame();
            frame?.Save(Path.Combine(shots, "boundary-activity-" + state + ".png"));
        }
        var block = new float[256];
        engine.RenderOffline(block, 128, 48000);
        view.Tick(true);
        var main = view.EdgeList.Single(e => e.Global is { Kind: GlobalRouteKind.Main } r && r.From.Address.Track == source);
        var sendEdge = view.EdgeList.Single(e => e.Global is { Kind: GlobalRouteKind.Send } r && r.From.Address.Track == source);
        check(main.Activity == 0 && sendEdge.Activity == 0,
            "Global silent main/send cables remain inactive even when the UI reports playback");
        CaptureActivity("silent");
        engine.TrackNoteOn(source, 60, 0.9f);
        for (int i = 0; i < 4; ++i) engine.RenderOffline(block, 128, 48000);
        view.Tick(false);
        check(main.Activity > 0.001f && sendEdge.Activity == main.Activity * 0.5f,
            "Global main/send activity follows actual stopped live audio and the send gain");
        CaptureActivity("live");
        engine.SetTrackSend(source, send, 0); engine.RenderOffline(block, 128, 48000); view.Tick(false);
        check(sendEdge.Activity == 0 && main.Activity > 0.001f,
            "a send fader at zero immediately clears cable activity without muting the main cable");
        engine.SetTrackMute(source, true); engine.RenderOffline(block, 128, 48000); view.Tick(false);
        check(main.Activity == 0 && sendEdge.Activity == 0,
            "Global boundary activity clears on actual muted output");
        window.Close(); pump();
    }

    private static void FixedCableActivity(Action<bool, string> check, Action pump)
    {
        using var engine = new NotaEngine { HybridBuffering = HybridBufferMode.Off };
        int track = engine.AddInstrumentTrack(), chord = engine.AddMidiEffect(track, 1);
        int rack = engine.AddBuiltinDevice(track, 5);
        int child = engine.RackDevAddChainDevice(track, rack, 0, 4);
        engine.RackDevSetDryWet(track, rack, 1);
        engine.RackDevChainDeviceParamSet(track, rack, 0, child, 6, 1); // Utility Mute
        var view = new ModularView(engine.RawEngine, engine);
        var window = new Window { Width = 1000, Height = 650, Content = view };
        window.Show(); view.ShowGlobal(); pump();
        var fixedEdges = view.EdgeList.Where(e => e.Global?.Kind == GlobalRouteKind.Fixed).ToArray();
        var midi = fixedEdges.Single(e => e.From.Global is { Address.Kind: GlobalNodeKind.MidiEffect, Address.Slot: var slot } && slot == chord);
        var localMidi = fixedEdges.Single(e => e.From.Global?.Address.Kind == GlobalNodeKind.Input
            && e.From.Global.Address.Track == track);
        var processorIn = fixedEdges.Single(e => e.From.Global?.Address.Kind == GlobalNodeKind.Instrument);
        var processorOut = fixedEdges.Single(e => e.From.Global is { Address.Kind: GlobalNodeKind.AudioEffect, Address.Chain: 0 });
        var rackOut = fixedEdges.Single(e => e.From.Global?.Address.Kind == GlobalNodeKind.RackOutput);
        var block = new float[512];
        engine.RenderOffline(block, 256, 48000); view.Tick(true);
        check(midi.Activity == 0 && processorIn.Activity == 0 && processorOut.Activity == 0,
            "fixed device cables stay still on a silent project");
        engine.TrackNoteOn(track, 60, 0.9f);
        for (int i = 0; i < 4; ++i) engine.RenderOffline(block, 256, 48000);
        view.Tick(false);
        check(localMidi.Activity == 1 && midi.Activity == 1 && processorIn.Activity > 0.001f && processorOut.Activity == 0 && rackOut.Activity == 0,
            "fixed MIDI and audio cables show stopped live input before a muted rack child and silence after it");
        engine.RackDevChainDeviceParamSet(track, rack, 0, child, 6, 0);
        for (int i = 0; i < 16; ++i) engine.RenderOffline(block, 256, 48000);
        view.Tick(false);
        check(processorOut.Activity > 0.001f && rackOut.Activity > 0.001f,
            "the internal child and rack output cables follow their own resumed audio");
        window.Close(); pump();
    }

    private static void MidiCableActivity(Action<bool, string> check, Action pump)
    {
        using var engine = new NotaEngine();
        int source = engine.AddInstrumentTrack(), receiver = engine.AddInstrumentTrack();
        engine.SetTrackMidiSources(receiver, new[] { source });
        var view = new ModularView(engine.RawEngine, engine);
        var window = new Window { Width = 1000, Height = 650, Content = view };
        window.Show(); view.ShowGlobal(); pump();
        var cable = view.EdgeList.Single(e => e.Global is { Kind: GlobalRouteKind.Midi });
        var block = new float[256];
        view.Tick(true);
        check(cable.Activity == 0, "Global MIDI cable stays inactive during silent playback");
        engine.TrackNoteOn(source, 60, 0.9f);
        engine.RenderOffline(block, 128, 48000);
        engine.TrackNoteOff(source, 60);
        engine.RenderOffline(block, 128, 48000);
        engine.RenderOffline(block, 128, 48000);
        view.Tick(false);
        ulong serial = engine.RoutingMidiOutputSerial(source, cable.Global!.From.TrackId);
        check(cable.Activity == 1 && serial >= 2 && engine.RoutingMidiOutputSerial(source, 0) == 0,
            "Global MIDI cable catches stopped live note on/off between UI ticks and validates source identity");
        engine.RenderOffline(block, 128, 48000);
        check(engine.RoutingMidiOutputSerial(source, cable.Global.From.TrackId) == serial,
            "silent callbacks do not restart the Global MIDI pulse");
        window.Close(); pump();
    }

    public static void Run(Action<bool, string> check, Action pump)
    {
        MultipleMidiSources(check, pump);
        BoundaryActivity(check, pump);
        FixedCableActivity(check, pump);
        MidiCableActivity(check, pump);
        using var engine = new NotaEngine();
        int track = engine.AddInstrumentTrack();
        engine.SetTrackName(track, "Rack owner");
        check(engine.SetTrackBuiltinInstrument(track, 3), "Global fixture installs an Instrument Rack");
        int chain = engine.RackAddChain(track, 6);
        int nested = engine.RackAddChain(track, 4);
        int nestedAddress = RackMacroMapping.NestedRackBase - nested;
        int pad = engine.RackDevAddChain(track, nestedAddress, 0);
        engine.RackDevAddChainDevice(track, nestedAddress, pad, 2);
        int child = engine.RackAddChainDevice(track, chain, 1);
        int chainMidi = engine.RackChainMidiAdd(track, chain, 0);
        int midi = engine.AddMidiEffect(track, 2);
        int midiRack = engine.AddMidiEffect(track, 6);
        engine.AddBuiltinDevice(track, 5); // audio and MIDI rack may both occupy slot zero after a move
        int midiChain = engine.MidiRackAddChain(track, midiRack);
        engine.MidiRackChainDeviceAdd(track, midiRack, midiChain, 1);
        engine.MidiRackSetMode(track, midiRack, 2);
        engine.MidiRackSetChainSelect(track, midiRack, midiChain, 17, 31);
        engine.MidiRackSetSelector(track, midiRack, 0.25f);
        int audio = engine.AddAudioTrack();
        int effectRack = engine.AddBuiltinDevice(audio, 5);
        int c0 = engine.RackDevAddChain(audio, effectRack, 0);
        int c1 = engine.RackDevAddChain(audio, effectRack, 0);
        engine.RackDevAddChainDevice(audio, effectRack, c0, 1);
        engine.RackDevAddChainDevice(audio, effectRack, c1, 2);
        engine.RackDevSetDryWet(audio, effectRack, 0.25f);
        int emptyRack = engine.AddBuiltinDevice(audio, 5);
        while (engine.RackDevChainCount(audio, emptyRack) > 0) engine.RackDevRemoveChain(audio, emptyRack, 0);
        int group = engine.AddGroupTrack(); engine.SetTrackGroup(track, group);
        int ret = engine.AddReturnTrack(); engine.SetTrackSend(track, 0, 0.5f);
        engine.SetTrackMidiSource(track, engine.AddInstrumentTrack());
        int dragTrack = engine.AddAudioTrack();
        engine.SetTrackName(dragTrack, "Drag order");
        int firstEffect = engine.AddBuiltinDevice(dragTrack, 1);
        int secondEffect = engine.AddBuiltinDevice(dragTrack, 4);
        int mod = engine.ModulatorAdd(track, 0);
        int math = engine.ModulatorAdd(track, 5);
        int scope = engine.ModulatorAdd(track, 6);
        engine.ModulatorSet(track, math, 10, mod);
        engine.ModulatorSet(track, scope, 10, math);
        engine.CvLinkAddNested(track, 0, mod, -1, -1, -1, -1, 0, -1, -1, chain, child, 0);
        engine.CvLinkAddNested(track, 1, -1, -1, chain, child, 0, 0, audio, effectRack, c0, 0, 0);
        engine.RackChainSetSidechainKey(audio, effectRack, c0, 0, new NestedSidechain(track, true, 0, 1), chain);

        ulong midiId = engine.RoutingObjectId(track, -1, -1, 2, midi);
        ulong childId = engine.RoutingObjectId(track, -1, chain, 1, child);
        ulong chainMidiId = engine.RoutingObjectId(track, -1, chain, 2, chainMidi);
        check(midiId != 0 && childId != 0 && chainMidiId != 0, "native Global identity covers top-level and rack-child MIDI/audio devices");
        check(engine.RoutingObjectId(track, -1, 9999, 1, 0) == 0 && engine.RoutingObjectId(track, -1, chain, 2, -1) == 0,
            "invalid identity addresses return zero rather than another slot's identity");
        engine.ClearUndoHistory();
        var graph = ModularGlobalGraph.Build(engine);
        check(!engine.CanUndo, "building the Global projection does not mutate project history");
        check(graph.Nodes.Select(n => n.Key).Distinct().Count() == graph.Nodes.Count, "all Global node keys are unique, including nested boundaries");
        check(graph.Nodes.Any(n => n.Address.Track == engine.MasterTrackId) && graph.Nodes.Any(n => n.Address.Track == group)
            && graph.Nodes.Any(n => n.Address.Track == ret), "Global includes groups, returns and Master");
        check(graph.Nodes.Any(n => n.Address.Track == track && n.Address.Rack == nestedAddress && n.Address.Kind == GlobalNodeKind.AudioEffect),
            "nested Drum Rack child effect is visible without opening a track or rack");
        check(graph.Nodes.Any(n => n.Address.Track == track && n.Address.Rack == -1000 - midiRack && n.Address.Kind == GlobalNodeKind.MidiEffect),
            "MIDI Effect Rack internal device is visible");
        check(graph.Edges.All(e => e.From.Ports.Any(p => p.Output && p.Key == e.FromPort) && e.To.Ports.Any(p => !p.Output && p.Key == e.ToPort)),
            "every projected cable joins actual typed input/output ports");
        check(graph.Edges.Any(e => e.From.Address is { Kind: GlobalNodeKind.AudioEffect, Slot: var s, Track: var owner, Chain: -1 }
            && owner == audio && s == emptyRack && e.FromPort == "dry" && e.From.Ports.Any(p => p.Key == "dry" && p.Label == Loc.T("modular.global_pass_through"))),
            "an empty Audio Effect Rack shows its real pass-through path even at fully wet");
        check(graph.Edges.Any(e => e.From.Address is { Kind: GlobalNodeKind.AudioEffect, Slot: var s, Track: var owner, Chain: -1 }
            && owner == audio && s == effectRack && e.FromPort == "dry" && e.To.Detail == Loc.F("modular.global_rack_mix", 25, 100)),
            "Audio Effect Rack exposes its dry branch and wet/gain output settings");
        check(graph.Nodes.Any(n => n.Address is { Kind: GlobalNodeKind.Chain, Rack: var rack } && rack == -1000 - midiRack
            && n.Detail.Contains(Loc.F("modular.global_select_range", 17, 31)))
            && graph.Edges.Any(e => e.From.Address is { Kind: GlobalNodeKind.MidiEffect, Slot: var s, Chain: -1 } && s == midiRack
                && e.FromPort == "thru" && e.From.Ports.Any(p => p.Key == "thru" && p.Label == Loc.T("modular.global_unmatched_notes"))),
            "Select MIDI Rack shows its chain range and labels thru as unmatched notes, rather than duplicating all input");
        check(graph.Edges.Where(e => e.From.Address.Track == track && e.To.Address.Track == group).Any(e => e.Kind == GlobalRouteKind.Main)
            && graph.Edges.Any(e => e.From.Address.Track == track && e.To.Address.Track == ret && e.Kind == GlobalRouteKind.Send),
            "main group output and parallel return send remain distinct routes");
        engine.SetTrackMainOutput(track, audio);
        var explicitMain = ModularGlobalGraph.Build(engine);
        check(explicitMain.Edges.Any(e => e.Kind == GlobalRouteKind.Main && e.From.Address.Track == track && e.To.Address.Track == audio)
            && !explicitMain.Edges.Any(e => e.Kind == GlobalRouteKind.Main && e.From.Address.Track == track && e.To.Address.Track == group)
            && explicitMain.Edges.Any(e => e.Kind == GlobalRouteKind.Send && e.From.Address.Track == track && e.To.Address.Track == ret),
            "Global follows an explicit main destination independently of group membership and parallel sends");
        engine.SetTrackMainOutput(track, -1);
        check(!ModularGlobalGraph.Build(engine).Edges.Any(e => e.Kind == GlobalRouteKind.Main && e.From.Address.Track == track),
            "Global shows no implicit Master cable when the main output is disconnected");
        int deletedDestination = engine.AddAudioTrack();
        engine.SetTrackMainOutput(track, deletedDestination); engine.RemoveTrack(deletedDestination);
        check(ModularGlobalGraph.Build(engine).Edges.Any(e => e.Kind == GlobalRouteKind.Main && e.From.Address.Track == track && e.To.Missing),
            "Global marks a removed main destination as missing rather than rerouting it to Master");
        engine.SetTrackMainOutput(track, -2);
        check(graph.Edges.Any(e => e.From.Address.Track != track && e.To.Address.Track == track && e.Kind == GlobalRouteKind.Midi),
            "internal MIDI route reaches the receiving instrument separately from its MIDI FX chain");
        check(graph.Edges.Count(e => e.Kind == GlobalRouteKind.Cv) == 4
            && graph.Edges.Any(e => e.Kind == GlobalRouteKind.Cv && e.From.Address.Chain == chain && e.To.Address.Track == audio),
            "Global includes nested parameter CV routes and Math/Scope input connections");
        check(graph.Edges.Any(e => e.Kind == GlobalRouteKind.Sidechain && e.TapPre && e.SourcePart == chain
            && e.From.Address.Kind == GlobalNodeKind.Instrument && e.From.Address.Chain == chain && e.To.Address.Rack == effectRack),
            "a part's pre-effects sidechain starts at its actual chain instrument output");
        var rootAccess = new GlobalDeviceAccess(engine.RawEngine, graph.Nodes.First(n => n.Address is { Track: var owner, Kind: GlobalNodeKind.AudioEffect, Chain: -1, Slot: 0 } && owner == dragTrack));
        var childAccess = new GlobalDeviceAccess(engine.RawEngine, graph.Nodes.First(n => n.Address is { Track: var owner, Kind: GlobalNodeKind.AudioEffect, Rack: -1, Chain: var c, Slot: 0 } && owner == track && c == chain));
        var instrumentAccess = new GlobalDeviceAccess(engine.RawEngine, graph.Nodes.First(n => n.Address is { Track: var owner, Kind: GlobalNodeKind.Instrument, Rack: -1, Chain: var c } && owner == track && c == chain));
        float macro = engine.PluginParamGet(track, -1, 0);
        rootAccess.Set(0, -23); childAccess.Set(0, -19); instrumentAccess.Set(0, 0.37f);
        check(Math.Abs(engine.DeviceGetParam(dragTrack, firstEffect, 0) + 23) < 1e-4
            && Math.Abs(engine.RackChainDeviceParamGet(track, chain, child, 0) + 19) < 1e-4
            && Math.Abs(engine.RackChainInstrumentParamGet(track, chain, 0) - 0.37f) < 1e-4
            && engine.PluginParamGet(track, -1, 0) == macro,
            "Global parameter editors independently address their owning track, rack child and chain instrument");
        childAccess.ToggleBypass();
        check(engine.RackChainDeviceBypassed(track, chain, child) && !engine.DeviceBypassed(dragTrack, firstEffect),
            "Global child bypass does not change a same-index device on another track");
        childAccess.ToggleBypass();

        string key = graph.Nodes.Single(n => n.Address.Track == track && n.Address.Kind == GlobalNodeKind.MidiEffect && n.Address.Chain < 0 && n.Address.Slot == midi).Key;
        engine.MoveMidiEffect(track, midi, midiRack);
        var moved = ModularGlobalGraph.Build(engine);
        check(moved.Nodes.Any(n => n.Key == key && n.Address.Slot == midiRack), "moving a MIDI effect retains its Global identity");
        check(moved.Nodes.Select(n => n.Key).Distinct().Count() == moved.Nodes.Count
            && moved.Nodes.Where(n => n.Address.Track == track && n.Address.Kind == GlobalNodeKind.RackOutput && n.Address.Chain < 0 && n.Address.Slot == 0)
                .Select(n => n.PersistenceSuffix).Distinct().Count() == 2,
            "audio and MIDI rack output boundaries keep separate runtime and saved identities when both occupy slot zero");
        engine.RackAddChainDevice(track, chain, 2);
        engine.RackMoveChainDevice(track, chain, child, 1);
        check(engine.RoutingObjectId(track, -1, chain, 1, 1) == childId, "moving a rack child retains its Global identity");
        float replacement = engine.RackChainDeviceParamGet(track, chain, 0, 0);
        childAccess.Set(0, 0.9f); childAccess.ToggleBypass();
        check(!childAccess.IsCurrent && engine.RackChainDeviceParamGet(track, chain, 0, 0) == replacement
            && !engine.RackChainDeviceBypassed(track, chain, 0),
            "an old Global editor rejects writes after its slot is occupied by a different device");

        // Serial rack topology must connect complete chains, rather than rendering parallel fan-out.
        engine.RackDevSetMode(audio, effectRack, 1);
        var serial = ModularGlobalGraph.Build(engine);
        check(serial.Edges.Any(e => e.From.Address.Track == audio && e.From.Address.Kind == GlobalNodeKind.Chain
            && e.From.Address.Chain == c0 && e.To.Address.Kind == GlobalNodeKind.Chain && e.To.Address.Chain == c1),
            "Serial Audio Effect Rack connects chain output to the next chain input");
        var view = new ModularView(engine.RawEngine, engine);
        var window = new Window { Width = 1400, Height = 900, Content = view }; window.Show(); view.ShowGlobal(); pump();
        check(view.Nodes.Count == serial.Nodes.Count && view.EdgeList.Count == serial.Edges.Count,
            "the real canvas materializes every Global node and cable");
        check(view.EdgeList.All(e => e.FromPort >= 0 && e.ToPort >= 0), "Global cables anchor to explicit indexed ports");
        var childNode = view.Nodes.First(n => n.Global?.ObjectId == childId);
        view.ShowGlobalDeviceEditor(childNode); pump();
        const System.Reflection.BindingFlags Private = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var inspectorField = typeof(ModularView).GetField("_globalInspector", Private)!;
        var inspector = (Flyout)inspectorField.GetValue(view)!;
        var inspectorContent = (StackPanel)inspector.Content!;
        var parameterList = inspectorContent.Children.OfType<ListBox>().Single();
        var parameterSlider = parameterList.GetVisualDescendants().OfType<SliderTrack>().First();
        float oldChildValue = engine.RackChainDeviceParamGet(track, chain, 1, 0);
        float oldRootValue = engine.DeviceGetParam(dragTrack, firstEffect, 0);
        typeof(SliderTrack).GetMethod("Nudge", Private)!.Invoke(parameterSlider, [0.07]); pump();
        check(engine.RackChainDeviceParamGet(track, chain, 1, 0) != oldChildValue
            && engine.DeviceGetParam(dragTrack, firstEffect, 0) == oldRootValue,
            "the realized Global parameter slider writes the nested device rather than a same-index root effect");
        var parameterSearch = inspectorContent.Children.OfType<TextBox>().Single();
        parameterSearch.Text = "no parameter matches this query"; pump();
        check(parameterList.ItemCount == 0, "Global parameter search removes nonmatching controls");
        parameterSearch.Text = ""; pump();
        engine.RackMoveChainDevice(track, chain, 1, 0);
        float nowAtOldSlot = engine.RackChainDeviceParamGet(track, chain, 1, 0);
        typeof(SliderTrack).GetMethod("Nudge", Private)!.Invoke(parameterSlider, [0.04]);
        view.Tick(false); pump();
        check(inspectorField.GetValue(view) is null && engine.RackChainDeviceParamGet(track, chain, 1, 0) == nowAtOldSlot,
            "a device move closes its old Global inspector and stale controls cannot edit its replacement");
        var mathInput = view.EdgeList.First(e => e.Global?.ModInputField == 10 && e.Global.To.Address.Slot == math);
        typeof(ModularView).GetMethod("RemoveModInputEdge", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(view, [mathInput]); pump();
        check(engine.ModulatorGet(track, math, 10) == -1 && engine.ModulatorGet(track, scope, 10) == math,
            "disconnecting a Global Math input edits its owning track and leaves the Scope connection alone");
        var audioFilter = view.GetVisualDescendants().OfType<ToggleButton>().First(b => Equals(b.Content, Loc.T("modular.global_audio")));
        int edgeCount = view.EdgeList.Count;
        audioFilter.IsChecked = false; audioFilter.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); pump();
        check(view.Nodes.Any(n => !n.View.IsVisible) && view.EdgeList.Count == edgeCount && engine.GetTrackSend(track, 0) == 0.5f,
            "signal filtering changes visibility without changing routes or send levels");
        audioFilter.IsChecked = true; audioFilter.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); pump();
        var search = view.GetVisualDescendants().OfType<TextBox>().First(b => b.PlaceholderText == Loc.T("modular.global_search"));
        search.Text = "Rack owner"; pump();
        check(view.Nodes.Single(n => n.Selected).Global?.Address.Track == track && view.Scale >= 0.85,
            "search selects the owning track and makes its result readable");
        search.Text = "";
        typeof(ModularView).GetMethod("FitNow", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(view, null); pump();
        var dragNode = view.Nodes.First(n => n.Global?.Address is { Track: var owner, Kind: GlobalNodeKind.AudioEffect, Chain: -1, Slot: 0 } && owner == dragTrack);
        search.Text = "Drag order"; pump();
        var start = dragNode.View.TranslatePoint(new Avalonia.Point(30, 12), window)!.Value;
        var original = dragNode.World;
        ulong deviceId = engine.RoutingObjectId(dragTrack, -1, -1, 1, firstEffect);
        ulong nextId = engine.RoutingObjectId(dragTrack, -1, -1, 1, secondEffect);
        Console.WriteLine($"  (Global drag: start {start}, node {original}, zoom {view.Scale}, hit {window.InputHitTest(start)?.GetType().Name})");
        window.MouseMove(start); window.MouseDown(start, MouseButton.Left);
        pump();
        window.MouseMove(start + new Avalonia.Vector(500, 50));
        window.MouseUp(start + new Avalonia.Vector(500, 50), MouseButton.Left); pump();
        check(dragNode.World.X > original.X + 310 && engine.RoutingObjectId(dragTrack, -1, -1, 1, firstEffect) == deviceId
            && engine.RoutingObjectId(dragTrack, -1, -1, 1, secondEffect) == nextId,
            $"dragging a Global device changes layout without reordering its processing chain ({original} → {dragNode.World})");
        string bundle = Path.Combine(Path.GetTempPath(), "nota-global-layout-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(bundle);
        try
        {
            var doc = ProjectService.Capture(engine, new TransportState(120, 0, false, false), new List<string>());
            ProjectService.Save(doc, bundle, engine);
            view.SaveLayout(bundle);
            using var restoredEngine = new NotaEngine();
            ProjectService.Apply(ProjectService.Load(bundle), restoredEngine, bundle);
            var restoredView = new ModularView(restoredEngine.RawEngine, restoredEngine);
            var restoredWindow = new Window { Width = 1400, Height = 900, Content = restoredView };
            restoredWindow.Show(); restoredView.LoadLayout(bundle); restoredView.ShowGlobal(); pump();
            int audioIndex = Enumerable.Range(0, engine.TrackCount).First(i => engine.TryGetTrackInfo(i, out var ti) && ti.Id == dragTrack);
            restoredEngine.TryGetTrackInfo(audioIndex, out var restoredTrack);
            var restoredNode = restoredView.Nodes.First(n => n.Global?.Address is { Track: var owner, Kind: GlobalNodeKind.AudioEffect, Chain: -1 } && owner == restoredTrack.Id);
            check(restoredNode.World == dragNode.World && restoredNode.Id != dragNode.Id,
                "Global layout remaps to new live device identities after saving and reopening a project");
            typeof(ModularView).GetMethod("ZoomAround", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(restoredView, [new Point(500, 400), 0.5]);
            restoredView.LoadLayout(bundle); restoredView.Refresh(); pump();
            check(Math.Abs(restoredView.Scale - view.Scale) < 1e-9 && restoredView.Pan == view.Pan,
                "loading while Global is already active restores its saved zoom and pan");
            restoredWindow.Close(); pump();
        }
        finally { Directory.Delete(bundle, true); }
        var keys = view.Nodes.Select(n => n.Id).ToArray();
        var selected = view.Nodes.First(n => n.Global?.Address.Kind == GlobalNodeKind.AudioEffect);
        selected.World = new Avalonia.Point(930, 175);
        selected.Selected = true;
        window.Content = null; window.UpdateLayout();
        var floating = new ModularWindow { Width = 1100, Height = 760 };
        floating.Host.Content = view; view.SetFloating(true); floating.Show(); pump();
        check(view.IsGlobal && keys.SequenceEqual(view.Nodes.Select(n => n.Id)) && selected.Selected
            && selected.World == new Avalonia.Point(930, 175), "detaching the same Global view preserves graph, selection and node positions");
        floating.WindowClosed += () => { window.Content = view; view.SetFloating(false); };
        floating.Close(); pump();
        check(ReferenceEquals(window.Content, view) && floating.Host.Content is null && view.IsGlobal,
            "closing Modular detaches the old host before re-docking the same view");
        window.Close(); pump();
        MainPatching(check, pump);
        SendPatching(check, pump);
        MidiPatching(check, pump);
        GlobalSidechainChecks.Run(check, pump);
        GlobalCvChecks.Run(check, pump);
    }

    private static void MidiPatching(Action<bool, string> check, Action pump)
    {
        using var engine = new NotaEngine();
        int a = engine.AddInstrumentTrack(), b = engine.AddInstrumentTrack(), c = engine.AddInstrumentTrack();
        int receiver = engine.AddInstrumentTrack(), audio = engine.AddAudioTrack();
        engine.SetTrackName(a, "Alpha"); engine.SetTrackName(b, "Beta"); engine.SetTrackName(c, "Gamma");
        engine.MidiTestPortAdd("Keys"); ushort channels = MidiInputRoute.Mask(new[] { 2, 7 });
        engine.SetTrackMidiInputs(receiver, new MidiInputList(false, MidiInputRoute.AllChannels,
            [new MidiInputRoute("test:Keys", channels, "Keys")]));
        engine.SetTrackMidiSources(receiver, [b]);
        var view = new ModularView(engine.RawEngine, engine); var window = new Window { Width = 1200, Height = 760, Content = view };
        window.Show(); view.ShowGlobal(); pump();
        const System.Reflection.BindingFlags Private = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        ModularView.GNode Source(int id) => view.Nodes.Single(n => n.Global?.Address.Track == id
            && n.Global.Ports.Any(p => p.Output && p.Purpose == GlobalRouteKind.Midi));
        ModularView.GNode Target() => view.Nodes.Single(n => n.Global?.Address.Track == receiver
            && n.Global.Ports.Any(p => !p.Output && p.Purpose == GlobalRouteKind.Midi));
        ModularView.GEdge Cable(int id) => view.EdgeList.Single(e => e.Global is { Kind: GlobalRouteKind.Midi } g
            && g.From.Address.Track == id && g.To.Address.Track == receiver);
        var from = Source(a); var to = Target();
        foreach (var n in view.Nodes) n.View.IsVisible = n == from || n == to;
        from.World = new Point(100, 80); to.World = new Point(650, 80);
        foreach (var n in new[] { from, to }) { Canvas.SetLeft(n.View, n.World.X); Canvas.SetTop(n.View, n.World.Y); }
        typeof(ModularView).GetField("_scale", Private)!.SetValue(view, 1.0);
        typeof(ModularView).GetField("_pan", Private)!.SetValue(view, new Vector());
        typeof(ModularView).GetMethod("ApplyTransform", Private)!.Invoke(view, null); pump();
        int oi = from.Global!.Ports.Where(p => p.Output).ToList().FindIndex(p => p.Purpose == GlobalRouteKind.Midi);
        int ii = to.Global!.Ports.Where(p => !p.Output).ToList().FindIndex(p => p.Purpose == GlobalRouteKind.Midi);
        var start = from.View.TranslatePoint(new Point(from.NodeWidth - 2, from.PortY(oi)), window)!.Value;
        var end = to.View.TranslatePoint(new Point(2, to.PortY(ii)), window)!.Value;
        engine.ClearUndoHistory();
        window.MouseMove(start); window.MouseDown(start, MouseButton.Left); pump();
        window.MouseMove(end); window.MouseUp(end, MouseButton.Left); pump();
        check(engine.GetTrackMidiSources(receiver).SequenceEqual(new[] { b, a }) && engine.CanUndo,
            "dragging a MIDI output into MIDI In adds one source and preserves the existing source");
        check(engine.Undo() && !engine.CanUndo && engine.GetTrackMidiSources(receiver).SequenceEqual(new[] { b }),
            "one undo removes only the newly patched MIDI source");
        engine.Redo(); view.Refresh(); pump(); engine.ClearUndoHistory();
        var oldCable = Cable(a);
        typeof(ModularView).GetMethod("ShowGlobalMidiEditor", Private)!.Invoke(view, [oldCable]); pump();
        var flyout = (Flyout)typeof(ModularView).GetField("_globalRouteInspector", Private)!.GetValue(view)!;
        var content = (StackPanel)flyout.Content!;
        var picker = content.Children.OfType<ComboBox>().Single();
        if (Environment.GetEnvironmentVariable("NOTA_GLOBAL_SHOTS") is { Length: > 0 } shots)
        { using var frame = window.CaptureRenderedFrame(); frame?.Save(Path.Combine(shots, "midi-cable-inspector.png")); }
        picker.SelectedIndex = picker.Items.Cast<string>().ToList().IndexOf("Gamma"); pump();
        check(engine.GetTrackMidiSources(receiver).SequenceEqual(new[] { b, c }) && engine.Undo()
            && !engine.CanUndo && engine.GetTrackMidiSources(receiver).SequenceEqual(new[] { b, a }),
            "the MIDI cable inspector replaces one source atomically; undo restores the complete list");
        content.Children.OfType<Button>().Single().RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); pump();
        check(engine.GetTrackMidiSources(receiver).SequenceEqual(new[] { b, a }) && !engine.CanUndo,
            "a closed MIDI cable inspector cannot remove a route restored by undo");
        view.Refresh(); pump(); var edge = Cable(a);
        view.SelectEdge(edge); view.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Delete }); pump();
        check(engine.GetTrackMidiSources(receiver).SequenceEqual(new[] { b })
            && engine.GetTrackMidiInputs(receiver).Routes is [{ Channels: var mask }] && mask == channels
            && engine.Undo() && engine.GetTrackMidiSources(receiver).SequenceEqual(new[] { b, a }),
            "MIDI cable disconnect preserves other sources and hardware channel filters in one undo step");
        view.Refresh(); pump(); engine.ClearUndoHistory();
        var bad = view.Nodes.Single(n => n.Global?.Address is { Kind: GlobalNodeKind.Input, Track: var id } && id == audio);
        check(!view.ConnectGlobalMidi(Source(a), bad, bad.Global!.Ports.First(p => !p.Output)) && !engine.CanUndo,
            "a MIDI patch rejected by an audio input leaves routing and history unchanged");
        typeof(ModularView).GetMethod("ShowGlobalMidiEditor", Private)!.Invoke(view, [Cable(a)]); pump();
        var staleInspector = (Flyout)typeof(ModularView).GetField("_globalRouteInspector", Private)!.GetValue(view)!;
        var stalePicker = ((StackPanel)staleInspector.Content!).Children.OfType<ComboBox>().Single();
        engine.SetTrackMidiSources(receiver, [a]); engine.ClearUndoHistory();
        stalePicker.SelectedIndex = stalePicker.Items.Cast<string>().ToList().IndexOf("Gamma"); pump();
        check(engine.GetTrackMidiSources(receiver).SequenceEqual(new[] { a }) && !engine.CanUndo
            && stalePicker.SelectedItem is "Alpha",
            "a reconnect from an outdated MIDI source list preserves the current routes and restores the displayed source");
        staleInspector.Hide(); view.Refresh(); pump();
        var staleSource = Source(a); var target = Target(); var input = target.Global!.Ports.Single(p => !p.Output && p.Purpose == GlobalRouteKind.Midi);
        engine.AddMidiEffect(a, 0); engine.ClearUndoHistory();
        check(!view.ConnectGlobalMidi(staleSource, target, input) && !engine.CanUndo,
            "a stale pre-effect MIDI output cannot pretend to patch the current post-effect source boundary");
        window.Close(); pump();
    }

    private static void SendPatching(Action<bool, string> check, Action pump)
    {
        using var engine = new NotaEngine();
        int source = engine.AddAudioTrack(), unused = engine.AddReturnTrack(), r0 = engine.AddReturnTrack(), r1 = engine.AddReturnTrack();
        int plain = engine.AddAudioTrack();
        var view = new ModularView(engine.RawEngine, engine);
        var window = new Window { Width = 1200, Height = 760, Content = view }; window.Show(); view.ShowGlobal(); pump();
        const System.Reflection.BindingFlags Private = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        float Level(int from, int ret) => engine.GetTrackSend(from, engine.TrackReturnIndex(ret));
        ModularView.GEdge Cable(int from, int ret) => view.EdgeList.Single(e => e.Global is { Kind: GlobalRouteKind.Send } g && g.From.Address.Track == from && g.To.Address.Track == ret);
        (Point Start, Point End) Arrange(int a, int b)
        {
            var from = view.Nodes.Single(n => n.Global?.Address is { Kind: GlobalNodeKind.Output, Track: var t } && t == a);
            var to = view.Nodes.Single(n => n.Global?.Address is { Kind: GlobalNodeKind.Input, Track: var t } && t == b);
            foreach (var n in view.Nodes) n.View.IsVisible = n == from || n == to;
            from.World = new Point(100, 80); to.World = new Point(650, 80);
            foreach (var n in new[] { from, to }) { Canvas.SetLeft(n.View, n.World.X); Canvas.SetTop(n.View, n.World.Y); }
            typeof(ModularView).GetField("_scale", Private)!.SetValue(view, 1.0);
            typeof(ModularView).GetField("_pan", Private)!.SetValue(view, new Vector());
            typeof(ModularView).GetMethod("ApplyTransform", Private)!.Invoke(view, null); pump();
            int output = from.Global!.Ports.Where(p => p.Output).ToList().FindIndex(p => p.Key == "send");
            return (from.View.TranslatePoint(new Point(from.NodeWidth - 2, from.PortY(output)), window)!.Value,
                to.View.TranslatePoint(new Point(2, to.PortY(0)), window)!.Value);
        }
        void Drag(int from, int ret)
        {
            var p = Arrange(from, ret);
            window.MouseMove(p.Start); window.MouseDown(p.Start, MouseButton.Left); pump();
            window.MouseMove(p.End); window.MouseUp(p.End, MouseButton.Left); pump();
        }
        (Flyout Flyout, StackPanel Content) Inspect(int from, int ret)
        {
            var p = Arrange(from, ret);
            var middle = new Point((p.Start.X + p.End.X) / 2, (p.Start.Y + p.End.Y) / 2);
            window.MouseMove(middle); window.MouseDown(middle, MouseButton.Left); window.MouseUp(middle, MouseButton.Left); pump();
            var f = (Flyout)typeof(ModularView).GetField("_globalRouteInspector", Private)!.GetValue(view)!;
            return (f, (StackPanel)f.Content!);
        }
        engine.ClearUndoHistory(); Drag(source, r0);
        check(Level(source, r0) == 1 && engine.GetTrackMainOutput(source) == -2 && engine.CanUndo,
            "dragging the distinct Send port adds a parallel cable without replacing main output");
        engine.ClearUndoHistory();
        var inspector = Inspect(source, r0);
        var slider = inspector.Content.Children.OfType<SliderTrack>().Single();
        typeof(SliderTrack).GetMethod("Nudge", Private)!.Invoke(slider, [-0.4]); pump();
        check(Math.Abs(Level(source, r0) - 0.6f) < 1e-5 && !engine.CanUndo,
            "the send inspector controls its actual Return level and preserves undo-free ordinary fader behavior");
        engine.SetTrackSend(source, engine.TrackReturnIndex(r0), 0.8f); view.Tick(false); pump();
        check(Math.Abs(slider.Norm - 0.8) < 1e-5, "the open send inspector follows levels changed by another control");
        inspector.Content.Children.OfType<ComboBox>().Single().SelectedIndex = 2; pump();
        typeof(SliderTrack).GetMethod("Nudge", Private)!.Invoke(slider, [0.05]);
        check(Level(source, r0) == 0 && Math.Abs(Level(source, r1) - 0.8f) < 1e-5 && engine.CanUndo,
            "the send destination picker reconnects atomically and a closed old slider cannot revive its previous cable");
        check(engine.Undo() && !engine.CanUndo && Math.Abs(Level(source, r0) - 0.8f) < 1e-5 && Level(source, r1) == 0,
            "one undo restores the send's old Return and level");
        inspector.Content.Children.OfType<ComboBox>().Single().SelectedIndex = 0; pump();
        check(Math.Abs(Level(source, r0) - 0.8f) < 1e-5 && Level(source, unused) == 0 && !engine.CanUndo,
            "a closed destination picker cannot reconnect a cable restored by undo");
        view.Refresh(); pump(); Drag(source, r1); engine.ClearUndoHistory();
        Drag(source, plain);
        check(Math.Abs(Level(source, r0) - 0.8f) < 1e-5 && Level(source, r1) == 1 && !engine.CanUndo,
            "a send dropped on an ordinary audio input is rejected without changing either parallel cable");
        inspector = Inspect(source, r0);
        var picker = inspector.Content.Children.OfType<ComboBox>().Single(); picker.SelectedIndex = 2; pump();
        check(picker.SelectedIndex == 1 && Math.Abs(Level(source, r0) - 0.8f) < 1e-5 && Level(source, r1) == 1 && !engine.CanUndo,
            "reconnecting to an already connected Return preserves both existing sends");
        inspector.Flyout.Hide(); view.Refresh(); pump();
        view.SelectEdge(Cable(source, r0)); view.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Delete }); pump();
        check(Level(source, r0) == 0 && Level(source, r1) == 1 && engine.GetTrackMainOutput(source) == -2
            && engine.Undo() && Math.Abs(Level(source, r0) - 0.8f) < 1e-5,
            "Delete disconnects only the selected send and undo restores it without changing main or other sends");
        view.Refresh(); pump(); Drag(r1, r0); engine.ClearUndoHistory(); Drag(r0, r1);
        check(Level(r1, r0) == 1 && Level(r0, r1) == 0 && !engine.CanUndo,
            "Return send ports support acyclic routing and reject a reverse feedback cable");
        var oldBusCable = Cable(source, r1);
        engine.RemoveTrack(unused); engine.ClearUndoHistory();
        check(Level(r1, r0) == 1 && Level(r1, r1) == 0,
            "bus compaction remaps a Return's own sends without creating a self-feedback route");
        check(view.DisconnectGlobalSend(oldBusCable) && Level(source, r1) == 0 && Math.Abs(Level(source, r0) - 0.8f) < 1e-5
            && engine.Undo() && Level(source, r1) == 1,
            "an old send edge resolves its Return identity after bus compaction instead of editing a same-index Return");
        window.Close(); pump();
    }

    private static void MainPatching(Action<bool, string> check, Action pump)
    {
        using var engine = new NotaEngine();
        int source = engine.AddAudioTrack(), receiver = engine.AddAudioTrack(), other = engine.AddAudioTrack();
        engine.AddBuiltinDevice(source, 1);
        var view = new ModularView(engine.RawEngine, engine);
        var window = new Window { Width = 1200, Height = 760, Content = view }; window.Show(); view.ShowGlobal(); pump();
        const System.Reflection.BindingFlags Private = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        (ModularView.GNode From, ModularView.GNode To, Point Start, Point End) Arrange(int a, int b)
        {
            var from = view.Nodes.Single(n => n.Global?.Address is { Kind: GlobalNodeKind.Output, Track: var track } && track == a);
            var to = view.Nodes.Single(n => n.Global?.Address is { Kind: GlobalNodeKind.Input, Track: var track } && track == b);
            foreach (var n in view.Nodes) n.View.IsVisible = n == from || n == to;
            from.World = new Point(100, 80); to.World = new Point(650, 80);
            foreach (var n in new[] { from, to }) { Canvas.SetLeft(n.View, n.World.X); Canvas.SetTop(n.View, n.World.Y); }
            typeof(ModularView).GetField("_scale", Private)!.SetValue(view, 1.0);
            typeof(ModularView).GetField("_pan", Private)!.SetValue(view, new Vector());
            typeof(ModularView).GetMethod("ApplyTransform", Private)!.Invoke(view, null); pump();
            return (from, to,
                from.View.TranslatePoint(new Point(from.NodeWidth - 2, from.PortY(0)), window)!.Value,
                to.View.TranslatePoint(new Point(2, to.PortY(0)), window)!.Value);
        }
        void Drag(Point start, Point end)
        {
            window.MouseMove(start); window.MouseDown(start, MouseButton.Left); pump();
            window.MouseMove(end); window.MouseUp(end, MouseButton.Left); pump();
        }
        var patch = Arrange(source, receiver);
        engine.ClearUndoHistory();
        Drag(patch.Start, patch.End);
        check(engine.GetTrackMainOutput(source) == receiver && !view.Connecting && engine.CanUndo,
            "dragging a real Global main output dot to an input patches authoritative routing");
        var reverse = Arrange(receiver, source);
        Drag(reverse.Start, reverse.End);
        check(engine.GetTrackMainOutput(receiver) == -2 && engine.GetTrackMainOutput(source) == receiver
            && engine.Undo() && !engine.CanUndo && engine.GetTrackMainOutput(source) == -2,
            "a rejected cable cycle preserves both routes and adds no undo step");
        engine.Redo(); view.Refresh(); pump();
        patch = Arrange(source, receiver);
        var fixedDevice = view.Nodes.First(n => n.Global?.Address is { Kind: GlobalNodeKind.AudioEffect, Track: var t } && t == source);
        fixedDevice.World = new Point(650, 300); fixedDevice.View.IsVisible = true;
        Canvas.SetLeft(fixedDevice.View, fixedDevice.World.X); Canvas.SetTop(fixedDevice.View, fixedDevice.World.Y); pump();
        engine.ClearUndoHistory();
        Drag(patch.Start, fixedDevice.View.TranslatePoint(new Point(2, fixedDevice.PortY(0)), window)!.Value);
        check(engine.GetTrackMainOutput(source) == receiver && engine.TrackDeviceCount(source) == 1 && !engine.CanUndo,
            "dropping main audio on a fixed device input preserves the linear chain and existing destination");
        patch = Arrange(source, other);
        window.MouseMove(patch.Start); window.MouseDown(patch.Start, MouseButton.Left); pump();
        check(view.Connecting, "a Global port drag captures the pointer until completion or cancel");
        view.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape }); pump();
        window.MouseUp(patch.End, MouseButton.Left); pump();
        check(!view.Connecting && engine.GetTrackMainOutput(source) == receiver,
            "the shared Cancel binding ends a main cable drag without rerouting");
        var stale = view.EdgeList.Single(e => e.Global is { Kind: GlobalRouteKind.Main, From.Address.Track: var t } && t == source);
        engine.SetTrackMainOutput(source, other); engine.ClearUndoHistory();
        check(!view.DisconnectGlobalMain(stale) && engine.GetTrackMainOutput(source) == other && !engine.CanUndo,
            "a stale selected cable cannot disconnect a newer destination");
        view.Refresh(); pump(); patch = Arrange(source, other);
        // The endpoints are on one horizontal line, so the cubic's middle is their midpoint.
        var cable = new Point((patch.Start.X + patch.End.X) / 2, patch.Start.Y);
        window.MouseMove(cable); window.MouseDown(cable, MouseButton.Left); window.MouseUp(cable, MouseButton.Left); pump();
        var flyout = typeof(ModularView).GetField("_globalRouteInspector", Private)!.GetValue(view) as Flyout;
        check(flyout?.Content is StackPanel, "clicking the actual main cable opens its route inspector");
        if (flyout?.Content is StackPanel content)
        {
            content.Children.OfType<Button>().Single().RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); pump();
        }
        check(engine.GetTrackMainOutput(source) == -1 && engine.Undo() && engine.GetTrackMainOutput(source) == other,
            "the cable inspector disconnects only main audio and one undo restores it");
        view.Refresh(); pump();
        var fixedEdge = view.EdgeList.First(e => e.Global?.Kind == GlobalRouteKind.Fixed);
        engine.ClearUndoHistory(); view.SelectEdge(fixedEdge);
        view.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Delete }); pump();
        check(!engine.CanUndo && engine.TrackDeviceCount(source) == 1,
            "Delete protects fixed linear audio cables and their devices");
        var mainEdge = view.EdgeList.First(e => e.Global is { Kind: GlobalRouteKind.Main, From.Address.Track: var t } && t == source);
        view.SelectEdge(mainEdge);
        view.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Delete }); pump();
        check(engine.GetTrackMainOutput(source) == -1 && engine.CanUndo,
            "the shared Delete binding disconnects the selected editable main cable");
        var oldFrom = view.Nodes.Single(n => n.Global?.Address is { Kind: GlobalNodeKind.Output, Track: var t } && t == source);
        var oldTo = view.Nodes.Single(n => n.Global?.Address is { Kind: GlobalNodeKind.Input, Track: var t } && t == receiver);
        var oldInput = oldTo.Global!.Ports.Single(p => !p.Output && p.Signal == ModularView.PortKind.Audio);
        engine.Reset();
        int newSource = engine.AddAudioTrack(), newReceiver = engine.AddAudioTrack(), newOther = engine.AddAudioTrack();
        engine.SetTrackMainOutput(newSource, newOther); engine.ClearUndoHistory();
        check(newSource == source && newReceiver == receiver
            && !view.ConnectGlobalMain(oldFrom, oldTo, oldInput) && !view.DisconnectGlobalMain(mainEdge)
            && engine.GetTrackMainOutput(newSource) == newOther && !engine.CanUndo,
            "after project reset, old ports and cables reject writes even when new tracks reuse the same numeric ids");
        window.Close(); pump();
    }

    public static void Capture(string directory)
    {
        Directory.CreateDirectory(directory);
        using var engine = new NotaEngine();
        int lead = engine.AddInstrumentTrack();
        engine.SetTrackName(lead, "Lead");
        engine.AddMidiEffect(lead, 0);
        engine.AddBuiltinDevice(lead, 7);
        int bass = engine.AddInstrumentTrack();
        engine.SetTrackName(bass, "Bass layers");
        engine.SetTrackBuiltinInstrument(bass, 3);
        int chain = engine.RackAddChain(bass, 0);
        engine.RackAddChainDevice(bass, chain, 1);
        engine.RackChainMidiAdd(bass, chain, 2);
        int drums = engine.AddAudioTrack();
        engine.SetTrackName(drums, "Drums");
        int comp = engine.AddBuiltinDevice(drums, 1);
        engine.SetDeviceSidechainSource(drums, comp, lead);
        int bus = engine.AddGroupTrack();
        engine.SetTrackName(bus, "Music bus");
        engine.SetTrackGroup(lead, bus);
        engine.SetTrackGroup(bass, bus);
        engine.AddBuiltinDevice(bus, 0);
        int reverb = engine.AddReturnTrack();
        engine.SetTrackName(reverb, "Room");
        engine.AddBuiltinDevice(reverb, 2);
        engine.SetTrackSend(lead, 0, 0.3f);
        engine.SetTrackMidiSource(bass, lead);
        int mod = engine.ModulatorAdd(lead, 0);
        engine.CvLinkAddToTarget(lead, mod, 0, drums, comp, 0);
        foreach (var theme in new[] { "studio-dark", "studio-light", "ember-graphite", "ember-paper" })
        {
            NotaThemeService.Set(new AppearanceChoice(false, theme, theme, theme));
            var view = new ModularView(engine.RawEngine, engine);
            var window = new Window { Width = 1700, Height = 1000, Content = view };
            window.Show();
            view.ShowGlobal();
            for (int i = 0; i < 3; i++) Dispatcher.UIThread.RunJobs();
            using (var frame = window.CaptureRenderedFrame()) frame?.Save(Path.Combine(directory, $"global-{theme}.png"));
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }

    public static void CaptureShortcuts(string directory, Action pump)
    {
        Directory.CreateDirectory(directory);
        NotaThemeService.Set(new AppearanceChoice(false, "studio-dark", "studio-dark", "studio-dark"));
        var preferences = new PreferencesWindow(null!);
        preferences.Show(); preferences.ShowPage("Shortcuts");
        for (int i = 0; i < 8; i++) pump();
        var filter = preferences.GetVisualDescendants().OfType<TextBox>()
            .Single(b => b.PlaceholderText == Loc.T("preferences.filter_shortcuts"));
        filter.Text = "Global"; pump();
        using (var frame = preferences.CaptureRenderedFrame()) frame?.Save(Path.Combine(directory, "shortcuts-global-main.png"));
        filter.Text = "Fit"; pump();
        const System.Reflection.BindingFlags Private = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        typeof(PreferencesWindow).GetMethod("StartCapture", Private)!.Invoke(preferences, ["modular.fit", Nota.Application.Input.KeySlot.Primary]);
        typeof(PreferencesWindow).GetMethod("Propose", Private)!.Invoke(preferences, [Nota.Application.Input.Shortcut.None("F8")]); pump();
        using (var frame = preferences.CaptureRenderedFrame()) frame?.Save(Path.Combine(directory, "shortcuts-main-capture.png"));
        typeof(PreferencesWindow).GetMethod("EndShortcutEdit", Private)!.Invoke(preferences, null);
        preferences.Close(); pump();
    }

    public static void LargeGraph(Action<bool, string> check, Action pump)
    {
        using var engine = new NotaEngine();
        int audibleTrack = -1;
        engine.SetMetronome(false);
        for (int i = 0; i < 32; i++)
        {
            int t = i == 0 ? engine.AddInstrumentTrack() : i == 31 ? engine.AddVoltSynthTrack() : engine.AddAudioTrack();
            if (i == 31) audibleTrack = t;
            engine.SetTrackName(t, $"Large track {i + 1}");
            for (int d = 0; d < 8; d++) engine.AddBuiltinDevice(t, d % 2 == 0 ? 1 : 4);
            if (i == 0)
            {
                engine.SetTrackBuiltinInstrument(t, 3);
                int nested = engine.RackAddChain(t, 4);
                int address = RackMacroMapping.NestedRackBase - nested;
                int pad = engine.RackDevAddChain(t, address, 0);
                engine.RackDevAddChainDevice(t, address, pad, 1);
            }
        }
        var view = new ModularView(engine.RawEngine, engine);
        var window = new Window { Width = 1400, Height = 900, Content = view };
        window.Show(); view.ShowGlobal(); pump();
        int devices = view.Nodes.Count(n => n.Global?.Address.Kind is GlobalNodeKind.AudioEffect or GlobalNodeKind.MidiEffect or GlobalNodeKind.Instrument);
        bool overlap = false;
        for (int i = 0; i < view.Nodes.Count; i++)
            for (int j = i + 1; j < view.Nodes.Count; j++)
                overlap |= new Rect(view.Nodes[i].World, view.Nodes[i].View.Bounds.Size).Intersects(new Rect(view.Nodes[j].World, view.Nodes[j].View.Bounds.Size));
        check(devices >= 256 && !overlap, $"32-track Global with nested rack and {devices} devices automatically lays out without node overlaps");
        if (Environment.GetEnvironmentVariable("NOTA_GLOBAL_SHOTS") is { Length: > 0 } shots)
        {
            Directory.CreateDirectory(shots);
            using var frame = window.CaptureRenderedFrame();
            frame?.Save(Path.Combine(shots, "large-global-fit.png"));
        }
        engine.ClearUndoHistory();
        var firstNode = view.Nodes[0];
        var samples = new List<double>();
        long allocated = GC.GetAllocatedBytesForCurrentThread();
        for (int poll = 0; poll < 10; ++poll)
        {
            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            for (int tick = 0; tick < 8; ++tick) view.Tick(false);
            samples.Add(System.Diagnostics.Stopwatch.GetElapsedTime(start).TotalMilliseconds);
        }
        allocated = GC.GetAllocatedBytesForCurrentThread() - allocated;
        samples.Sort();
        check(ReferenceEquals(firstNode, view.Nodes[0]) && !engine.CanUndo,
            $"unchanged {devices}-device Global polls preserve realized controls/history (median {samples[5]:F2} ms/poll, {allocated / 10240.0:F0} KiB/poll)");
        var search = view.GetVisualDescendants().OfType<TextBox>().First(b => b.PlaceholderText == Loc.T("modular.global_search"));
        search.Text = "Large track 31"; pump();
        check(view.Nodes.Single(n => n.Selected).Global?.Owner == "Large track 31" && view.Scale >= 0.85,
            "large-project search brings the requested track to a usable zoom");
        if (Environment.GetEnvironmentVariable("NOTA_GLOBAL_SHOTS") is { Length: > 0 } directory)
        {
            search.Text = "Drum Rack"; pump();
            using (var frame = window.CaptureRenderedFrame())
                frame?.Save(Path.Combine(directory, "large-global-rack.png"));
            CheckNavigationWhilePlaying(engine, audibleTrack, window, view, check, pump);
        }
        window.Close(); pump();
    }

    private static void CheckNavigationWhilePlaying(NotaEngine engine, int track, Window window, ModularView view,
        Action<bool, string> check, Action pump)
    {
        const int frames = 512, sampleRate = 48000;
        double budgetMs = 1000.0 * frames / sampleRate;
        var block = new float[frames * 2];
        engine.RenderOffline(block, frames, sampleRate);
        engine.Play(); engine.TrackNoteOn(track, 60, 0.8f);
        for (int i = 0; i < 12; ++i) engine.RenderDeviceBlock(block, frames);
        var initialPan = view.Pan;
        double initialScale = view.Scale;
        var zoom = view.GetVisualDescendants().OfType<Button>().First(b => Equals(b.Content, "+"));
        using var stop = new CancellationTokenSource();
        using var running = new ManualResetEventSlim();
        var render = Task.Factory.StartNew(() =>
        {
            int count = 0, silent = 0, late = 0;
            double worstMs = 0;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (!stop.IsCancellationRequested)
            {
                double blockStart = clock.Elapsed.TotalMilliseconds;
                engine.RenderDeviceBlock(block, frames);
                double elapsed = clock.Elapsed.TotalMilliseconds - blockStart;
                worstMs = Math.Max(worstMs, elapsed);
                if (elapsed > budgetMs) ++late;
                if (block.Any(x => !float.IsFinite(x)) || !block.Any(x => Math.Abs(x) > 1e-4f)) ++silent;
                ++count; running.Set();
                double remaining = count * budgetMs - clock.Elapsed.TotalMilliseconds;
                if (remaining >= 1) Thread.Sleep((int)remaining);
            }
            return (count, silent, late, worstMs);
        }, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        try
        {
            if (!running.Wait(TimeSpan.FromSeconds(5))) throw new TimeoutException("Global audio callback did not start.");
            for (int i = 0; i < 12; ++i)
            {
                var from = new Point(500, 300);
                var to = from + new Vector(i % 2 == 0 ? 25 : -15, 8);
                window.MouseMove(from);
                window.MouseDown(from, MouseButton.Middle);
                window.MouseMove(to);
                window.MouseUp(to, MouseButton.Middle);
                if (i == 4) zoom.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                view.Tick(true); pump();
            }
        }
        finally
        {
            stop.Cancel();
            render.GetAwaiter().GetResult();
            engine.TrackNoteOff(track, 60); engine.StopTransport();
        }
        var result = render.Result;
        check(view.Pan != initialPan && view.Scale > initialScale && result.count >= 32 && result.silent == 0 && result.late == 0,
            $"large Global pointer navigation and zoom keep audio flowing ({result.count} blocks, {result.silent} silent, {result.late} late, max {result.worstMs:F2} ms / {budgetMs:F2} ms)");
    }
}
