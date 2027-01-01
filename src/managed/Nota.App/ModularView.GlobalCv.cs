// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Engine;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Avalonia.Controls;
using Nota.Application;
using Nota.Application.Localization;
using Nota.Presentation;

namespace Nota.App;

public sealed partial class ModularView
{
    private readonly Dictionary<string, HashSet<int>> _globalExposedCv = new();
    private sealed record GlobalCvTarget(GlobalNode Node, int Parameter);

    private ModularGlobalGraph GlobalProjection()
    {
        var graph = ModularGlobalGraph.Build(_tracks, _midi);
        foreach (var node in graph.Nodes)
            if (_globalExposedCv.TryGetValue(node.Key, out var parameters))
                foreach (int p in parameters.Order())
                    if (IsGlobalCvSourceParameter(node, p)) node.Port("param:" + p, PortKind.Cv, true,
                        GlobalRouteKind.Cv, new GlobalDeviceAccess(_tracks, node).Name(p), p);
        return graph;
    }

    private static CvPortAddress GlobalCvPort(GlobalNode node, int parameter)
    {
        var a = node.Address;
        return new(a.Track, a.Rack, a.Chain, (CvObjectKind)a.Kind, a.Slot, parameter, new(node.TrackId, node.ObjectId));
    }

    private bool IsGlobalCvSourceParameter(GlobalNode node, int parameter) =>
        node.Address.Kind == GlobalNodeKind.AudioEffect
        && (_tracks.ReadCvParameterPort(GlobalCvPort(node, parameter)) & CvParameterPort.Output) != 0;

    internal bool ExposeGlobalCvParameter(GlobalNode node, int parameter)
    {
        if (!IsGlobalCvSourceParameter(node, parameter)) return false;
        if (!_globalExposedCv.TryGetValue(node.Key, out var parameters)) _globalExposedCv[node.Key] = parameters = new();
        if (parameters.Add(parameter)) Rebuild();
        return true;
    }

    private bool IsGlobalCvTarget(GlobalNode from, GlobalPort? output, GlobalNode target)
        => output is { Output: true, Signal: PortKind.Cv, Purpose: GlobalRouteKind.Cv }
            && (target.Address.Kind is GlobalNodeKind.Instrument or GlobalNodeKind.AudioEffect or GlobalNodeKind.MidiEffect
                || target.Address.Kind == GlobalNodeKind.Modulator && (target.Ports.Any(p => p is { Output: false, Key: "cv" })
                    || from.Address.Kind == GlobalNodeKind.Modulator && from.Address.Track == target.Address.Track
                        && from.Address.Slot != target.Address.Slot && target.Ports.Any(p => !p.Output && p.Signal == PortKind.Cv)));

    private bool CurrentGlobalCvSource(GlobalNode node, GlobalPort output)
        => CurrentGlobalPort(node, output) && (node.Address.Kind == GlobalNodeKind.Modulator && output.Key == "cv"
            || node.Address.Kind == GlobalNodeKind.AudioEffect && output.Key.StartsWith("param:", StringComparison.Ordinal)
                && int.TryParse(output.Key.AsSpan(6), NumberStyles.Integer, CultureInfo.InvariantCulture, out int p) && IsGlobalCvSourceParameter(node, p));

    internal bool ConnectGlobalCv(GNode from, GlobalPort output, GNode to, GlobalPort input)
    {
        if (from.Global is not { Missing: false } source || to.Global is not { Missing: false } target
            || output is not { Output: true, Signal: PortKind.Cv, Purpose: GlobalRouteKind.Cv }
            || input is not { Output: false, Signal: PortKind.Cv, Purpose: GlobalRouteKind.Cv })
        { _status.Text = Loc.T("modular.global_incompatible_cv"); return false; }
        if (target.Address.Kind == GlobalNodeKind.Modulator && input.Key is "a" or "b")
        {
            if (source.Address.Kind != GlobalNodeKind.Modulator || output.Key != "cv"
                || source.Address.Track != target.Address.Track)
            { _status.Text = Loc.T("modular.global_local_mod_input"); return false; }
            return input.Key switch
            {
                "a" => ApplyModInput(target.ModEndpoint, ModulatorInput.A, target.InputA, source.ModEndpoint),
                "b" => ApplyModInput(target.ModEndpoint, ModulatorInput.B, target.InputB, source.ModEndpoint),
                _ => false,
            };
        }
        if (!CurrentGlobalCvSource(source, output) || !CurrentGlobalPort(target, input))
        { _status.Text = Loc.T("modular.global_endpoint_changed"); return false; }
        if (!IsGlobalCvTarget(source, output, target))
        { _status.Text = Loc.T("modular.global_incompatible_cv"); return false; }
        if (input.Parameter >= 0) return CommitGlobalCv(source, output, target, input.Parameter);
        ShowGlobalCvPicker(target, picked => CommitGlobalCv(source, output, picked.Node, picked.Parameter));
        return true;
    }

