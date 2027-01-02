// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
// Global patches address authoritative track boundaries; fixed insert cables stay linear.

using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Nota.Application;
using Nota.Application.Localization;

namespace Nota.App;

public sealed partial class ModularView
{
    private GNode? _globalConnectFrom;
    private IPointer? _globalConnectPointer;
    private Flyout? _globalRouteInspector;
    private GlobalRouteKind _globalConnectKind;
    private GlobalPort? _globalConnectPort;

    private bool CurrentGlobalTrack(GlobalNode node) => node.TrackId != 0
        && TrackOf(node.Address.Track)?.GetRoutingObjectId(-1, -1, 4, -1) == node.TrackId;

    private bool CanStartGlobalMain(GNode node, int output)
        => node.Global is { Missing: false } g
            && g.Ports.Where(p => p.Output).ElementAtOrDefault(output) is { } port
            && (g.Address.Track != _tracks.Master.Id || port is { Signal: PortKind.Cv, Purpose: GlobalRouteKind.Cv })
            && (port is { Signal: PortKind.Cv, Purpose: GlobalRouteKind.Cv }
                || port is { Signal: PortKind.Midi, Purpose: GlobalRouteKind.Midi }
                || port is { Signal: PortKind.Audio, Purpose: GlobalRouteKind.Sidechain }
                || g.Address.Kind == GlobalNodeKind.Output && port is { Signal: PortKind.Audio, Purpose: GlobalRouteKind.Main or GlobalRouteKind.Send });

    private bool IsGlobalMainTarget(GNode node) => _globalConnectFrom?.Global is { } source
        && node.Global is { Missing: false } target
        && (_globalConnectKind == GlobalRouteKind.Cv ? IsGlobalCvTarget(source, _globalConnectPort, target)
            : target.Ports.Any(p => CompatibleGlobalSidechain(_globalConnectPort, p))
            || target.Address.Track != source.Address.Track && (_globalConnectKind == GlobalRouteKind.Midi
                ? target.Ports.Any(p => !p.Output && p.Signal == PortKind.Midi && p.Purpose == GlobalRouteKind.Midi)
                : _globalConnectKind != GlobalRouteKind.Sidechain && target.Address.Kind == GlobalNodeKind.Input
                    && (_globalConnectKind != GlobalRouteKind.Send || _tracks.GetReturnIndex(target.Address.Track) >= 0)
                    && target.Ports.Any(p => !p.Output && p.Signal == PortKind.Audio && p.Purpose == GlobalRouteKind.Main)));

    private void BeginGlobalMain(GNode node, int output, PointerPressedEventArgs e)
    {
        if (!CanStartGlobalMain(node, output) || !e.GetCurrentPoint(_viewport).Properties.IsLeftButtonPressed) return;
        Focus();
        _selectedEdge = _hoverEdge = null;
        _globalRouteInspector?.Hide();
        _globalConnectFrom = node;
        _globalConnectPort = node.Global!.Ports.Where(p => p.Output).ElementAt(output);
        _globalConnectKind = _globalConnectPort.Purpose;
        _globalConnectPointer = e.Pointer;
        _connecting = true;
        _connectStartWorld = node.IndexedAnchor(output, true);
        _connectCursor = e.GetPosition(_viewport);
        e.Pointer.Capture(_viewport);
        foreach (var n in _nodes) PaintOutline(n);
        _status.Text = GlobalPatchHint(_globalConnectKind);
        RedrawCables();
    }

    private void CancelGlobalMain()
    {
        if (_globalConnectFrom is null) return;
        _globalConnectFrom = null;
        _globalConnectPort = null;
        _connecting = false;
        _targets.ClearParamUnderCable();
        var pointer = _globalConnectPointer;
        _globalConnectPointer = null;
        pointer?.Capture(null);
        _status.Text = Loc.T("modular.global_patch_cancelled");
        foreach (var n in _nodes) PaintOutline(n);
        RedrawCables();
    }

