// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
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

    private bool CurrentGlobalTrack(GlobalNode node) => node.ObjectId != 0
        && _engine.RoutingObjectId(node.Address.Track, -1, -1, 4, -1) == node.ObjectId;

    private bool CanStartGlobalMain(GNode node, int output)
        => node.Global is { Missing: false, Address.Kind: GlobalNodeKind.Output } g
            && g.Address.Track != _engine.MasterTrackId
            && g.Ports.Where(p => p.Output).ElementAtOrDefault(output) is { Signal: PortKind.Audio, Purpose: GlobalRouteKind.Main, Key: "audio" };

    private bool IsGlobalMainTarget(GNode node) => _globalConnectFrom?.Global is { } source
        && node.Global is { Missing: false, Address.Kind: GlobalNodeKind.Input } target
        && target.Address.Track != source.Address.Track
        && target.Ports.Any(p => !p.Output && p.Signal == PortKind.Audio && p.Purpose == GlobalRouteKind.Main);

    private void BeginGlobalMain(GNode node, int output, PointerPressedEventArgs e)
    {
        if (!CanStartGlobalMain(node, output) || !e.GetCurrentPoint(_viewport).Properties.IsLeftButtonPressed) return;
        Focus();
        _selectedEdge = _hoverEdge = null;
        _globalRouteInspector?.Hide();
        _globalConnectFrom = node;
        _globalConnectPointer = e.Pointer;
        _connecting = true;
        _connectStartWorld = node.IndexedAnchor(output, true);
        _connectCursor = e.GetPosition(_viewport);
        e.Pointer.Capture(_viewport);
        foreach (var n in _nodes) PaintOutline(n);
        _status.Text = Loc.T("modular.global_patch_main_hint");
        _edges.InvalidateVisual();
    }

    private void CancelGlobalMain()
    {
        if (_globalConnectFrom is null) return;
        _globalConnectFrom = null;
        _connecting = false;
        var pointer = _globalConnectPointer;
        _globalConnectPointer = null;
        pointer?.Capture(null);
        _status.Text = Loc.T("modular.global_patch_cancelled");
        foreach (var n in _nodes) PaintOutline(n);
        _edges.InvalidateVisual();
    }

    private (GNode Node, GlobalPort Port)? GlobalInputAt(Point screen)
    {
        double radius = 16 / _scale;
        var world = new Point((screen.X - _pan.X) / _scale, (screen.Y - _pan.Y) / _scale);
        foreach (var node in _nodes.AsEnumerable().Reverse().Where(n => n.View.IsVisible && n.Global is not null))
        {
            int index = 0;
            foreach (var port in node.Global!.Ports.Where(p => !p.Output))
            {
                var anchor = node.IndexedAnchor(index++, false);
                double dx = anchor.X - world.X, dy = anchor.Y - world.Y;
                if (dx * dx + dy * dy <= radius * radius) return (node, port);
            }
        }
        return null;
    }

    private void FinishGlobalMain(PointerReleasedEventArgs e)
    {
        var from = _globalConnectFrom;
        var target = GlobalInputAt(e.GetPosition(_viewport));
        CancelGlobalMain();
        if (from is null) return;
        if (target is not { } hit) { _status.Text = Loc.T("modular.global_patch_cancelled"); return; }
        ConnectGlobalMain(from, hit.Node, hit.Port);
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
        if (!CurrentGlobalTrack(source) || !CurrentGlobalTrack(target))
        { _status.Text = Loc.T("modular.global_endpoint_changed"); return false; }
        if (_engine.GetTrackMainOutput(sourceId) == destination) return true;
        var result = _engine.SetTrackMainOutput(sourceId, destination);
        if (result != MainOutputResult.Ok) { MainRouteError(result); return false; }
        Rebuild(); Changed?.Invoke();
        return true;
    }

    private void MainRouteError(MainOutputResult result) => _status.Text = result switch
    {
        MainOutputResult.Cycle => Loc.T("modular.global_audio_cycle"),
        MainOutputResult.IncompatibleDestination => Loc.T("modular.global_incompatible_input"),
        _ => Loc.T("modular.global_endpoint_changed"),
    };

    internal bool DisconnectGlobalMain(GEdge edge)
    {
        if (edge.Global is not { Kind: GlobalRouteKind.Main } route) return false;
        if (!CurrentGlobalTrack(route.From) || (!route.To.Missing && !CurrentGlobalTrack(route.To)))
        { _status.Text = Loc.T("modular.global_endpoint_changed"); return false; }
        int source = route.From.Address.Track;
        int destination = _engine.GetTrackMainOutput(source);
        if (destination == -2)
        {
            destination = _engine.MasterTrackId;
            for (int i = 0; i < _engine.TrackCount; ++i)
                if (_engine.TryGetTrackInfo(i, out var info) && info.Id == source)
                { if (info.GroupId > 0) destination = info.GroupId; break; }
        }
        int expected = route.To.Missing ? route.To.Address.Slot : route.To.Address.Track;
        if (destination != expected) { _status.Text = Loc.T("modular.global_endpoint_changed"); return false; }
        var result = _engine.SetTrackMainOutput(source, -1);
        if (result != MainOutputResult.Ok) { MainRouteError(result); return false; }
        _selectedEdge = null;
        Rebuild(); Changed?.Invoke();
        return true;
    }

    private void ShowGlobalMainEditor(GEdge edge)
    {
        if (edge.Global is not { Kind: GlobalRouteKind.Main } route) return;
        _globalRouteInspector?.Hide();
        var flyout = _globalRouteInspector = new Flyout();
        var disconnect = new Button { Content = Loc.T("modular.global_disconnect_main") };
        disconnect.Click += (_, _) => { flyout.Hide(); DisconnectGlobalMain(edge); };
        flyout.Content = new StackPanel { Width = 300, Spacing = 8, Children =
        {
            new TextBlock { Text = Loc.T("modular.global_main_route"), FontWeight = Avalonia.Media.FontWeight.SemiBold },
            new TextBlock { Text = route.From.Owner + " → " + route.To.Owner, TextWrapping = Avalonia.Media.TextWrapping.Wrap },
            disconnect,
        } };
        flyout.Closed += (_, _) => { if (ReferenceEquals(_globalRouteInspector, flyout)) _globalRouteInspector = null; };
        flyout.ShowAt(edge.To.View);
    }
}
