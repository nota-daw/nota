// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The Modular canvas when a gesture is cut short (#1247, 049): a node drag, a pan or a cable that loses the
// pointer ends there, so the graph goes on following the project, and only a graph that can be seen ticks.

using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;
using Nota.App;
using Nota.Engine;
using Nota.Presentation;

internal static class ModularGestureChecks
{
    private const BindingFlags Flags = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;

    /// <summary>Runs the cases and returns how many checks ran.</summary>
    internal static int Run(Action<bool, string> check, Action pump)
    {
        int ran = 0;
        void Check(bool ok, string label) { ran++; check(ok, label); }
        NodeDrags(Check, pump);
        Pans(Check, pump);
        Cables(Check, pump);
        Views(Check, pump);
        Hosts(Check, pump);
        return ran;
    }

    private static void NodeDrags(Action<bool, string> check, Action pump)
    {
        foreach (bool global in new[] { true, false })
        {
            string view = global ? "the global graph" : "a track's graph";
            using var r = new Rig(pump, global);
            var node = r.Node(r.Effect);
            var home = node.World;
            r.Grab(node);
            r.Move(new Vector(60, 30));
            check(node.World != home, $"in {view}, a node follows the pointer");
            r.LosePointer();
            check(node.World == home, $"in {view}, a node whose drag lost the pointer goes back");
            r.Move(new Vector(40, 40));
            check(node.World == home, $"in {view}, it no longer follows the pointer");
            r.Up();

            var other = r.Node(r.Second);
            var place = other.World;
            Thread.Sleep(600);   // the node is back where it was pressed, and this is not a double-click
            r.Grab(r.Node(r.Effect));
            r.Move(new Vector(10, 10));
            r.View.Refresh(); pump();
            r.MoveOver(r.Node(r.Second), new Vector(25, 5));
            check(r.Node(r.Second).World == place, $"in {view}, after a rebuild in the middle of a drag no other node moves");
            r.Up();
            if (!global) continue;
            r.Track.Devices.SetAudioEffectBypassed(r.Effect, true);
            r.Poll();
            check(r.Node(r.Effect).Global!.Bypassed, "the global graph follows the project after a drag was cut short");
        }
        using var done = new Rig(pump, global: true);
        var moved = done.Node(done.Effect);
        done.Grab(moved);
        done.Move(new Vector(60, 30));
        var end = moved.World;
        done.Up();
        done.View.Refresh(); pump();
        check(done.Node(done.Effect).World == end, "a finished drag keeps the node where it was dropped");

        // macOS: the pointer is lost first, and the button-up follows in the same turn.
        using var mac = new Rig(pump, global: true);
        mac.Grab(mac.Node(mac.Effect));
        mac.Move(new Vector(60, 30));
        end = mac.Node(mac.Effect).World;
        mac.LoseThenRelease();
        mac.View.Refresh(); pump();
        check(mac.Node(mac.Effect).World == end, "a drag that lost the pointer just before the release keeps the node there");
        using var chain = new Rig(pump, global: false);
        chain.Grab(chain.Node(chain.Effect));
        chain.Move(new Vector(chain.Node(chain.Second).World.X - chain.Node(chain.Effect).World.X + 150, 0) * chain.View.Scale);
        string order = chain.Chain;
        chain.LoseThenRelease();
        check(chain.Chain != order, $"and reorders the chain when it crossed a sibling ({order} → {chain.Chain})");
    }

    private static void Pans(Action<bool, string> check, Action pump)
    {
        using var r = new Rig(pump, global: true);
        r.Press(new Point(20, 600));
        r.Move(new Vector(30, 20));
        var pan = r.View.Pan;
        r.LosePointer();
        r.Move(new Vector(50, 50));
        check(r.View.Pan == pan, "a pan that lost the pointer stays where it is");
        r.Up();
        r.Track.Devices.SetAudioEffectBypassed(r.Effect, true);
        r.Poll();
        check(r.Node(r.Effect).Global!.Bypassed, "the global graph follows the project after a pan was cut short");
    }

