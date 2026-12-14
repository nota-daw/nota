// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Nota.App;
using Nota.Application;
using Nota.Engine;

static class GlobalPollingChecks
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    public static void Run(Action<bool, string> check, Action pump)
    {
        using var engine = new Engine();
        var source = engine.Tracks.AddInstrument((InstrumentKind)0);
        var target = engine.Tracks.AddAudio();
        var receiver = engine.Tracks.AddInstrument((InstrumentKind)0);
        var ret = engine.Tracks.AddReturn()!;
        int bus = engine.Tracks.GetReturnIndex(ret.Id);
        int gain = target.Devices.AddAudioEffectIndex(4), rackIdx = target.Devices.AddAudioEffectIndex(5);
        var rack = target.Devices.EffectRackAt(rackIdx);
        int chain = rack.AddChain(0);
        rack.AddAudioEffect(chain, 1);
        source.SetSend(bus, 0.5f);
        var view = new ModularView(engine.Tracks, engine.Audio, engine.Midi, engine.Mixer, engine.Transport, engine.History, servicePluginLoads: () => _ = engine.ServicePluginLoads());
        var window = new Window { Width = 1200, Height = 760, Content = view };
        window.Show(); view.ShowGlobal(); pump();
        void Poll() { for (int i = 0; i < 8; ++i) view.Tick(false); pump(); }
        ModularView.GNode Gain() => view.Nodes.Single(n => n.Global?.Address is { Track: var t, Kind: GlobalNodeKind.AudioEffect, Chain: -1, Slot: var s } && t == target.Id && s == gain);
        var original = Gain();
        typeof(ModularView).GetMethod("SelectNode", Private)!.Invoke(view, [original]);
        var saved = (Dictionary<string, Point>)typeof(ModularView).GetField("_savedPos", Private)!.GetValue(view)!;
        var position = saved[original.Id] = new Point(905, 175);
        double scale = view.Scale; Vector pan = view.Pan;
        engine.History.Clear();
        source.SetMainOutput(target.Id); Poll();
        check(view.EdgeList.Any(e => e.Global is { Kind: GlobalRouteKind.Main } g && g.From.Address.Track == source.Id && g.To.Address.Track == target.Id)
            && Gain().World == position && Gain().Selected && view.Scale == scale && view.Pan == pan,
            "Global polls external main edits while preserving manual layout, selection and viewport");
        bool undone = engine.History.Undo(); Poll();
        check(undone && view.EdgeList.Any(e => e.Global is { Kind: GlobalRouteKind.Main } g && g.From.Address.Track == source.Id && g.To.Address.Track == engine.MasterTrackId),
            "Global polling follows authoritative route undo without a host Refresh");
        receiver.SetMidiSources([source.Id]); Poll();
        check(view.EdgeList.Any(e => e.Global is { Kind: GlobalRouteKind.Midi } g && g.From.Address.Track == source.Id && g.To.Address.Track == receiver.Id),
            "Global polls externally edited internal MIDI source lists while stopped");
        engine.History.Clear();
        var stable = Gain(); view.ShowGlobalDeviceEditor(stable); pump();
        var inspector = (Flyout)typeof(ModularView).GetField("_globalInspector", Private)!.GetValue(view)!;
        source.SetSend(bus, 0.8f); rack.Volume = 0.5f; Poll();
        check(ReferenceEquals(stable, Gain()) && inspector.IsOpen && !engine.History.CanUndo
            && view.Nodes.Any(n => n.Global?.Address is { Track: var t, Rack: -1, Slot: var r, Kind: GlobalNodeKind.RackOutput } && t == target.Id && r == rackIdx
                && n.Global.Detail.Contains("50") && n.View.GetVisualDescendants().OfType<TextBlock>().Any(text => text.Text == n.Global.Detail)),
            "display-only send/rack levels refresh without rebuilding nodes, closing editors or writing history");
        inspector.Hide(); pump();
        source.SetSend(bus, 0); Poll();
        check(!view.EdgeList.Any(e => e.Global is { Kind: GlobalRouteKind.Send } g && g.From.Address.Track == source.Id && g.To.Address.Track == ret.Id),
            "a default-path send fader crossing zero removes its cable on the next poll");
        int added = rack.AddAudioEffect(chain, 4); Poll();
        check(view.Nodes.Any(n => n.Global?.Address is { Track: var t, Rack: var r, Chain: var c, Slot: var s, Kind: GlobalNodeKind.AudioEffect }
            && t == target.Id && r == rackIdx && c == chain && s == added),
            "Global polls device additions inside an existing rack");
        var beforeDrag = Gain();
        typeof(ModularView).GetField("_nodeDrag", Private)!.SetValue(view, true);
        target.Devices.SetAudioEffectBypassed(gain, true); Poll();
        check(ReferenceEquals(beforeDrag, Gain()) && !Gain().Global!.Bypassed,
            "external graph updates wait while a node owns pointer capture");
        typeof(ModularView).GetField("_nodeDrag", Private)!.SetValue(view, false); Poll();
        check(Gain().Global!.Bypassed, "the deferred external bypass update arrives after node dragging ends");
        ulong oldIdentity = Gain().Global!.ObjectId;
        engine.Reset(); var replacement = engine.Tracks.AddAudio(); replacement.Devices.AddAudioEffectIndex(4); Poll();
        check(view.Nodes.All(n => n.Global?.ObjectId != oldIdentity)
            && view.Nodes.Any(n => n.Global?.Address.Track == replacement.Id && n.Global.Address.Kind == GlobalNodeKind.AudioEffect),
            "polling replaces stale Global identities after project reset and numeric id reuse");
        window.Close(); pump();
    }
}
