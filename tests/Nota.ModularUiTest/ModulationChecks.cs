// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Modulation in the Modular view (specs/170): the cycle modulators' nodes, cables onto rows and onto other
// cables, a cable's editor, Replace, and an LFO's shape window. With --shots <folder> it also takes pictures.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;
using Nota.App;
using Nota.Engine;

internal static class ModulationChecks
{
    private const int Lfo = 0, Random = 7, Steps = 8;

    internal static int Run(Action<bool, string> check, Action pump, string? shots)
    {
        int ran = 0;
        void Check(bool ok, string label) { ran++; check(ok, "modulation: " + label); }
        void Shot(TopLevel of, string name)
        {
            if (shots is null) return;
            pump();
            Directory.CreateDirectory(shots);
            using var frame = of.CaptureRenderedFrame();
            frame?.Save(Path.Combine(shots, name + ".png"));
        }
        Nodes(Check, pump, Shot);
        Cables(Check, pump, Shot);
        Editor(Check, pump, Shot);
        Shape(Check, pump, Shot);
        Global(Check, pump, Shot);
        return ran;
    }

    /// <summary>Undo takes back exactly this edit, and redo brings it again.</summary>
    private static bool OneStep(ModularGestureChecks.Rig r, Func<string> state, string before)
    {
        string after = state();
        if (after == before || !r.Engine.History.Undo() || state() != before) return false;
        return r.Engine.History.Redo() && state() == after;
    }

    private static ModularView.GNode Modulator(ModularGestureChecks.Rig r, int kind) =>
        r.View.Nodes.First(n => n.Slot == ModularView.Slot.Modulator && n.ModKind == kind);

    private static void Nodes(Action<bool, string> check, Action pump, Action<TopLevel, string> shot)
    {
        using var r = new ModularGestureChecks.Rig(pump, global: false);
        r.View.AddModulatorAt(Random, new(150, 430)); r.View.AddModulatorAt(Steps, new(1200, 400)); pump();
        foreach (int kind in new[] { Lfo, Random, Steps })
            check(Modulator(r, kind).View.GetVisualDescendants().OfType<CycleGraph>().Count() == 1, $"the node of kind {kind} shows its graph");
        shot(r.Host, "nodes");

        // A wavetable is none of the shapes on the node.
        var wave = Modulator(r, Lfo).ModEndpoint;
        r.Track.Modulation.SetWavetableBank(wave.Id, 0);
        r.Track.Modulation.SetFieldById(wave.Id, ModulatorFields.Choice, 6);
        r.View.Refresh(); pump();
        var shapes = Modulator(r, Lfo).View.GetVisualDescendants().OfType<Nota.UI.Segments>().First();
        check((int)r.Track.Modulation.ReadFieldById(wave.Id, ModulatorFields.Choice) == 6 && shapes.SelectedIndex == -1, $"an LFO on a wavetable shows no shape as picked ({shapes.SelectedIndex}, waveform {r.Track.Modulation.ReadFieldById(wave.Id, ModulatorFields.Choice)})");
        r.Track.Modulation.SetFieldById(wave.Id, ModulatorFields.Choice, 0); r.View.Refresh(); pump();

        // Phase in notes: a lane records Phase, so it has to be the note the row snapped to.
        var mods = r.Track.Modulation;
        mods.SetFieldById(wave.Id, ModulatorFields.PhaseUnit, 1); r.View.Refresh(); pump();
        var phase = Modulator(r, Lfo).View.GetVisualDescendants().OfType<SliderTrack>()
            .First(b => AutomationAddress.Of(b, r.Engine.Tracks) is { } at && at.ParamIndex == ModulatorFields.Phase);
        r.Press(phase.TranslatePoint(new Point(2, phase.Bounds.Height / 2), r.Host)!.Value);
        r.Move(new Vector(phase.Bounds.Width * r.View.Scale * 0.43, 0));
        r.Up();
        float beats = mods.ReadFieldById(wave.Id, ModulatorFields.PhaseBeats), turn = mods.ReadFieldById(wave.Id, ModulatorFields.Phase);
        check(beats > 0 && Math.Abs(turn * mods.ReadFieldById(wave.Id, ModulatorFields.RateSyncBeats) - beats) < 1e-4, $"Phase dragged in notes records the note it snapped to ({turn:G4}, {beats:G4} beats)");

        // Drawing steps is one edit.
        var steps = Modulator(r, Steps);
        var graph = steps.View.GetVisualDescendants().OfType<StepsGraph>().Single();
        int id = steps.ModEndpoint.Id;
        var before = r.Track.Modulation.ReadShape(id)!.Steps.ToArray();
        string StepText() => string.Join(",", r.Track.Modulation.ReadShape(id)!.Steps);
        string was = StepText();
        r.Press(graph.TranslatePoint(new Point(3, graph.Bounds.Height - 5), r.Host)!.Value);
        r.Move(new Vector(graph.Bounds.Width * r.View.Scale * 0.6, -20 * r.View.Scale));
        r.Up();
        var after = r.Track.Modulation.ReadShape(id)!.Steps.ToArray();
        check(after.Zip(before).Count(p => Math.Abs(p.First - p.Second) > 0.001) >= 5, "a drag across the graph draws the steps it passes");
        check(OneStep(r, StepText, was), "and is one undo step");

        // The menus of a node.
        MenuFlyoutPresenter? menu = null;
        using (Control.LoadedEvent.AddClassHandler<MenuFlyoutPresenter>((presenter, _) => menu = presenter))
        {
            var node = Modulator(r, Lfo);
            int menus = 0;
            foreach (var (name, open) in new (string, Action)[]
            {
                ("menu-replace", () => r.View._cycles.ShowReplaceMenu(node.View, node.ModEndpoint)),
                ("menu-units", () => r.View._cycles.ShowRateUnits(node.View, r.Track.Modulation, node.ModEndpoint.Id)),
            })
            {
                menu = null;
                open(); pump();
                if (menu is null) continue;
                menus++;
                shot(TopLevel.GetTopLevel(menu)!, name);
                menu.Close(); pump();
            }
            check(menus == 2, "Replace and the units of Rate open as menus");
        }

        // Replace keeps the cables that still have a place.
        var lfo = Modulator(r, Lfo).ModEndpoint;
        r.Track.Modulation.SetFieldById(lfo.Id, ModulatorFields.RateHz, 3.5f);
        r.View._cycles.ReplaceModulator(lfo, ModulatorKind.Random); pump();
        check(r.Track.Modulation.GetKindById(lfo.Id) == ModulatorKind.Random, "Replace changes the kind");
        check(Math.Abs(r.Track.Modulation.ReadFieldById(lfo.Id, ModulatorFields.RateHz) - 3.5f) < 0.001, "and keeps the rate");
    }