    private static void Cables(Action<bool, string> check, Action pump)
    {
        using (var r = new Rig(pump, global: false))
        {
            bool? hint = null;
            r.View.ConnectHintChanged += on => hint = on;
            r.PullCable();
            check(r.View.Connecting && hint == true, "a CV cable is pulled from a modulator");
            r.LosePointer();
            check(!r.View.Connecting && hint == false, "a CV cable that lost the pointer is dropped, with its hint");
            r.Up();
        }
        using (var r = new Rig(pump, global: false))
        {
            r.PullCable();
            r.View.Show(r.Other.Id); pump();
            check(!r.View.Connecting, "a CV cable ends when the graph shows another track");
            r.Up();
            check(r.Links == 0, $"and links nothing there ({r.Links})");
        }
        using (var r = new Rig(pump, global: false))
        {
            r.PullCable();
            r.Up();
            check(!r.View.Connecting && r.Links == 0, "a CV cable dropped on nothing links nothing");
        }
    }

    // A connection is the project's: another view of the graph shows it again and changes nothing.
    private static void Views(Action<bool, string> check, Action pump)
    {
        using var r = new Rig(pump, global: true);
        r.Send();
        int Sends() => r.View.EdgeList.Count(e => e.Global is { Kind: GlobalRouteKind.Send });
        r.View.Refresh(); pump();
        int before = Sends(), steps = r.Changes;
        r.View.Show(r.Track.Id); pump();
        r.View.Show(r.Other.Id); pump();
        r.View.ShowGlobal(); pump();
        check(before == 1 && Sends() == 1 && r.Track.GetSend(0) == 1 && r.Changes == steps, $"a send survives a look at two tracks ({before}, {Sends()}, {r.Track.GetSend(0)})");
    }

    // The app's tick runs the graph only where it can be seen.
    private static void Hosts(Action<bool, string> check, Action pump)
    {
        var vm = App.Services.GetRequiredService<MainWindowViewModel>();
        vm.Engine.Audio.Stop();
        vm.Engine.Tracks.AddAudio().Devices.AddAudioEffectIndex(4);
        var window = new MainWindow { DataContext = vm };
        T Field<T>(string name) => (T)typeof(MainWindow).GetField(name, Flags)!.GetValue(window)!;
        void Call(string name, params object[] args) => typeof(MainWindow).GetMethod(name, Flags)!.Invoke(window, args);
        var views = typeof(MainWindow).GetNestedType("MainView", Flags)!;
        void Show(string view) => Call("SetView", Enum.Parse(views, view));
        window.Show(); pump();
        var graph = Field<ModularView>("_modular");
        var tick = typeof(MainWindowViewModel).GetMethod("OnTick", Flags)!;
        void Expect(bool want, string label)
        {
            pump();
            double before = graph.CvPhase;
            tick.Invoke(vm, null);
            check(graph.CvPhase != before == want, $"{label}: the graph {(want ? "ticks" : "rests")}");
        }
        Show("Arrangement"); Expect(false, "behind the Arrangement");
        Show("Modular"); Expect(true, "in the main window");
        Call("SetDetailMaximized", true); Expect(graph.IsEffectivelyVisible, "with the editor maximized");
        Call("SetDetailMaximized", false);
        Call("ToggleModularWindow"); Expect(true, "in its own window");
        var own = Field<ModularWindow>("_modularWindow");
        own.WindowState = WindowState.Minimized; Expect(false, "in a minimized window");
        own.WindowState = WindowState.Normal; Expect(true, "in its window restored");
        window.WindowState = WindowState.Minimized; Expect(true, "in its window over a minimized main window");
        window.WindowState = WindowState.Normal;
        Call("ToggleModularWindow"); Expect(true, "docked again");
        Show("Arrangement"); Expect(false, "behind the Arrangement again");
    }

    /// <summary>A shown graph of a track with two effects and a modulator, beside another with one.</summary>
    internal sealed class Rig : IDisposable
    {
        private readonly Engine _engine = new();
        internal Engine Engine => _engine;
        internal Window Host => _host;
        private readonly Action _pump;
        private readonly Window _host;
        private Point _at;
        private IPointer? _pointer;
        internal readonly Track Track, Other;
        internal readonly int Effect, Second;
        internal readonly ModularView View;

