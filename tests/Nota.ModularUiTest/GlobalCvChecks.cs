// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Nota.App;
using Nota.Application;
using Nota.Application.Localization;
using Nota.Engine;

static class GlobalCvChecks
{
    public static void Run(Action<bool, string> check, Action pump)
    {
        using var engine = new Engine();
        var owner = engine.Tracks.AddAudio();
        int lfo = owner.Modulation.AddId((ModulatorKind)0), math = owner.Modulation.AddId((ModulatorKind)5);
        int scope = owner.Modulation.AddId((ModulatorKind)6), effect = owner.Devices.AddAudioEffectIndex(4);
        var target = engine.Tracks.AddAudio();
        int first = target.Devices.AddAudioEffectIndex(4), second = target.Devices.AddAudioEffectIndex(1);
        var rack = engine.Tracks.AddInstrument(InstrumentKind.InstrumentRack);
        int outer = rack.Rack.AddChain(4);
        int host = InstrumentRack.NestedRackAddress(outer);
        var nestedRack = rack.Rack.NestedRack(outer);
        int pad = nestedRack.AddChain(0), nested = nestedRack.AddAudioEffect(pad, 4);
        var view = new ModularView(engine.Tracks, engine.Audio, engine.Midi, engine.Mixer, engine.Transport, engine.History, servicePluginLoads: () => _ = engine.ServicePluginLoads()); var window = new Window { Width = 1200, Height = 800, Content = view };
        window.Show(); view.ShowGlobal(); pump();
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        ModularView.GNode Node(int track, GlobalNodeKind kind, int slot, int chain = -1, int rackId = -1)
            => view.Nodes.Single(n => n.Global?.Address is { } a && a.Track == track && a.Kind == kind && a.Slot == slot && a.Chain == chain && a.Rack == rackId);
        ModularView.GNode Mod(int id) => Node(owner.Id, GlobalNodeKind.Modulator, id);
        ModularView.GNode Fx(int id) => Node(target.Id, GlobalNodeKind.AudioEffect, id);
        GlobalPort Port(ModularView.GNode n, bool output, string key) => n.Global!.Ports.Single(p => p.Output == output && p.Key == key);
        ModularView.GEdge Cable(ulong id) => view.EdgeList.Single(x => x.Global is { Kind: GlobalRouteKind.Cv } route && route.Identity == id);
        bool Connect(ModularView.GNode from, string key, ModularView.GNode to, string input = "cv")
            => view.ConnectGlobalCv(from, Port(from, true, key), to, Port(to, false, input));
        void Refresh() { view.Refresh(); pump(); }
        void Pick(string query)
        {
            var picker = ParamPickerPanel.Last!.Value; picker.Model.Query = query;
            picker.Pick(picker.Model.Pick()!); pump();
        }
        void Drag(ModularView.GNode from, string key, ModularView.GNode to, bool cancel = false)
        {
            foreach (var n in view.Nodes) n.View.IsVisible = n == from || n == to;
            from.World = new Point(100, 100); to.World = new Point(650, 100);
            foreach (var n in new[] { from, to }) { Canvas.SetLeft(n.View, n.World.X); Canvas.SetTop(n.View, n.World.Y); }
            typeof(ModularView).GetField("_scale", Private)!.SetValue(view, 0.6);
            typeof(ModularView).GetField("_pan", Private)!.SetValue(view, new Vector());
            typeof(ModularView).GetMethod("ApplyTransform", Private)!.Invoke(view, null); pump();
            int oi = from.Global?.Ports.Where(p => p.Output).ToList().FindIndex(p => p.Key == key) ?? 0;
            int ii = to.Global?.Ports.Where(p => !p.Output).ToList().FindIndex(p => p.Key == "cv") ?? 0;
            var start = from.View.TranslatePoint(new Point(from.NodeWidth - 2, from.PortY(oi)), window)!.Value;
            var end = to.View.TranslatePoint(new Point(2, to.PortY(ii)), window)!.Value;
            window.MouseMove(start); window.MouseDown(start, MouseButton.Left); pump();
            if (cancel) { view.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Escape }); pump(); }
            window.MouseMove(end); window.MouseUp(end, MouseButton.Left); pump();
        }
        (Flyout Flyout, StackPanel Content) Inspect(ModularView.GEdge edge)
        {
            typeof(ModularView).GetMethod("ShowGlobalCvEditor", Private)!.Invoke(view, [edge]); pump();
            var f = (Flyout)typeof(ModularView).GetField("_globalRouteInspector", Private)!.GetValue(view)!;
            return (f, (StackPanel)f.Content!);
        }
        void Click(StackPanel panel, string key)
        { panel.Children.OfType<Button>().Single(b => Equals(b.Content, Loc.T(key))).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); pump(); }

        engine.History.Clear(); Drag(Mod(lfo), "cv", Fx(first));
        check(ParamPickerPanel.Last is not null && !engine.History.CanUndo, "Global CV pointer drop opens a parameter picker without changing the engine");
        Pick(target.Devices.GetAudioEffectParameterName(first, 0));
        ulong id = owner.Modulation.GetRoutingCvId(0);
        check(owner.Modulation.CvLinkCount == 1 && owner.Modulation.GetCvLinkTargetTrack(0) == target.Id && owner.Modulation.GetCvLinkDevice(0) == first
            && owner.Modulation.GetCvLinkParameter(0) == 0 && engine.History.Undo() && !engine.History.CanUndo && engine.History.Redo(),
            "a picked cross-track CV cable stores the addressed parameter in one native undo step");
        Refresh(); engine.History.Clear(); var inspector = Inspect(Cable(id));
        inspector.Content.Children.OfType<Slider>().Single().Value = -0.25;
        inspector.Content.Children.OfType<ComboBox>().Single().SelectedIndex = 2;
        Click(inspector.Content, "modular.global_apply_route");
        check(owner.Modulation.GetCvLinkDepth(0) == -0.25f && owner.Modulation.GetCvLinkMode(0) == 2 && engine.History.Undo() && !engine.History.CanUndo,
            "CV depth and mode Apply form one undoable transaction");
        Click(inspector.Content, "modular.remove_connection");
        check(!engine.History.CanUndo && owner.Modulation.CvLinkCount == 1, "a closed CV inspector cannot delete a cable restored by undo");

        Refresh(); Connect(Mod(lfo), "cv", Fx(second)); Pick(target.Devices.GetAudioEffectParameterName(second, 0));
        ulong secondId = owner.Modulation.GetRoutingCvId(1); var saved = Cable(secondId);
        view.DisconnectGlobalCv(Cable(id)); engine.History.Clear();
        check(view.DisconnectGlobalCv(saved) && owner.Modulation.CvLinkCount == 0 && engine.History.Undo() && !engine.History.CanUndo
            && owner.Modulation.GetRoutingCvId(0) == secondId,
            "a CV cable retains its identity after an earlier link is removed and its vector index changes");
        Refresh(); inspector = Inspect(Cable(secondId)); engine.History.Clear();
        inspector.Content.Children.OfType<Slider>().Single().Value = 0.5;
        Click(inspector.Content, "modular.global_cv_reconnect");
        Pick(Fx(first).Global!.Owner + " / " + Fx(first).Global!.Title);
        check(owner.Modulation.GetCvLinkDevice(0) == first && owner.Modulation.GetCvLinkDepth(0) == 0.5f && owner.Modulation.GetRoutingCvId(0) == secondId
            && engine.History.Undo() && !engine.History.CanUndo && owner.Modulation.GetCvLinkDevice(0) == second,
            "CV reconnect changes target and draft depth atomically while preserving cable identity");

        Refresh(); Connect(Mod(lfo), "cv", Fx(first)); Pick(target.Devices.GetAudioEffectParameterName(first, 0));
        ulong duplicateId = owner.Modulation.GetRoutingCvId(1); inspector = Inspect(Cable(secondId)); engine.History.Clear();
        inspector.Content.Children.OfType<Slider>().Single().Value = -0.75;
        Click(inspector.Content, "modular.global_cv_reconnect");
        Pick(Fx(first).Global!.Owner + " / " + Fx(first).Global!.Title);
        check(owner.Modulation.CvLinkCount == 2 && owner.Modulation.GetCvLinkDevice(0) == second && owner.Modulation.GetCvLinkDepth(0) == 1 && !engine.History.CanUndo,
            "a CV reconnect onto an existing route preserves both cables and their settings without history");
        view.DisconnectGlobalCv(Cable(duplicateId));
        Refresh(); engine.History.Clear(); Connect(Mod(lfo), "cv", Fx(first));
        var closed = ParamPickerPanel.Last!.Value; var payload = closed.Model.Pick()!; closed.Flyout.Hide(); pump(); closed.Pick(payload);
        check(owner.Modulation.CvLinkCount == 1 && !engine.History.CanUndo, "a cancelled CV picker cannot replay its captured callback");
        Refresh(); Drag(Mod(lfo), "cv", Fx(first), cancel: true);
        check(ParamPickerPanel.Last is null && !engine.History.CanUndo, "Escape cancels a CV cable drag without a picker or history");

        Refresh(); var sourceFx = Node(owner.Id, GlobalNodeKind.AudioEffect, effect);
        view.ShowGlobalDeviceEditor(sourceFx); pump();
        var editor = (Flyout)typeof(ModularView).GetField("_globalInspector", Private)!.GetValue(view)!;
        var search = ((StackPanel)editor.Content!).Children.OfType<TextBox>().Single();
        search.Text = owner.Devices.GetAudioEffectParameterName(effect, 0); pump();
        var item = ((Control)editor.Content!).GetVisualDescendants().OfType<Control>()
            .SelectMany(c => c.ContextMenu?.Items.OfType<MenuItem>() ?? Enumerable.Empty<MenuItem>())
            .First(m => Equals(m.Header, Loc.T("modular.global_expose_cv_parameter")));
        item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)); pump();
        check(Node(owner.Id, GlobalNodeKind.AudioEffect, effect).Global!.Ports.Any(p => p.Output && p.Key == "param:0") && !engine.History.CanUndo,
            "the realized parameter context menu exposes a CV output without changing project history");
        sourceFx = Node(owner.Id, GlobalNodeKind.AudioEffect, effect);
        var deep = Node(rack.Id, GlobalNodeKind.AudioEffect, nested, pad, host);
        Drag(sourceFx, "param:0", deep); Pick(nestedRack.GetChainDeviceParameterName(pad, nested, 0));
        var path = owner.Modulation.GetCvLinkPath(1);
        check(owner.Modulation.GetCvLinkSourceKind(1) == 1 && owner.Modulation.GetCvLinkSourceDevice(1) == effect
            && owner.Modulation.GetCvLinkTargetTrack(1) == rack.Id && owner.Modulation.GetCvLinkDevice(1) == host && path.TargetChain == pad && path.TargetSlot == nested
            && engine.History.Undo() && !engine.History.CanUndo,
            "a parameter-output pointer drag reaches a nested Drum Rack parameter with an undoable native address");

        Refresh(); engine.History.Clear();
        check(Connect(Mod(lfo), "cv", Mod(math), "a") && owner.Modulation.ReadFieldById(math, 10) == lfo && engine.History.Undo() && !engine.History.CanUndo && engine.History.Redo(),
            "Math inputs use the same typed Global CV patch gesture and native undo");
        Refresh(); engine.History.Clear();
        check(!Connect(Mod(math), "cv", Mod(math), "a") && !engine.History.CanUndo,
            "a self-referential Math input is rejected without history");
        check(Connect(Mod(lfo), "cv", Mod(scope), "a") && owner.Modulation.ReadFieldById(scope, 10) == lfo,
            "Scope receives the actual same-track modulator source");

        Refresh();
        check(!Connect(Node(owner.Id, GlobalNodeKind.AudioEffect, effect), "param:0", Mod(math), "a"),
            "Math rejects parameter-output sources that its engine input cannot represent");
        owner.Modulation.RemoveById(lfo); Refresh(); engine.History.Clear();
        var missing = view.EdgeList.Single(x => x.Global is { Kind: GlobalRouteKind.Cv, ModInput: ModulatorInput.A } r && r.To.Address.Slot == math);
        check(missing.Global!.From.Missing && view.DisconnectGlobalCv(missing) && owner.Modulation.ReadFieldById(math, 10) == -1
            && engine.History.Undo() && !engine.History.CanUndo && owner.Modulation.ReadFieldById(math, 10) == lfo,
            "a missing Math input remains visible and can be disconnected and restored without adopting another source");
        lfo = owner.Modulation.AddId((ModulatorKind)0);
        owner.Modulation.SetCvRoute(0, new(0, lfo, -1, -1, -1, -1, 0, target.Id, second, -1, -1, 0));
        secondId = owner.Modulation.GetRoutingCvId(0);
        Refresh(); engine.History.Clear(); Connect(Mod(lfo), "cv", Fx(first));
        var stalePicker = ParamPickerPanel.Last!.Value; var stalePayload = stalePicker.Model.Pick()!;
        target.Devices.MoveAudioEffect(first, second); engine.History.Clear(); stalePicker.Pick(stalePayload); pump();
        check(owner.Modulation.CvLinkCount == 1 && !engine.History.CanUndo,
            "a picker opened before a device move cannot write into its former slot");
        Refresh(); engine.History.Clear(); view.SelectEdge(Cable(secondId));
        view.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Delete }); pump();
        check(owner.Modulation.CvLinkCount == 0 && engine.History.Undo() && !engine.History.CanUndo && owner.Modulation.GetRoutingCvId(0) == secondId,
            "Delete removes only the selected CV route and undo restores its identity");
        var instrument = engine.Tracks.AddInstrument((InstrumentKind)0);
        int midi = instrument.Devices.AddMidiEffect(0); Refresh(); engine.History.Clear();
        Connect(Mod(lfo), "cv", Node(instrument.Id, GlobalNodeKind.Instrument, -1));
        ParamPickerPanel.Last!.Value.Pick(ParamPickerPanel.Last.Value.Model.Pick()!); pump();
        check(owner.Modulation.CvLinkCount == 2 && owner.Modulation.GetCvLinkTargetKind(1) == 1 && owner.Modulation.GetCvLinkDevice(1) == -1
            && engine.History.Undo() && !engine.History.CanUndo,
            "a Global CV picker addresses a top-level instrument parameter and preserves one-step undo");
        Refresh(); Connect(Mod(lfo), "cv", Node(instrument.Id, GlobalNodeKind.MidiEffect, midi));
        ParamPickerPanel.Last!.Value.Pick(ParamPickerPanel.Last.Value.Model.Pick()!); pump();
        check(owner.Modulation.CvLinkCount == 2 && owner.Modulation.GetCvLinkTargetKind(1) == 2 && owner.Modulation.GetCvLinkDevice(1) == midi
            && engine.History.Undo() && !engine.History.CanUndo,
            "a Global CV picker addresses a top-level MIDI effect separately from its instrument");
        var master = engine.Tracks.Master; int masterFx = master.Devices.AddAudioEffectIndex(4); int masterMod = master.Modulation.AddId((ModulatorKind)0);
        Refresh(); engine.History.Clear();
        Drag(Mod(lfo), "cv", Node(master.Id, GlobalNodeKind.AudioEffect, masterFx)); Pick(master.Devices.GetAudioEffectParameterName(masterFx, 0));
        check(owner.Modulation.CvLinkCount == 2 && owner.Modulation.GetCvLinkTargetTrack(1) == master.Id
            && engine.History.Undo() && !engine.History.CanUndo,
            "a real Global pointer patch reaches a Master parameter in one undo step");
        Refresh(); engine.History.Clear();
        Drag(Node(master.Id, GlobalNodeKind.Modulator, masterMod), "cv", Fx(first)); Pick(target.Devices.GetAudioEffectParameterName(first, 0));
        check(master.Modulation.CvLinkCount == 1 && master.Modulation.GetCvLinkTargetTrack(0) == target.Id
            && engine.History.Undo() && !engine.History.CanUndo,
            "Master-owned modulator output dots can start CV patches without exposing a Master audio feedback output");
        Refresh(); engine.History.Clear();
        view.ExposeGlobalCvParameter(Node(master.Id, GlobalNodeKind.AudioEffect, masterFx).Global!, 0);
        Drag(Node(master.Id, GlobalNodeKind.AudioEffect, masterFx), "param:0", Fx(first)); Pick(target.Devices.GetAudioEffectParameterName(first, 0));
        check(master.Modulation.CvLinkCount == 1 && master.Modulation.GetCvLinkSourceKind(0) == 1 && master.Modulation.GetCvLinkSourceDevice(0) == masterFx
            && engine.History.Undo() && !engine.History.CanUndo,
            "an exposed Master effect parameter patches an ordinary target with native undo");
        Refresh(); inspector = Inspect(Cable(secondId));
        if (Environment.GetEnvironmentVariable("NOTA_GLOBAL_SHOTS") is { Length: > 0 } directory)
        { using var frame = window.CaptureRenderedFrame(); frame?.Save(Path.Combine(directory, "cv-inspector.png")); }
        inspector.Flyout.Hide();

        owner.Modulation.SetModulatorInput(math, (int)ModulatorInput.A, lfo);
        Refresh();
        var oldGlobalCable = view.EdgeList.Single(x => x.Global is { ModInput: ModulatorInput.A } r && r.To.Address.Slot == math);
        view.ShowTrack(owner.Id); pump();
        var oldTrackCable = view.EdgeList.Single(x => x.ModInput == ModulatorInput.A && x.To.ModId == math);
        owner.Modulation.SetModulatorInput(math, (int)ModulatorInput.A, scope);
        engine.History.Clear();
        int changes = 0;
        view.Changed += () => changes++;
        check(!view.DisconnectGlobalCv(oldGlobalCable), "Global rejects a cable action after its source is replaced");
        void DeleteTrackCable(ModularView.GEdge cable)
        {
            view.SelectEdge(cable);
            view.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Delete });
            pump();
        }
        DeleteTrackCable(oldTrackCable);
        check(owner.Modulation.ReadInput(math, ModulatorInput.A).Id == scope && changes == 0 && !engine.History.CanUndo,
            "Track rejects a stale cable without notifying the project or altering history");
        Refresh();
        DeleteTrackCable(view.EdgeList.Single(x => x.ModInput == ModulatorInput.A && x.To.ModId == math));
        check(owner.Modulation.ReadInput(math, ModulatorInput.A) == ModulatorEndpoint.Disconnected && changes == 1
            && engine.History.Undo() && !engine.History.CanUndo && owner.Modulation.ReadInput(math, ModulatorInput.A).Id == scope,
            "Track removes a current Math cable through the checked engine edit in one undo step");
        Refresh();
        ModularView.GNode TrackMod(int id) => view.Nodes.Single(n => n.ModId == id);
        Drag(TrackMod(lfo), "cv", TrackMod(math));
        check(owner.Modulation.ReadInput(math, ModulatorInput.A).Id == lfo && changes == 2
            && engine.History.Undo() && !engine.History.CanUndo && owner.Modulation.ReadInput(math, ModulatorInput.A).Id == scope,
            "a Track pointer drag reconnects a Math input through the checked engine edit");
        window.Close(); pump();
    }
}
