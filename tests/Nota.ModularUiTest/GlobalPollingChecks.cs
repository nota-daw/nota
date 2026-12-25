// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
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
        var drag = typeof(ModularView).GetField("_nodeDrag", Private)!.GetValue(view)!;
        void HoldNode(bool held) => drag.GetType().GetProperty("IsActive", Private)!.SetValue(drag, held);
        var beforeDrag = Gain();
        HoldNode(true);
        target.Devices.SetAudioEffectBypassed(gain, true); Poll();
        check(ReferenceEquals(beforeDrag, Gain()) && !Gain().Global!.Bypassed,
            "external graph updates wait while a node owns pointer capture");
        HoldNode(false); Poll();
        check(Gain().Global!.Bypassed, "the deferred external bypass update arrives after node dragging ends");
        ulong oldIdentity = Gain().Global!.ObjectId;
        engine.Reset(); var replacement = engine.Tracks.AddAudio(); replacement.Devices.AddAudioEffectIndex(4); Poll();
        check(view.Nodes.All(n => n.Global?.ObjectId != oldIdentity)
            && view.Nodes.Any(n => n.Global?.Address.Track == replacement.Id && n.Global.Address.Kind == GlobalNodeKind.AudioEffect),
            "polling replaces stale Global identities after project reset and numeric id reuse");
        window.Close(); pump();
        ScopePolling(replacement.Modulation, check, pump);
        AuroraPreviewPolling(check, pump);
        DeviceLfoPreviewPolling(check, pump);
        EffectPreviewPolling(check, pump);
    }

    private static void ScopePolling(ModulatorCollection mods, Action<bool, string> check, Action pump)
    {
        int requests = 0;
        int scope = mods.AddId(ModulatorKind.Scope);
        var trace = new ModularView.ScopeViz(mods, scope, () => { ++requests; return null; });
        var panel = new Border { Child = trace };
        var window = new Window { Width = 480, Height = 300, Content = panel };
        window.Show(); pump();
        trace.Update();
        panel.IsVisible = false; pump();
        trace.Update();
        panel.Child = null; pump();
        trace.Update();
        check(requests == 1, "Scope requests a native trace only while its visual is attached and visible");
        window.Close(); pump();
    }

    private static void AuroraPreviewPolling(Action<bool, string> check, Action pump)
    {
        var requests = new List<int>();
        var strip = new AuroraLfoStrip((lfo, output) =>
        {
            requests.Add(lfo);
            return output.Length;
        });
        var panel = new Border { Child = strip, IsVisible = false };
        var window = new Window { Width = 480, Height = 300, Content = panel };
        void Paint() { pump(); using var frame = window.CaptureRenderedFrame(); }
        strip.Set(0, 0, 0.5f, 0, 1);
        window.Show(); Paint();
        bool hidden = requests.Count == 0;
        panel.IsVisible = true; Paint(); Paint();
        strip.Set(1, 0, 0.5f, 0, 1); Paint();
        check(hidden && requests.SequenceEqual([0, 1]),
            "Aurora requests one engine preview per selected waveform when its graph is visible");
        window.Close(); pump();
    }

    private static void DeviceLfoPreviewPolling(Action<bool, string> check, Action pump)
    {
        int samplerReads = 0, twinReads = 0, filterReads = 0;
        var sampler = new SamplerModView(samples => { samplerReads++; return new(samples.Length, 0.25f, 1); })
        { Height = 120 };
        var twin = new TwinLfoView(samples => { twinReads++; return new(samples.Length, -1, 0); }) { Height = 120 };
        var filter = new AfLfoView((raw, left, right) => { filterReads++; return new(raw.Length, 2, 1, 1, -1, 0, false, false); })
        { Height = 120 };
        var hidden = new StackPanel { IsVisible = false, Children = { sampler, filter } };
        var panel = new StackPanel { Children = { hidden, twin } };
        var window = new Window { Width = 480, Height = 300, Content = panel };
        void Paint() { pump(); using var frame = window.CaptureRenderedFrame(); }
        window.Show(); Paint();
        bool twinOnly = twinReads > 0 && samplerReads == 0 && filterReads == 0;
        int visibleReads = twinReads;
        panel.Children.Remove(twin);
        hidden.IsVisible = true;
        twin.Refresh(); Paint();
        check(twinOnly && samplerReads > 0 && filterReads > 0 && twinReads == visibleReads,
            "Sampler, Twin and Auto Filter request engine previews only while attached and visible");
        window.Close(); pump();
    }

    private static void EffectPreviewPolling(Action<bool, string> check, Action pump)
    {
        int orbitReads = 0, chorusReads = 0, keysReads = 0;
        var orbit = new OrbitGainView(new StereoLfoTrace((left, _) => { orbitReads++; return new(left.Length, 0); }));
        var chorus = new ChorusVoicesView((_, _) => { chorusReads++; return 2; });
        var keys = new KeysTremView(_ => 0, samples => { keysReads++; return new(samples.Length, 0.3f, 0); });
        var panel = new StackPanel { IsVisible = false, Children = { orbit, chorus, keys } };
        var window = new Window { Width = 480, Height = 300, Content = panel };
        void Paint() { pump(); using var frame = window.CaptureRenderedFrame(); }
        void Update()
        {
            orbit.Set(0.3, 0.8, 0.4, 500, true);
            chorus.Set(8, 4, 0, 500, false, true, [8, 8, 8]);
            keys.InvalidateVisual();
        }
        window.Show(); Update(); Paint();
        bool hidden = orbitReads == 0 && chorusReads == 0 && keysReads == 0;
        panel.IsVisible = true; Update(); Paint();
        var visible = (orbitReads, chorusReads, keysReads);
        panel.Children.Clear(); Update(); Paint();
        check(hidden && visible is (> 0, > 0, > 0) && visible == (orbitReads, chorusReads, keysReads),
            "Orbit, Chorus and Keys read native previews only while attached and visible");
        window.Close(); pump();
    }
}
