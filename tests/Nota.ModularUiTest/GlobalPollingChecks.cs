// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Nota.App;
using Nota.Application;
using Nota.Infrastructure;

static class GlobalPollingChecks
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
    public static void Run(Action<bool, string> check, Action pump)
    {
        using var engine = new NotaEngine();
        int source = engine.AddInstrumentTrack(), target = engine.AddAudioTrack(), receiver = engine.AddInstrumentTrack();
        int ret = engine.AddReturnTrack(), bus = engine.TrackReturnIndex(ret);
        int gain = engine.AddBuiltinDevice(target, 4), rack = engine.AddBuiltinDevice(target, 5);
        int chain = engine.RackDevAddChain(target, rack, 0);
        engine.RackDevAddChainDevice(target, rack, chain, 1);
        engine.SetTrackSend(source, bus, 0.5f);
        var view = new ModularView(engine.RawEngine, engine);
        var window = new Window { Width = 1200, Height = 760, Content = view };
        window.Show(); view.ShowGlobal(); pump();
        void Poll() { for (int i = 0; i < 8; ++i) view.Tick(false); pump(); }
        ModularView.GNode Gain() => view.Nodes.Single(n => n.Global?.Address is { Track: var t, Kind: GlobalNodeKind.AudioEffect, Chain: -1, Slot: var s } && t == target && s == gain);
        var original = Gain();
        typeof(ModularView).GetMethod("SelectNode", Private)!.Invoke(view, [original]);
        var saved = (Dictionary<string, Point>)typeof(ModularView).GetField("_savedPos", Private)!.GetValue(view)!;
        var position = saved[original.Id] = new Point(905, 175);
        double scale = view.Scale; Vector pan = view.Pan;
        engine.ClearUndoHistory();
        engine.SetTrackMainOutput(source, target); Poll();
        check(view.EdgeList.Any(e => e.Global is { Kind: GlobalRouteKind.Main } g && g.From.Address.Track == source && g.To.Address.Track == target)
            && Gain().World == position && Gain().Selected && view.Scale == scale && view.Pan == pan,
            "Global polls external main edits while preserving manual layout, selection and viewport");
        bool undone = engine.Undo(); Poll();
        check(undone && view.EdgeList.Any(e => e.Global is { Kind: GlobalRouteKind.Main } g && g.From.Address.Track == source && g.To.Address.Track == engine.MasterTrackId),
            "Global polling follows authoritative route undo without a host Refresh");
        engine.SetTrackMidiSources(receiver, [source]); Poll();
        check(view.EdgeList.Any(e => e.Global is { Kind: GlobalRouteKind.Midi } g && g.From.Address.Track == source && g.To.Address.Track == receiver),
            "Global polls externally edited internal MIDI source lists while stopped");
        engine.ClearUndoHistory();
        var stable = Gain(); view.ShowGlobalDeviceEditor(stable); pump();
        var inspector = (Flyout)typeof(ModularView).GetField("_globalInspector", Private)!.GetValue(view)!;
        engine.SetTrackSend(source, bus, 0.8f); engine.RackDevSetVolume(target, rack, 0.5f); Poll();
        check(ReferenceEquals(stable, Gain()) && inspector.IsOpen && !engine.CanUndo
            && view.Nodes.Any(n => n.Global?.Address is { Track: var t, Rack: -1, Slot: var r, Kind: GlobalNodeKind.RackOutput } && t == target && r == rack
                && n.Global.Detail.Contains("50") && n.View.GetVisualDescendants().OfType<TextBlock>().Any(text => text.Text == n.Global.Detail)),
            "display-only send/rack levels refresh without rebuilding nodes, closing editors or writing history");
        inspector.Hide(); pump();
        engine.SetTrackSend(source, bus, 0); Poll();
        check(!view.EdgeList.Any(e => e.Global is { Kind: GlobalRouteKind.Send } g && g.From.Address.Track == source && g.To.Address.Track == ret),
            "a default-path send fader crossing zero removes its cable on the next poll");
        int added = engine.RackDevAddChainDevice(target, rack, chain, 4); Poll();
        check(view.Nodes.Any(n => n.Global?.Address is { Track: var t, Rack: var r, Chain: var c, Slot: var s, Kind: GlobalNodeKind.AudioEffect }
            && t == target && r == rack && c == chain && s == added),
            "Global polls device additions inside an existing rack");
        var beforeDrag = Gain();
        typeof(ModularView).GetField("_nodeDrag", Private)!.SetValue(view, true);
        engine.SetDeviceBypassed(target, gain, true); Poll();
        check(ReferenceEquals(beforeDrag, Gain()) && !Gain().Global!.Bypassed,
            "external graph updates wait while a node owns pointer capture");
        typeof(ModularView).GetField("_nodeDrag", Private)!.SetValue(view, false); Poll();
        check(Gain().Global!.Bypassed, "the deferred external bypass update arrives after node dragging ends");
        ulong oldIdentity = Gain().Global!.ObjectId;
        engine.Reset(); int replacement = engine.AddAudioTrack(); engine.AddBuiltinDevice(replacement, 4); Poll();
        check(view.Nodes.All(n => n.Global?.ObjectId != oldIdentity)
            && view.Nodes.Any(n => n.Global?.Address.Track == replacement && n.Global.Address.Kind == GlobalNodeKind.AudioEffect),
            "polling replaces stale Global identities after project reset and numeric id reuse");
        window.Close(); pump();
    }
}
