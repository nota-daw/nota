// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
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
using Nota.Application.Localization;
using Nota.Application.Mosaic;
using Nota.Engine;
using Nota.Infrastructure;

static class GlobalRoutingChecks
{
    internal static ProjectTarget Project(this Engine e) =>
        new(e.Reset, e.Tracks, e.Transport, e.Mixer, e.Midi, e.Session, e.Audio,
            new Nota.Application.Samples.SampleProvenance(e.Tracks));
    private static void MultipleMidiSources(Action<bool, string> check, Action pump)
    {
        using var engine = new Engine();
        var aTrack = engine.Tracks.AddInstrument((InstrumentKind)0);
        var bTrack = engine.Tracks.AddInstrument((InstrumentKind)0);
        var receiverTrack = engine.Tracks.AddInstrument((InstrumentKind)0);
        int a = aTrack.Id, b = bTrack.Id, receiver = receiverTrack.Id;
        aTrack.Name = "Alpha"; bTrack.Name = "Beta"; receiverTrack.Name = "Receiver";
        engine.Midi.AddTestPort("Keys");
        ushort channels = TrackMidiRoute.Mask(new[] { 2, 7 });
        receiverTrack.SetMidiInputs(false, TrackMidiRoute.AllChannels,
            [new TrackMidiRoute("test:Keys", channels, "Keys")]);
        receiverTrack.SetMidiSources([a, b]); engine.History.Clear();
        var graph = ModularGlobalGraph.Build(engine.Tracks, engine.Midi);
        check(graph.Edges.Where(e => e.Kind == GlobalRouteKind.Midi && e.To.Address.Track == receiver)
            .Select(e => e.From.Address.Track).Order().SequenceEqual(new[] { a, b }),
            "Global projects every source in a MIDI fan-in list as a separate instrument cable");
        check(graph.Nodes.Any(n => n.Title == Loc.T("midi_input.all_inputs") && n.Address.Kind == GlobalNodeKind.Endpoint)
            && graph.Nodes.Any(n => n.Title == Loc.T("modular.global_midi_source") && n.Address.Kind == GlobalNodeKind.Input),
            "Global distinguishes the all-hardware source from each track's MIDI input");
        var pick = MidiInputPick.Compact(engine.Midi, engine.Tracks, receiver, new[] { (a, "Alpha"), (b, "Beta"), (receiver, "Receiver") });
        var current = pick.Items[pick.Current];
        check(current.FromTrack == MidiInputPick.KeepInternalSources && current.Label.Contains("Alpha") && current.Label.Contains("Beta"),
            "compact MIDI In selectors show the complete source list rather than selecting only its first track");
        MidiInputPick.Apply(engine.Tracks, receiver, current);
        check(receiverTrack.GetMidiSources().SequenceEqual(new[] { a, b }) && !engine.History.CanUndo
            && receiverTrack.GetMidiInputs().Routes is [{ Uid: "test:Keys", Channels: var mask }] && mask == channels,
            "selecting the current multi-source entry preserves all internal routes and hardware ports/channels without history");
        MidiInputPick.Apply(engine.Tracks, receiver, pick.Items.Single(i => i.FromTrack == b));
        check(receiverTrack.GetMidiSources().SequenceEqual(new[] { b }) && engine.History.Undo()
            && receiverTrack.GetMidiSources().SequenceEqual(new[] { a, b }),
            "a legacy single-source pick still replaces the list atomically and undo restores every source");
        var panel = new MidiRoutesPanel(engine.Tracks, engine.Midi);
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
        var timeline = new ArrangementView(engine);
        var inspector = new TrackInspectorView(engine.Tracks, engine.Audio, engine.Midi, engine.Recorder, timeline, _ => Array.Empty<FreezeEntry>(), () => false);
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
            engine.History.Clear(); summary?.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)); pump();
            check(receiverTrack.GetMidiSources().SequenceEqual(new[] { a, b }) && !engine.History.CanUndo,
                "choosing the inspector's current multi-source row cannot clear its routes");
            if (popup is not null) popup.IsOpen = false; pump();
        }
        var context = timeline.BuildTrackMenu(chip, receiver)!;
        var midiMenu = context.Items.OfType<MenuItem>().Single(item => item.Items.OfType<MenuItem>()
            .Any(child => child.Header is string text && text == "Alpha, Beta"));
        var currentMenu = midiMenu.Items.OfType<MenuItem>().Single(item => item.Header is string text && text == "Alpha, Beta");
        currentMenu.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        check(currentMenu.IsChecked && receiverTrack.GetMidiSources().SequenceEqual(new[] { a, b }) && !engine.History.CanUndo,
            "the Arrangement context menu shows and preserves the current multi-source routing");
        midiMenu.Items.OfType<MenuItem>().Single(item => item.Header is string text && text == "Beta")
            .RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        check(receiverTrack.GetMidiSources().SequenceEqual(new[] { b }) && engine.History.Undo()
            && receiverTrack.GetMidiSources().SequenceEqual(new[] { a, b }),
            "a source chosen in the Arrangement menu replaces the list in one undoable step");
        timeline.AttachEngine(null);
        window.Content = panel; window.Height = 460; panel.Refresh(true); pump();
        engine.Tracks.Remove(bTrack); engine.History.Clear(); panel.Refresh(true); pump();
        var missingPick = MidiInputPick.Compact(engine.Midi, engine.Tracks, receiver, new[] { (a, "Alpha"), (receiver, "Receiver") });
        var missingGraph = ModularGlobalGraph.Build(engine.Tracks, engine.Midi);
        check(missingPick.Items[missingPick.Current].FromTrack == MidiInputPick.KeepInternalSources
            && missingPick.Items[missingPick.Current].Label.Contains(Loc.T("midi_input.from_removed_track")),
            "compact selectors retain a missing secondary MIDI source in the current list");
        check(missingGraph.Edges.Any(e => e.Kind == GlobalRouteKind.Midi && e.To.Address.Track == receiver && e.From.Missing),
            "Global shows a missing secondary MIDI source at the disconnected source endpoint");
        check(panel.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text?.Contains(Loc.T("midi_input.from_removed_track")) == true)
            && source.SelectedItem is string selected && selected.Contains(Loc.T("midi_input.from_removed_track")),
            "MIDI routes refreshes a missing secondary source while filtered by that source");
        check(!engine.History.CanUndo, "reading a missing MIDI source in selectors and routes leaves history unchanged");
        window.Close(); pump();
    }

    private static void BoundaryActivity(Action<bool, string> check, Action pump)
    {
        using var engine = new Engine();
        var source = engine.Tracks.AddInstrument((InstrumentKind)0);
        var receiver = engine.Tracks.AddAudio();
        var bus = engine.Tracks.AddReturn()!;
        source.SetMainOutput(receiver.Id);
        int send = engine.Tracks.GetReturnIndex(bus.Id); source.SetSend(send, 0.5f);
        var view = new ModularView(engine.Tracks, engine.Audio, engine.Midi, engine.Mixer, engine.Transport, engine.History, servicePluginLoads: () => _ = engine.ServicePluginLoads());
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
        var main = view.EdgeList.Single(e => e.Global is { Kind: GlobalRouteKind.Main } r && r.From.Address.Track == source.Id);
        var sendEdge = view.EdgeList.Single(e => e.Global is { Kind: GlobalRouteKind.Send } r && r.From.Address.Track == source.Id);
        check(main.Activity == 0 && sendEdge.Activity == 0,
            "Global silent main/send cables remain inactive even when the UI reports playback");
        CaptureActivity("silent");
        engine.Midi.NoteOn(source, 60, 0.9f);
        for (int i = 0; i < 4; ++i) engine.RenderOffline(block, 128, 48000);
        view.Tick(false);
        check(main.Activity > 0.001f && sendEdge.Activity == main.Activity * 0.5f,
            "Global main/send activity follows actual stopped live audio and the send gain");
        CaptureActivity("live");
        source.SetSend(send, 0); engine.RenderOffline(block, 128, 48000); view.Tick(false);
        check(sendEdge.Activity == 0 && main.Activity > 0.001f,
            "a send fader at zero immediately clears cable activity without muting the main cable");
        source.SetMute(true); engine.RenderOffline(block, 128, 48000); view.Tick(false);
        check(main.Activity == 0 && sendEdge.Activity == 0,
            "Global boundary activity clears on actual muted output");
        window.Close(); pump();
    }

    private static void FixedCableActivity(Action<bool, string> check, Action pump)
    {
        using var engine = new Engine();
        engine.Diagnostics.Lookahead = LookaheadMode.Off;
        var track = engine.Tracks.AddInstrument((InstrumentKind)0);
        int chord = track.Devices.AddMidiEffect(1);
        int rackIdx = track.Devices.AddAudioEffectIndex(5);
        var rack = track.Devices.EffectRackAt(rackIdx);
        int child = rack.AddAudioEffect(0, 4);
        rack.DryWet = 1;
        rack.SetChainDeviceParameter(0, child, 6, 1); // Utility Mute
        var view = new ModularView(engine.Tracks, engine.Audio, engine.Midi, engine.Mixer, engine.Transport, engine.History, servicePluginLoads: () => _ = engine.ServicePluginLoads());
        var window = new Window { Width = 1000, Height = 650, Content = view };
        window.Show(); view.ShowGlobal(); pump();
        var fixedEdges = view.EdgeList.Where(e => e.Global?.Kind == GlobalRouteKind.Fixed).ToArray();
        var midi = fixedEdges.Single(e => e.From.Global is { Address.Kind: GlobalNodeKind.MidiEffect, Address.Slot: var slot } && slot == chord);
        var localMidi = fixedEdges.Single(e => e.From.Global?.Address.Kind == GlobalNodeKind.Input
            && e.From.Global.Address.Track == track.Id);
        var processorIn = fixedEdges.Single(e => e.From.Global?.Address.Kind == GlobalNodeKind.Instrument);
        var processorOut = fixedEdges.Single(e => e.From.Global is { Address.Kind: GlobalNodeKind.AudioEffect, Address.Chain: 0 });
        var rackOut = fixedEdges.Single(e => e.From.Global?.Address.Kind == GlobalNodeKind.RackOutput);
        var block = new float[512];
        engine.RenderOffline(block, 256, 48000); view.Tick(true);
        check(midi.Activity == 0 && processorIn.Activity == 0 && processorOut.Activity == 0,
            "fixed device cables stay still on a silent project");
        engine.Midi.NoteOn(track, 60, 0.9f);
        for (int i = 0; i < 4; ++i) engine.RenderOffline(block, 256, 48000);
        view.Tick(false);
        check(localMidi.Activity == 1 && midi.Activity == 1 && processorIn.Activity > 0.001f && processorOut.Activity == 0 && rackOut.Activity == 0,
            "fixed MIDI and audio cables show stopped live input before a muted rack child and silence after it");
        rack.SetChainDeviceParameter(0, child, 6, 0);
        for (int i = 0; i < 16; ++i) engine.RenderOffline(block, 256, 48000);
        view.Tick(false);
        check(processorOut.Activity > 0.001f && rackOut.Activity > 0.001f,
            "the internal child and rack output cables follow their own resumed audio");
        window.Close(); pump();
    }

    private static void MidiCableActivity(Action<bool, string> check, Action pump)
    {
        using var engine = new Engine();
        var source = engine.Tracks.AddInstrument((InstrumentKind)0);
        var receiver = engine.Tracks.AddInstrument((InstrumentKind)0);
        receiver.SetMidiSources([source.Id]);
        var view = new ModularView(engine.Tracks, engine.Audio, engine.Midi, engine.Mixer, engine.Transport, engine.History, servicePluginLoads: () => _ = engine.ServicePluginLoads());
        var window = new Window { Width = 1000, Height = 650, Content = view };
        window.Show(); view.ShowGlobal(); pump();
        var cable = view.EdgeList.Single(e => e.Global is { Kind: GlobalRouteKind.Midi });
        var block = new float[256];
        view.Tick(true);
        check(cable.Activity == 0, "Global MIDI cable stays inactive during silent playback");
        engine.Midi.NoteOn(source, 60, 0.9f);
        engine.RenderOffline(block, 128, 48000);
        engine.Midi.NoteOff(source, 60);
        engine.RenderOffline(block, 128, 48000);
        engine.RenderOffline(block, 128, 48000);
        view.Tick(false);
        ulong serial = source.GetRoutingMidiOutputSerial(cable.Global!.From.TrackId);
        check(cable.Activity == 1 && serial >= 2 && source.GetRoutingMidiOutputSerial(0) == 0,
            "Global MIDI cable catches stopped live note on/off between UI ticks and validates source identity");
        engine.RenderOffline(block, 128, 48000);
        check(source.GetRoutingMidiOutputSerial(cable.Global.From.TrackId) == serial,
            "silent callbacks do not restart the Global MIDI pulse");
        window.Close(); pump();
    }

    private static void BespokeRackEffectCard(Action<bool, string> check, Action pump)
    {
        using var engine = new Engine();
        var track = engine.Tracks.AddInstrument(Nota.Engine.InstrumentKind.InstrumentRack);
        int chain = track.Rack.AddChain(0);
        int slot = track.Rack.AddChainDevice(chain, 4);
        track.Rack.AddChainDevice(chain, 4);
        track.Devices.AddAudioEffect(4);
        var target = track.Rack.GetChainDeviceTarget(chain, slot)!;
        var access = new InstrumentRackAccess(track.Rack);
        var ticks = new List<Action>();
        var context = new DeviceCardContext(track.Id, ticks.Add, () => { }, (_, _, _, _) => { }, _ => { }, _ => { },
            () => chain, _ => { }, ticks.Add, () => { }, () => { }, _ => { }, () => { }, targetTrack: track, tracks: engine.Tracks,
            audio: engine.Audio, history: engine.History, midi: engine.Midi);
        var rackCard = new RackCardView(context);
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var body = (Control)typeof(RackCardView).GetMethod("BuildChainDeviceBespoke", flags)!
            .Invoke(rackCard, [access, chain, slot, new UtilityDeviceBody(), target, (Action<Action>)ticks.Add])!;
        var window = new Window { Width = 740, Height = 290, Content = body };
        window.Show();
        pump();
        try
        {
            var knob = body.GetVisualDescendants().OfType<Knob>()
                .FirstOrDefault(k => MidiLearn.GetBinding(k)?.Target == MidiTarget.RackChainDeviceParam(track.Id, -1, chain, slot, 0));
            check(knob is not null, "Utility in a rack binds MIDI Learn to the displayed chain effect");
            if (knob?.EntryField("Gain") is not { } gain) return;
            float insertGain = track.Devices.GetAudioEffectParameter(0, 0);
            gain.Set(0.75);
            check(track.Rack.GetChainDeviceParameter(chain, slot, 0) != insertGain
                && track.Devices.GetAudioEffectParameter(0, 0) == insertGain,
                "typing a value on a bespoke rack card edits its device");
            track.Rack.MoveChainDevice(chain, slot, slot + 1);
            float replacement = track.Rack.GetChainDeviceParameter(chain, slot, 0);
            gain.Set(0.1);
            foreach (var tick in ticks) tick();
            check(track.Rack.GetChainDeviceParameter(chain, slot, 0) == replacement,
                "a bespoke rack card rejects typed values after a same-kind device moves to its slot");
        }
        finally { window.Close(); pump(); }
    }

    private static void ChainInstrumentEditorRebind(Action<bool, string> check, Action pump)
    {
        const System.Reflection.BindingFlags flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        using var engine = new Engine();
        var track = engine.Tracks.AddInstrument(Nota.Engine.InstrumentKind.InstrumentRack);
        var samples = new Nota.Application.Samples.SampleProvenance(engine.Tracks);
        var factory = new FactoryPresetCatalog();
        int grainChain = track.Rack.AddChain(10);
        int mosaicChain = track.Rack.AddChain(17);
        var mosaicProgram = new Nota.Application.Mosaic.MosaicProgram
        {
            Files = { "test.wav" },
            Zones = { new Nota.Application.Mosaic.MosaicZone { File = 0 } },
        };
        track.Rack.GetChainInstrumentTarget(mosaicChain)!.Instrument!.SetMosaicProgram(mosaicProgram.Serialize(), undoable: false);

        var access = new InstrumentRackAccess(track.Rack);
        var ticks = new List<Action>();
        var hostContent = new Border();
        var hostWindow = new Window { Width = 740, Height = 290, Content = hostContent };
        var context = new DeviceCardContext(track.Id, ticks.Add, () => { }, (_, _, _, _) => { }, _ => { }, _ => { },
            () => grainChain, _ => { }, ticks.Add, () => { }, () => { }, _ => { }, () => { }, factory,
            targetTrack: track, tracks: engine.Tracks, midi: engine.Midi, transport: engine.Transport,
            audio: engine.Audio, samples: samples, mixer: engine.Mixer, history: engine.History);
        var rackCard = new RackCardView(context);
        var openGui = typeof(RackCardView).GetMethod("OpenChainInstrumentGui", flags)!;
        var mouse = new Pointer(0, PointerType.Mouse, true);
        void ClickBorder(Border b)
        {
            b.RaiseEvent(new PointerPressedEventArgs(b, mouse, b, new Point(2, 2), 0,
                new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed),
                KeyModifiers.None));
            pump();
        }
        Border? FindTipBorder(DeviceWindow w, string tip) => w.GetVisualDescendants().OfType<Border>()
            .FirstOrDefault(b => Equals(ToolTip.GetTip(b), tip));

        hostWindow.Show();
        pump();
        DeviceWindow? grainWin = null, mosaicWin = null;
        try
        {
            // ---- Grain chain editor: preset replacement & refill + unrelated rejection ----
            var grainTarget = track.Rack.GetChainInstrumentTarget(grainChain)!;
            ulong gId0 = grainTarget.Identity;
            openGui.Invoke(rackCard, [access, grainChain, hostContent, grainTarget]);
            pump();
            grainWin = hostWindow.OwnedWindows.OfType<DeviceWindow>().Last();
            var grainPresets = factory.All()
                .Where(p => p.IsInstrument && p.BuiltinKind == 10 && !p.IsMidiEffect)
                .Select(p => p.DisplayName)
                .ToList();
            int warmIdx = grainPresets.IndexOf("Warm Ensemble");
            int bloomIdx = grainPresets.IndexOf("Slow Bloom");
            check(warmIdx >= 0 && bloomIdx > warmIdx && FindTipBorder(grainWin, Loc.T("device.card.next_preset")) is not null,
                "Grain chain editor window renders the preset picker");
            for (int step = 0; step <= warmIdx; step++)
                ClickBorder(FindTipBorder(grainWin, Loc.T("device.card.next_preset"))!);
            ulong gId1 = track.Rack.GetChainInstrumentTarget(grainChain)!.Identity;
            bool gHasSample1 = track.Rack.GetChainInstrumentTarget(grainChain)!.Instrument!.TryGetGrainInfo(out var gi1) && gi1.SampleId != 0;
            bool gPopulated1 = grainWin.GetVisualDescendants().OfType<Knob>().Any();
            for (int step = warmIdx; step < bloomIdx; step++)
                ClickBorder(FindTipBorder(grainWin, Loc.T("device.card.next_preset"))!);
            ulong gId2 = track.Rack.GetChainInstrumentTarget(grainChain)!.Identity;
            bool gHasSample2 = track.Rack.GetChainInstrumentTarget(grainChain)!.Instrument!.TryGetGrainInfo(out var gi2) && gi2.SampleId != 0;
            bool gPopulated2 = grainWin.GetVisualDescendants().OfType<Knob>().Any();
            check(gId1 != gId0 && gHasSample1 && gPopulated1 && gId2 != gId1 && gHasSample2 && gi2.SampleId != gi1.SampleId && gPopulated2,
                $"Grain chain editor rebinds across consecutive sample presets and stays populated after refill (id0={gId0}, id1={gId1}, id2={gId2}, s1={gi1.SampleId}, s2={gi2.SampleId}, p1={gPopulated1}, p2={gPopulated2})");

            check(track.Rack.SetChainInstrument(grainChain, 6), "Grain chain swaps externally to Nota Twin");
            ulong gExternalId = track.Rack.GetChainInstrumentTarget(grainChain)!.Identity;
            grainWin.Refill();
            pump();
            check(!grainWin.GetVisualDescendants().OfType<Knob>().Any()
                && track.Rack.GetChainInstrumentTarget(grainChain)!.Identity == gExternalId,
                "Grain chain editor rejects an unrelated external instrument replacement");

            // ---- Mosaic chain editor: ordinary edits keep controls alive + preset refill ----
            var mosaicTarget = track.Rack.GetChainInstrumentTarget(mosaicChain)!;
            ulong mId0 = mosaicTarget.Identity;
            openGui.Invoke(rackCard, [access, mosaicChain, hostContent, mosaicTarget]);
            pump();
            mosaicWin = hostWindow.OwnedWindows.OfType<DeviceWindow>().Last();
            var zFine = FindTipBorder(mosaicWin, Loc.T("device.mosaic.the_zones_fine_tune_drag"));
            check(zFine is not null, "Mosaic chain editor shows zone fine-tune control");
            void WheelUp(Control target, ulong ts)
            {
                target.RaiseEvent(new PointerWheelEventArgs(target, mouse, target, new Point(2, 2), ts,
                    new PointerPointProperties(), KeyModifiers.None, new Vector(0, 1)));
                pump();
            }
            if (zFine is not null) WheelUp(zFine, 100);
            var mosaicTarget1 = track.Rack.GetChainInstrumentTarget(mosaicChain)!;
            ulong mId1 = mosaicTarget1.Identity;
            double mTune1 = Nota.Application.Mosaic.MosaicProgram.Parse(mosaicTarget1.Instrument!.GetMosaicProgram()).Zones[0].Tune;
            if (zFine is not null) WheelUp(zFine, 500);
            var mosaicTarget2 = track.Rack.GetChainInstrumentTarget(mosaicChain)!;
            ulong mId2 = mosaicTarget2.Identity;
            double mTune2 = Nota.Application.Mosaic.MosaicProgram.Parse(mosaicTarget2.Instrument!.GetMosaicProgram()).Zones[0].Tune;
            var mosaicKnob = mosaicWin.GetVisualDescendants().OfType<Knob>().FirstOrDefault();
            double mParamBefore = mosaicKnob?.Value ?? 0.0;
            if (mosaicKnob is not null)
            {
                mosaicKnob.RaiseEvent(new PointerPressedEventArgs(mosaicKnob, mouse, mosaicKnob, new Point(12, 12), 600,
                    new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed),
                    KeyModifiers.None));
                mosaicKnob.RaiseEvent(new PointerEventArgs(InputElement.PointerMovedEvent, mosaicKnob, mouse, mosaicKnob,
                    new Point(12, 4), 616, new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.Other),
                    KeyModifiers.None));
                mosaicKnob.RaiseEvent(new PointerReleasedEventArgs(mosaicKnob, mouse, mosaicKnob, new Point(12, 4), 632,
                    new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.LeftButtonReleased),
                    KeyModifiers.None, MouseButton.Left));
                pump();
            }
            check(mId1 != mId0 && Math.Abs(mTune1 - 1.0) < 1e-6 && mId2 != mId1 && Math.Abs(mTune2 - 2.0) < 1e-6
                && mosaicKnob is not null && Math.Abs(mosaicKnob.Value - mParamBefore) > 1e-4,
                $"Mosaic chain editor keeps visible controls working across consecutive program edits (id0={mId0}, id1={mId1}, id2={mId2}, t1={mTune1}, t2={mTune2}, k0={mParamBefore:F3}, k1={mosaicKnob?.Value:F3})");

            var mosaicNext = FindTipBorder(mosaicWin, Loc.T("device.card.next_preset"));
            if (mosaicNext is not null) ClickBorder(mosaicNext);
            var mosaicTarget3 = track.Rack.GetChainInstrumentTarget(mosaicChain)!;
            ulong mId3 = mosaicTarget3.Identity;
            check(mId3 != mId2 && string.IsNullOrEmpty(mosaicTarget3.Instrument!.GetMosaicProgram())
                && mosaicWin.GetVisualDescendants().OfType<Knob>().Any(),
                "Mosaic chain editor rebinds preset Init callbacks cleanly across refills");

            check(track.Rack.SetChainInstrument(mosaicChain, 0), "Mosaic chain swaps externally to Analog");
            ulong mExternalId = track.Rack.GetChainInstrumentTarget(mosaicChain)!.Identity;
            float externalParam0 = track.Rack.GetChainInstrumentParameter(mosaicChain, 0);
            if (zFine is not null) WheelUp(zFine, 900);
            mosaicWin.Refill();
            pump();
            check(!mosaicWin.GetVisualDescendants().OfType<Knob>().Any()
                && track.Rack.GetChainInstrumentTarget(mosaicChain)!.Identity == mExternalId
                && Math.Abs(track.Rack.GetChainInstrumentParameter(mosaicChain, 0) - externalParam0) < 1e-6,
                "Mosaic chain editor rejects unrelated external replacements");
        }
        finally
        {
            grainWin?.Close();
            mosaicWin?.Close();
            hostWindow.Close();
            pump();
        }
    }

    private static void TopLevelMosaicEditorRebind(Action<bool, string> check, Action pump)
    {
        using var engine = new Engine();
        var track = engine.Tracks.AddInstrument(InstrumentKind.Mosaic);
        long initialId = track.Devices.InstrumentId;
        var chainView = new DeviceChainView(engine.Tracks, new FactoryPresetCatalog(), engine.Audio,
            midi: engine.Midi, transport: engine.Transport, mixer: engine.Mixer, history: engine.History);
        var window = new Window { Width = 900, Height = 360, Content = chainView };
        var mouse = new Pointer(0, PointerType.Mouse, true);
        void Click(Border target, ulong timestamp)
        {
            target.RaiseEvent(new PointerPressedEventArgs(target, mouse, target, new Point(2, 2), timestamp,
                new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed),
                KeyModifiers.None));
            pump();
        }
        window.Show();
        chainView.Show(track.Id);
        pump();
        try
        {
            var groupsTab = chainView.GetVisualDescendants().OfType<Border>()
                .FirstOrDefault(b => b.Child is TextBlock { Text: "Groups" });
            check(groupsTab is not null, "fresh top-level Mosaic card shows the Groups tab");
            if (groupsTab is null) return;
            Click(groupsTab, 100);
            var addGroup = chainView.GetVisualDescendants().OfType<Border>()
                .FirstOrDefault(b => Equals(ToolTip.GetTip(b), Loc.T("device.mosaic.a_new_empty_layer_move")));
            check(addGroup is not null, "fresh top-level Mosaic card shows the add-group control");
            if (addGroup is null) return;

            Click(addGroup, 200);
            long firstId = track.Devices.InstrumentId;
            check(firstId != initialId && MosaicProgram.Parse(track.GetMosaicProgram()).Groups.Count == 1,
                "the first group edit replaces the empty top-level Mosaic");
            Click(addGroup, 300);
            check(track.Devices.InstrumentId != firstId && MosaicProgram.Parse(track.GetMosaicProgram()).Groups.Count == 2,
                "the same Mosaic card can edit the replacement instrument");

            int polyphony = Enumerable.Range(0, track.Devices.GetPluginParameterCount(-1))
                .Single(i => track.Devices.GetPluginParameterId(-1, i) == "polyphony");
            track.Devices.SetPluginParameter(-1, polyphony, 0f);
            chainView.RefreshSynthLive();
            check(chainView.GetVisualDescendants().OfType<TextBlock>()
                    .Any(text => text.Text?.EndsWith($" · 0/{MosaicModel.Poly(0f)}", StringComparison.Ordinal) == true),
                "the Mosaic card header reads polyphony from the replacement instrument");

            string externalProgram = new MosaicProgram { Name = "External" }.Serialize();
            check(track.SetMosaicProgram(externalProgram), "the track accepts an external Mosaic replacement");
            long externalId = track.Devices.InstrumentId;
            Click(addGroup, 400);
            check(track.Devices.InstrumentId == externalId && track.GetMosaicProgram() == externalProgram,
                "the old Mosaic card rejects edits after an external replacement of the same kind");
        }
        finally { window.Close(); pump(); }
    }

    private static void AuroraEditorRebind(Action<bool, string> check, Action pump)
    {
        using var engine = new Engine();
        var track = engine.Tracks.AddInstrument(InstrumentKind.WavetableSynth);
        var chainView = new DeviceChainView(engine.Tracks, new FactoryPresetCatalog(), engine.Audio,
            midi: engine.Midi, transport: engine.Transport, mixer: engine.Mixer, history: engine.History);
        var window = new Window { Width = 900, Height = 360, Content = chainView };
        var mouse = new Pointer(0, PointerType.Mouse, true);
        string path = Path.Combine(Path.GetTempPath(), $"nota-aurora-{Guid.NewGuid():N}.wav");
        var frame = Enumerable.Range(0, 2048).Select(i => (float)Math.Sin(i * Math.Tau / 2048)).ToArray();
        using (var wav = new WavWriter(path, 48000, 1, WavBitDepth.Float32)) wav.WriteFrames(frame, frame.Length);
        int Parameter(string id) => Enumerable.Range(0, track.Devices.GetPluginParameterCount(-1))
            .Single(i => track.Devices.GetPluginParameterId(-1, i) == id);
        bool IsImported(int osc) => track.Aurora.TryGetTableInfo(osc, out var info) && info.UseCustom && info.HasTable;
        bool WaitFor(Func<bool> done)
        {
            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            while (!done() && System.Diagnostics.Stopwatch.GetElapsedTime(start) < TimeSpan.FromSeconds(5)) pump();
            return done();
        }

        window.Show();
        chainView.Show(track.Id);
        pump();
        try
        {
            var tables = chainView.GetVisualDescendants().OfType<AuroraTableView>().ToArray();
            check(tables.Length == 2, "Aurora shows both oscillator tables");
            if (tables.Length != 2) return;
            void Drop(int osc)
            {
                var target = tables[osc];
                var data = new DataTransfer();
                data.Add(DataTransferItem.Create(DataFormat.Text, path));
                target.RaiseEvent(new DragEventArgs(DragDrop.DropEvent, data, target, new Point(2, 2), KeyModifiers.None));
            }

            int position = Parameter("position");
            int bank = Parameter("table");
            var knob = chainView.GetVisualDescendants().OfType<Knob>()
                .FirstOrDefault(k => MidiLearn.GetBinding(k)?.Target == MidiTarget.PluginParam(track.Id, -1, position));
            var picker = chainView.GetVisualDescendants().OfType<Border>()
                .FirstOrDefault(b => MidiLearn.GetBinding(b)?.Target == MidiTarget.PluginParam(track.Id, -1, bank));
            var positionEntry = knob?.EntryField("Position");
            check(positionEntry is not null && picker is not null, "Aurora shows the first oscillator position and bank controls");
            if (positionEntry is null || picker is null) return;
            bool Pick(string header)
            {
                Popup? popup = null;
                using var handler = Popup.IsOpenProperty.Changed.AddClassHandler<Popup>((p, _) => { if (p.IsOpen) popup = p; });
                picker.RaiseEvent(new PointerPressedEventArgs(picker, mouse, picker, new Point(2, 2), 100,
                    new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed),
                    KeyModifiers.None));
                pump();
                var item = popup?.Child?.GetVisualDescendants().OfType<MenuItem>()
                    .SingleOrDefault(i => Equals(i.Header, header));
                item?.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                if (popup is not null) popup.IsOpen = false;
                pump();
                return item is not null;
            }
            bool SetPosition(double value)
            {
                positionEntry.Set(value);
                return Math.Abs(track.Devices.GetPluginParameter(-1, position) - value) < 1e-5;
            }

            Drop(0);
            Drop(1);
            check(WaitFor(() => IsImported(0) && IsImported(1)) && SetPosition(0.25),
                "Aurora can import into both oscillators and edit the replacement instrument");
            check(Pick("Chroma") && !IsImported(0) && track.Devices.GetPluginParameter(-1, bank) == 1f && SetPosition(0.5),
                "Aurora stays editable after picking a built-in bank");
            check(Pick(Path.GetFileName(path)) && IsImported(0) && SetPosition(0.75),
                "Aurora stays editable after switching back to the imported table");
            check(Pick(Loc.T("device.aurora.remove_imported_table"))
                && track.Aurora.TryGetTableInfo(0, out var cleared) && !cleared.HasTable && SetPosition(0.4),
                "Aurora stays editable after removing the imported table");
            long clearedId = track.Devices.InstrumentId;
            Drop(0);
            check(WaitFor(() => track.Devices.InstrumentId != clearedId && IsImported(0)),
                "Aurora can import again from the same card after removing a table");

            check(track.Aurora.ClearTable(0), "the track accepts an external Aurora replacement");
            long externalId = track.Devices.InstrumentId;
            float externalBank = track.Devices.GetPluginParameter(-1, bank);
            float externalPosition = track.Devices.GetPluginParameter(-1, position);
            positionEntry.Set(0.9);
            check(Pick("Pulse") && track.Devices.InstrumentId == externalId
                && track.Devices.GetPluginParameter(-1, bank) == externalBank
                && track.Devices.GetPluginParameter(-1, position) == externalPosition,
                "the old Aurora card rejects edits after an external table change");
        }
        finally
        {
            window.Close();
            pump();
            File.Delete(path);
        }
    }

    private static void RackEqEditors(Action<bool, string> check, Action pump)
    {
        using var engine = new Engine();
        var tracks = engine.Tracks;
        var track = tracks.AddInstrument(Nota.Engine.InstrumentKind.InstrumentRack);
        var keyTrack = tracks.AddAudio();
        keyTrack.Name = "Rack EQ key";
        int chain = track.Rack.AddChain(0);
        var tests = new (int Kind, string Name, IDeviceBody Strategy, int On, int Frequency)[]
        {
            (0, "EQ-8", new EqDeviceBody(), Eq8.On, Eq8.FreqF),
            (13, "Dynamic EQ-8", new DynamicEqDeviceBody(), DynEq.On, DynEq.FreqF),
        };
        foreach (var test in tests)
        {
            int slot = track.Rack.AddChainDevice(chain, test.Kind);
            track.Rack.AddChainDevice(chain, test.Kind);
            var insert = track.Devices.AddAudioEffect(test.Kind)!;
            if (!insert.TryGetIndex(out int insertIndex)) throw new InvalidOperationException("Cannot locate the track insert.");
            var target = track.Rack.GetChainDeviceTarget(chain, slot)!;
            target.TrySetParameter(test.On, 1f);
            var ticks = new List<Action>();
            var context = new DeviceCardContext(track.Id, ticks.Add, () => { }, (_, _, _, _) => { }, _ => { }, _ => { },
                () => chain, _ => { }, ticks.Add, () => { }, () => { }, _ => { }, () => { },
                targetTrack: track, tracks: tracks, rackEffect: target, chainEffect: true,
                audio: engine.Audio, history: engine.History, midi: engine.Midi);
            var body = test.Strategy.Build(context, slot);
            var window = new Window { Width = 740, Height = 290, Content = body };
            window.Show();
            pump();
            try
            {
                var curve = body.GetVisualDescendants().FirstOrDefault(c => c is Eq8Curve or DynamicEqCurve);
                var field = (curve as IValueEntryHost)?.AllFields.FirstOrDefault();
                check(field is not null, $"{test.Name} rack graph exposes typed band entry");
                if (field is null) continue;
                float insertFrequency = track.Devices.GetAudioEffectParameter(insertIndex, test.Frequency);
                field.Set(0.7);
                check(Math.Abs(track.Rack.GetChainDeviceParameter(chain, slot, test.Frequency) - EqMath.NToFreq(0.7)) < 0.1
                    && track.Devices.GetAudioEffectParameter(insertIndex, test.Frequency) == insertFrequency,
                    $"{test.Name} rack graph edits the displayed band and leaves the track insert alone");

                var menu = new MenuFlyout();
                EqActions.PopulateSidechainMenu(menu, context.EditEffect(slot), () => { });
                var pick = menu.Items.OfType<MenuItem>().Single(item => item.Header as string == "Rack EQ key");
                pick.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                check(target.AudioEffect!.GetSidechain().Source == keyTrack.Id
                    && track.Devices.GetAudioEffectSidechainSource(insertIndex) < 0,
                    $"{test.Name} rack sidechain menu writes to the rack effect");

                track.Rack.MoveChainDevice(chain, slot, slot + 1);
                float replacement = track.Rack.GetChainDeviceParameter(chain, slot, test.Frequency);
                field.Set(0.2);
                pick.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                foreach (var tick in ticks) tick();
                check(track.Rack.GetChainDeviceParameter(chain, slot, test.Frequency) == replacement
                    && track.Rack.GetChainDeviceTarget(chain, slot)?.AudioEffect?.GetSidechain().Source < 0,
                    $"{test.Name} rack graph and menu reject edits to a same-kind replacement");
            }
            finally { window.Close(); pump(); }
        }
    }

    private static void ChainMidiMappings(Action<bool, string> check)
    {
        using var engine = new Engine();
        var live = engine;
        var host = live.Tracks.AddInstrument(Nota.Engine.InstrumentKind.InstrumentRack);
        host.Rack.AddChain(0);
        int outer = host.Rack.AddChain(4);
        var nested = host.Rack.NestedRack(outer);
        int pad = nested.AddChain(0);
        nested.AddAudioEffect(pad, 4);
        int padSlot = nested.AddAudioEffect(pad, 4);

        var drum = live.Tracks.AddInstrument(Nota.Engine.InstrumentKind.RhythmMachine);
        drum.Rhythm.AddVoiceDevice(3, 4);
        int voiceSlot = drum.Rhythm.AddVoiceDevice(3, 4);
        drum.Devices.AddAudioEffect(4);
        var voice = MidiTarget.RhythmVoiceDeviceParam(drum.Id, 3, voiceSlot, 0);
        var padParam = MidiTarget.NestedRackDeviceParam(host.Id, outer, pad, padSlot, 0);

        var applier = new Nota.App.Controllers.ControlApplier(live);
        var learn = new MidiLearnService(live.Tracks, live.Midi, live.Session, applier);
        learn.SelectForLearn(new MidiBinding(voice, "Voice gain"));
        learn.HandleGamepadAxis((int)GamepadAxis.LeftX, 127);
        learn.SelectForLearn(new MidiBinding(padParam, "Pad gain"));
        learn.HandleGamepadAxis((int)GamepadAxis.RightX, 127);

        var directory = Directory.CreateTempSubdirectory("nota-chain-mappings-");
        try
        {
            learn.SaveMappings(directory.FullName);
            var reloaded = new MidiLearnService(live.Tracks, live.Midi, live.Session, applier);
            reloaded.LoadMappings(directory.FullName);
            check(reloaded.MappingFor(voice) is not null && reloaded.MappingFor(padParam) is not null,
                "MIDI Learn round trips the nested pad and Rhythm voice effect addresses");
            reloaded.HandleGamepadAxis((int)GamepadAxis.LeftX, 127);
            reloaded.HandleGamepadAxis((int)GamepadAxis.RightX, 0);
            check(drum.Rhythm.GetVoiceDeviceParameter(3, voiceSlot, 0) > 0
                && drum.Rhythm.GetVoiceDeviceParameter(3, 0, 0) == 0
                && drum.Devices.GetAudioEffectParameter(0, 0) == 0
                && nested.GetChainDeviceParameter(pad, padSlot, 0) < 0
                && nested.GetChainDeviceParameter(pad, 0, 0) == 0
                && applier.CurrentNormalized(voice) == 1 && applier.CurrentNormalized(padParam) == 0,
                "reloaded controls drive the exact nested or voice effect and read its normalized value");
        }
        finally { directory.Delete(recursive: true); }
    }

    public static void Run(Action<bool, string> check, Action pump)
    {
        MultipleMidiSources(check, pump);
        BoundaryActivity(check, pump);
        FixedCableActivity(check, pump);
        MidiCableActivity(check, pump);
        BespokeRackEffectCard(check, pump);
        ChainInstrumentEditorRebind(check, pump);
        TopLevelMosaicEditorRebind(check, pump);
        AuroraEditorRebind(check, pump);
        RackEqEditors(check, pump);
        ChainMidiMappings(check);
        using var engine = new Engine();
        var trackObj = engine.Tracks.AddInstrument();
        int track = trackObj.Id;
        trackObj.Name = "Rack owner";
        check(trackObj.Devices.TrySetBuiltinInstrument(3), "Global fixture installs an Instrument Rack");
        int chain = trackObj.Rack.AddChain(6);
        int nested = trackObj.Rack.AddChain(4);
        int nestedAddress = InstrumentRack.NestedRackAddress(nested);
        var nestedRack = trackObj.Rack.NestedRack(nested);
        int pad = nestedRack.AddChain(0);
        nestedRack.AddAudioEffect(pad, 2);
        int child = trackObj.Rack.AddChainDevice(chain, 1);
        int chainMidi = trackObj.Rack.AddChainMidi(chain, 0);
        int midi = trackObj.Devices.AddMidiEffect(2);
        int midiRack = trackObj.Devices.AddMidiEffect(6);
        trackObj.Devices.AddAudioEffect(5); // audio and MIDI rack may both occupy slot zero after a move
        var midiRackObj = trackObj.Devices.MidiRackAt(midiRack);
        int midiChain = midiRackObj.AddChain();
        midiRackObj.AddChainDevice(midiChain, 1);
        midiRackObj.Mode = 2;
        midiRackObj.SetChainSelect(midiChain, 17, 31);
        midiRackObj.Selector = 0.25f;
        var audioObj = engine.Tracks.AddAudio();
        int audio = audioObj.Id;
        int effectRack = audioObj.Devices.AddAudioEffectIndex(5);
        var effectRackObj = audioObj.Devices.EffectRackAt(effectRack);
        int c0 = effectRackObj.AddChain(0);
        int c1 = effectRackObj.AddChain(0);
        effectRackObj.AddAudioEffect(c0, 1);
        effectRackObj.AddAudioEffect(c1, 2);
        effectRackObj.DryWet = 0.25f;
        int emptyRack = audioObj.Devices.AddAudioEffectIndex(5);
        var emptyRackObj = audioObj.Devices.EffectRackAt(emptyRack);
        while (emptyRackObj.ChainCount > 0) emptyRackObj.RemoveChain(0);
        var groupObj = engine.Tracks.AddGroup(); int group = groupObj.Id; engine.Tracks.SetGroup(trackObj, groupObj);
        var retObj = engine.Tracks.AddReturn()!; int ret = retObj.Id; trackObj.SetSend(0, 0.5f);
        trackObj.SetMidiSources([engine.Tracks.AddInstrument().Id]);
        var dragTrackObj = engine.Tracks.AddAudio();
        int dragTrack = dragTrackObj.Id;
        dragTrackObj.Name = "Drag order";
        int firstEffect = dragTrackObj.Devices.AddAudioEffectIndex(1);
        int secondEffect = dragTrackObj.Devices.AddAudioEffectIndex(4);
        int mod = trackObj.Modulation.AddId(ModulatorKind.Lfo);
        int math = trackObj.Modulation.AddId(ModulatorKind.Math);
        int scope = trackObj.Modulation.AddId(ModulatorKind.Scope);
        trackObj.Modulation.SetFieldById(math, 10, mod);
        trackObj.Modulation.SetFieldById(scope, 10, math);
        trackObj.Modulation.AddNestedCvLink(0, mod, -1, -1, -1, -1, 0, -1, -1, chain, child, 0);
        trackObj.Modulation.AddNestedCvLink(1, -1, -1, chain, child, 0, 0, audio, effectRack, c0, 0, 0);
        audioObj.Devices.SetRackChainSidechainKey(effectRack, c0, 0, new NestedSidechainInfo(track, true, 0, 1), chain);

        ulong midiId = trackObj.GetRoutingObjectId(-1, -1, 2, midi);
        ulong childId = trackObj.GetRoutingObjectId(-1, chain, 1, child);
        ulong chainMidiId = trackObj.GetRoutingObjectId(-1, chain, 2, chainMidi);
        check(midiId != 0 && childId != 0 && chainMidiId != 0, "native Global identity covers top-level and rack-child MIDI/audio devices");
        check(trackObj.GetRoutingObjectId(-1, 9999, 1, 0) == 0 && trackObj.GetRoutingObjectId(-1, chain, 2, -1) == 0,
            "invalid identity addresses return zero rather than another slot's identity");
        engine.History.Clear();
        var graph = ModularGlobalGraph.Build(engine.Tracks, engine.Midi);
        check(!engine.History.CanUndo, "building the Global projection does not mutate project history");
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
        trackObj.SetMainOutput(audio);
        var explicitMain = ModularGlobalGraph.Build(engine.Tracks, engine.Midi);
        check(explicitMain.Edges.Any(e => e.Kind == GlobalRouteKind.Main && e.From.Address.Track == track && e.To.Address.Track == audio)
            && !explicitMain.Edges.Any(e => e.Kind == GlobalRouteKind.Main && e.From.Address.Track == track && e.To.Address.Track == group)
            && explicitMain.Edges.Any(e => e.Kind == GlobalRouteKind.Send && e.From.Address.Track == track && e.To.Address.Track == ret),
            "Global follows an explicit main destination independently of group membership and parallel sends");
        trackObj.SetMainOutput(-1);
        check(!ModularGlobalGraph.Build(engine.Tracks, engine.Midi).Edges.Any(e => e.Kind == GlobalRouteKind.Main && e.From.Address.Track == track),
            "Global shows no implicit Master cable when the main output is disconnected");
        var deletedDestination = engine.Tracks.AddAudio();
        trackObj.SetMainOutput(deletedDestination.Id); engine.Tracks.Remove(deletedDestination);
        check(ModularGlobalGraph.Build(engine.Tracks, engine.Midi).Edges.Any(e => e.Kind == GlobalRouteKind.Main && e.From.Address.Track == track && e.To.Missing),
            "Global marks a removed main destination as missing rather than rerouting it to Master");
        trackObj.SetMainOutput(-2);
        check(graph.Edges.Any(e => e.From.Address.Track != track && e.To.Address.Track == track && e.Kind == GlobalRouteKind.Midi),
            "internal MIDI route reaches the receiving instrument separately from its MIDI FX chain");
        check(graph.Edges.Count(e => e.Kind == GlobalRouteKind.Cv) == 4
            && graph.Edges.Any(e => e.Kind == GlobalRouteKind.Cv && e.From.Address.Chain == chain && e.To.Address.Track == audio),
            "Global includes nested parameter CV routes and Math/Scope input connections");
        check(graph.Edges.Any(e => e.Kind == GlobalRouteKind.Sidechain && e.TapPre && e.SourcePart == chain
            && e.From.Address.Kind == GlobalNodeKind.Instrument && e.From.Address.Chain == chain && e.To.Address.Rack == effectRack),
            "a part's pre-effects sidechain starts at its actual chain instrument output");
        var rootAccess = new GlobalDeviceAccess(engine.Tracks, graph.Nodes.First(n => n.Address is { Track: var owner, Kind: GlobalNodeKind.AudioEffect, Chain: -1, Slot: 0 } && owner == dragTrack));
        var childDescriptor = graph.Nodes.First(n => n.Address is
            { Track: var owner, Kind: GlobalNodeKind.AudioEffect, Rack: -1, Chain: var c, Slot: 0 } && owner == track && c == chain);
        var childAccess = new GlobalDeviceAccess(engine.Tracks, childDescriptor);
        var instrumentAccess = new GlobalDeviceAccess(engine.Tracks, graph.Nodes.First(n => n.Address is { Track: var owner, Kind: GlobalNodeKind.Instrument, Rack: -1, Chain: var c } && owner == track && c == chain));
        float macro = trackObj.Devices.GetPluginParameter(-1, 0);
        rootAccess.Set(0, -23); childAccess.Set(0, -19); instrumentAccess.Set(0, 0.37f);
        check(Math.Abs(dragTrackObj.Devices.GetAudioEffectParameter(firstEffect, 0) + 23) < 1e-4
            && Math.Abs(trackObj.Rack.GetChainDeviceParameter(chain, child, 0) + 19) < 1e-4
            && Math.Abs(trackObj.Rack.GetChainInstrumentParameter(chain, 0) - 0.37f) < 1e-4
            && trackObj.Devices.GetPluginParameter(-1, 0) == macro,
            "Global parameter editors independently address their owning track, rack child and chain instrument");
        childAccess.ToggleBypass();
        check(trackObj.Rack.IsChainDeviceBypassed(chain, child) && !dragTrackObj.Devices.IsAudioEffectBypassed(firstEffect),
            "Global child bypass does not change a same-index device on another track");
        childAccess.ToggleBypass();

        var rackMidiNode = graph.Nodes.Single(n => n.Address ==
            new GlobalAddress(track, -1000 - midiRack, midiChain, GlobalNodeKind.MidiEffect, 0));
        var rackMidiAccess = new GlobalDeviceAccess(engine.Tracks, rackMidiNode);
        float midiParam = rackMidiAccess.Range(0).Maximum;
        rackMidiAccess.Set(0, midiParam);
        rackMidiAccess.ToggleBypass();
        check(rackMidiAccess.IsCurrent && rackMidiAccess.CanBypass && rackMidiAccess.Count > 0
            && midiRackObj.GetChainDeviceParameter(midiChain, 0, 0) == midiParam
            && midiRackObj.IsChainDeviceBypassed(midiChain, 0)
            && !trackObj.Rack.IsChainMidiBypassed(chain, chainMidi),
            "Global edits a MIDI Effect Rack child independently of the Instrument Rack's MIDI chain");

        string key = graph.Nodes.Single(n => n.Address.Track == track && n.Address.Kind == GlobalNodeKind.MidiEffect && n.Address.Chain < 0 && n.Address.Slot == midi).Key;
        trackObj.Devices.MoveMidiEffect(midi, midiRack);
        rackMidiAccess.ToggleBypass();
        check(!rackMidiAccess.IsCurrent && rackMidiAccess.Count == 0
            && trackObj.Devices.MidiRackAt(midi).IsChainDeviceBypassed(midiChain, 0),
            "moving a MIDI Effect Rack expires its old Global parameter and bypass controls");
        var moved = ModularGlobalGraph.Build(engine.Tracks, engine.Midi);
        check(moved.Nodes.Any(n => n.Key == key && n.Address.Slot == midiRack), "moving a MIDI effect retains its Global identity");
        check(moved.Nodes.Select(n => n.Key).Distinct().Count() == moved.Nodes.Count
            && moved.Nodes.Where(n => n.Address.Track == track && n.Address.Kind == GlobalNodeKind.RackOutput && n.Address.Chain < 0 && n.Address.Slot == 0)
                .Select(n => n.PersistenceSuffix).Distinct().Count() == 2,
            "audio and MIDI rack output boundaries keep separate runtime and saved identities when both occupy slot zero");
        trackObj.Rack.AddChainDevice(chain, 2);
        trackObj.Rack.MoveChainDevice(chain, child, 1);
        check(trackObj.GetRoutingObjectId(-1, chain, 1, 1) == childId, "moving a rack child retains its Global identity");
        float replacement = trackObj.Rack.GetChainDeviceParameter(chain, 0, 0);
        childAccess.Set(0, 0.9f); childAccess.ToggleBypass();
        var staleSnapshot = new GlobalDeviceAccess(engine.Tracks, childDescriptor);
        staleSnapshot.Set(0, 0.8f); staleSnapshot.ToggleBypass();
        check(!childAccess.IsCurrent && !staleSnapshot.IsCurrent && staleSnapshot.Count == 0
            && trackObj.Rack.GetChainDeviceParameter(chain, 0, 0) == replacement
            && !trackObj.Rack.IsChainDeviceBypassed(chain, 0),
            "an old Global editor and its snapshot reject writes after a different device occupies the slot");

        // Serial rack topology must connect complete chains, rather than rendering parallel fan-out.
        effectRackObj.Mode = 1;
        var serial = ModularGlobalGraph.Build(engine.Tracks, engine.Midi);
        check(serial.Edges.Any(e => e.From.Address.Track == audio && e.From.Address.Kind == GlobalNodeKind.Chain
            && e.From.Address.Chain == c0 && e.To.Address.Kind == GlobalNodeKind.Chain && e.To.Address.Chain == c1),
            "Serial Audio Effect Rack connects chain output to the next chain input");
        var view = new ModularView(engine.Tracks, engine.Audio, engine.Midi, engine.Mixer, engine.Transport, engine.History, servicePluginLoads: () => _ = engine.ServicePluginLoads());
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
        float oldChildValue = trackObj.Rack.GetChainDeviceParameter(chain, 1, 0);
        float oldRootValue = dragTrackObj.Devices.GetAudioEffectParameter(firstEffect, 0);
        typeof(SliderTrack).GetMethod("Nudge", Private)!.Invoke(parameterSlider, [0.07]); pump();
        check(trackObj.Rack.GetChainDeviceParameter(chain, 1, 0) != oldChildValue
            && dragTrackObj.Devices.GetAudioEffectParameter(firstEffect, 0) == oldRootValue,
            "the realized Global parameter slider writes the nested device rather than a same-index root effect");
        var parameterSearch = inspectorContent.Children.OfType<TextBox>().Single();
        parameterSearch.Text = "no parameter matches this query"; pump();
        check(parameterList.ItemCount == 0, "Global parameter search removes nonmatching controls");
        parameterSearch.Text = ""; pump();
        trackObj.Rack.MoveChainDevice(chain, 1, 0);
        float nowAtOldSlot = trackObj.Rack.GetChainDeviceParameter(chain, 1, 0);
        typeof(SliderTrack).GetMethod("Nudge", Private)!.Invoke(parameterSlider, [0.04]);
        view.Tick(false); pump();
        check(inspectorField.GetValue(view) is null && trackObj.Rack.GetChainDeviceParameter(chain, 1, 0) == nowAtOldSlot,
            "a device move closes its old Global inspector and stale controls cannot edit its replacement");
        var mathInput = view.EdgeList.First(e => e.Global?.ModInput == Nota.Engine.ModulatorInput.A && e.Global.To.Address.Slot == math);
        typeof(ModularView).GetMethod("RemoveModInputEdge", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(view, [mathInput]); pump();
        check(trackObj.Modulation.ReadFieldById(math, 10) == -1 && trackObj.Modulation.ReadFieldById(scope, 10) == math,
            "disconnecting a Global Math input edits its owning track and leaves the Scope connection alone");
        var audioFilter = view.GetVisualDescendants().OfType<ToggleButton>().First(b => Equals(b.Content, Loc.T("modular.global_audio")));
        int edgeCount = view.EdgeList.Count;
        audioFilter.IsChecked = false; audioFilter.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); pump();
        check(view.Nodes.Any(n => !n.View.IsVisible) && view.EdgeList.Count == edgeCount && trackObj.GetSend(0) == 0.5f,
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
        ulong deviceId = dragTrackObj.GetRoutingObjectId(-1, -1, 1, firstEffect);
        ulong nextId = dragTrackObj.GetRoutingObjectId(-1, -1, 1, secondEffect);
        Console.WriteLine($"  (Global drag: start {start}, node {original}, zoom {view.Scale}, hit {window.InputHitTest(start)?.GetType().Name})");
        window.MouseMove(start); window.MouseDown(start, MouseButton.Left);
        pump();
        window.MouseMove(start + new Avalonia.Vector(500, 50));
        window.MouseUp(start + new Avalonia.Vector(500, 50), MouseButton.Left); pump();
        check(dragNode.World.X > original.X + 310 && dragTrackObj.GetRoutingObjectId(-1, -1, 1, firstEffect) == deviceId
            && dragTrackObj.GetRoutingObjectId(-1, -1, 1, secondEffect) == nextId,
            $"dragging a Global device changes layout without reordering its processing chain ({original} → {dragNode.World})");
        string bundle = Path.Combine(Path.GetTempPath(), "nota-global-layout-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(bundle);
        try
        {
            var doc = ProjectService.Capture(engine.Project(), new TransportState(120, 0, false, false), new List<string>());
            ProjectService.Save(doc, bundle, engine.Audio);
            view.SaveLayout(bundle);
            using var restoredEngine = new Engine();
            ProjectService.Apply(ProjectService.Load(bundle), restoredEngine.Project(), bundle);
            var restoredView = new ModularView(restoredEngine.Tracks, restoredEngine.Audio, restoredEngine.Midi, restoredEngine.Mixer, restoredEngine.Transport, restoredEngine.History, servicePluginLoads: () => _ = restoredEngine.ServicePluginLoads());
            var restoredWindow = new Window { Width = 1400, Height = 900, Content = restoredView };
            restoredWindow.Show(); restoredView.LoadLayout(bundle); restoredView.ShowGlobal(); pump();
            int audioIndex = Enumerable.Range(0, engine.Tracks.Count).First(i => engine.Tracks.TryGetSnapshot(i, out var ti) && ti.Id == dragTrack);
            restoredEngine.Tracks.TryGetSnapshot(audioIndex, out var restoredTrack);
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
        using var engine = new Engine();
        var aObj = engine.Tracks.AddInstrument();
        var bObj = engine.Tracks.AddInstrument();
        var cObj = engine.Tracks.AddInstrument();
        var receiverObj = engine.Tracks.AddInstrument();
        var audioObj = engine.Tracks.AddAudio();
        int a = aObj.Id, b = bObj.Id, c = cObj.Id, receiver = receiverObj.Id, audio = audioObj.Id;
        aObj.Name = "Alpha"; bObj.Name = "Beta"; cObj.Name = "Gamma";
        engine.Midi.AddTestPort("Keys"); ushort channels = TrackMidiRoute.Mask(new[] { 2, 7 });
        receiverObj.SetMidiInputs(false, TrackMidiRoute.AllChannels,
            [new TrackMidiRoute("test:Keys", channels, "Keys")]);
        receiverObj.SetMidiSources([b]);
        var view = new ModularView(engine.Tracks, engine.Audio, engine.Midi, engine.Mixer, engine.Transport, engine.History, servicePluginLoads: () => _ = engine.ServicePluginLoads()); var window = new Window { Width = 1200, Height = 760, Content = view };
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
        engine.History.Clear();
        window.MouseMove(start); window.MouseDown(start, MouseButton.Left); pump();
        window.MouseMove(end); window.MouseUp(end, MouseButton.Left); pump();
        check(receiverObj.GetMidiSources().SequenceEqual(new[] { b, a }) && engine.History.CanUndo,
            "dragging a MIDI output into MIDI In adds one source and preserves the existing source");
        check(engine.History.Undo() && !engine.History.CanUndo && receiverObj.GetMidiSources().SequenceEqual(new[] { b }),
            "one undo removes only the newly patched MIDI source");
        engine.History.Redo(); view.Refresh(); pump(); engine.History.Clear();
        var oldCable = Cable(a);
        typeof(ModularView).GetMethod("ShowGlobalMidiEditor", Private)!.Invoke(view, [oldCable]); pump();
        var flyout = (Flyout)typeof(ModularView).GetField("_globalRouteInspector", Private)!.GetValue(view)!;
        var content = (StackPanel)flyout.Content!;
        var picker = content.Children.OfType<ComboBox>().Single();
        if (Environment.GetEnvironmentVariable("NOTA_GLOBAL_SHOTS") is { Length: > 0 } shots)
        { using var frame = window.CaptureRenderedFrame(); frame?.Save(Path.Combine(shots, "midi-cable-inspector.png")); }
        picker.SelectedIndex = picker.Items.Cast<string>().ToList().IndexOf("Gamma"); pump();
        check(receiverObj.GetMidiSources().SequenceEqual(new[] { b, c }) && engine.History.Undo()
            && !engine.History.CanUndo && receiverObj.GetMidiSources().SequenceEqual(new[] { b, a }),
            "the MIDI cable inspector replaces one source atomically; undo restores the complete list");
        content.Children.OfType<Button>().Single().RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); pump();
        check(receiverObj.GetMidiSources().SequenceEqual(new[] { b, a }) && !engine.History.CanUndo,
            "a closed MIDI cable inspector cannot remove a route restored by undo");
        view.Refresh(); pump(); var edge = Cable(a);
        view.SelectEdge(edge); view.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Delete }); pump();
        check(receiverObj.GetMidiSources().SequenceEqual(new[] { b })
            && receiverObj.GetMidiInputs().Routes is [{ Channels: var mask }] && mask == channels
            && engine.History.Undo() && receiverObj.GetMidiSources().SequenceEqual(new[] { b, a }),
            "MIDI cable disconnect preserves other sources and hardware channel filters in one undo step");
        view.Refresh(); pump(); engine.History.Clear();
        var bad = view.Nodes.Single(n => n.Global?.Address is { Kind: GlobalNodeKind.Input, Track: var id } && id == audio);
        check(!view.ConnectGlobalMidi(Source(a), bad, bad.Global!.Ports.First(p => !p.Output)) && !engine.History.CanUndo,
            "a MIDI patch rejected by an audio input leaves routing and history unchanged");
        typeof(ModularView).GetMethod("ShowGlobalMidiEditor", Private)!.Invoke(view, [Cable(a)]); pump();
        var staleInspector = (Flyout)typeof(ModularView).GetField("_globalRouteInspector", Private)!.GetValue(view)!;
        var stalePicker = ((StackPanel)staleInspector.Content!).Children.OfType<ComboBox>().Single();
        receiverObj.SetMidiSources([a]); engine.History.Clear();
        stalePicker.SelectedIndex = stalePicker.Items.Cast<string>().ToList().IndexOf("Gamma"); pump();
        check(receiverObj.GetMidiSources().SequenceEqual(new[] { a }) && !engine.History.CanUndo
            && stalePicker.SelectedItem is "Alpha",
            "a reconnect from an outdated MIDI source list preserves the current routes and restores the displayed source");
        staleInspector.Hide(); view.Refresh(); pump();
        var staleSource = Source(a); var target = Target(); var input = target.Global!.Ports.Single(p => !p.Output && p.Purpose == GlobalRouteKind.Midi);
        aObj.Devices.AddMidiEffect(0); engine.History.Clear();
        check(!view.ConnectGlobalMidi(staleSource, target, input) && !engine.History.CanUndo,
            "a stale pre-effect MIDI output cannot pretend to patch the current post-effect source boundary");
        window.Close(); pump();
    }

    private static void SendPatching(Action<bool, string> check, Action pump)
    {
        using var engine = new Engine();
        var sourceObj = engine.Tracks.AddAudio();
        var unusedObj = engine.Tracks.AddReturn()!;
        var r0Obj = engine.Tracks.AddReturn()!;
        var r1Obj = engine.Tracks.AddReturn()!;
        engine.Tracks.AddAudio();
        int source = sourceObj.Id, unused = unusedObj.Id, r0 = r0Obj.Id, r1 = r1Obj.Id;
        Nota.Engine.Track TrackOf(int id) => engine.Tracks.FindById(id)!;
        var view = new ModularView(engine.Tracks, engine.Audio, engine.Midi, engine.Mixer, engine.Transport, engine.History, servicePluginLoads: () => _ = engine.ServicePluginLoads());
        var window = new Window { Width = 1200, Height = 760, Content = view }; window.Show(); view.ShowGlobal(); pump();
        const System.Reflection.BindingFlags Private = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        float Level(int from, int ret) => TrackOf(from).GetSend(engine.Tracks.GetReturnIndex(ret));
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
        engine.History.Clear(); Drag(source, r0);
        check(Level(source, r0) == 1 && sourceObj.GetMainOutput() == -2 && engine.History.CanUndo,
            "dragging the distinct Send port adds a parallel cable without replacing main output");
        engine.History.Clear();
        var inspector = Inspect(source, r0);
        var slider = inspector.Content.Children.OfType<SliderTrack>().Single();
        typeof(SliderTrack).GetMethod("Nudge", Private)!.Invoke(slider, [-0.4]); pump();
        check(Math.Abs(Level(source, r0) - 0.6f) < 1e-5 && engine.History.Undo() && !engine.History.CanUndo && Level(source, r0) == 1
            && engine.History.Redo() && Math.Abs(Level(source, r0) - 0.6f) < 1e-5,
            "the send inspector controls its actual Return level, and one move is one undo step");
        engine.History.Clear();
        sourceObj.SetSend(engine.Tracks.GetReturnIndex(r0), 0.8f); view.Tick(false); pump();
        check(Math.Abs(slider.Norm - 0.8) < 1e-5, "the open send inspector follows levels changed by another control");
        inspector.Content.Children.OfType<ComboBox>().Single().SelectedIndex = 2; pump();
        typeof(SliderTrack).GetMethod("Nudge", Private)!.Invoke(slider, [0.05]);
        check(Level(source, r0) == 0 && Math.Abs(Level(source, r1) - 0.8f) < 1e-5 && engine.History.CanUndo,
            "the send destination picker reconnects atomically and a closed old slider cannot revive its previous cable");
        check(engine.History.Undo() && !engine.History.CanUndo && Math.Abs(Level(source, r0) - 0.8f) < 1e-5 && Level(source, r1) == 0,
            "one undo restores the send's old Return and level");
        inspector.Content.Children.OfType<ComboBox>().Single().SelectedIndex = 0; pump();
        check(Math.Abs(Level(source, r0) - 0.8f) < 1e-5 && Level(source, unused) == 0 && !engine.History.CanUndo,
            "a closed destination picker cannot reconnect a cable restored by undo");
        view.Refresh(); pump(); Drag(source, r1); engine.History.Clear();
        int plain = engine.Tracks.At(4)!.Id;
        Drag(source, plain);
        check(Math.Abs(Level(source, r0) - 0.8f) < 1e-5 && Level(source, r1) == 1 && !engine.History.CanUndo,
            "a send dropped on an ordinary audio input is rejected without changing either parallel cable");
        inspector = Inspect(source, r0);
        var picker = inspector.Content.Children.OfType<ComboBox>().Single(); picker.SelectedIndex = 2; pump();
        check(picker.SelectedIndex == 1 && Math.Abs(Level(source, r0) - 0.8f) < 1e-5 && Level(source, r1) == 1 && !engine.History.CanUndo,
            "reconnecting to an already connected Return preserves both existing sends");
        inspector.Flyout.Hide(); view.Refresh(); pump();
        view.SelectEdge(Cable(source, r0)); view.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Delete }); pump();
        check(Level(source, r0) == 0 && Level(source, r1) == 1 && sourceObj.GetMainOutput() == -2
            && engine.History.Undo() && Math.Abs(Level(source, r0) - 0.8f) < 1e-5,
            "Delete disconnects only the selected send and undo restores it without changing main or other sends");
        view.Refresh(); pump(); Drag(r1, r0); engine.History.Clear(); Drag(r0, r1);
        check(Level(r1, r0) == 1 && Level(r0, r1) == 0 && !engine.History.CanUndo,
            "Return send ports support acyclic routing and reject a reverse feedback cable");
        var oldBusCable = Cable(source, r1);
        engine.Tracks.Remove(unusedObj); engine.History.Clear();
        check(Level(r1, r0) == 1 && Level(r1, r1) == 0,
            "bus compaction remaps a Return's own sends without creating a self-feedback route");
        check(view.DisconnectGlobalSend(oldBusCable) && Level(source, r1) == 0 && Math.Abs(Level(source, r0) - 0.8f) < 1e-5
            && engine.History.Undo() && Level(source, r1) == 1,
            "an old send edge resolves its Return identity after bus compaction instead of editing a same-index Return");
        window.Close(); pump();
    }

    private static void MainPatching(Action<bool, string> check, Action pump)
    {
        using var engine = new Engine();
        var sourceObj = engine.Tracks.AddAudio();
        var receiverObj = engine.Tracks.AddAudio();
        var otherObj = engine.Tracks.AddAudio();
        int source = sourceObj.Id, receiver = receiverObj.Id, other = otherObj.Id;
        sourceObj.Devices.AddAudioEffect(1);
        var view = new ModularView(engine.Tracks, engine.Audio, engine.Midi, engine.Mixer, engine.Transport, engine.History, servicePluginLoads: () => _ = engine.ServicePluginLoads());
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
        engine.History.Clear();
        Drag(patch.Start, patch.End);
        check(sourceObj.GetMainOutput() == receiver && !view.Connecting && engine.History.CanUndo,
            "dragging a real Global main output dot to an input patches authoritative routing");
        var reverse = Arrange(receiver, source);
        Drag(reverse.Start, reverse.End);
        check(receiverObj.GetMainOutput() == -2 && sourceObj.GetMainOutput() == receiver
            && engine.History.Undo() && !engine.History.CanUndo && sourceObj.GetMainOutput() == -2,
            "a rejected cable cycle preserves both routes and adds no undo step");
        engine.History.Redo(); view.Refresh(); pump();
        patch = Arrange(source, receiver);
        var fixedDevice = view.Nodes.First(n => n.Global?.Address is { Kind: GlobalNodeKind.AudioEffect, Track: var t } && t == source);
        fixedDevice.World = new Point(650, 300); fixedDevice.View.IsVisible = true;
        Canvas.SetLeft(fixedDevice.View, fixedDevice.World.X); Canvas.SetTop(fixedDevice.View, fixedDevice.World.Y); pump();
        engine.History.Clear();
        Drag(patch.Start, fixedDevice.View.TranslatePoint(new Point(2, fixedDevice.PortY(0)), window)!.Value);
        check(sourceObj.GetMainOutput() == receiver && sourceObj.Devices.AudioEffectCount == 1 && !engine.History.CanUndo,
            "dropping main audio on a fixed device input preserves the linear chain and existing destination");
        patch = Arrange(source, other);
        window.MouseMove(patch.Start); window.MouseDown(patch.Start, MouseButton.Left); pump();
        check(view.Connecting, "a Global port drag captures the pointer until completion or cancel");
        view.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape }); pump();
        window.MouseUp(patch.End, MouseButton.Left); pump();
        check(!view.Connecting && sourceObj.GetMainOutput() == receiver,
            "the shared Cancel binding ends a main cable drag without rerouting");
        var stale = view.EdgeList.Single(e => e.Global is { Kind: GlobalRouteKind.Main, From.Address.Track: var t } && t == source);
        sourceObj.SetMainOutput(other); engine.History.Clear();
        check(!view.DisconnectGlobalMain(stale) && sourceObj.GetMainOutput() == other && !engine.History.CanUndo,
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
        check(sourceObj.GetMainOutput() == -1 && engine.History.Undo() && sourceObj.GetMainOutput() == other,
            "the cable inspector disconnects only main audio and one undo restores it");
        view.Refresh(); pump();
        var fixedEdge = view.EdgeList.First(e => e.Global?.Kind == GlobalRouteKind.Fixed);
        engine.History.Clear(); view.SelectEdge(fixedEdge);
        view.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Delete }); pump();
        check(!engine.History.CanUndo && sourceObj.Devices.AudioEffectCount == 1,
            "Delete protects fixed linear audio cables and their devices");
        var mainEdge = view.EdgeList.First(e => e.Global is { Kind: GlobalRouteKind.Main, From.Address.Track: var t } && t == source);
        view.SelectEdge(mainEdge);
        view.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Delete }); pump();
        check(sourceObj.GetMainOutput() == -1 && engine.History.CanUndo,
            "the shared Delete binding disconnects the selected editable main cable");
        var oldFrom = view.Nodes.Single(n => n.Global?.Address is { Kind: GlobalNodeKind.Output, Track: var t } && t == source);
        var oldTo = view.Nodes.Single(n => n.Global?.Address is { Kind: GlobalNodeKind.Input, Track: var t } && t == receiver);
        var oldInput = oldTo.Global!.Ports.Single(p => !p.Output && p.Signal == ModularView.PortKind.Audio);
        engine.Reset();
        var newSourceObj = engine.Tracks.AddAudio();
        var newReceiverObj = engine.Tracks.AddAudio();
        var newOtherObj = engine.Tracks.AddAudio();
        int newSource = newSourceObj.Id, newReceiver = newReceiverObj.Id, newOther = newOtherObj.Id;
        newSourceObj.SetMainOutput(newOther); engine.History.Clear();
        check(newSource == source && newReceiver == receiver
            && !view.ConnectGlobalMain(oldFrom, oldTo, oldInput) && !view.DisconnectGlobalMain(mainEdge)
            && newSourceObj.GetMainOutput() == newOther && !engine.History.CanUndo,
            "after project reset, old ports and cables reject writes even when new tracks reuse the same numeric ids");
        window.Close(); pump();
    }

    public static void Capture(string directory)
    {
        Directory.CreateDirectory(directory);
        using var engine = new Engine();
        var lead = engine.Tracks.AddInstrument();
        lead.Name = "Lead";
        lead.Devices.AddMidiEffect(0);
        lead.Devices.AddAudioEffect(7);
        var bass = engine.Tracks.AddInstrument();
        bass.Name = "Bass layers";
        bass.Devices.SetInstrument(3);
        int chain = bass.Rack.AddChain(0);
        bass.Rack.AddChainDevice(chain, 1);
        bass.Rack.AddChainMidi(chain, 2);
        var drums = engine.Tracks.AddAudio();
        drums.Name = "Drums";
        int comp = drums.Devices.AddAudioEffectIndex(1);
        drums.Devices.SetAudioEffectSidechainSource(comp, lead.Id);
        var bus = engine.Tracks.AddGroup();
        bus.Name = "Music bus";
        engine.Tracks.SetGroup(lead, bus);
        engine.Tracks.SetGroup(bass, bus);
        bus.Devices.AddAudioEffect(0);
        var reverb = engine.Tracks.AddReturn()!;
        reverb.Name = "Room";
        reverb.Devices.AddAudioEffect(2);
        lead.SetSend(0, 0.3f);
        bass.SetMidiSources([lead.Id]);
        int mod = lead.Modulation.AddId(ModulatorKind.Lfo);
        lead.Modulation.AddCvLinkToTarget(mod, 0, drums.Id, comp, 0);
        foreach (var theme in new[] { "studio-dark", "studio-light", "ember-graphite", "ember-paper" })
        {
            NotaThemeService.Set(new AppearanceChoice(false, theme, theme, theme));
            var view = new ModularView(engine.Tracks, engine.Audio, engine.Midi, engine.Mixer, engine.Transport, engine.History, servicePluginLoads: () => _ = engine.ServicePluginLoads());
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
        using var engine = new Engine();
        Nota.Engine.Track? audibleTrack = null;
        engine.Transport.SetMetronome(false);
        for (int i = 0; i < 32; i++)
        {
            var t = i == 0
                ? engine.Tracks.AddInstrument()
                : i == 31
                    ? engine.Tracks.AddInstrument(Nota.Engine.InstrumentKind.VoltSynth)
                    : engine.Tracks.AddAudio();
            if (i == 31) audibleTrack = t;
            t.Name = $"Large track {i + 1}";
            for (int d = 0; d < 8; d++) t.Devices.AddAudioEffect(d % 2 == 0 ? 1 : 4);
            if (i == 0)
            {
                t.Devices.SetInstrument(3);
                int nested = t.Rack.AddChain(4);
                var nestedRack = t.Rack.NestedRack(nested);
                int pad = nestedRack.AddChain(0);
                nestedRack.AddAudioEffect(pad, 1);
            }
        }
        var view = new ModularView(engine.Tracks, engine.Audio, engine.Midi, engine.Mixer, engine.Transport, engine.History, servicePluginLoads: () => _ = engine.ServicePluginLoads());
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
        engine.History.Clear();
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
        check(ReferenceEquals(firstNode, view.Nodes[0]) && !engine.History.CanUndo,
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
            CheckNavigationWhilePlaying(engine, audibleTrack!, window, view, check, pump);
        }
        window.Close(); pump();
    }

    private static void CheckNavigationWhilePlaying(Engine engine, Nota.Engine.Track track, Window window, ModularView view,
        Action<bool, string> check, Action pump)
    {
        const int frames = 512, sampleRate = 48000;
        double budgetMs = 1000.0 * frames / sampleRate;
        var block = new float[frames * 2];
        engine.RenderOffline(block, frames, sampleRate);
        engine.Transport.Play(); engine.Midi.NoteOn(track, 60, 0.8f);
        for (int i = 0; i < 12; ++i) engine.Diagnostics.RenderDeviceBlock(block, frames);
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
                engine.Diagnostics.RenderDeviceBlock(block, frames);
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
            engine.Midi.NoteOff(track, 60); engine.Transport.Stop();
        }
        var result = render.Result;
        check(view.Pan != initialPan && view.Scale > initialScale && result.count >= 32 && result.silent == 0 && result.late == 0,
            $"large Global pointer navigation and zoom keep audio flowing ({result.count} blocks, {result.silent} silent, {result.late} late, max {result.worstMs:F2} ms / {budgetMs:F2} ms)");
    }
}