    private Nota.Engine.CvRoute GlobalCvRoute(GlobalNode source, GlobalPort output, GlobalNode target, int parameter, float depth = 1, int mode = 0)
    {
        var s = source.Address; var t = target.Address;
        bool mod = s.Kind == GlobalNodeKind.Modulator;
        int p = mod ? -1 : int.Parse(output.Key.AsSpan(6), CultureInfo.InvariantCulture);
        int slot = t.Kind == GlobalNodeKind.Instrument ? -1 : t.Kind == GlobalNodeKind.MidiEffect ? RackMapping.MidiDeviceAddress(t.Slot) : t.Slot;
        return new(mod ? 0 : 1, mod ? s.Slot : -1, mod ? -1 : s.Chain < 0 ? s.Slot : s.Rack,
            mod ? -1 : s.Chain, mod || s.Chain < 0 ? -1 : s.Slot, p,
            CvTargetKind((CvObjectKind)t.Kind is var kind && t.Kind == GlobalNodeKind.Modulator ? CvObjectKind.Modulator : kind),
            t.Track == s.Track ? -1 : t.Track, t.Chain < 0 ? t.Kind == GlobalNodeKind.Instrument ? -1 : t.Slot : t.Rack,
            t.Chain, t.Chain < 0 ? -1 : slot, parameter, depth, mode);
    }

    private bool ConnectGlobalDepth(GNode from, GlobalPort output, GEdge cable)
    {
        if (from.Global is not { Missing: false } source || !CurrentGlobalCvSource(source, output))
        { _status.Text = Loc.T("modular.global_endpoint_changed"); return false; }
        var route = GlobalCvRoute(source, output, source, 0) with
        {
            TargetKind = CableTarget, TargetTrack = cable.LinkOwner == source.Address.Track ? -1 : cable.LinkOwner,
            TargetDevice = cable.LinkNumber, TargetChain = -1, TargetSlot = -1, TargetParam = 0,
        };
        return CommitCv(source.Address.Track, route, new(source.TrackId, source.ObjectId), LocalCvEndpoint(cable.LinkOwner, CableTarget, cable.LinkNumber));
    }

    private bool CommitGlobalCv(GlobalNode source, GlobalPort output, GlobalNode target, int parameter,
        ulong identity = 0, float depth = 1, int mode = 0, CvRoute? expected = null) =>
        CommitCv(source.Address.Track, GlobalCvRoute(source, output, target, parameter, depth, mode),
            new(source.TrackId, source.ObjectId), new(target.TrackId, target.ObjectId), identity, expected);

    private bool CommitCv(int owner, CvRoute route, CvEndpointIdentity source, CvEndpointIdentity target,
        ulong identity = 0, CvRoute? expected = null)
    {
        switch (TrackOf(owner)?.Modulation.EditCvRoute(identity, route, source, target, expected))
        {
            case CvRouteStatus.Changed:
                _selectedEdge = null;
                Rebuild();
                Changed?.Invoke();
                return true;
            case CvRouteStatus.Unchanged: return true;
            case CvRouteStatus.Duplicate: _status.Text = Loc.T("modular.global_cv_duplicate"); return false;
            case CvRouteStatus.Invalid: _status.Text = Loc.T("modular.global_cv_rejected"); return false;
            default: _status.Text = Loc.T("modular.global_endpoint_changed"); return false;
        }
    }

