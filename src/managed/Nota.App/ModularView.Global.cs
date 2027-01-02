// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
// Global uses the same canvas and node shell as Track, with explicitly addressed devices.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Nota.Application.Localization;
using Avalonia.Interactivity;
using Avalonia.Styling;

namespace Nota.App;

public sealed partial class ModularView
{
    private ModularGlobalGraph? _globalGraph, _polledGlobalGraph;
    private int _globalPollTicks;

    private readonly Dictionary<int, float> _globalOutputPeaks = new();

    private readonly Dictionary<int, ulong> _globalMidiSerials = new();

    private void PollGlobalActivity()
    {
        if (!_global) return;
        _globalOutputPeaks.Clear();
        _globalMidiSerials.Clear();
        long now = Stopwatch.GetTimestamp();
        bool requestedActivity = false;
        foreach (var edge in _edgeList)
        {
            edge.Activity = null;
            if (edge.Global is not { } route) continue;
            if (route.Kind == GlobalRouteKind.Fixed && (route.From.OutputMeterOwner ?? route.From) is { } device
                && (!route.From.IsRackInput || route.FromPort == "bypass")
                && device.Address.Kind is GlobalNodeKind.Input or GlobalNodeKind.Instrument or GlobalNodeKind.AudioEffect or GlobalNodeKind.MidiEffect)
            {
                if (!requestedActivity) { _mixer.RequestRoutingKeyActivity(); requestedActivity = true; }
                var address = device.Address;
                float outputPeak = 0f; ulong outputMidi = 0;
                TrackOf(address.Track)?.ReadRoutingOutputActivity(address.Rack, address.Chain, (int)address.Kind, address.Slot,
                    device.ObjectId, out outputPeak, out outputMidi);
                if (edge.FromKind == PortKind.Midi) UpdateMidiActivity(edge, outputMidi, now);
                else edge.Activity = float.IsFinite(outputPeak) ? Math.Max(0, outputPeak) : 0;
                continue;
            }
            if (route.Kind == GlobalRouteKind.Sidechain)
            {
                if (route.From.Missing || route.To.Missing || route.To.Bypassed) { edge.Activity = 0; continue; }
                if (!requestedActivity) { _mixer.RequestRoutingKeyActivity(); requestedActivity = true; }
                var address = route.To.Address;
                float keyPeak = 0f; ulong keyMidi = 0;
                TrackOf(address.Track)?.ReadRoutingKeyActivity(address.Rack, address.Chain, (int)address.Kind, address.Slot,
                    route.To.ObjectId, out keyPeak, out keyMidi);
                if (edge.FromKind == PortKind.Midi) UpdateMidiActivity(edge, keyMidi, now);
                else edge.Activity = float.IsFinite(keyPeak) ? Math.Max(0, keyPeak) : 0;
                continue;
            }
            if (route.Kind == GlobalRouteKind.Midi)
            {
                if (route.From.Missing || route.To.Missing) { edge.Activity = 0; continue; }
                int source = route.From.Address.Track;
                if (!_globalMidiSerials.TryGetValue(source, out ulong serial))
                {
                    serial = TrackOf(source)?.GetRoutingMidiOutputSerial(route.From.TrackId) ?? 0;
                    _globalMidiSerials.Add(source, serial);
                }
                UpdateMidiActivity(edge, serial, now);
                continue;
            }
            if (route.Kind is not (GlobalRouteKind.Main or GlobalRouteKind.Send)) continue;
            if (route.From.Missing || route.To.Missing) { edge.Activity = 0; continue; }
            int track = route.From.Address.Track;
            var trackObj = TrackOf(track);
            if (!_globalOutputPeaks.TryGetValue(track, out float peak))
            {
                float rawPeak = 0f;
                if (trackObj is not null && route.From.TrackId == trackObj.GetRoutingObjectId(-1, -1, 4, -1)
                    && _mixer.TryReadTrackMeter(track, out var meter))
                    rawPeak = Math.Max(meter.PeakLeft, meter.PeakRight);
                peak = float.IsFinite(rawPeak) ? Math.Max(0, rawPeak) : 0;
                _globalOutputPeaks.Add(track, peak);
            }
            if (route.Kind == GlobalRouteKind.Send && trackObj is not null) peak *= Math.Max(0, trackObj.GetSend(route.RouteIndex));
            edge.Activity = peak;
        }
    }