    private static ModularView.GEdge Cable(ModularGestureChecks.Rig r, int i = 0) => r.View.EdgeList.Where(e => e.LinkIdentity != 0).ElementAt(i);

    private static Point MiddleOf(ModularGestureChecks.Rig r, ModularView.GEdge e)
    {
        var layer = EnvelopeEditingChecks.Prop<object>(r.View, "_edges");
        return r.OnCanvas((Point)layer.GetType().GetMethod("Middle", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)!.Invoke(layer, [e])!);
    }

    private static void Drop(ModularGestureChecks.Rig r, int kind, Func<Point> at, Action? over = null)
    {
        r.PullCable(kind);
        r.MoveTo(at());
        over?.Invoke();
        r.Up();
    }

    private static void Link(ModularGestureChecks.Rig r, int modId, int param, float depth = 0.25f)
    {
        r.Track.Modulation.SetCvRoute(0, new(0, modId, -1, -1, -1, -1, 0, -1, r.Effect, -1, -1, param, depth, 0));
        r.View.Refresh();
    }

    private static void Cables(Action<bool, string> check, Action pump, Action<TopLevel, string> shot)
    {
        using var r = new ModularGestureChecks.Rig(pump, global: false);
        r.View.AddModulatorAt(Random, new(150, 430)); pump();
        int lfo = Modulator(r, Lfo).ModEndpoint.Id;
        Link(r, lfo, 0); pump();
        check(r.Links == 1 && Cable(r).LinkNumber >= 0, "a cable knows its number");

        // Onto a row of another modulator.
        var target = Modulator(r, Lfo);
        var bar = target.View.GetVisualDescendants().OfType<SliderTrack>().First(b => b.IsEffectivelyVisible);
        Drop(r, Random, () => bar.TranslatePoint(new Point(bar.Bounds.Width / 2, bar.Bounds.Height / 2), r.Host)!.Value, () => shot(r.Host, "cable-over-row"));
        var links = r.Engine.Tracks.ReadCvTopology().Links;
        check(links.Any(l => l.Target.Kind == CvObjectKind.Modulator && l.Target.Slot == lfo), $"a cable dropped on a modulator's row drives it ({r.Links})");

        // Onto the diamond of a cable.
        var first = r.View.EdgeList.First(e => e.LinkIdentity != 0 && e.To.IsChainDevice);
        Drop(r, Random, () => MiddleOf(r, first), () =>
        {
            check(r.View._targets.HoverCable == first, "a dragged cable lights the diamond under it");
            shot(r.Host, "cable-over-cable");
        });
        check(r.View.EdgeList.Count(e => e.ToCable is not null) == 1, "a cable dropped there drives the depth, and ends at the other cable");
        shot(r.Host, "depth-cable");

        // A modulator onto itself: one control step late, so it is allowed.
        int links0 = r.Links;
        var own = Modulator(r, Random).View.GetVisualDescendants().OfType<SliderTrack>().First(b => b.IsEffectivelyVisible);
        Drop(r, Random, () => own.TranslatePoint(new Point(own.Bounds.Width / 2, own.Bounds.Height / 2), r.Host)!.Value);
        check(r.Links == links0 + 1, "a modulator may drive its own value");
        r.Poll();
        shot(r.Host, "self-loop");
    }