        internal Rig(Action pump, bool global)
        {
            _pump = pump;
            _engine.Audio.Stop();
            Track = _engine.Tracks.AddAudio();
            Other = _engine.Tracks.AddAudio();
            Effect = Track.Devices.AddAudioEffectIndex(4);
            Second = Track.Devices.AddAudioEffectIndex(1);
            Other.Devices.AddAudioEffectIndex(4);
            View = new ModularView(_engine.Tracks, _engine.Audio, _engine.Midi, _engine.Mixer, _engine.Transport, _engine.History, servicePluginLoads: () => _ = _engine.ServicePluginLoads());
            View.Changed += () => Changes++;
            _host = new Window { Width = 1500, Height = 800, Content = View };
            _host.AddHandler(InputElement.PointerPressedEvent, (_, e) => _pointer = e.Pointer, RoutingStrategies.Tunnel, handledEventsToo: true);
            _host.Show();
            if (global) View.ShowGlobal(); else { View.Show(Track.Id); View.AddModulatorAt(0); }
            _pump();
        }

        internal int Changes { get; private set; }
        internal void Send() { var bus = _engine.Tracks.AddReturn(); Track.SetSendConnections([bus.Id], [1]); }

        internal int Links => _engine.Tracks.ReadCvTopology().Links.Count();

        internal ModularView.GNode Node(int slot) => View.IsGlobal
            ? View.Nodes.Single(n => n.Global?.Address is { Kind: GlobalNodeKind.AudioEffect, Chain: -1 } a && a.Track == Track.Id && a.Slot == slot)
            : View.Nodes.Single(n => n.IsChainDevice && n.SlotIndex == slot);

        private Point Header(ModularView.GNode node) => node.View.TranslatePoint(new Point(node.View.Bounds.Width / 2, 10), _host)!.Value;

        internal void Press(Point at) { _host.MouseDown(_at = at, MouseButton.Left); _pump(); }
        internal void Grab(ModularView.GNode node) => Press(Header(node));
        internal void Move(Vector by) { _host.MouseMove(_at += by, RawInputModifiers.LeftMouseButton); _pump(); }
        internal void MoveOver(ModularView.GNode node, Vector by) { _host.MouseMove(_at = Header(node), RawInputModifiers.LeftMouseButton); Move(by); }
        internal void MoveTo(Point to) => Move(to - _at);
        internal void Up() { _host.MouseUp(_at, MouseButton.Left); _pump(); }

        /// <summary>What happens when the window is left in the middle of a drag.</summary>
        internal void LosePointer() { _pointer!.Capture(null); _pump(); }

        internal void LoseThenRelease()
        {
            var held = (Interactive)_pointer!.Captured!;
            _pointer.Capture(null);
            held.RaiseEvent(new PointerReleasedEventArgs(held, _pointer, _host, _at, 0, new PointerPointProperties(), KeyModifiers.None, MouseButton.Left));
            _pump();
        }

        internal string Chain => string.Join(",", Enumerable.Range(0, Track.Devices.AudioEffectCount).Select(Track.Devices.GetAudioEffectName));

        /// <summary>A point of the canvas, as the window counts it.</summary>
        internal Point OnCanvas(Point p) => EnvelopeEditingChecks.Prop<Control>(View, "_viewport").TranslatePoint(p, _host)!.Value;

        internal void PullCable(int kind = -1)
        {
            var node = View.Nodes.First(n => n.Slot == ModularView.Slot.Modulator && (kind < 0 || n.ModKind == kind));
            var world = node.Anchor(ModularView.PortKind.Cv, output: true);
            var viewport = EnvelopeEditingChecks.Prop<Control>(View, "_viewport");
            Press(viewport.TranslatePoint(new Point(world.X * View.Scale + View.Pan.X, world.Y * View.Scale + View.Pan.Y), _host)!.Value);
            Move(new Vector(30, 60));
        }

        internal void Poll() { for (int i = 0; i < 8; i++) View.Tick(false); _pump(); }

        public void Dispose() { _host.Close(); _pump(); _engine.Dispose(); }
    }
}