    private static void UpdateMidiActivity(GEdge edge, ulong serial, long now)
    {
        if (serial != 0 && edge.MidiSerial is { } previous && previous != serial)
            edge.MidiActiveUntil = now + Stopwatch.Frequency / 6;
        edge.MidiSerial = serial;
        edge.Activity = serial != 0 && now < edge.MidiActiveUntil ? 1 : 0;
    }

    private void PollGlobalTopology()
    {
        // Host ticks at 30 Hz. Avoid replacing pointer-captured controls mid-gesture;
        // the next eligible poll catches every authoritative change, including undo
        // and edits made through Mixer, another window or MCP.
        if (!_global || _connecting || _nodeDrag.IsActive || _panning || ++_globalPollTicks < 8) return;
        _globalPollTicks = 0;
        var next = GlobalProjection();
        if (_globalGraph is not null && _globalGraph.HasSameTopologyAs(next))
        {
            for (int i = 0; i < next.Nodes.Count; ++i) _globalGraph.Nodes[i].Detail = next.Nodes[i].Detail;
            return;
        }
        _polledGlobalGraph = next;
        try { Rebuild(); }
        finally { _polledGlobalGraph = null; }
    }

    private void RebuildGlobal()
    {
        _globalGraph = _polledGlobalGraph ?? GlobalProjection();
        _globalPollTicks = 0;
        var nodes = new Dictionary<GlobalNode, GNode>();
        int rows = _globalGraph.Nodes.Count == 0 ? 1 : _globalGraph.Nodes.Max(n => Math.Max(n.Ports.Count(p => p.Output), n.Ports.Count(p => !p.Output)));
        double rowHeight = Math.Max(190, HeaderH + rows * PortRow + 70);
        foreach (var descriptor in _globalGraph.Nodes)
        {
            int track = descriptor.Address.Track;
            var color = ArrangementView.TrackBrush(ArrangementView.EffectiveColorIndex(_tracks, track));
            var node = new GNode(descriptor.Key, descriptor.Title, color,
                new Point(340 + descriptor.Column * 310, 50 + descriptor.Row * rowHeight))
            {
                Global = descriptor, Slot = Slot.Global, Width = 260, Bypassed = descriptor.Bypassed,
                ModId = descriptor.Address.Kind == GlobalNodeKind.Modulator ? descriptor.Address.Slot : -1,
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
                ModInput = route.ModInput,
                Tip = $"{route.From.Owner} / {route.From.Title} ({outputs[from].Label}) → {route.To.Owner} / {route.To.Title} ({inputs[to].Label})",
            };
            if (route.Kind == GlobalRouteKind.Cv && route.ModInput is null && TrackOf(route.From.Address.Track) is { } cableOwner)
            {
                (edge.LinkOwner, edge.LinkIdentity) = (route.From.Address.Track, route.Identity);
                edge.LinkNumber = cableOwner.Modulation.GetCvRoute(route.RouteIndex)?.Number ?? -1;
            }
            if (route.OnCable != 0)
            {
                edge.ToCable = _edgeList.Find(e => e.LinkOwner == route.OnCableTrack && e.LinkIdentity == route.OnCable);
                if (edge.ToCable is null) continue;
                edge.Tip = route.From.Owner + " / " + route.From.Title + " → " + Loc.F("modular.target_depth", edge.ToCable.Tip);
            }
            _edgeList.Add(edge);
        }
        _status.Text = Loc.F("modular.global_graph_status",
            _globalGraph.Nodes.Count(n => n.Address.Kind is GlobalNodeKind.AudioEffect or GlobalNodeKind.Instrument or GlobalNodeKind.MidiEffect), _edgeList.Count);
        _statusRight.Text = "";
        if (_selId is not null && _nodes.FirstOrDefault(n => n.Id == _selId) is { } selected) SelectNode(selected);
        ApplyGlobalFilters();
        PollGlobalActivity();
        if (_globalNeedsFit) { _globalNeedsFit = false; FitToScreen(); }
        _grid.InvalidateVisual(); RedrawCables(); _mini.InvalidateVisual();
    }