    private (GNode Node, GlobalPort Port)? GlobalInputAt(Point screen)
    {
        double radius = 16 / _scale;
        var world = new Point((screen.X - _pan.X) / _scale, (screen.Y - _pan.Y) / _scale);
        (GNode Node, GlobalPort Port)? nearest = null;
        double best = radius * radius;
        foreach (var node in _nodes.AsEnumerable().Reverse().Where(n => n.View.IsVisible && n.Global is not null))
        {
            int index = 0;
            foreach (var port in node.Global!.Ports.Where(p => !p.Output))
            {
                var anchor = node.IndexedAnchor(index++, false);
                double dx = anchor.X - world.X, dy = anchor.Y - world.Y;
                double distance = dx * dx + dy * dy;
                if (distance <= best && (nearest is null || distance < best)) { best = distance; nearest = (node, port); }
            }
        }
        return nearest;
    }

    private void FinishGlobalMain(PointerReleasedEventArgs e)
    {
        var from = _globalConnectFrom;
        var kind = _globalConnectKind;
        var output = _globalConnectPort;
        var target = GlobalInputAt(e.GetPosition(_viewport));
        var onCable = kind == GlobalRouteKind.Cv && target is null ? _targets.CableAt(e.GetPosition(_viewport)) : null;
        CancelGlobalMain();
        if (from is null) return;
        if (onCable is not null && output is not null) { ConnectGlobalDepth(from, output, onCable); return; }
        if (target is not { } hit) { _status.Text = Loc.T("modular.global_patch_cancelled"); return; }
        if (kind == GlobalRouteKind.Cv && output is not null) ConnectGlobalCv(from, output, hit.Node, hit.Port);
        else if (output is not null && hit.Port.Purpose == GlobalRouteKind.Sidechain) ConnectGlobalSidechain(from, output, hit.Node, hit.Port);
        else if (kind == GlobalRouteKind.Midi) ConnectGlobalMidi(from, hit.Node, hit.Port);
        else if (kind == GlobalRouteKind.Send) ConnectGlobalSend(from, hit.Node, hit.Port);
        else ConnectGlobalMain(from, hit.Node, hit.Port);
    }

    internal bool ConnectGlobalSend(GNode from, GNode to, GlobalPort input)
    {
        if (from.Global is not { Missing: false, Address.Kind: GlobalNodeKind.Output } source
            || to.Global is not { Missing: false, Address.Kind: GlobalNodeKind.Input } target
            || input is not { Output: false, Signal: PortKind.Audio, Purpose: GlobalRouteKind.Main, Key: "audio" }
            || _tracks.GetReturnIndex(target.Address.Track) is not (>= 0))
        { _status.Text = Loc.T("modular.global_send_requires_return"); return false; }
        if (!CurrentGlobalTrack(source) || !CurrentGlobalTrack(target) || TrackOf(source.Address.Track) is not { } srcTrack)
        { _status.Text = Loc.T("modular.global_endpoint_changed"); return false; }
        int bus = _tracks.GetReturnIndex(target.Address.Track);
        if (srcTrack.GetSend(bus) != 0) return true;
        if (!srcTrack.SetSendConnections([target.Address.Track], [1]))
        { _status.Text = Loc.T("modular.global_audio_cycle"); return false; }
        Rebuild(); Changed?.Invoke(); return true;
    }

    internal bool DisconnectGlobalSend(GEdge edge)
    {
        if (edge.Global is not { Kind: GlobalRouteKind.Send } route) return false;
        if (!CurrentGlobalTrack(route.From) || !CurrentGlobalTrack(route.To)
            || _tracks.GetReturnIndex(route.To.Address.Track) is not (>= 0)
            || TrackOf(route.From.Address.Track) is not { } srcTrack)
        { _status.Text = Loc.T("modular.global_endpoint_changed"); return false; }
        if (!srcTrack.SetSendConnections([route.To.Address.Track], [0]))
        { _status.Text = Loc.T("modular.global_endpoint_changed"); return false; }
        _selectedEdge = null; Rebuild(); Changed?.Invoke(); return true;
    }

