// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
// One deterministic project for the parent/branch Global captures and real routing checks.

using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Nota.App;
using Nota.Application;
using Nota.Infrastructure;

static class GlobalRoutingChecks
{
    public static void Run(Action<bool, string> check, Action pump)
    {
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
        int midiChain = engine.MidiRackAddChain(track, midiRack);
        engine.MidiRackChainDeviceAdd(track, midiRack, midiChain, 1);
        int audio = engine.AddAudioTrack();
        int effectRack = engine.AddBuiltinDevice(audio, 5);
        int c0 = engine.RackDevAddChain(audio, effectRack, 0);
        int c1 = engine.RackDevAddChain(audio, effectRack, 0);
        engine.RackDevAddChainDevice(audio, effectRack, c0, 1);
        engine.RackDevAddChainDevice(audio, effectRack, c1, 2);
        int group = engine.AddGroupTrack(); engine.SetTrackGroup(track, group);
        int ret = engine.AddReturnTrack(); engine.SetTrackSend(track, 0, 0.5f);
        engine.SetTrackMidiSource(track, engine.AddInstrumentTrack());

        ulong midiId = engine.RoutingObjectId(track, -1, -1, 2, midi);
        ulong childId = engine.RoutingObjectId(track, -1, chain, 1, child);
        ulong chainMidiId = engine.RoutingObjectId(track, -1, chain, 2, chainMidi);
        check(midiId != 0 && childId != 0 && chainMidiId != 0, "native Global identity covers top-level and rack-child MIDI/audio devices");
        check(engine.RoutingObjectId(track, -1, 9999, 1, 0) == 0 && engine.RoutingObjectId(track, -1, chain, 2, -1) == 0,
            "invalid identity addresses return zero rather than another slot's identity");
        var graph = ModularGlobalGraph.Build(engine);
        check(graph.Nodes.Select(n => n.Key).Distinct().Count() == graph.Nodes.Count, "all Global node keys are unique, including nested boundaries");
        check(graph.Nodes.Any(n => n.Address.Track == engine.MasterTrackId) && graph.Nodes.Any(n => n.Address.Track == group)
            && graph.Nodes.Any(n => n.Address.Track == ret), "Global includes groups, returns and Master");
        check(graph.Nodes.Any(n => n.Address.Track == track && n.Address.Rack == nestedAddress && n.Address.Kind == GlobalNodeKind.AudioEffect),
            "nested Drum Rack child effect is visible without opening a track or rack");
        check(graph.Nodes.Any(n => n.Address.Track == track && n.Address.Rack == -1000 - midiRack && n.Address.Kind == GlobalNodeKind.MidiEffect),
            "MIDI Effect Rack internal device is visible");
        check(graph.Edges.All(e => e.From.Ports.Any(p => p.Output && p.Key == e.FromPort) && e.To.Ports.Any(p => !p.Output && p.Key == e.ToPort)),
            "every projected cable joins actual typed input/output ports");
        check(graph.Edges.Where(e => e.From.Address.Track == track && e.To.Address.Track == group).Any(e => e.Kind == GlobalRouteKind.Main)
            && graph.Edges.Any(e => e.From.Address.Track == track && e.To.Address.Track == ret && e.Kind == GlobalRouteKind.Send),
            "main group output and parallel return send remain distinct routes");
        check(graph.Edges.Any(e => e.From.Address.Track != track && e.To.Address.Track == track && e.Kind == GlobalRouteKind.Midi),
            "internal MIDI route reaches the receiving instrument separately from its MIDI FX chain");

        string key = graph.Nodes.Single(n => n.Address.Track == track && n.Address.Kind == GlobalNodeKind.MidiEffect && n.Address.Chain < 0 && n.Address.Slot == midi).Key;
        engine.MoveMidiEffect(track, midi, midiRack);
        var moved = ModularGlobalGraph.Build(engine);
        check(moved.Nodes.Any(n => n.Key == key && n.Address.Slot == midiRack), "moving a MIDI effect retains its Global identity");
        engine.RackAddChainDevice(track, chain, 2);
        engine.RackMoveChainDevice(track, chain, child, 1);
        check(engine.RoutingObjectId(track, -1, chain, 1, 1) == childId, "moving a rack child retains its Global identity");

        // Serial rack topology must connect complete chains, rather than rendering parallel fan-out.
        engine.RackDevSetMode(audio, effectRack, 1);
        var serial = ModularGlobalGraph.Build(engine);
        check(serial.Edges.Any(e => e.From.Address.Track == audio && e.From.Address.Kind == GlobalNodeKind.Chain
            && e.From.Address.Chain == c0 && e.To.Address.Kind == GlobalNodeKind.Chain && e.To.Address.Chain == c1),
            "Serial Audio Effect Rack connects chain output to the next chain input");
        var view = new ModularView(engine);
        var window = new Window { Width = 1400, Height = 900, Content = view }; window.Show(); view.ShowGlobal(); pump();
        check(view.Nodes.Count == serial.Nodes.Count && view.EdgeList.Count == serial.Edges.Count,
            "the real canvas materializes every Global node and cable");
        check(view.EdgeList.All(e => e.FromPort >= 0 && e.ToPort >= 0), "Global cables anchor to explicit indexed ports");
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
            var view = new ModularView(engine);
            var window = new Window { Width = 1700, Height = 1000, Content = view };
            window.Show();
            view.ShowGlobal();
            for (int i = 0; i < 3; i++) Dispatcher.UIThread.RunJobs();
            using (var frame = window.CaptureRenderedFrame()) frame?.Save(Path.Combine(directory, $"global-{theme}.png"));
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
    }
}
