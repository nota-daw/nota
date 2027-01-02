// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// A CV cable as something to edit and to drive (specs/170): the editor with Depth, Mode and Curve, the cables
// that end on another cable, and the diamonds that mark where they do.

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Nota.Application;
using Nota.Application.Editing;
using Nota.Application.Localization;
using Nota.Engine;

namespace Nota.App;

public sealed partial class ModularView
{
    /// <summary>The cables that end on a cable, and what a click on a cable opens.</summary>
    internal sealed class CableEditor(ModularView view)
    {
        internal readonly List<Action> _editorLive = new();   // what the open cable editor follows, each tick

        internal int CableNumber(CvTopologyLink link) => view.TrackOf(link.Source.Track)?.Modulation.GetCvRoute(link.Index)?.Number ?? -1;

        // ---- cables into cables -----------------------------------------------------

        // Inputs of Math and Scope, then the cables into devices, modulators and other cables.
        internal void AddCvEdges(CvTopology cv, List<(CvTopologyLink Link, int Port)> incoming, Dictionary<int, GNode> modNodes)
        {
            foreach (var mn in modNodes.Values)
            {
                view.AddModInputEdge(mn, ModulatorInput.A, mn.InputA, modNodes);
                view.AddModInputEdge(mn, ModulatorInput.B, mn.InputB, modNodes);
            }

            // CV links (Phase 3/14): dashed brass edges. Source is a modulator node or,
            // for param → param links, the source device node.
            foreach (var (link, port) in incoming)
            {
                if (link.Source.Track != view._trackId || link.Source.Chain >= 0) continue;
                var from = link.Source.Kind == CvObjectKind.Modulator
                    ? modNodes.GetValueOrDefault(link.Source.Slot) : view.TrackCvNode(link.Source);
                if (from is null || view.TrackCvNode(link.Target) is not { } to || to == from && to.Slot != Slot.Modulator) continue;
                string name = view._cvTargets[(CvTargetKind(link.Target.Kind), link.Target.Slot)][port];
                view._edgeList.Add(new GEdge(from, PortKind.Cv, to, PortKind.Cv)
                { LinkOwner = link.Source.Track, LinkIdentity = link.Identity, LinkNumber = CableNumber(link), ToCvInput = port, Tip = $"{from.Title} → {to.Title}.{name}" });
            }

            AddDepthCables(cv, source => source.Kind == CvObjectKind.Modulator ? modNodes.GetValueOrDefault(source.Slot) : view.TrackCvNode(source));
        }

        /// <summary>Adds the cables that drive the depth of one that is shown, and of each other.</summary>
        internal void AddDepthCables(CvTopology cv, Func<CvPortAddress, GNode?> nodeOf)
        {
            var waiting = cv.Links.Where(l => l.Target.Kind == CvObjectKind.Cable).ToList();
            for (bool found = true; found;)
            {
                found = false;
                foreach (var link in waiting.ToArray())
                {
                    var on = view._edgeList.FirstOrDefault(e => e.LinkOwner == link.Target.Track && e.LinkIdentity == link.Target.Identity.Object);
                    if (on is null || nodeOf(link.Source) is not { } from) continue;
                    waiting.Remove(link);
                    view._edgeList.Add(new GEdge(from, PortKind.Cv, on.To, PortKind.Cv)
                    {
                        LinkOwner = link.Source.Track, LinkIdentity = link.Identity, LinkNumber = CableNumber(link), ToCable = on,
                        Tip = from.Title + " → " + Loc.F("modular.target_depth", on.Tip),
                    });
                    found = true;
                }
            }
        }

        /// <summary>The diamonds in the middle of cables: filled where another cable drives the depth, and hollow on
        /// every cable while a source is dragged. Over the nodes, so that one is never hidden.</summary>
        internal sealed class DepthMarks : Control
        {
            private readonly ModularView _v;
            public DepthMarks(ModularView v) { _v = v; IsHitTestVisible = false; }