    private void ShowGlobalCvPicker(GlobalNode? onlyTarget, Action<GlobalCvTarget> picked)
    {
        var entries = new List<ParamPickerEntry>();
        foreach (var node in onlyTarget is null ? GlobalProjection().Nodes : new[] { onlyTarget }.AsEnumerable())
        {
            if (node.Address.Kind == GlobalNodeKind.Modulator && TrackOf(node.Address.Track) is { } owner)
            {
                var own = new List<ParamPickerEntry>();
                string name = node.Owner + " / " + node.Title;
                _targets.AddModulatorEntries(own, owner.Id, node.Address.Slot, onlyTarget is null ? name : null, field => new GlobalCvTarget(node, field));
                if (onlyTarget is null && own.Count > 0) entries.Add(ParamPickerEntry.Heading(name));
                entries.AddRange(own);
                continue;
            }
            if (node.Address.Kind is not (GlobalNodeKind.Instrument or GlobalNodeKind.AudioEffect or GlobalNodeKind.MidiEffect)) continue;
            var access = new GlobalDeviceAccess(_tracks, node); var seen = ParamPickerModel.NewSeen(); bool headed = false;
            string group = node.Owner + " / " + node.Title;
            var ports = _tracks.ReadCvParameterPorts(GlobalCvPort(node, -1));
            for (int p = 0; p < ports.Length; ++p)
            {
                if ((ports[p] & CvParameterPort.Input) == 0) continue;
                if (onlyTarget is null && !headed) { entries.Add(ParamPickerEntry.Heading(group)); headed = true; }
                entries.Add(ParamPickerEntry.Item(ParamPickerModel.Label(access.Name(p), p, seen,
                    n => Loc.F("modular.picker_param_fallback", n)), new GlobalCvTarget(node, p), onlyTarget is null ? group : null));
            }
        }
        ParamPickerPanel.Show(_viewport, Loc.T("modular.global_cv_target"), new ParamPickerModel(entries, grouped: onlyTarget is null), payload =>
        {
            if (payload is GlobalCvTarget target) picked(target);
        });
    }

    private GlobalEdge? CurrentGlobalCvEdge(GlobalEdge edge)
    {
        if (!CurrentGlobalTrack(edge.To) || !CurrentGlobalTrack(edge.From)) return null;
        return GlobalProjection().Edges.FirstOrDefault(current => current.Kind == GlobalRouteKind.Cv
            && current.From.Address.Track == edge.From.Address.Track && current.Identity == edge.Identity
            && current.ModInput == edge.ModInput && current.Parameter == edge.Parameter
            && current.From.Key == edge.From.Key && current.To.Key == edge.To.Key && current.FromPort == edge.FromPort
            && current.From.Address == edge.From.Address && current.To.Address == edge.To.Address);
    }

    internal bool DisconnectGlobalCv(GEdge edge)
    {
        if (edge.Global is { Kind: GlobalRouteKind.Cv, ModInput: not null })
            return RemoveModInputEdge(edge);
        if (edge.Global is not { Kind: GlobalRouteKind.Cv } route || CurrentGlobalCvEdge(route) is null)
        { _status.Text = Loc.T("modular.global_endpoint_changed"); return false; }
        if (TrackOf(route.From.Address.Track)?.Modulation.RemoveRoutingCv(route.Identity) != true) return false;
        _selectedEdge = null; Rebuild(); Changed?.Invoke(); return true;
    }