    internal bool ConnectGlobalMain(GNode from, GNode to, GlobalPort input)
    {
        if (from.Global is not { Missing: false, Address.Kind: GlobalNodeKind.Output } source
            || to.Global is not { Missing: false, Address.Kind: GlobalNodeKind.Input } target
            || input is not { Output: false, Signal: PortKind.Audio, Purpose: GlobalRouteKind.Main, Key: "audio" })
        {
            _status.Text = Loc.T("modular.global_fixed_audio_chain");
            return false;
        }
        int sourceId = source.Address.Track, destination = target.Address.Track;
        if (!CurrentGlobalTrack(source) || !CurrentGlobalTrack(target) || TrackOf(sourceId) is not { } srcTrack)
        { _status.Text = Loc.T("modular.global_endpoint_changed"); return false; }
        if (srcTrack.GetMainOutput() == destination) return true;
        var result = srcTrack.SetMainOutput(destination);
        if (result != Nota.Engine.RoutingResult.Ok) { MainRouteError(result); return false; }
        Rebuild(); Changed?.Invoke();
        return true;
    }

    private void MainRouteError(Nota.Engine.RoutingResult result) => _status.Text = result switch
    {
        Nota.Engine.RoutingResult.Cycle => Loc.T("modular.global_audio_cycle"),
        Nota.Engine.RoutingResult.IncompatibleDestination => Loc.T("modular.global_incompatible_input"),
        _ => Loc.T("modular.global_endpoint_changed"),
    };

    internal bool DisconnectGlobalMain(GEdge edge)
    {
        if (edge.Global is not { Kind: GlobalRouteKind.Main } route) return false;
        if (!CurrentGlobalTrack(route.From) || (!route.To.Missing && !CurrentGlobalTrack(route.To)) || TrackOf(route.From.Address.Track) is not { } srcTrack)
        { _status.Text = Loc.T("modular.global_endpoint_changed"); return false; }
        int destination = srcTrack.GetMainOutput();
        if (destination == -2)
        {
            destination = _tracks.Master.Id;
            if (srcTrack.TryGetSnapshot(out var info) && info.GroupId > 0) destination = info.GroupId;
        }
        int expected = route.To.Missing ? route.To.Address.Slot : route.To.Address.Track;
        if (destination != expected) { _status.Text = Loc.T("modular.global_endpoint_changed"); return false; }
        var result = srcTrack.SetMainOutput(-1);
        if (result != Nota.Engine.RoutingResult.Ok) { MainRouteError(result); return false; }
        _selectedEdge = null;
        Rebuild(); Changed?.Invoke();
        return true;
    }

