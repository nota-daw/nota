// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
// Modular's dock/window transition moves one view; routing, selection and layout stay in it.

using System;
using Avalonia;
using Avalonia.Controls;
using Microsoft.Extensions.DependencyInjection;
using Nota.Application;

namespace Nota.App;

public partial class MainWindow
{
    private ModularWindow? _modularWindow;

    // The track's timeline under the graph (specs/164): the Arrangement's lanes, hosted by Modular.
    private void WireModularTimeline()
    {
        var settings = App.Services.GetRequiredService<ISettingsService>();
        var (view, timeline) = (_modular!, Timeline.CreateModularTimeline());
        view.AttachTimeline(timeline, settings.Current.ModularTimelineShown, settings.Current.ModularTimelineHeight, (shown, height) =>
        {
            (settings.Current.ModularTimelineShown, settings.Current.ModularTimelineHeight) = (shown, height);
            settings.Save();
        });
        if (_automationUi is not { } ui) return;
        ui.ShowNearby = view.ShowAutomation;
        ui.ExtendMenu = view.AddModulateItems;
        view.AutomationItems = ui.Items;
    }

    private void ToggleModularWindow()
    {
        if (_modular is null) return;
        if (_modularWindow is { } open) { open.Close(); return; }
        var view = _modular;
        var settings = App.Services.GetRequiredService<ISettingsService>();
        var win = new ModularWindow(this)
        {
            Width = double.IsFinite(settings.Current.ModularWindowWidth) ? Math.Clamp(settings.Current.ModularWindowWidth, 600, 3000) : 1200,
            Height = double.IsFinite(settings.Current.ModularWindowHeight) ? Math.Clamp(settings.Current.ModularWindowHeight, 360, 2000) : 800,
        };
        win.EnableMidiLearn(_learn);
        _automationUi?.Attach(win); _controllerMenu?.Attach(win);
        if (NewControllerOverlay() is { } overlay) win.AddBodyOverlay(overlay);
        _modularWindow = win;
        MainContent.Children.Remove(view);
        UpdateLayout();
        SetHost(win.Host, view);
        view.SetFloating(true);
        view.Margin = new Thickness(0);
        SetView(MainView.Arrangement);
        win.WindowClosed += () =>
        {
            if (win.WindowState == WindowState.Normal)
            {
                settings.Current.ModularWindowWidth = win.Width / NotaUiScale.Factor;
                settings.Current.ModularWindowHeight = win.Height / NotaUiScale.Factor;
                settings.Current.ModularWindowX = win.Position.X;
                settings.Current.ModularWindowY = win.Position.Y;
                settings.Save();
            }
            _modularWindow = null;
            if (_shuttingDown || _quitRequested) return;
            FlushOtherWindows(this);
            MainContent.Children.Add(view);
            view.SetFloating(false);
            SetView(MainView.Modular);
        };
        win.Opened += (_, _) =>
        {
            if (settings.Current.ModularWindowX is not int x || settings.Current.ModularWindowY is not int y) return;
            var screen = win.Screens.ScreenFromPoint(new PixelPoint(x, y)) ?? win.Screens.Primary;
            if (screen is null) return;
            var area = screen.WorkingArea;
            win.Position = new PixelPoint(Math.Clamp(x, area.X, Math.Max(area.X, area.Right - (int)(win.Width * screen.Scaling))),
                Math.Clamp(y, area.Y, Math.Max(area.Y, area.Bottom - (int)(win.Height * screen.Scaling))));
        };
        win.Show(this);
        view.Focus();
    }
}