    private void ShowGlobalCvEditor(GEdge edge)
    {
        if (edge.Global is not { Kind: GlobalRouteKind.Cv } route || CurrentGlobalCvEdge(route) is null) return;
        _globalRouteInspector?.Hide();
        if (route.OnCable != 0) { _cables.ShowLinkEditor(_viewport, edge.LinkOwner, edge.LinkIdentity, atPointer: true); return; }
        var flyout = _globalRouteInspector = new Flyout();
        var content = new StackPanel { Width = 320, Spacing = 8 };
        content.Children.Add(new TextBlock { Text = Loc.T("modular.global_cv_route"), FontWeight = Avalonia.Media.FontWeight.SemiBold });
        content.Children.Add(new TextBlock { Text = edge.Tip, TextWrapping = Avalonia.Media.TextWrapping.Wrap });
        if (route.ModInput is { } inputPort)
        {
            var choices = GlobalProjection().Nodes.Where(n => n.Address.Kind == GlobalNodeKind.Modulator
                && n.Address.Track == route.To.Address.Track && n.Address.Slot != route.To.Address.Slot).ToArray();
            var source = new ComboBox { ItemsSource = choices.Select(n => n.Title).ToArray(),
                SelectedIndex = Array.FindIndex(choices, n => n.Key == route.From.Key) };
            var apply = new Button { Content = Loc.T("modular.global_apply_route") };
            apply.Click += (_, _) =>
            {
                if (!ReferenceEquals(_globalRouteInspector, flyout) || source.SelectedIndex < 0) return;
                ApplyModInput(route.To.ModEndpoint, inputPort, route.From.ModEndpoint, choices[source.SelectedIndex].ModEndpoint);
                flyout.Hide();
            };
            content.Children.Add(source); content.Children.Add(apply);
        }
        else if (TrackOf(route.From.Address.Track)?.Modulation is { } mods && mods.ReadCvRoute(route.Identity) is { } expected)
        {
            var depth = new Slider { Minimum = -1, Maximum = 1, Value = expected.Depth, SmallChange = 0.05, Width = 290 };
            var depthLabel = new TextBlock();
            void Label() => depthLabel.Text = Loc.T("modular.depth") + " · " + Math.Round(depth.Value * 100).ToString(NotaNum.Culture) + "%";
            Label(); depth.PropertyChanged += (_, e) => { if (e.Property == Slider.ValueProperty) Label(); };
            var mode = new ComboBox { ItemsSource = new[] { Loc.T("modular.add_2"), Loc.T("modular.multiply"), Loc.T("modular.override") }, SelectedIndex = expected.Mode };
            var apply = new Button { Content = Loc.T("modular.global_apply_route") };
            apply.Click += (_, _) =>
            {
                if (!ReferenceEquals(_globalRouteInspector, flyout)) return;
                var output = route.From.Ports.Single(p => p.Output && p.Key == route.FromPort);
                if (CommitGlobalCv(route.From, output, route.To, route.Parameter, route.Identity, (float)depth.Value, mode.SelectedIndex, expected)) flyout.Hide();
            };
            var reconnect = new Button { Content = Loc.T("modular.global_cv_reconnect") };
            reconnect.Click += (_, _) =>
            {
                if (!ReferenceEquals(_globalRouteInspector, flyout)) return;
                float pickedDepth = (float)depth.Value; int pickedMode = mode.SelectedIndex;
                var output = route.From.Ports.Single(p => p.Output && p.Key == route.FromPort);
                flyout.Hide();
                ShowGlobalCvPicker(null, picked => CommitGlobalCv(route.From, output, picked.Node, picked.Parameter,
                    route.Identity, pickedDepth, pickedMode, expected));
            };
            content.Children.Add(depthLabel); content.Children.Add(depth); content.Children.Add(mode);
            var curve = new Button { Content = Loc.T("modular.curve") + "…" };
            curve.Click += (_, _) =>
            {
                if (!ReferenceEquals(_globalRouteInspector, flyout)) return;
                flyout.Hide();
                _cables.ShowLinkEditor(_viewport, edge.LinkOwner, edge.LinkIdentity, atPointer: true);
            };
            content.Children.Add(apply); content.Children.Add(curve); content.Children.Add(reconnect);
        }
        var remove = new Button { Content = Loc.T("modular.remove_connection") };
        remove.Click += (_, _) => { if (!ReferenceEquals(_globalRouteInspector, flyout)) return; flyout.Hide(); DisconnectGlobalCv(edge); };
        content.Children.Add(remove); flyout.Content = content;
        flyout.Closed += (_, _) => { if (ReferenceEquals(_globalRouteInspector, flyout)) _globalRouteInspector = null; };
        flyout.ShowAt(_viewport);
    }
}
