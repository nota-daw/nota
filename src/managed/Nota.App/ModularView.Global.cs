// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
// Global uses the same canvas and node shell as Track, with explicitly addressed devices.

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Nota.Application.Localization;

namespace Nota.App;

public sealed partial class ModularView
{
    private ModularGlobalGraph? _globalGraph;

    private void RebuildGlobal()
    {
        _globalGraph = ModularGlobalGraph.Build(_engine);
        var nodes = new Dictionary<GlobalNode, GNode>();
        int rows = _globalGraph.Nodes.Count == 0 ? 1 : _globalGraph.Nodes.Max(n => Math.Max(n.Ports.Count(p => p.Output), n.Ports.Count(p => !p.Output)));
        double rowHeight = Math.Max(190, HeaderH + rows * PortRow + 70);
        foreach (var descriptor in _globalGraph.Nodes)
        {
            int track = descriptor.Address.Track;
            var color = ArrangementView.TrackBrush(ArrangementView.EffectiveColorIndex(_engine, track));
            var node = new GNode(descriptor.Key, descriptor.Title, color,
                new Point(340 + descriptor.Column * 310, 50 + descriptor.Row * rowHeight))
            {
                Global = descriptor, Slot = Slot.Global, Width = 260, Bypassed = descriptor.Bypassed,
            };
            BuildNodeView(node);
            AddNode(node);
            nodes[descriptor] = node;
        }
        foreach (var route in _globalGraph.Edges)
        {
            var outputs = route.From.Ports.Where(p => p.Output).ToList();
            var inputs = route.To.Ports.Where(p => !p.Output).ToList();
            int from = outputs.FindIndex(p => p.Key == route.FromPort);
            int to = inputs.FindIndex(p => p.Key == route.ToPort);
            if (from < 0 || to < 0) continue; // never invent a cable anchor on an unrelated port
            var edge = new GEdge(nodes[route.From], outputs[from].Signal, nodes[route.To], inputs[to].Signal)
            {
                Global = route, FromPort = from, ToPort = to,
                LinkOwner = route.Kind == GlobalRouteKind.Cv ? route.From.Address.Track : -1,
                LinkIndex = route.Kind == GlobalRouteKind.Cv ? route.RouteIndex : -1,
                Tip = $"{route.From.Owner} / {route.From.Title} ({outputs[from].Label}) → {route.To.Owner} / {route.To.Title} ({inputs[to].Label})",
            };
            _edgeList.Add(edge);
        }
        _status.Text = Loc.F("modular.global_graph_status",
            _globalGraph.Nodes.Count(n => n.Address.Kind is GlobalNodeKind.AudioEffect or GlobalNodeKind.Instrument or GlobalNodeKind.MidiEffect), _edgeList.Count);
        _statusRight.Text = "";
        if (_selId is not null && _nodes.FirstOrDefault(n => n.Id == _selId) is { } selected) SelectNode(selected);
        ApplyGlobalFilters();
        _grid.InvalidateVisual(); _edges.InvalidateVisual(); _mini.InvalidateVisual();
    }

    private Border GlobalHeader(GNode node, GlobalNode descriptor)
    {
        var title = new TextBlock
        {
            Text = descriptor.Title, Foreground = descriptor.Missing ? Text4 : Text1,
            FontSize = NotaType.Name, FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis,
        };
        var header = new Border
        {
            Height = HeaderH, Padding = new Thickness(10, 0), Child = title,
            Background = node.Stripe is SolidColorBrush trackColor ? NotaPalette.Wash(trackColor, 0x25) : GreyHead,
            BorderBrush = node.Stripe, BorderThickness = new Thickness(0, 2, 0, 1),
            CornerRadius = NotaRadius.Top(NotaRadius.GroupValue),
        };
        ToolTip.SetTip(header, descriptor.Owner + " / " + descriptor.Title);
        return header;
    }

    private static Control GlobalDescription(GlobalNode node)
    {
        var stack = new StackPanel { Margin = new Thickness(10, 6), Spacing = 3 };
        stack.Children.Add(new TextBlock
        {
            Text = node.Owner, FontSize = 10, Foreground = Text2,
            TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 240,
        });
        if (node.Detail.Length > 0) stack.Children.Add(new TextBlock
        {
            Text = node.Detail, FontSize = 10, Foreground = Text3,
            TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 240,
        });
        ToolTip.SetTip(stack, Loc.T("modular.global_open_track"));
        return new Border { Child = stack, BorderBrush = Divider, BorderThickness = new Thickness(0, 1, 0, 0) };
    }
    private StackPanel? _globalTools;
    private TextBox? _globalSearch;
    private bool _showGlobalAudio = true, _showGlobalMidi = true, _showGlobalCv = true, _focusGlobalPaths;
    private HashSet<GlobalNode>? _globalPathNodes;
    private (double Scale, Vector Pan)? _globalViewport;