            public override void Render(DrawingContext ctx)
            {
                bool dragging = _v._connecting && (_v._globalConnectPort is not { } port || port.Signal == PortKind.Cv);
                foreach (var e in _v._edgeList)
                {
                    if (e.LinkNumber < 0 || !_v.GlobalEdgeVisible(e)) continue;
                    bool driven = _v._edgeList.Any(d => d.ToCable == e), hot = dragging && _v._targets._hoverCable == e;
                    if (!driven && !dragging) continue;
                    var p = _v._edges.Middle(e);
                    double r = (hot ? 8 : 6) * Math.Clamp(_v._scale, 0.7, 1.3);
                    var shape = new StreamGeometry();
                    using (var g = shape.Open())
                    {
                        g.BeginFigure(new Point(p.X, p.Y - r), true);
                        g.LineTo(new Point(p.X + r, p.Y)); g.LineTo(new Point(p.X, p.Y + r)); g.LineTo(new Point(p.X - r, p.Y));
                        g.EndFigure(true);
                    }
                    ctx.DrawGeometry(driven || hot ? hot ? BrassBright : Brass : NotaPalette.SurfaceRaised, new Pen(hot ? BrassBright : Brass, 1.5), shape);
                }
            }
        }

        // ---- the editor -------------------------------------------------------------

        internal string TargetName(CvPortAddress target)
        {
            if (target.Kind != CvObjectKind.Cable)
                return view.TrackOf(target.Track) is not { } owner ? ""
                    : ModularGlobalGraph.ParamName(owner, new(target.Track, target.Rack, target.Chain, ModularGlobalGraph.NodeKindOf(target.Kind), target.Slot), target.Parameter);
            var on = view._tracks.ReadCvTopology().Links.FirstOrDefault(l => l.Source.Track == target.Track && l.Identity == target.Identity.Object);
            return on.Identity == 0 ? Loc.T("modular.depth") : Loc.F("modular.target_depth", CableName(on));
        }

        internal string CableName(CvTopologyLink link) => $"{view._targets.SourceName(link.Source)} → {TargetName(link.Target)}";

        /// <summary>One open editor: the cable, where it was opened, and its panel.</summary>
        private sealed record Editing(Control Anchor, bool AtPointer, CvTopology Topology, CvTopologyLink Link, ModulatorCollection Mods, StackPanel Panel, Flyout Flyout)
        {
            public int Track => Link.Source.Track;
            public ulong Identity => Link.Identity;
            public CvRoute? Route => Mods.ReadCvRoute(Identity);
            public TargetRef Target => new(CvTargetKind(Link.Target.Kind), Link.Target.Slot, Link.Target.Parameter, default);
        }

        /// <summary>A cable's Depth, Mode and Curve. Every change is heard at once and is one undo step.</summary>
        internal void ShowLinkEditor(Control anchor, int ownerTrack, ulong identity, bool atPointer = false)
        {
            var cv = view._tracks.ReadCvTopology();
            var link = cv.Links.FirstOrDefault(l => l.Source.Track == ownerTrack && l.Identity == identity);
            if (link.Identity == 0 || view.TrackOf(ownerTrack)?.Modulation is not { } mods || mods.ReadCvRoute(identity) is null) return;
            int shared = view._liveKnobs.Count;
            var panel = new StackPanel { Spacing = 9, Width = 240 };
            var flyout = new Flyout { Placement = atPointer ? PlacementMode.Pointer : PlacementMode.Bottom };
            var on = new Editing(anchor, atPointer, cv, link, mods, panel, flyout);
            panel.Children.Add(new TextBlock { Text = CableName(link), FontSize = NotaType.Name, FontWeight = FontWeight.SemiBold, Foreground = Text1, TextWrapping = TextWrapping.Wrap });
            var gesture = AddDepth(on);
            panel.Children.Add(Choice(Loc.T("modular.mode"), [Loc.T("modular.add_2"), Loc.T("modular.multiply"), Loc.T("modular.override")],
                () => on.Route?.Mode ?? 0, mode => SetMode(on, mode), out _));
            AddCurve(on);
            if (link.Target.Chain < 0) AddReach(on);
            var remove = new Button { Content = Loc.T("modular.remove_modulation"), HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center };
            remove.Click += (_, _) => { flyout.Hide(); view.RemoveTrackCv(ownerTrack, identity); };
            panel.Children.Add(remove);

            // The editor outlives a rebuild of the graph, so it follows on its own list.
            var mine = view._liveKnobs.Skip(shared).ToArray();
            view._liveKnobs.RemoveRange(shared, view._liveKnobs.Count - shared);
            _editorLive.Clear();
            _editorLive.AddRange(mine);
            foreach (var follow in mine) follow();
            flyout.Content = panel;
            flyout.Closed += (_, _) =>
            {
                gesture.End();
                _editorLive.RemoveAll(mine.Contains);
            };
            _linkEditor = flyout;
            flyout.ShowAt(anchor);
        }

