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
        var dragNode = view.Nodes.First(n => n.Global?.Address is { Track: var owner, Kind: GlobalNodeKind.AudioEffect, Chain: -1 } && owner == audio);
        search.Text = dragNode.Global!.Title; pump();
        var start = dragNode.View.TranslatePoint(new Avalonia.Point(30, 12), window)!.Value;
        var original = dragNode.World;
        ulong deviceId = engine.RoutingObjectId(audio, -1, -1, 1, effectRack);
        Console.WriteLine($"  (Global drag: start {start}, node {original}, zoom {view.Scale}, hit {window.InputHitTest(start)?.GetType().Name})");
        window.MouseMove(start); window.MouseDown(start, MouseButton.Left);
        pump();
        window.MouseMove(start + new Avalonia.Vector(90, 50));
        window.MouseUp(start + new Avalonia.Vector(90, 50), MouseButton.Left); pump();
        check(dragNode.World != original && engine.RoutingObjectId(audio, -1, -1, 1, effectRack) == deviceId,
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
            var restoredView = new ModularView(restoredEngine);
            var restoredWindow = new Window { Width = 1400, Height = 900, Content = restoredView };
            restoredWindow.Show(); restoredView.LoadLayout(bundle); restoredView.ShowGlobal(); pump();
            int audioIndex = Enumerable.Range(0, engine.TrackCount).First(i => engine.TryGetTrackInfo(i, out var ti) && ti.Id == audio);
            restoredEngine.TryGetTrackInfo(audioIndex, out var restoredTrack);
            var restoredNode = restoredView.Nodes.First(n => n.Global?.Address is { Track: var owner, Kind: GlobalNodeKind.AudioEffect, Chain: -1 } && owner == restoredTrack.Id);
            check(restoredNode.World == dragNode.World && restoredNode.Id != dragNode.Id,
                "Global layout remaps to new live device identities after saving and reopening a project");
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
