// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Nota.Application;
using Nota.Application.Localization;
using Nota.Presentation.OnScreenController;

namespace Nota.App.OnScreenController;

/// <summary>The on-screen controller in its own window (specs/151 US3), where it was left the last
/// time. It hosts the one view there is, and hands every key on to the main window.</summary>
internal sealed class ControllerWindow : NotaWindow
{
    private const double GrabWidth = 80;   // this much of the title bar on a screen is enough to move it

    private readonly MainWindow _owner;
    private readonly ISettingsService _settings;

    public ControllerWindow(MainWindow owner, ISettingsService settings, ControllerView view)
    {
        (_owner, _settings) = (owner, settings);
        MainWindow.ReleaseTextFocusOnOutsidePress(this);
        AddHandler(KeyDownEvent, (_, e) => _owner.HandleTransportKeyTunnel(e), RoutingStrategies.Tunnel);

        var s = settings.Current;
        Title = Loc.T("controller.title");
        Width = s.ControllerWindowWidth;
        Height = s.ControllerWindowHeight + TitleBar;
        MinWidth = ControllerLayout.MinWidth;
        MinHeight = ControllerLayout.MinHeight + TitleBar;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        if (s is { ControllerWindowX: { } x, ControllerWindowY: { } y } && OnAScreen(new PixelPoint(x, y)))
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Position = new PixelPoint(x, y);
        }
        SetBody(view);
    }

    private static double TitleBar => NativeFrame ? 0 : 32;

    // The monitor it was on may be gone.
    private bool OnAScreen(PixelPoint at) => _owner.Screens.All.Any(screen =>
    {
        var bar = new PixelRect(at, PixelSize.FromSize(new Size(Width, 32), screen.Scaling * NotaUiScale.Factor));
        var seen = screen.WorkingArea.Intersect(bar);
        return seen.Width >= GrabWidth && seen.Height >= bar.Height / 2;
    });

    protected override void OnKeyDown(KeyEventArgs e)
    {
        _owner.HandleFloatingKeyDown(e);
        if (!e.Handled) base.OnKeyDown(e);
    }

    protected override void OnKeyUp(KeyEventArgs e)
    {
        _owner.HandleKeyUp(e);
        if (!e.Handled) base.OnKeyUp(e);
    }

    protected override void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (e.Cancel) return;
        if (WindowState == WindowState.Normal)
        {
            var s = _settings.Current;
            s.ControllerWindowWidth = Math.Round(ClientSize.Width / NotaUiScale.Factor);
            s.ControllerWindowHeight = Math.Round(ClientSize.Height / NotaUiScale.Factor - TitleBar);
            (s.ControllerWindowX, s.ControllerWindowY) = (Position.X, Position.Y);
            _settings.Save();
        }
        // The view has one parent, and its queued layout must not outlive the move.
        SetBody(new Panel());
        UpdateLayout();
    }
}