    private Control GlobalToolbar()
    {
        _globalTools = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, IsVisible = _global };
        _globalSearch = new TextBox { Width = 180, Height = 26, PlaceholderText = Loc.T("modular.global_search") };
        _globalSearch.TextChanged += (_, _) => SearchGlobal();
        _globalTools.Children.Add(_globalSearch);
        ToggleButton Filter(string label, bool initial, Action<bool> set)
        {
            var button = new ToggleButton { Content = label, IsChecked = initial, Classes = { "seg" }, Height = 26, Padding = new Thickness(6, 0) };
            button.Click += (_, _) => { set(button.IsChecked == true); ApplyGlobalFilters(); };
            return button;
        }
        _globalTools.Children.Add(Filter(Loc.T("modular.global_audio"), true, v => _showGlobalAudio = v));
        _globalTools.Children.Add(Filter(Loc.T("modular.global_midi"), true, v => _showGlobalMidi = v));
        _globalTools.Children.Add(Filter(Loc.T("modular.global_cv"), true, v => _showGlobalCv = v));
        _globalTools.Children.Add(Filter(Loc.T("modular.global_selected_paths"), false, v => _focusGlobalPaths = v));
        var arrange = Chip(Loc.T("modular.global_arrange"));
        arrange.Click += (_, _) =>
        {
            foreach (var node in _nodes) _savedPos.Remove(node.Id);
            Rebuild(); FitToScreen();
        };
        _globalTools.Children.Add(arrange);
        return _globalTools;
    }
    private bool GlobalSignalVisible(PortKind kind) => kind switch { PortKind.Audio => _showGlobalAudio, PortKind.Midi => _showGlobalMidi, _ => _showGlobalCv };
    private bool GlobalEdgeVisible(GEdge edge) => edge.Global is null || edge.From.View.IsVisible && edge.To.View.IsVisible && GlobalSignalVisible(edge.FromKind);

    private void ApplyGlobalFilters()
    {
        if (!_global || _globalGraph is null) return;
        _globalPathNodes = null;
        if (_focusGlobalPaths && Selected()?.Global is { } selected)
        {
            _globalPathNodes = new HashSet<GlobalNode> { selected };
            foreach (bool forward in new[] { true, false })
            {
                var seen = new HashSet<GlobalNode> { selected };
                var pending = new Queue<GlobalNode>(); pending.Enqueue(selected);
                while (pending.TryDequeue(out var node))
                {
                    foreach (var edge in _globalGraph.Edges)
                    {
                        var other = forward && edge.From == node ? edge.To : !forward && edge.To == node ? edge.From : null;
                        if (other is not null && seen.Add(other)) { pending.Enqueue(other); _globalPathNodes.Add(other); }
                    }
                }
            }
        }
        foreach (var node in _nodes)
            if (node.Global is { } g) node.View.IsVisible = (_globalPathNodes is null || _globalPathNodes.Contains(g))
                && g.Ports.Any(p => GlobalSignalVisible(p.Signal));
        _edges.InvalidateVisual(); _mini.InvalidateVisual();
    }
    private void SearchGlobal()
    {
        if (!_global || _globalSearch?.Text is not { Length: > 0 } text) return;
        var node = _nodes.FirstOrDefault(n => n.Global is { } g &&
            (g.Title.Contains(text, StringComparison.OrdinalIgnoreCase) || g.Owner.Contains(text, StringComparison.OrdinalIgnoreCase)));
        if (node is null) return;
        SelectNode(node);
        // A search result must remain readable even when the whole project fits at 25%.
        _scale = Math.Max(_scale, 0.85);
        var center = Center();
        _pan = new Vector(center.X - (node.World.X + node.NodeWidth / 2) * _scale, center.Y - (node.World.Y + node.View.Bounds.Height / 2) * _scale);
        ApplyTransform();
    }

    private sealed record GlobalLayoutState(Dictionary<string, double[]> Nodes, double Scale, double PanX, double PanY);
    private const string GlobalLayoutSidecar = "modular-global-layout.json";
    private string GlobalDocumentKey(GlobalNode node)
    {
        var a = node.Address;
        string track = a.Track == _engine.MasterTrackId ? "master" : DocIndexOf(a.Track).ToString(System.Globalization.CultureInfo.InvariantCulture);
        // A boundary's suffix distinguishes the two ends of one chain; endpoint keys also
        // include their saved port/role identity rather than using the current display name.
        string suffix = node.PersistenceSuffix;
        return $"{track}/{a.Rack}/{a.Chain}/{(int)a.Kind}/{a.Slot}{suffix}";
    }
    private void SaveGlobalLayout(string bundleDir)
    {
        try
        {
            var graph = ModularGlobalGraph.Build(_engine); // resolve current slots after edits/reorders
            var nodes = new Dictionary<string, double[]>();
            foreach (var node in graph.Nodes)
                if (_savedPos.TryGetValue(node.Key, out var point)) nodes[GlobalDocumentKey(node)] = new[] { point.X, point.Y };
            var viewport = _global ? (_scale, _pan) : _globalViewport ?? (1.0, new Vector());
            System.IO.File.WriteAllText(System.IO.Path.Combine(bundleDir, GlobalLayoutSidecar),
                System.Text.Json.JsonSerializer.Serialize(new GlobalLayoutState(nodes, viewport.Item1, viewport.Item2.X, viewport.Item2.Y)));
        }
        catch (System.Exception) { /* cosmetic state must not block an audio project save */ }
    }
    private void LoadGlobalLayout(string bundleDir)
    {
        _globalViewport = null;
        try
        {
            string path = System.IO.Path.Combine(bundleDir, GlobalLayoutSidecar);
            if (!System.IO.File.Exists(path)) return;
            var layout = System.Text.Json.JsonSerializer.Deserialize<GlobalLayoutState>(System.IO.File.ReadAllText(path));
            if (layout is null) return;
            foreach (var node in ModularGlobalGraph.Build(_engine).Nodes)
                if (layout.Nodes.TryGetValue(GlobalDocumentKey(node), out var p) && p.Length >= 2 && double.IsFinite(p[0]) && double.IsFinite(p[1]))
                    _savedPos[node.Key] = new Point(p[0], p[1]);
            if (double.IsFinite(layout.Scale) && layout.Scale is >= 0.03 and <= 2.5 && double.IsFinite(layout.PanX) && double.IsFinite(layout.PanY))
                _globalViewport = (layout.Scale, new Vector(layout.PanX, layout.PanY));
        }
        catch (System.Exception) { /* an invalid layout uses automatic placement */ }
    }

}
