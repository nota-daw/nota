// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// A Modular Scope node popped out into its own resizable window (specs/047): the same live
// trace and the same controls as the node, the trace filling the window. It closes itself
// when its Scope (or its track) is gone. Settings changed here or on the node follow each
// other through the engine fields; freeze is shared through the Modular view.

using System;
using System.Collections.Generic;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Nota.Engine;
using Nota.Presentation.Devices;

namespace Nota.App;

internal sealed class ScopeWindow : NotaWindow
{
    private readonly ModularView _view;
    private readonly Track _track;
    private readonly ModulatorEndpoint _scope;
    private CardRefresh _live = new();   // the shown content's callbacks; Refill ends them
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(33) };
    private bool _refillQueued;

    public ScopeWindow(ModularView view, Track track, ModulatorEndpoint scope, string title)
    {
        _view = view; _track = track; _scope = scope;
        Title = title;
        Width = 720; Height = 340; MinWidth = 420; MinHeight = 220;
        CanResize = true;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        _timer.Tick += (_, _) => Tick();
        Opened += (_, _) => _timer.Start();
        Closed += (_, _) => { _timer.Stop(); _live.Retire(); };
        Refill();
    }

    private void Refill()
    {
        if (!ScopeIsCurrent) return;
        _live.Retire();
        _live = new CardRefresh();
        var mods = _track.Modulation;
        var viz = new ModularView.ScopeViz(mods, _scope.Id, () => _view.ScopeHeld(_scope));
        _live.Add(viz.Update);
        var controls = _view.ScopeControls(mods, _scope, _live.Add, QueueRefill);
        var side = new Border { Width = 214, Child = controls, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top };
        DockPanel.SetDock(side, Dock.Right);
        var dock = new DockPanel { Margin = new Thickness(12) };
        dock.Children.Add(side);
        dock.Children.Add(new Border { Margin = new Thickness(0, 0, 12, 0), Child = viz });
        SetBody(dock);
    }

    private void QueueRefill()
    {
        if (_refillQueued) return;
        _refillQueued = true;
        Dispatcher.UIThread.Post(() => { _refillQueued = false; Refill(); });
    }

    private void Tick()
    {
        if (!ScopeIsCurrent) { Close(); return; }
        if (!IsVisible || WindowState == WindowState.Minimized) return;
        _live.Tick();
    }

    private bool ScopeIsCurrent => _track.IsAvailable && _track.Modulation.GetEndpoint(_scope.Id) == _scope;

    /// <summary>Show over <paramref name="owner"/> (the window that holds the node; the main
    /// window when that is gone), so it stays in front of it; over the main window, forward
    /// its keys (transport, undo …) as the device window does.</summary>
    public void ShowOver(Window? owner)
    {
        owner ??= (Avalonia.Application.Current?.ApplicationLifetime as Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime)?.MainWindow;
        if (owner is null) { Show(); return; }
        if (owner is MainWindow mw)
        {
            AddHandler(KeyDownEvent, (_, e) => mw.HandleTransportKeyTunnel(e), RoutingStrategies.Tunnel);
            KeyDown += (_, e) => { if (!e.Handled) mw.HandleFloatingKeyDown(e); };
            KeyUp += (_, e) => { if (!e.Handled) mw.HandleKeyUp(e); };
        }
        Show(owner);
    }
}
