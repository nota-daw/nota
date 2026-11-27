// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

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
        var graph = ModularGlobalGraph.Build(_engine);
        foreach (var node in graph.Nodes)
            if (_globalExposedCv.TryGetValue(node.Key, out var parameters))
                foreach (int p in parameters.Order())
                    if (IsGlobalCvParameter(node, p)) node.Port("param:" + p, PortKind.Cv, true,
                        GlobalRouteKind.Cv, new GlobalDeviceAccess(_engine, node).Name(p), p);
        return graph;
    }

    private bool IsGlobalCvParameter(GlobalNode node, int parameter)
    {
        if (node.Missing || node.Address.Kind is not (GlobalNodeKind.Instrument or GlobalNodeKind.AudioEffect or GlobalNodeKind.MidiEffect)) return false;
        var access = new GlobalDeviceAccess(_engine, node);
        if (!CurrentGlobalTrack(node) || !access.IsCurrent || parameter < 0 || parameter >= access.Count) return false;
        var a = node.Address;
        if (a.Chain < 0) return !IsExcludedParam(a.Track, a.Kind == GlobalNodeKind.Instrument ? 1 : a.Kind == GlobalNodeKind.MidiEffect ? 2 : 0,
            a.Kind == GlobalNodeKind.Instrument ? -1 : a.Slot, parameter);
        if (a.Kind != GlobalNodeKind.AudioEffect) return access.Name(parameter) != DeviceView.ParamName;
        int kind = _engine.RackDevChainDeviceBuiltinKind(a.Track, a.Rack, a.Chain, a.Slot);
        return kind < 0 ? access.Name(parameter) != DeviceView.ParamName : DeviceView.IsSoundParam(access.Name(parameter), kind);
    }

    internal bool ExposeGlobalCvParameter(GlobalNode node, int parameter)
    {
        if (node.Address.Kind != GlobalNodeKind.AudioEffect || node.Address.Track == _engine.MasterTrackId
            || !IsGlobalCvParameter(node, parameter)) return false;
        if (!_globalExposedCv.TryGetValue(node.Key, out var parameters)) _globalExposedCv[node.Key] = parameters = new();
        if (parameters.Add(parameter)) Rebuild();
        return true;
    }

    private bool IsGlobalCvTarget(GlobalNode from, GlobalPort? output, GlobalNode target)
        => output is { Output: true, Signal: PortKind.Cv, Purpose: GlobalRouteKind.Cv }
            && target.Address.Track != _engine.MasterTrackId && (target.Address.Kind is GlobalNodeKind.Instrument or GlobalNodeKind.AudioEffect or GlobalNodeKind.MidiEffect
                || from.Address.Kind == GlobalNodeKind.Modulator && target.Address.Kind == GlobalNodeKind.Modulator
                    && from.Address.Track == target.Address.Track && from.Address.Slot != target.Address.Slot
                    && target.Ports.Any(p => !p.Output && p.Signal == PortKind.Cv));

    private bool CurrentGlobalCvSource(GlobalNode node, GlobalPort output)
        => CurrentGlobalPort(node, output) && (node.Address.Kind == GlobalNodeKind.Modulator && output.Key == "cv"
            || node.Address.Kind == GlobalNodeKind.AudioEffect && output.Key.StartsWith("param:", StringComparison.Ordinal)
                && int.TryParse(output.Key.AsSpan(6), NumberStyles.Integer, CultureInfo.InvariantCulture, out int p) && IsGlobalCvParameter(node, p));

    internal bool ConnectGlobalCv(GNode from, GlobalPort output, GNode to, GlobalPort input)
    {
        if (from.Global is not { Missing: false } source || to.Global is not { Missing: false } target
            || output is not { Output: true, Signal: PortKind.Cv, Purpose: GlobalRouteKind.Cv }
            || input is not { Output: false, Signal: PortKind.Cv, Purpose: GlobalRouteKind.Cv })
        { _status.Text = Loc.T("modular.global_incompatible_cv"); return false; }
        if (!CurrentGlobalCvSource(source, output) || !CurrentGlobalPort(target, input))
        { _status.Text = Loc.T("modular.global_endpoint_changed"); return false; }
        if (target.Address.Kind == GlobalNodeKind.Modulator)
        {
            if (source.Address.Kind != GlobalNodeKind.Modulator || source.Address.Track != target.Address.Track)
            { _status.Text = Loc.T("modular.global_local_mod_input"); return false; }
            int field = input.Key == "a" ? 10 : input.Key == "b" ? 11 : -1;
            return ApplyGlobalModInput(target, field, source.Address.Slot);
        }
        if (!IsGlobalCvTarget(source, output, target))
        { _status.Text = Loc.T("modular.global_incompatible_cv"); return false; }
        if (input.Parameter >= 0) return CommitGlobalCv(source, output, target, input.Parameter);
        ShowGlobalCvPicker(source, output, target, picked => CommitGlobalCv(source, output, picked.Node, picked.Parameter));
        return true;
    }

    private bool ApplyGlobalModInput(GlobalNode target, int field, int source)
    {
        if (!CurrentGlobalTrack(target) || _engine.RoutingObjectId(target.Address.Track, -1, -1, 5, target.Address.Slot) != target.ObjectId)
        { _status.Text = Loc.T("modular.global_endpoint_changed"); return false; }
        if (field is 10 or 11 && _engine.ModulatorGet(target.Address.Track, target.Address.Slot, field) == source) return true;
        if (field is not (10 or 11) || !_engine.SetRoutingModInput(target.Address.Track, target.Address.Slot, field, source))
        { _status.Text = Loc.T("modular.global_local_mod_input"); return false; }
        _selectedEdge = null; Rebuild(); Changed?.Invoke(); return true;
    }

    private CvRouting GlobalCvRoute(GlobalNode source, GlobalPort output, GlobalNode target, int parameter, float depth = 1, int mode = 0)
    {
        var s = source.Address; var t = target.Address;
        bool mod = s.Kind == GlobalNodeKind.Modulator;
        int p = mod ? -1 : int.Parse(output.Key.AsSpan(6), CultureInfo.InvariantCulture);
        int slot = t.Kind == GlobalNodeKind.Instrument ? -1 : t.Kind == GlobalNodeKind.MidiEffect ? RackMacroMapping.MidiDeviceBase - t.Slot : t.Slot;
        return new(mod ? 0 : 1, mod ? s.Slot : -1, mod ? -1 : s.Chain < 0 ? s.Slot : s.Rack,
            mod ? -1 : s.Chain, mod || s.Chain < 0 ? -1 : s.Slot, p,
            t.Kind == GlobalNodeKind.Instrument ? 1 : t.Kind == GlobalNodeKind.MidiEffect ? 2 : 0,
            t.Track == s.Track ? -1 : t.Track, t.Chain < 0 ? t.Kind == GlobalNodeKind.Instrument ? -1 : t.Slot : t.Rack,
            t.Chain, t.Chain < 0 ? -1 : slot, parameter, depth, mode);
    }

    private bool CommitGlobalCv(GlobalNode source, GlobalPort output, GlobalNode target, int parameter,
        ulong identity = 0, float depth = 1, int mode = 0)
    {
        if (!CurrentGlobalCvSource(source, output) || !IsGlobalCvParameter(target, parameter))
        { _status.Text = Loc.T("modular.global_endpoint_changed"); return false; }
        var next = GlobalCvRoute(source, output, target, parameter, depth, mode);
        int before = _engine.CvLinkCount(source.Address.Track);
        int result = _engine.SetRoutingCv(source.Address.Track, identity, next);
        if (result < 0)
        { _status.Text = result == -2 ? Loc.T("modular.global_cv_duplicate") : Loc.T("modular.global_cv_rejected"); return false; }
        if (identity == 0 && _engine.CvLinkCount(source.Address.Track) == before)
        { _status.Text = Loc.T("modular.global_cv_duplicate"); return true; }
        _selectedEdge = null; Rebuild(); Changed?.Invoke(); return true;
    }

    private void ShowGlobalCvPicker(GlobalNode source, GlobalPort output, GlobalNode? onlyTarget, Action<GlobalCvTarget> picked)
    {
        var entries = new List<ParamPickerEntry>();
        foreach (var node in onlyTarget is null ? GlobalProjection().Nodes : new[] { onlyTarget }.AsEnumerable())
        {
            if (node.Address.Track == _engine.MasterTrackId || node.Address.Kind is not (GlobalNodeKind.Instrument or GlobalNodeKind.AudioEffect or GlobalNodeKind.MidiEffect)) continue;
            var access = new GlobalDeviceAccess(_engine, node); var seen = ParamPickerModel.NewSeen(); bool headed = false;
            string group = node.Owner + " / " + node.Title;
            for (int p = 0; p < access.Count; ++p)
            {
                if (!IsGlobalCvParameter(node, p)) continue;
                if (onlyTarget is null && !headed) { entries.Add(ParamPickerEntry.Heading(group)); headed = true; }
                entries.Add(ParamPickerEntry.Item(ParamPickerModel.Label(access.Name(p), p, seen,
                    n => Loc.F("modular.picker_param_fallback", n)), new GlobalCvTarget(node, p), onlyTarget is null ? group : null));
            }
        }
        ParamPickerPanel.Show(_viewport, Loc.T("modular.global_cv_target"), new ParamPickerModel(entries, grouped: onlyTarget is null), payload =>
        {
            if (payload is GlobalCvTarget target && CurrentGlobalCvSource(source, output) && IsGlobalCvParameter(target.Node, target.Parameter)) picked(target);
        });
    }

    private GlobalEdge? CurrentGlobalCvEdge(GlobalEdge edge)
    {
        if (!CurrentGlobalTrack(edge.To) || !CurrentGlobalTrack(edge.From)) return null;
        return GlobalProjection().Edges.FirstOrDefault(current => current.Kind == GlobalRouteKind.Cv
            && current.From.Address.Track == edge.From.Address.Track && current.Identity == edge.Identity
            && current.ModInputField == edge.ModInputField && current.Parameter == edge.Parameter
            && current.From.Key == edge.From.Key && current.To.Key == edge.To.Key && current.FromPort == edge.FromPort
            && current.From.Address == edge.From.Address && current.To.Address == edge.To.Address);
    }

    internal bool DisconnectGlobalCv(GEdge edge)
    {
        if (edge.Global is not { Kind: GlobalRouteKind.Cv } route || CurrentGlobalCvEdge(route) is null)
        { _status.Text = Loc.T("modular.global_endpoint_changed"); return false; }
        if (route.ModInputField >= 0) return ApplyGlobalModInput(route.To, route.ModInputField, -1);
        if (!_engine.RemoveRoutingCv(route.From.Address.Track, route.Identity)) return false;
        _selectedEdge = null; Rebuild(); Changed?.Invoke(); return true;
    }

    private CvRouting? ReadGlobalCv(GlobalEdge route)
    {
        int owner = route.From.Address.Track;
        for (int i = 0; i < _engine.CvLinkCount(owner); ++i) if (_engine.RoutingCvId(owner, i) == route.Identity)
        {
            var path = _engine.CvLinkPath(owner, i);
            return new(_engine.CvLinkSourceKind(owner, i), _engine.CvLinkSource(owner, i), _engine.CvLinkSourceDevice(owner, i),
                path.SourceChain, path.SourceSlot, _engine.CvLinkSourceParam(owner, i), _engine.CvLinkTargetKind(owner, i),
                _engine.CvLinkTargetTrack(owner, i), _engine.CvLinkDevice(owner, i), path.TargetChain, path.TargetSlot,
                _engine.CvLinkParam(owner, i), _engine.CvLinkDepth(owner, i), _engine.CvLinkMode(owner, i));
        }
        return null;
    }

    private void ShowGlobalCvEditor(GEdge edge)
    {
        if (edge.Global is not { Kind: GlobalRouteKind.Cv } route || CurrentGlobalCvEdge(route) is null) return;
        _globalRouteInspector?.Hide();
        var flyout = _globalRouteInspector = new Flyout();
        var content = new StackPanel { Width = 320, Spacing = 8 };
        content.Children.Add(new TextBlock { Text = Loc.T("modular.global_cv_route"), FontWeight = Avalonia.Media.FontWeight.SemiBold });
        content.Children.Add(new TextBlock { Text = edge.Tip, TextWrapping = Avalonia.Media.TextWrapping.Wrap });
        if (route.ModInputField >= 0)
        {
            var choices = GlobalProjection().Nodes.Where(n => n.Address.Kind == GlobalNodeKind.Modulator
                && n.Address.Track == route.To.Address.Track && n.Address.Slot != route.To.Address.Slot).ToArray();
            var source = new ComboBox { ItemsSource = choices.Select(n => n.Title).ToArray(),
                SelectedIndex = Array.FindIndex(choices, n => n.Key == route.From.Key) };
            var apply = new Button { Content = Loc.T("modular.global_apply_route") };
            apply.Click += (_, _) =>
            {
                if (!ReferenceEquals(_globalRouteInspector, flyout) || source.SelectedIndex < 0 || CurrentGlobalCvEdge(route) is null) return;
                var node = choices[source.SelectedIndex]; var port = node.Ports.Single(p => p.Output && p.Key == "cv");
                if (!CurrentGlobalCvSource(node, port)) return;
                if (node.Key != route.From.Key) ApplyGlobalModInput(route.To, route.ModInputField, node.Address.Slot);
                flyout.Hide();
            };
            content.Children.Add(source); content.Children.Add(apply);
        }
        else if (ReadGlobalCv(route) is { } expected)
        {
            var depth = new Slider { Minimum = -1, Maximum = 1, Value = expected.Depth, SmallChange = 0.05, Width = 290 };
            var depthLabel = new TextBlock();
            void Label() => depthLabel.Text = Loc.T("modular.depth") + " · " + Math.Round(depth.Value * 100).ToString(NotaNum.Culture) + "%";
            Label(); depth.PropertyChanged += (_, e) => { if (e.Property == Slider.ValueProperty) Label(); };
            var mode = new ComboBox { ItemsSource = new[] { Loc.T("modular.add_2"), Loc.T("modular.multiply"), Loc.T("modular.override") }, SelectedIndex = expected.Mode };
            bool Current() => CurrentGlobalCvEdge(route) is not null && ReadGlobalCv(route) == expected;
            var apply = new Button { Content = Loc.T("modular.global_apply_route") };
            apply.Click += (_, _) =>
            {
                if (!ReferenceEquals(_globalRouteInspector, flyout)) return;
                if (!Current()) { _status.Text = Loc.T("modular.global_endpoint_changed"); return; }
                if ((float)depth.Value != expected.Depth || mode.SelectedIndex != expected.Mode)
                {
                    var output = route.From.Ports.Single(p => p.Output && p.Key == route.FromPort);
                    if (!CommitGlobalCv(route.From, output, route.To, route.Parameter, route.Identity, (float)depth.Value, mode.SelectedIndex)) return;
                }
                flyout.Hide();
            };
            var reconnect = new Button { Content = Loc.T("modular.global_cv_reconnect") };
            reconnect.Click += (_, _) =>
            {
                if (!ReferenceEquals(_globalRouteInspector, flyout) || !Current()) return;
                float pickedDepth = (float)depth.Value; int pickedMode = mode.SelectedIndex;
                var output = route.From.Ports.Single(p => p.Output && p.Key == route.FromPort);
                flyout.Hide();
                ShowGlobalCvPicker(route.From, output, null, picked =>
                {
                    if (!Current()) { _status.Text = Loc.T("modular.global_endpoint_changed"); return; }
                    if (picked.Node.Key == route.To.Key && picked.Parameter == route.Parameter && pickedDepth == expected.Depth && pickedMode == expected.Mode) return;
                    CommitGlobalCv(route.From, output, picked.Node, picked.Parameter, route.Identity, pickedDepth, pickedMode);
                });
            };
            content.Children.Add(depthLabel); content.Children.Add(depth); content.Children.Add(mode);
            content.Children.Add(apply); content.Children.Add(reconnect);
        }
        var remove = new Button { Content = Loc.T("modular.remove_connection") };
        remove.Click += (_, _) => { if (!ReferenceEquals(_globalRouteInspector, flyout)) return; flyout.Hide(); DisconnectGlobalCv(edge); };
        content.Children.Add(remove); flyout.Content = content;
        flyout.Closed += (_, _) => { if (ReferenceEquals(_globalRouteInspector, flyout)) _globalRouteInspector = null; };
        flyout.ShowAt(_viewport);
    }
}
