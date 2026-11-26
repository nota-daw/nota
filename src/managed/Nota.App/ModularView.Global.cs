// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
// Global uses the same canvas and node shell as Track, with explicitly addressed devices.

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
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
}