    private static void Editor(Action<bool, string> check, Action pump, Action<TopLevel, string> shot)
    {
        using var r = new ModularGestureChecks.Rig(pump, global: false);
        int lfo = Modulator(r, Lfo).ModEndpoint.Id;
        Link(r, lfo, 0); pump();
        ulong identity = Cable(r).LinkIdentity;
        var mods = r.Track.Modulation;
        mods.SetCvRoute(0, new(0, lfo, -1, -1, -1, -1, 3, -1, lfo, -1, -1, ModulatorFields.Phase, 0.25f, 0)); r.View.Refresh(); pump();
        var phase = r.Engine.Tracks.ReadCvTopology().Links.First(l => l.Target.Kind == CvObjectKind.Modulator);
        check(r.View._cables.TargetName(phase.Target) == "Phase", $"a cable into a modulator is named after the value it drives ({r.View._cables.TargetName(phase.Target)})");
        r.View._cables.ShowLinkEditor(r.View.Nodes.First(n => n.IsChainDevice).View, r.Track.Id, identity, false);
        pump();
        var panel = (Panel)r.View._cables.LinkEditor!.Content!;
        var graph = panel.Children.OfType<CableCurveGraph>().Single();
        var top = TopLevel.GetTopLevel(panel)!;
        check(!graph.Editable, "a fixed curve is only shown");
        void Press(string text)
        {
            var cell = panel.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == text);
            var at = cell.TranslatePoint(new Point(3, 3), top)!.Value;
            top.MouseDown(at, MouseButton.Left); top.MouseUp(at, MouseButton.Left); pump();
        }
        string CableText() => $"{mods.ReadCvRoute(identity)} {mods.ReadCvCurve(identity).Kind} {string.Join(",", mods.ReadCvCurve(identity).Points)}";
        string was = CableText();
        Press("Multiply");
        check(mods.ReadCvRoute(identity)!.Value.Mode == 1 && OneStep(r, CableText, was), "Mode is set at once, as one undo step");
        Press("Exp");
        check(mods.ReadCvCurve(identity).Kind == CvCurveKind.Exponential, "Curve is set at once");
        Press("Draw");
        var drawn = mods.ReadCvCurve(identity);
        check(drawn.Kind == CvCurveKind.Drawn && drawn.Points.Count == 5 && Math.Abs(drawn.Points[2].Y - 0.125f) < 0.001, "drawing starts from the curve that was there");
        was = CableText();
        var mid = graph.TranslatePoint(new Point(graph.Bounds.Width / 2, 8 + 0.875 * (graph.Bounds.Height - 16)), top)!.Value;
        top.MouseDown(mid, MouseButton.Left);
        top.MouseMove(mid + new Vector(0, -40), RawInputModifiers.LeftMouseButton);
        top.MouseUp(mid + new Vector(0, -40), MouseButton.Left); pump();
        check(mods.ReadCvCurve(identity).Points[2].Y > 0.3f && OneStep(r, CableText, was), "a dragged point is one undo step");
        r.View.Tick(false); pump();
        shot(top, "cable-editor");
        r.Engine.History.Undo(); r.View.Tick(false);
        check(Math.Abs(graph.Points[2].Y - 0.125f) < 0.001, "and the editor follows undo");
        r.View._cables.LinkEditor!.Hide(); pump();
    }

    private static void Shape(Action<bool, string> check, Action pump, Action<TopLevel, string> shot)
    {
        using var r = new ModularGestureChecks.Rig(pump, global: false);
        var lfo = Modulator(r, Lfo).ModEndpoint;
        var mods = r.Track.Modulation;
        mods.SetFieldById(lfo.Id, ModulatorFields.Choice, 5);
        mods.SetShape(lfo.Id, new([new(0, 0), new(0.25f, 1), new(0.6f, 0.3f), new(1, 0)], [new(ModulatorWarpKind.Bend, 0.4f), new(ModulatorWarpKind.Fold, 0.3f)], mods.ReadShape(lfo.Id)!.Steps));
        r.View.Refresh(); pump();
        shot(r.Host, "lfo-warps");
        var window = new ModulatorShapeWindow(r.Track, lfo, r.Engine.History, r.Engine.Mixer, "LFO 1 · Keys", () => { });
        window.Show(); pump();
        check(window.Graph is { Editable: true } g && g.Points.Count == 4, "the shape window shows the drawn points");
        shot(window, "shape-window");
        // A cable into a warp goes with it.
        int second = ModulatorFields.WarpAmount + 1;
        mods.SetCvRoute(0, new(0, lfo.Id, -1, -1, -1, -1, 3, -1, lfo.Id, -1, -1, second, 0.25f, 0));
        string WarpText() => string.Join(",", mods.ReadShape(lfo.Id)!.Warps) + string.Join(",", r.Engine.Tracks.ReadCvTopology().Links.Select(l => l.Target.Parameter));
        string was = WarpText();
        window.MoveWarp(1, 0); pump();
        check(mods.ReadShape(lfo.Id)!.Warps[0].Kind == ModulatorWarpKind.Fold, "a warp can be moved");
        check(r.Engine.Tracks.ReadCvTopology().Links.Any(l => l.Target.Parameter == ModulatorFields.WarpAmount), "with the cable that drives it");
        check(OneStep(r, WarpText, was), "as one undo step");
        mods.SetWavetableBank(lfo.Id, 2); mods.SetFieldById(lfo.Id, ModulatorFields.WavePosition, 0.4f);
        mods.SetFieldById(lfo.Id, ModulatorFields.Choice, 6); window.Tick(); pump();
        check(window.Graph is { Editable: false }, "a wavetable is shown, not drawn");
        shot(window, "shape-window-wavetable");
        // With a Waveform lane, a pick here takes the lane over as the node's own control does.
        var lanes = r.Track.Automation;
        int lane = lanes.Add(AutomationTarget.ModulatorParameter, lfo.Id, ModulatorFields.Choice);
        lanes.SetPoints(lane, [new(0, 0)]);
        window.SetWave(5);
        check(lanes.IsOverridden(lane) && (int)mods.ReadFieldById(lfo.Id, ModulatorFields.Choice) == 5, "a waveform picked in the shape window takes its lane over");
        mods.SetFieldById(lfo.Id, ModulatorFields.Choice, 4); window.Tick(); pump();
        shot(window, "shape-window-random");
        mods.RemoveById(lfo.Id); window.Tick(); pump();
        check(!window.IsVisible, "the window closes with its modulator");
    }

    private static void Global(Action<bool, string> check, Action pump, Action<TopLevel, string> shot)
    {
        using var r = new ModularGestureChecks.Rig(pump, global: true);
        int lfo = r.Track.Modulation.AddId((ModulatorKind)Lfo), random = r.Track.Modulation.AddId((ModulatorKind)Random);
        Link(r, lfo, 0); pump();
        var on = r.Engine.Tracks.ReadCvTopology().Links.Single();
        int number = r.Track.Modulation.GetCvRoute(on.Index)!.Value.Number;
        r.Track.Modulation.SetCvRoute(0, new(0, random, -1, -1, -1, -1, 4, -1, number, -1, -1, 0, 0.5f, 0));
        r.Track.Modulation.SetCvRoute(0, new(0, random, -1, -1, -1, -1, 3, -1, lfo, -1, -1, ModulatorFields.Phase, 0.5f, 0));
        r.View.Refresh(); pump();
        check(r.View.EdgeList.Count(e => e.ToCable is not null) == 1, "Global shows a cable into a cable");
        check(r.View.EdgeList.Any(e => e.ToCable is null && e.LinkIdentity != 0 && e.To.Global?.Address is { Kind: GlobalNodeKind.Modulator } a && a.Slot == lfo), "and a cable into a modulator");
        shot(r.Host, "global");
    }
}
