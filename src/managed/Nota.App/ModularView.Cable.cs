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
    private readonly List<Action> _editorLive = new();   // what the open cable editor follows, each tick

    private void RedrawCables()
    {
        _edges.InvalidateVisual();
        _depthMarks.InvalidateVisual();
    }

    private int CableNumber(CvTopologyLink link) => TrackOf(link.Source.Track)?.Modulation.GetCvRoute(link.Index)?.Number ?? -1;

    // ---- cables into cables -----------------------------------------------------

    /// <summary>Adds the cables that drive the depth of one that is shown, and of each other.</summary>
    private void AddDepthCables(CvTopology cv, Func<CvPortAddress, GNode?> nodeOf)
    {
        var waiting = cv.Links.Where(l => l.Target.Kind == CvObjectKind.Cable).ToList();
        for (bool found = true; found;)
        {
            found = false;
            foreach (var link in waiting.ToArray())
            {
                var on = _edgeList.FirstOrDefault(e => e.LinkOwner == link.Target.Track && e.LinkIdentity == link.Target.Identity.Object);
                if (on is null || nodeOf(link.Source) is not { } from) continue;
                waiting.Remove(link);
                _edgeList.Add(new GEdge(from, PortKind.Cv, on.To, PortKind.Cv)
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
    private sealed class DepthMarks : Control
    {
        private readonly ModularView _v;
        public DepthMarks(ModularView v) { _v = v; IsHitTestVisible = false; }

        public override void Render(DrawingContext ctx)
        {
            bool dragging = _v._connecting && (_v._globalConnectPort is not { } port || port.Signal == PortKind.Cv);
            foreach (var e in _v._edgeList)
            {
                if (e.LinkNumber < 0 || !_v.GlobalEdgeVisible(e)) continue;
                bool driven = _v._edgeList.Any(d => d.ToCable == e), hot = dragging && _v._hoverCable == e;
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

    private string TargetName(CvPortAddress target)
    {
        if (target.Kind != CvObjectKind.Cable)
            return TrackOf(target.Track) is not { } owner ? ""
                : ModularGlobalGraph.ParamName(owner, new(target.Track, target.Rack, target.Chain, (GlobalNodeKind)target.Kind, target.Slot), target.Parameter);
        var on = _tracks.ReadCvTopology().Links.FirstOrDefault(l => l.Source.Track == target.Track && l.Identity == target.Identity.Object);
        return on.Identity == 0 ? Loc.T("modular.depth") : Loc.F("modular.target_depth", CableName(on));
    }

    private string CableName(CvTopologyLink link) => $"{SourceName(link.Source)} → {TargetName(link.Target)}";

    /// <summary>A cable's Depth, Mode and Curve. Every change is heard at once and is one undo step.</summary>
    private void ShowLinkEditor(Control anchor, int ownerTrack, ulong identity, bool atPointer = false)
    {
        var cv = _tracks.ReadCvTopology();
        var link = cv.Links.FirstOrDefault(l => l.Source.Track == ownerTrack && l.Identity == identity);
        if (link.Identity == 0 || TrackOf(ownerTrack)?.Modulation is not { } mods || mods.ReadCvRoute(identity) is not { } route) return;
        string source = SourceName(link.Source);
        int shared = _liveKnobs.Count;
        var panel = new StackPanel { Spacing = 9, Width = 240 };
        var flyout = new Flyout { Placement = atPointer ? PlacementMode.Pointer : PlacementMode.Bottom };
        panel.Children.Add(new TextBlock { Text = CableName(link), FontSize = NotaType.Name, FontWeight = FontWeight.SemiBold, Foreground = Text1, TextWrapping = TextWrapping.Wrap });

        // Depth, with the reach of the cables that drive it.
        int number = CableNumber(link);
        var depthTarget = new TargetRef(CableTarget, number, 0, default);
        var gesture = new MixGesture(_mixer, _history, MixGestureTarget.CableDepth(ownerTrack, number));
        double Depth() => mods.ReadCvRoute(identity)?.Depth ?? 0;
        var drivers = cv.Links.Where(l => l.Target.Kind == CvObjectKind.Cable && l.Target.Track == ownerTrack && l.Target.Identity.Object == identity).ToList();
        var depth = ParamRow(Loc.T("modular.depth"), (Depth() + 1) / 2, 1, n => SignedPercent(n * 2 - 1),
            n => gesture.Change(n, v => mods.SetRoutingCvDepth(identity, (float)(v * 2 - 1))), gesture.Begin, gesture.End, () => (Depth() + 1) / 2, out var bar,
            labelInk: drivers.Count > 0 ? Text2 : null, modulated: drivers.Count > 0, labelWidth: 48, valueWidth: CycleValueW);
        bar.Bipolar = true;
        if (drivers.Count > 0) FollowCables(bar, ownerTrack, depthTarget);
        panel.Children.Add(depth);
        foreach (var driver in drivers)
            if (TrackOf(driver.Source.Track)?.Modulation.ReadCvRoute(driver.Identity) is { } by)
                panel.Children.Add(Fact(Loc.T("modular.depth_modulated_by"), SourceName(driver.Source) + " · " + SignedPercent(by.Depth), out _,
                    () => { flyout.Hide(); ShowLinkEditor(anchor, driver.Source.Track, driver.Identity, atPointer); }));

        panel.Children.Add(Choice(Loc.T("modular.mode"), [Loc.T("modular.add_2"), Loc.T("modular.multiply"), Loc.T("modular.override")],
            () => mods.ReadCvRoute(identity)?.Mode ?? 0, mode =>
            {
                if (mods.ReadCvRoute(identity) is { } now && now.Mode != mode
                    && mods.EditCvRoute(identity, now with { Mode = mode }, link.Source.Identity, link.Target.Identity, now) == CvRouteStatus.Changed) Changed?.Invoke();
            }, out _));

        // Curve: how the target answers the source, from the least it gives to the most.
        var graph = new CableCurveGraph { Height = 132, Focusable = false };
        void ShowCurve()
        {
            var curve = mods.ReadCvCurve(identity);
            graph.Kind = curve.Kind;
            graph.Editable = curve.Kind == CvCurveKind.Drawn;
            graph.Points = curve.Points;
            graph.InvalidateVisual();
        }
        void SetCurve(CvCurve curve) { if (mods.SetCvCurve(identity, curve)) Changed?.Invoke(); ShowCurve(); }
        panel.Children.Add(Choice(Loc.T("modular.curve"), [Loc.T("modular.curve_linear"), Loc.T("modular.curve_exp"), Loc.T("modular.curve_log"), "S", Loc.T("modular.draw")],
            () => (int)mods.ReadCvCurve(identity).Kind, i =>
            {
                var now = mods.ReadCvCurve(identity);
                var kind = (CvCurveKind)i;
                if (kind == now.Kind) return;
                // Drawing starts from the curve that was there.
                SetCurve(new(kind, kind != CvCurveKind.Drawn ? [] : [.. Enumerable.Range(0, now.Kind == CvCurveKind.Linear ? 3 : 5).Select(p =>
                {
                    double x = p / (now.Kind == CvCurveKind.Linear ? 2.0 : 4.0);
                    return new ShapePoint((float)x, (float)CableCurveGraph.At(now.Kind, now.Points, x));
                })]));
            }, out var syncCurve));
        graph.Edited += points => SetCurve(new(CvCurveKind.Drawn, points));
        ToolTip.SetTip(graph, Loc.T("modular.curve_tip"));
        ShowCurve();
        panel.Children.Add(graph);
        var axis = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,*"), Margin = new Thickness(0, -5, 0, 0) };
        var ends = new TextBlock[3];
        for (int i = 0; i < 3; i++)
        {
            ends[i] = new TextBlock { FontSize = 9, Foreground = NotaPalette.TextAxis, HorizontalAlignment = (HorizontalAlignment)(i + 1) };
            Grid.SetColumn(ends[i], i);
            axis.Children.Add(ends[i]);
        }
        ends[1].Text = Loc.F("modular.source_out", source);
        panel.Children.Add(axis);

        // How far all the cables of the target take it.
        var text = ShareText(link.Target.Track, new(CvTargetKind(link.Target.Kind), link.Target.Slot, link.Target.Parameter, default));
        var reach = Fact(Loc.F("modular.target_moves", TargetName(link.Target)), "", out var reachText);
        if (link.Target.Chain < 0) panel.Children.Add(reach);
        _liveKnobs.Add(() =>
        {
            if (!mods.TryReadCvLive(identity, out var live)) { flyout.Hide(); return; }
            graph.Now = live.Share;
            (ends[0].Text, ends[2].Text) = (Percent(live.Low), Percent(live.High));
            if (link.Target.Chain < 0 && TargetState(link.Target.Track, new(CvTargetKind(link.Target.Kind), link.Target.Slot, link.Target.Parameter, default)) is { } s)
                reachText.Text = $"{text(s.Low)} – {text(s.High)}";
            if (!graph.Holding) { ShowCurve(); syncCurve(); }
        });

        var remove = new Button { Content = Loc.T("modular.remove_modulation"), HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center };
        remove.Click += (_, _) => { flyout.Hide(); RemoveTrackCv(ownerTrack, identity); };
        panel.Children.Add(remove);

        // The editor outlives a rebuild of the graph, so it follows on its own list.
        _editorLive.Clear();
        _editorLive.AddRange(_liveKnobs.Skip(shared));
        _liveKnobs.RemoveRange(shared, _liveKnobs.Count - shared);
        foreach (var follow in _editorLive.ToArray()) follow();
        flyout.Content = panel;
        var mine = _editorLive.ToArray();
        flyout.Closed += (_, _) =>
        {
            gesture.End();
            _editorLive.RemoveAll(mine.Contains);
        };
        _linkEditor = flyout;
        flyout.ShowAt(anchor);
    }

    private Flyout? _linkEditor;
    internal Flyout? LinkEditor => _linkEditor;

    private static Control Choice(string name, string[] names, Func<int> current, Action<int> pick, out Action sync)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("48,*"), ColumnSpacing = 8 };
        grid.Children.Add(new TextBlock { Text = name, FontSize = NotaType.RowLabel, Foreground = Text3, VerticalAlignment = VerticalAlignment.Center });
        var strip = DeviceCardKit.Segments(names, current, pick, out sync, fill: true, padX: 2);
        Grid.SetColumn(strip, 1);
        grid.Children.Add(strip);
        return grid;
    }

    /// <summary>A quiet line: what on the left, its value on the right. With <paramref name="open"/>, a click opens it.</summary>
    private static Control Fact(string name, string value, out TextBlock text, Action? open = null)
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
