// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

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
using Nota.Infrastructure;

static class GlobalCvChecks
{
    public static void Run(Action<bool, string> check, Action pump)
    {
        using var e = new NotaEngine();
        int owner = e.AddAudioTrack(), lfo = e.ModulatorAdd(owner, 0), math = e.ModulatorAdd(owner, 5);
        int scope = e.ModulatorAdd(owner, 6), effect = e.AddBuiltinDevice(owner, 4);
        int target = e.AddAudioTrack(), first = e.AddBuiltinDevice(target, 4), second = e.AddBuiltinDevice(target, 1);
        int rack = e.AddInstrumentRackTrack(), outer = e.RackAddChain(rack, 4);
        int host = RackMacroMapping.NestedRackBase - outer, pad = e.RackDevAddChain(rack, host, 0);
        int nested = e.RackDevAddChainDevice(rack, host, pad, 4);
        var view = new ModularView(e.RawEngine, e); var window = new Window { Width = 1200, Height = 800, Content = view };
        window.Show(); view.ShowGlobal(); pump();
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        ModularView.GNode Node(int track, GlobalNodeKind kind, int slot, int chain = -1, int rack = -1)
            => view.Nodes.Single(n => n.Global?.Address is { } a && a.Track == track && a.Kind == kind && a.Slot == slot && a.Chain == chain && a.Rack == rack);
        ModularView.GNode Mod(int id) => Node(owner, GlobalNodeKind.Modulator, id);
        ModularView.GNode Fx(int id) => Node(target, GlobalNodeKind.AudioEffect, id);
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
            int oi = from.Global!.Ports.Where(p => p.Output).ToList().FindIndex(p => p.Key == key);
            int ii = to.Global!.Ports.Where(p => !p.Output).ToList().FindIndex(p => p.Key == "cv");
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

        e.ClearUndoHistory(); Drag(Mod(lfo), "cv", Fx(first));
        check(ParamPickerPanel.Last is not null && !e.CanUndo, "Global CV pointer drop opens a parameter picker without changing the engine");
        Pick(e.DeviceParamName(target, first, 0));
        ulong id = e.RoutingCvId(owner, 0);
        check(e.CvLinkCount(owner) == 1 && e.CvLinkTargetTrack(owner, 0) == target && e.CvLinkDevice(owner, 0) == first
            && e.CvLinkParam(owner, 0) == 0 && e.Undo() && !e.CanUndo && e.Redo(),
            "a picked cross-track CV cable stores the addressed parameter in one native undo step");
        Refresh(); e.ClearUndoHistory(); var inspector = Inspect(Cable(id));
        inspector.Content.Children.OfType<Slider>().Single().Value = -0.25;
        inspector.Content.Children.OfType<ComboBox>().Single().SelectedIndex = 2;
        Click(inspector.Content, "modular.global_apply_route");
        check(e.CvLinkDepth(owner, 0) == -0.25f && e.CvLinkMode(owner, 0) == 2 && e.Undo() && !e.CanUndo,
            "CV depth and mode Apply form one undoable transaction");
        Click(inspector.Content, "modular.remove_connection");
        check(!e.CanUndo && e.CvLinkCount(owner) == 1, "a closed CV inspector cannot delete a cable restored by undo");

        Refresh(); Connect(Mod(lfo), "cv", Fx(second)); Pick(e.DeviceParamName(target, second, 0));
        ulong secondId = e.RoutingCvId(owner, 1); var saved = Cable(secondId);
        view.DisconnectGlobalCv(Cable(id)); e.ClearUndoHistory();
        check(view.DisconnectGlobalCv(saved) && e.CvLinkCount(owner) == 0 && e.Undo() && !e.CanUndo
            && e.RoutingCvId(owner, 0) == secondId,
            "a CV cable retains its identity after an earlier link is removed and its vector index changes");
        Refresh(); inspector = Inspect(Cable(secondId)); e.ClearUndoHistory();
        inspector.Content.Children.OfType<Slider>().Single().Value = 0.5;
        Click(inspector.Content, "modular.global_cv_reconnect");
        Pick(Fx(first).Global!.Owner + " / " + Fx(first).Global!.Title);
        check(e.CvLinkDevice(owner, 0) == first && e.CvLinkDepth(owner, 0) == 0.5f && e.RoutingCvId(owner, 0) == secondId
            && e.Undo() && !e.CanUndo && e.CvLinkDevice(owner, 0) == second,
            "CV reconnect changes target and draft depth atomically while preserving cable identity");

        Refresh(); Connect(Mod(lfo), "cv", Fx(first)); Pick(e.DeviceParamName(target, first, 0));
        ulong duplicateId = e.RoutingCvId(owner, 1); inspector = Inspect(Cable(secondId)); e.ClearUndoHistory();
        inspector.Content.Children.OfType<Slider>().Single().Value = -0.75;
        Click(inspector.Content, "modular.global_cv_reconnect");
        Pick(Fx(first).Global!.Owner + " / " + Fx(first).Global!.Title);
        check(e.CvLinkCount(owner) == 2 && e.CvLinkDevice(owner, 0) == second && e.CvLinkDepth(owner, 0) == 1 && !e.CanUndo,
            "a CV reconnect onto an existing route preserves both cables and their settings without history");
        view.DisconnectGlobalCv(Cable(duplicateId));
        Refresh(); e.ClearUndoHistory(); Connect(Mod(lfo), "cv", Fx(first));
        var closed = ParamPickerPanel.Last!.Value; var payload = closed.Model.Pick()!; closed.Flyout.Hide(); pump(); closed.Pick(payload);
        check(e.CvLinkCount(owner) == 1 && !e.CanUndo, "a cancelled CV picker cannot replay its captured callback");
        Refresh(); Drag(Mod(lfo), "cv", Fx(first), cancel: true);
        check(ParamPickerPanel.Last is null && !e.CanUndo, "Escape cancels a CV cable drag without a picker or history");

        Refresh(); var sourceFx = Node(owner, GlobalNodeKind.AudioEffect, effect);
        view.ShowGlobalDeviceEditor(sourceFx); pump();
        var editor = (Flyout)typeof(ModularView).GetField("_globalInspector", Private)!.GetValue(view)!;
        var search = ((StackPanel)editor.Content!).Children.OfType<TextBox>().Single();
        search.Text = e.DeviceParamName(owner, effect, 0); pump();
        var item = ((Control)editor.Content!).GetVisualDescendants().OfType<Control>()
            .SelectMany(c => c.ContextMenu?.Items.OfType<MenuItem>() ?? Enumerable.Empty<MenuItem>())
            .First(m => Equals(m.Header, Loc.T("modular.global_expose_cv_parameter")));
        item.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent)); pump();
        check(Node(owner, GlobalNodeKind.AudioEffect, effect).Global!.Ports.Any(p => p.Output && p.Key == "param:0") && !e.CanUndo,
            "the realized parameter context menu exposes a CV output without changing project history");
        sourceFx = Node(owner, GlobalNodeKind.AudioEffect, effect);
        var deep = Node(rack, GlobalNodeKind.AudioEffect, nested, pad, host);
        Drag(sourceFx, "param:0", deep); Pick(e.RackDevChainDeviceParamName(rack, host, pad, nested, 0));
        var path = e.CvLinkPath(owner, 1);
        check(e.CvLinkSourceKind(owner, 1) == 1 && e.CvLinkSourceDevice(owner, 1) == effect
            && e.CvLinkTargetTrack(owner, 1) == rack && e.CvLinkDevice(owner, 1) == host && path.TargetChain == pad && path.TargetSlot == nested
            && e.Undo() && !e.CanUndo,
            "a parameter-output pointer drag reaches a nested Drum Rack parameter with an undoable native address");

        Refresh(); e.ClearUndoHistory();
        check(Connect(Mod(lfo), "cv", Mod(math), "a") && e.ModulatorGet(owner, math, 10) == lfo && e.Undo() && !e.CanUndo && e.Redo(),
            "Math inputs use the same typed Global CV patch gesture and native undo");
        Refresh(); e.ClearUndoHistory();
        check(!Connect(Mod(math), "cv", Mod(math), "a") && !e.CanUndo,
            "a self-referential Math input is rejected without history");
        check(Connect(Mod(lfo), "cv", Mod(scope), "a") && e.ModulatorGet(owner, scope, 10) == lfo,
            "Scope receives the actual same-track modulator source");

        Refresh();
        check(!Connect(Node(owner, GlobalNodeKind.AudioEffect, effect), "param:0", Mod(math), "a"),
            "Math rejects parameter-output sources that its engine input cannot represent");
        e.ModulatorRemove(owner, lfo); Refresh(); e.ClearUndoHistory();
        var missing = view.EdgeList.Single(x => x.Global is { Kind: GlobalRouteKind.Cv, ModInputField: 10 } r && r.To.Address.Slot == math);
        check(missing.Global!.From.Missing && view.DisconnectGlobalCv(missing) && e.ModulatorGet(owner, math, 10) == -1
            && e.Undo() && !e.CanUndo && e.ModulatorGet(owner, math, 10) == lfo,
            "a missing Math input remains visible and can be disconnected and restored without adopting another source");
        lfo = e.ModulatorAdd(owner, 0);
        e.SetRoutingCv(owner, 0, new(0, lfo, -1, -1, -1, -1, 0, target, second, -1, -1, 0));
        secondId = e.RoutingCvId(owner, 0);
        Refresh(); e.ClearUndoHistory(); Connect(Mod(lfo), "cv", Fx(first));
        var stalePicker = ParamPickerPanel.Last!.Value; var stalePayload = stalePicker.Model.Pick()!;
        e.MoveDevice(target, first, second); e.ClearUndoHistory(); stalePicker.Pick(stalePayload); pump();
        check(e.CvLinkCount(owner) == 1 && !e.CanUndo,
            "a picker opened before a device move cannot write into its former slot");
        Refresh(); e.ClearUndoHistory(); view.SelectEdge(Cable(secondId));
        view.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Delete }); pump();
        check(e.CvLinkCount(owner) == 0 && e.Undo() && !e.CanUndo && e.RoutingCvId(owner, 0) == secondId,
            "Delete removes only the selected CV route and undo restores its identity");
        int instrument = e.AddInstrumentTrack(); e.SetTrackBuiltinInstrument(instrument, 0);
        int midi = e.AddMidiEffect(instrument, 0); Refresh(); e.ClearUndoHistory();
        Connect(Mod(lfo), "cv", Node(instrument, GlobalNodeKind.Instrument, -1));
        ParamPickerPanel.Last!.Value.Pick(ParamPickerPanel.Last.Value.Model.Pick()!); pump();
        check(e.CvLinkCount(owner) == 2 && e.CvLinkTargetKind(owner, 1) == 1 && e.CvLinkDevice(owner, 1) == -1
            && e.Undo() && !e.CanUndo,
            "a Global CV picker addresses a top-level instrument parameter and preserves one-step undo");
        Refresh(); Connect(Mod(lfo), "cv", Node(instrument, GlobalNodeKind.MidiEffect, midi));
        ParamPickerPanel.Last!.Value.Pick(ParamPickerPanel.Last.Value.Model.Pick()!); pump();
        check(e.CvLinkCount(owner) == 2 && e.CvLinkTargetKind(owner, 1) == 2 && e.CvLinkDevice(owner, 1) == midi
            && e.Undo() && !e.CanUndo,
            "a Global CV picker addresses a top-level MIDI effect separately from its instrument");
        int master = e.MasterTrackId, masterFx = e.AddBuiltinDevice(master, 4), masterMod = e.ModulatorAdd(master, 0);
        Refresh(); e.ClearUndoHistory();
        Drag(Mod(lfo), "cv", Node(master, GlobalNodeKind.AudioEffect, masterFx)); Pick(e.DeviceParamName(master, masterFx, 0));
        check(e.CvLinkCount(owner) == 2 && e.CvLinkTargetTrack(owner, 1) == master
            && e.Undo() && !e.CanUndo,
            "a real Global pointer patch reaches a Master parameter in one undo step");
        Refresh(); e.ClearUndoHistory();
        Drag(Node(master, GlobalNodeKind.Modulator, masterMod), "cv", Fx(first)); Pick(e.DeviceParamName(target, first, 0));
        check(e.CvLinkCount(master) == 1 && e.CvLinkTargetTrack(master, 0) == target
            && e.Undo() && !e.CanUndo,
            "Master-owned modulator output dots can start CV patches without exposing a Master audio feedback output");
        Refresh(); e.ClearUndoHistory();
        view.ExposeGlobalCvParameter(Node(master, GlobalNodeKind.AudioEffect, masterFx).Global!, 0);
        Drag(Node(master, GlobalNodeKind.AudioEffect, masterFx), "param:0", Fx(first)); Pick(e.DeviceParamName(target, first, 0));
        check(e.CvLinkCount(master) == 1 && e.CvLinkSourceKind(master, 0) == 1 && e.CvLinkSourceDevice(master, 0) == masterFx
            && e.Undo() && !e.CanUndo,
            "an exposed Master effect parameter patches an ordinary target with native undo");
        Refresh(); inspector = Inspect(Cable(secondId));
        if (Environment.GetEnvironmentVariable("NOTA_GLOBAL_SHOTS") is { Length: > 0 } directory)
        { using var frame = window.CaptureRenderedFrame(); frame?.Save(Path.Combine(directory, "cv-inspector.png")); }
        inspector.Flyout.Hide(); window.Close(); pump();
    }
}