        // Depth, with the reach of the cables that drive it.
        private MixGesture AddDepth(Editing on)
        {
            int number = CableNumber(on.Link);
            var gesture = new MixGesture(view._mixer, view._history, MixGestureTarget.CableDepth(on.Track, number));
            double Depth() => on.Route?.Depth ?? 0;
            var drivers = on.Topology.Links.Where(l => l.Target.Kind == CvObjectKind.Cable && l.Target.Track == on.Track && l.Target.Identity.Object == on.Identity).ToList();
            bool driven = drivers.Count > 0;
            on.Panel.Children.Add(view.ParamRow(Loc.T("modular.depth"), (Depth() + 1) / 2, 1, n => CableTargets.SignedPercent(n * 2 - 1),
                n => gesture.Change(n, v => on.Mods.SetRoutingCvDepth(on.Identity, (float)(v * 2 - 1))), gesture.Begin, gesture.End, () => (Depth() + 1) / 2, out var bar,
                labelInk: driven ? Text2 : null, modulated: driven, labelWidth: 48, valueWidth: CycleNodes.CycleValueW));
            bar.Bipolar = true;
            if (driven) view._targets.FollowCables(bar, on.Track, new TargetRef(CableTarget, number, 0, default));
            foreach (var driver in drivers)
                if (view.TrackOf(driver.Source.Track)?.Modulation.ReadCvRoute(driver.Identity) is { } by)
                    on.Panel.Children.Add(Fact(Loc.T("modular.depth_modulated_by"), view._targets.SourceName(driver.Source) + " · " + CableTargets.SignedPercent(by.Depth), out _,
                        () => { on.Flyout.Hide(); ShowLinkEditor(on.Anchor, driver.Source.Track, driver.Identity, on.AtPointer); }));
            return gesture;
        }

        private void SetMode(Editing on, int mode)
        {
            if (on.Route is { } now && now.Mode != mode
                && on.Mods.EditCvRoute(on.Identity, now with { Mode = mode }, on.Link.Source.Identity, on.Link.Target.Identity, now) == CvRouteStatus.Changed) view.Changed?.Invoke();
        }

