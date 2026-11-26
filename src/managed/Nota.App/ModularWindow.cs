// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
// Rehosts the main Modular instance. Detach and flush layout before handing it back.

using System;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Nota.Application.Localization;

namespace Nota.App;

internal sealed class ModularWindow : NotaWindow
{
    public ContentControl Host { get; } = new()
    {
        HorizontalAlignment = HorizontalAlignment.Stretch,
        VerticalAlignment = VerticalAlignment.Stretch,
    };
    public event Action? WindowClosed;
    private readonly MainWindow? _owner;

    public ModularWindow(MainWindow? owner = null)
    {
        _owner = owner;
        Title = Loc.T("common.modular");
        Width = 1200; Height = 800; MinWidth = 600; MinHeight = 360;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        SetBody(Host);
        MainWindow.ReleaseTextFocusOnOutsidePress(this);
        AddHandler(KeyDownEvent, (_, e) => _owner?.HandleTransportKeyTunnel(e), RoutingStrategies.Tunnel);
    }
    protected override void OnKeyDown(KeyEventArgs e)
    {
        _owner?.HandleFloatingKeyDown(e);
        if (!e.Handled) base.OnKeyDown(e);
    }
    protected override void OnKeyUp(KeyEventArgs e)
    {
        _owner?.HandleKeyUp(e);
        if (!e.Handled) base.OnKeyUp(e);
    }
    protected override void OnClosing(WindowClosingEventArgs e)
    {
        base.OnClosing(e);
        if (e.Cancel) return;
        Host.Content = null;
        UpdateLayout();
        WindowClosed?.Invoke();
    }
}