    private void ShowGlobalMainEditor(GEdge edge)
    {
        if (edge.Global is not { Kind: GlobalRouteKind.Main or GlobalRouteKind.Send } route) return;
        _globalRouteInspector?.Hide();
        var flyout = _globalRouteInspector = new Flyout();
        bool send = route.Kind == GlobalRouteKind.Send;
        var disconnect = new Button { Content = send ? Loc.T("modular.global_disconnect_send") : Loc.T("modular.global_disconnect_main") };
        disconnect.Click += (_, _) =>
        {
            if (!ReferenceEquals(_globalRouteInspector, flyout)) return;
            flyout.Hide(); if (send) DisconnectGlobalSend(edge); else DisconnectGlobalMain(edge);
        };
        var content = new StackPanel { Width = 300, Spacing = 8 };
        content.Children.Add(new TextBlock { Text = send ? Loc.T("modular.global_send_route") : Loc.T("modular.global_main_route"), FontWeight = Avalonia.Media.FontWeight.SemiBold });
        content.Children.Add(new TextBlock { Text = route.From.Owner + " → " + route.To.Owner, TextWrapping = Avalonia.Media.TextWrapping.Wrap });
        if (send && TrackOf(route.From.Address.Track) is { } srcTrack)
        {
            var returns = new System.Collections.Generic.List<(int Id, ulong Identity, string Label)>();
            for (int i = 0; i < _tracks.Count; ++i)
                if (_tracks.TryGetSnapshot(i, out var info) && info.Kind == Nota.Engine.TrackKind.Return && _tracks.At(i) is { } retTrack)
                {
                    string name = retTrack.Name;
                    if (name.Length == 0) name = Loc.F("common.track_n", info.Id);
                    returns.Add((info.Id, retTrack.GetRoutingObjectId(-1, -1, 4, -1),
                        Loc.F("modular.global_return_choice", _tracks.GetReturnIndex(info.Id) + 1, name)));
                }
            int selectedReturn = returns.FindIndex(r => r.Id == route.To.Address.Track);
            var destination = new ComboBox { ItemsSource = returns.Select(r => r.Label).ToArray(), SelectedIndex = selectedReturn };
            ToolTip.SetTip(destination, Loc.T("modular.global_reconnect_send"));
            bool selecting = false;
            destination.SelectionChanged += (_, _) =>
            {
                if (!ReferenceEquals(_globalRouteInspector, flyout) || selecting || destination.SelectedIndex < 0 || destination.SelectedIndex == selectedReturn) return;
                var chosen = returns[destination.SelectedIndex];
                if (!CurrentGlobalTrack(route.From) || !CurrentGlobalTrack(route.To)
                    || chosen.Identity != TrackOf(chosen.Id)?.GetRoutingObjectId(-1, -1, 4, -1))
                { flyout.Hide(); _status.Text = Loc.T("modular.global_endpoint_changed"); return; }
                int oldBus = _tracks.GetReturnIndex(route.To.Address.Track), newBus = _tracks.GetReturnIndex(chosen.Id);
                if (oldBus < 0 || newBus < 0 || srcTrack.GetSend(oldBus) == 0)
                { flyout.Hide(); _status.Text = Loc.T("modular.global_endpoint_changed"); return; }
                bool alreadyConnected = srcTrack.GetSend(newBus) != 0;
                float value = srcTrack.GetSend(oldBus);
                if (alreadyConnected || !srcTrack.SetSendConnections([route.To.Address.Track, chosen.Id], [0, value]))
                {
                    selecting = true; destination.SelectedIndex = selectedReturn; selecting = false;
                    _status.Text = alreadyConnected ? Loc.T("modular.global_send_already_connected") : Loc.T("modular.global_audio_cycle");
                    return;
                }
                flyout.Hide(); Rebuild(); Changed?.Invoke();
            };
            content.Children.Add(destination);
            int bus = _tracks.GetReturnIndex(route.To.Address.Track);
            var level = new SliderTrack { Norm = Math.Clamp(srcTrack.GetSend(bus), 0, 1), Height = 28 };
            var valueText = new TextBlock();
            ToolTip.SetTip(level, Loc.T("modular.global_send_level"));
            // A move is one undo step and can record or override the send's lane (specs/166).
            var gesture = new SendGesture(_tracks, _mixer, srcTrack, bus);
            level.GestureBegin += gesture.Begin;
            level.Changed += value =>
            {
                if (!ReferenceEquals(_globalRouteInspector, flyout)) return;
                if (!CurrentGlobalTrack(route.From) || !CurrentGlobalTrack(route.To)) { flyout.Hide(); return; }
                if (!gesture.Set(value)) { flyout.Hide(); return; }
                float actual = gesture.Level;
                if (Math.Abs(actual - value) > 1e-6) { level.Norm = actual; _status.Text = Loc.T("modular.global_audio_cycle"); }
                valueText.Text = Loc.F("modular.global_send_level_value", (int)Math.Round(actual * 100));
            };
            level.GestureEnd += () => { gesture.End(); Changed?.Invoke(); };
            void RefreshLevel()
            {
                if (!CurrentGlobalTrack(route.From) || !CurrentGlobalTrack(route.To)) { flyout.Hide(); return; }
                int currentBus = _tracks.GetReturnIndex(route.To.Address.Track);
                if (currentBus < 0) { flyout.Hide(); return; }
                float value = srcTrack.GetSend(currentBus);
                if (!level.Dragging) level.Norm = value;
                valueText.Text = Loc.F("modular.global_send_level_value", (int)Math.Round(value * 100));
            }
            content.AttachedToVisualTree += (_, _) => { _liveKnobs.Add(RefreshLevel); RefreshLevel(); };
            content.DetachedFromVisualTree += (_, _) => _liveKnobs.Remove(RefreshLevel);
            content.Children.Add(valueText);
            content.Children.Add(level);
        }
        content.Children.Add(disconnect);
        flyout.Content = content;
        flyout.Closed += (_, _) => { if (ReferenceEquals(_globalRouteInspector, flyout)) _globalRouteInspector = null; };
        flyout.ShowAt(edge.To.View);
    }
}