    private Border GlobalHeader(GNode node, GlobalNode descriptor)
    {
        var title = new TextBlock
        {
            Text = descriptor.Title, Foreground = descriptor.Missing || descriptor.Bypassed ? Text4 : Text1,
            FontSize = NotaType.Name, FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis,
        };
        var head = new DockPanel { LastChildFill = true };
        if (descriptor.Address.Kind is GlobalNodeKind.Instrument or GlobalNodeKind.AudioEffect or GlobalNodeKind.MidiEffect)
        {
            var access = new GlobalDeviceAccess(_tracks, descriptor);
            if (access.CanBypass)
            {
                var power = new SwitchTrack { IsOn = !access.Bypassed, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
                ToolTip.SetTip(power, Loc.T("modular.global_toggle_bypass"));
                power.PointerPressed += (_, e) => { e.Handled = true; access.ToggleBypass(); Rebuild(); Changed?.Invoke(); };
                DockPanel.SetDock(power, Dock.Left); head.Children.Add(power);
            }
            var edit = HeaderGlyph(GlyphKind.ChevronDown, Text3, Loc.T("modular.global_edit_device"), () => ShowGlobalDeviceEditor(node));
            DockPanel.SetDock(edit, Dock.Right); head.Children.Add(edit);
        }
        head.Children.Add(title);
        var header = new Border
        {
            Height = HeaderH, Padding = new Thickness(10, 0), Child = head,
            Background = node.Stripe is SolidColorBrush trackColor ? NotaPalette.Wash(trackColor, 0x25) : GreyHead,
            BorderBrush = node.Stripe, BorderThickness = new Thickness(0, 2, 0, 1),
            CornerRadius = NotaRadius.Top(NotaRadius.GroupValue),
        };
        ToolTip.SetTip(header, descriptor.Owner + " / " + descriptor.Title);
        return header;
    }

    private Control GlobalDescription(GlobalNode node)
    {
        var stack = new StackPanel { Margin = new Thickness(10, 6), Spacing = 3 };
        stack.Children.Add(new TextBlock
        {
            Text = node.Owner, FontSize = 10, Foreground = Text2,
            TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 240,
        });
        var detail = new TextBlock
        {
            Text = node.Detail, IsVisible = node.Detail.Length > 0, FontSize = 10, Foreground = Text3,
            TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 240,
        };
        stack.Children.Add(detail);
        void RefreshDetail()
        {
            if (detail.Text == node.Detail) return;
            detail.Text = node.Detail; detail.IsVisible = node.Detail.Length > 0;
            ToolTip.SetTip(stack, node.Owner + (node.Detail.Length > 0 ? "\n" + node.Detail : "") + "\n" + Loc.T("modular.global_open_track"));
        }
        _liveKnobs.Add(RefreshDetail);
        ToolTip.SetTip(stack, node.Owner + (node.Detail.Length > 0 ? "\n" + node.Detail : "") + "\n" + Loc.T("modular.global_open_track"));
        return new Border { Child = stack, BorderBrush = Divider, BorderThickness = new Thickness(0, 1, 0, 0) };
    }
    private Flyout? _globalInspector;
    private GlobalDeviceAccess? _globalInspectorAccess;
    internal void ShowGlobalDeviceEditor(GNode node)
    {
        if (node.Global is not { } g || g.Address.Kind is not (GlobalNodeKind.Instrument or GlobalNodeKind.AudioEffect or GlobalNodeKind.MidiEffect)) return;
        _globalInspector?.Hide();
        var access = new GlobalDeviceAccess(_tracks, g);
        if (!access.IsCurrent) return;
        _globalInspectorAccess = access;
        var flyout = _globalInspector = new Flyout();
        var search = new TextBox { Classes = { "field" }, PlaceholderText = Loc.T("modular.global_find_parameter") };
        var parameters = new ListBox { Height = 320 };
        parameters.Styles.Add(new Style(s => s.OfType<ListBoxItem>()) { Setters = { new Setter(ContentControl.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch) } });
        parameters.ItemTemplate = new FuncDataTemplate<int>((param, scope) =>
        {
            var (min, max) = access.Range(param);
            double span = Math.Max(1e-6, max - min);
            var row = ParamRow(access.Name(param), (access.Get(param) - min) / span, null,
                n => Fmt((float)(min + n * span)), n => access.Set(param, (float)(min + n * span)), null, null,
                () => (access.Get(param) - min) / span, out _);
            if (IsGlobalCvSourceParameter(g, param))
            {
                var expose = new MenuItem { Header = Loc.T("modular.global_expose_cv_parameter") };
                expose.Click += (_, _) => ExposeGlobalCvParameter(g, param);
                row.ContextMenu = new ContextMenu { ItemsSource = new[] { expose } };
            }
            // Virtualized rows own their tick registration; scrolling must not leave every
            // parameter ever visited in the editor's live-update list.
            var refresh = _liveKnobs[^1]; _liveKnobs.RemoveAt(_liveKnobs.Count - 1);
            row.AttachedToVisualTree += (_, _) => { if (!_liveKnobs.Contains(refresh)) _liveKnobs.Add(refresh); };
            row.DetachedFromVisualTree += (_, _) => _liveKnobs.Remove(refresh);
            return row;
        });
        void Filter() => parameters.ItemsSource = Enumerable.Range(0, access.Count)
            .Where(p => string.IsNullOrEmpty(search.Text) || access.Name(p).Contains(search.Text, StringComparison.OrdinalIgnoreCase)).ToArray();
        search.TextChanged += (_, _) => Filter();
        Filter();
        flyout.Content = new StackPanel { Width = 380, Spacing = 8, Children =
        {
            new TextBlock { Text = g.Owner + " / " + g.Title, TextWrapping = TextWrapping.Wrap }, search, parameters,
        } };
        flyout.Closed += (_, _) => { if (ReferenceEquals(_globalInspector, flyout)) { _globalInspector = null; _globalInspectorAccess = null; } };
        flyout.ShowAt(node.View);
    }

    private StackPanel? _globalTools;
    private TextBox? _globalSearch;
    private bool _showGlobalAudio = true, _showGlobalMidi = true, _showGlobalCv = true, _focusGlobalPaths;
    private HashSet<GlobalNode>? _globalPathNodes;
    private (double Scale, Vector Pan)? _globalViewport;
    private bool _globalNeedsFit;

    private Control GlobalToolbar()
    {
        _globalTools = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, VerticalAlignment = VerticalAlignment.Center, IsVisible = _global };
        var search = new SearchField(Loc.T("modular.global_search")) { Width = 180 };
        _globalSearch = search.Input;
        _globalSearch.TextChanged += (_, _) => SearchGlobal();
        _globalTools.Children.Add(search);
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
    private bool GlobalEdgeVisible(GEdge edge) => edge.Global is null || edge.From.View.IsVisible && edge.To.View.IsVisible && GlobalSignalVisible(edge.FromKind)
        && (edge.ToCable is null || GlobalEdgeVisible(edge.ToCable));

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
        RedrawCables(); _mini.InvalidateVisual();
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
        string track = a.Track == _tracks.Master.Id ? "master" : $"{DocIndexOf(a.Track)}";
        // A boundary's suffix distinguishes the two ends of one chain; endpoint keys also
        // include their saved port/role identity rather than using the current display name.
        string suffix = node.PersistenceSuffix;
        return $"{track}/{a.Rack}/{a.Chain}/{(int)a.Kind}/{a.Slot}{suffix}";
    }
    private void SaveGlobalLayout(string bundleDir)
    {
        try
        {
            var graph = ModularGlobalGraph.Build(_tracks, _midi); // resolve current slots after edits/reorders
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
        _globalNeedsFit = true;
        try
        {
            string path = System.IO.Path.Combine(bundleDir, GlobalLayoutSidecar);
            if (!System.IO.File.Exists(path)) return;
            var layout = System.Text.Json.JsonSerializer.Deserialize<GlobalLayoutState>(System.IO.File.ReadAllText(path));
            if (layout is null) return;
            foreach (var node in ModularGlobalGraph.Build(_tracks, _midi).Nodes)
                if (layout.Nodes.TryGetValue(GlobalDocumentKey(node), out var p) && p.Length >= 2 && double.IsFinite(p[0]) && double.IsFinite(p[1]))
                    _savedPos[node.Key] = new Point(p[0], p[1]);
            if (double.IsFinite(layout.Scale) && layout.Scale is >= 0.03 and <= 2.5 && double.IsFinite(layout.PanX) && double.IsFinite(layout.PanY))
            {
                _globalViewport = (layout.Scale, new Vector(layout.PanX, layout.PanY));
                _globalNeedsFit = false;
                if (_global) { _scale = layout.Scale; _pan = _globalViewport.Value.Pan; ApplyTransform(); }
            }
        }
        catch (System.Exception) { /* an invalid layout uses automatic placement */ }
    }

}
