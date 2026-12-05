// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The detached Devices/Clip window (multi-window mode). Unlike the docked panel — which
// tabs between the clip editor and the device chain — this window places the clip editor
// above the optional device chain. The two hosts receive the same control instances the main
// window uses (reparented, not rebuilt), so state and live updates carry over. On close
// it detaches them and asks the owner to re-dock.

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Nota.Application;
using Nota.Application.Localization;

namespace Nota.App;

internal sealed class DetailWindow : NotaWindow
{
    public ContentControl ClipHost { get; }    // top — piano roll / clip editor
    public ContentControl ChainHost { get; }   // bottom — device chain
    public event Action? DockRequested;

    private readonly MainWindow _owner;
    private readonly ISettingsService _settings;

    public DetailWindow(MainWindow owner, ISettingsService settings)
    {
        _owner = owner;
        _settings = settings;
        MainWindow.ReleaseTextFocusOnOutsidePress(this);

        // Route transport keys (Space/Return) in the tunnel phase so a focused control here
        // can't steal them, exactly like the main window does.
        AddHandler(KeyDownEvent, (_, e) => _owner.HandleTransportKeyTunnel(e), RoutingStrategies.Tunnel);

        Title = Loc.T("detail.devices_clip");
        Width = 900;
        Height = 760;
        MinWidth = 520;
        MinHeight = 400;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = NotaPalette.SurfaceDeep;   // the device panel sits on the deep tone

        ClipHost = new ContentControl { HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch };
        ChainHost = new ContentControl { HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch };
        ClipHost.PropertyChanged += (_, e) =>
        {
            if (e.Property != ContentControl.ContentProperty) return;
            if (e.OldValue is ClipEditorView oldEditor) oldEditor.SetDetachedDevicesState(null);
            if (ClipHost.Content is ClipEditorView editor) editor.SetDetachedDevicesState(ChainHost.IsVisible);
        };
        Opened += (_, _) =>
        {
            _settings.Changed += SyncDevicesVisibility;
            SyncDevicesVisibility();
        };
        Closed += (_, _) => _settings.Changed -= SyncDevicesVisibility;
        SyncDevicesVisibility();

        // Piano roll fills the top; the device chain has its own fixed height, so the
        // bottom row just sizes to it (Auto) — no splitter needed.
        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition(GridLength.Star));   // clip (top)
        grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));   // device chain (bottom)

        Grid.SetRow(ClipHost, 0);
        Grid.SetRow(ChainHost, 1);
        grid.Children.Add(ClipHost);
        grid.Children.Add(ChainHost);
        SetBody(grid);
    }

    internal void SetDevicesVisible(bool visible)
    {
        if (_settings.Current.DetachedDetailShowDevices == visible) return;
        _settings.Current.DetachedDetailShowDevices = visible;
        _settings.Save();
    }

    private void SyncDevicesVisibility()
    {
        bool visible = _settings.Current.DetachedDetailShowDevices;
        ChainHost.IsVisible = visible;
        if (ClipHost.Content is ClipEditorView editor) editor.SetDetachedDevicesState(visible);
    }

    // Unhandled keys bubble up to here; forward them to the main window so its shortcuts
    // (undo/redo, R/M/A, clip copy-paste, note keys…) work while this window has focus.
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
        // Detach the hosted controls before they go back to the main window (a control
        // can have only one parent), then run this window's pending layout so no entry
        // queued for them here outlives the move (see MainWindow.SetHost).
        ClipHost.Content = null;
        ChainHost.Content = null;
        UpdateLayout();
        DockRequested?.Invoke();
    }
}