        // Curve: how the target answers the source, from the least it gives to the most.
        private void AddCurve(Editing on)
        {
            var graph = new CableCurveGraph { Height = 132, Focusable = false };
            void Show()
            {
                var curve = on.Mods.ReadCvCurve(on.Identity);
                graph.Kind = curve.Kind;
                graph.Editable = curve.Kind == CvCurveKind.Drawn;
                graph.Points = curve.Points;
                graph.InvalidateVisual();
            }
            void Set(CvCurve curve) { if (on.Mods.SetCvCurve(on.Identity, curve)) view.Changed?.Invoke(); Show(); }
            on.Panel.Children.Add(Choice(Loc.T("modular.curve"), [Loc.T("modular.curve_linear"), Loc.T("modular.curve_exp"), Loc.T("modular.curve_log"), "S", Loc.T("modular.draw")],
                () => (int)on.Mods.ReadCvCurve(on.Identity).Kind, i =>
                {
                    var now = on.Mods.ReadCvCurve(on.Identity);
                    if ((CvCurveKind)i != now.Kind) Set(new((CvCurveKind)i, (CvCurveKind)i == CvCurveKind.Drawn ? Sampled(now) : []));
                }, out var sync));
            graph.Edited += points => Set(new(CvCurveKind.Drawn, points));
            ToolTip.SetTip(graph, Loc.T("modular.curve_tip"));
            Show();
            on.Panel.Children.Add(graph);
            var axis = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,*"), Margin = new Thickness(0, -5, 0, 0) };
            TextBlock End(int column, HorizontalAlignment side)
            {
                var text = new TextBlock { FontSize = 9, Foreground = NotaPalette.TextAxis, HorizontalAlignment = side };
                Grid.SetColumn(text, column);
                axis.Children.Add(text);
                return text;
            }
            var (low, high) = (End(0, HorizontalAlignment.Left), End(2, HorizontalAlignment.Right));
            End(1, HorizontalAlignment.Center).Text = Loc.F("modular.source_out", view._targets.SourceName(on.Link.Source));
            on.Panel.Children.Add(axis);
            view._liveKnobs.Add(() =>
            {
                if (!on.Mods.TryReadCvLive(on.Identity, out var live)) { on.Flyout.Hide(); return; }
                graph.Now = live.Share;
                (low.Text, high.Text) = (CycleNodes.Percent(live.Low), CycleNodes.Percent(live.High));
                if (!graph.Holding) { Show(); sync(); }
            });
        }

        /// <summary>Drawing starts from the curve that was there.</summary>
        private static ShapePoint[] Sampled(CvCurve curve)
        {
            int parts = curve.Kind == CvCurveKind.Linear ? 2 : 4;
            return [.. Enumerable.Range(0, parts + 1).Select(i => new ShapePoint((float)i / parts, (float)CableCurveGraph.At(curve.Kind, curve.Points, (double)i / parts)))];
        }

        // How far all the cables of the target take it.
        private void AddReach(Editing on)
        {
            var text = view._targets.ShareText(on.Link.Target.Track, on.Target);
            on.Panel.Children.Add(Fact(Loc.F("modular.target_moves", TargetName(on.Link.Target)), "", out var reach));
            view._liveKnobs.Add(() =>
            {
                if (view._targets.TargetState(on.Link.Target.Track, on.Target) is { } s) reach.Text = $"{text(s.Low)} – {text(s.High)}";
            });
        }

        internal Flyout? _linkEditor;
        internal Flyout? LinkEditor => _linkEditor;

        internal static Control Choice(string name, string[] names, Func<int> current, Action<int> pick, out Action sync)
        {
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("48,*"), ColumnSpacing = 8 };
            grid.Children.Add(new TextBlock { Text = name, FontSize = NotaType.RowLabel, Foreground = Text3, VerticalAlignment = VerticalAlignment.Center });
            var strip = DeviceCardKit.Segments(names, current, pick, out sync, fill: true, padX: 2);
            Grid.SetColumn(strip, 1);
            grid.Children.Add(strip);
            return grid;
        }

        /// <summary>A quiet line: what on the left, its value on the right. With <paramref name="open"/>, a click opens it.</summary>
        internal static Control Fact(string name, string value, out TextBlock text, Action? open = null)
        {
            text = new TextBlock { Text = value, FontSize = NotaType.RowLabel, Foreground = Text1 };
            var row = new DockPanel { Background = Brushes.Transparent };
            DockPanel.SetDock(text, Dock.Right);
            row.Children.Add(text);
            row.Children.Add(new TextBlock { Text = name, FontSize = NotaType.RowLabel, Foreground = Text3, TextTrimming = TextTrimming.CharacterEllipsis });
            if (open is null) return row;
            row.Cursor = new Cursor(StandardCursorType.Hand);
            row.PointerPressed += (_, e) => { e.Handled = true; open(); };
            return row;
        }
    }
}
