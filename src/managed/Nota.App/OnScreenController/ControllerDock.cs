// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using Avalonia.Controls;
using Nota.Application;
using Nota.Presentation.Shell;

namespace Nota.App.OnScreenController;

/// <summary>Where the controller is (specs/151 R10): hidden, a panel under the Detail panel, or a
/// window. The one view moves between the two, so nothing it shows is lost.</summary>
internal sealed class ControllerDock
{
    // The view's smallest height and the seam over it.
    private const double Seam = 1, MinHeight = Presentation.OnScreenController.ControllerLayout.MinHeight + Seam, DefaultHeight = 390;

    private readonly Border _panel;
    private readonly ControllerSession _session;
    private readonly Action _layout;
    private readonly Func<ControllerView, ControllerWindow> _open;
    private readonly Func<bool> _quitting;
    private readonly ISettingsService _settings;

    /// <param name="layout">Lays the main window's panels out again.</param>
    /// <param name="open">Makes the window and shows it.</param>
    /// <param name="quitting">The app is closing its windows; nobody is hiding the controller.</param>
    public ControllerDock(Border panel, ControllerView view, Action layout, Func<ControllerView, ControllerWindow> open, Func<bool> quitting)
    {
        (_panel, View, _session, _settings) = (panel, view, view.Session, view.Session.Settings);
        (_layout, _open, _quitting) = (layout, open, quitting);
        View.CloseRequested += () => Show(false);
        View.FloatRequested += SetFloating;
    }

    public ControllerView View { get; }
    public ControllerWindow? Window { get; private set; }
    public RowDefinition Row { get; } = new(new GridLength(0));
    public bool Shown { get; private set; }
    public bool Docked => Shown && Window is null;

    /// <summary>Shown, hidden or moved, by any way there is.</summary>
    public event Action? PlaceChanged;

    /// <summary>What it asks of the room under the main view.</summary>
    public BottomPanel Asks => Docked ? new(true, _settings.Current.ControllerHeight + Seam, MinHeight, 0) : default;

    public void Toggle() => Show(!Shown);

    public void Show(bool shown)
    {
        if (Shown != shown)
        {
            Shown = shown;
            _session.SetShown(shown);
            Place();
        }
        if (_settings.Current.ControllerShown == shown) return;
        _settings.Current.ControllerShown = shown;
        _settings.Save();
    }

    /// <summary>In its own window or docked. A hidden one opens there the next time.</summary>
    public void SetFloating(bool floating)
    {
        if (_settings.Current.ControllerFloating == floating) return;
        _settings.Current.ControllerFloating = floating;
        _settings.Save();
        Place();
    }

    private void Place()
    {
        bool floating = Shown && _settings.Current.ControllerFloating;
        View.Floating = _settings.Current.ControllerFloating;
        if (!floating && Window is { } open)
        {
            Window = null;
            open.Close();
        }
        if (Shown && !floating) _panel.Child = View;
        else if (floating && Window is null)
        {
            _panel.Child = null;
            _panel.UpdateLayout();   // no layout queued for the view here may outlive the move
            var window = Window = _open(View);
            window.Closed += (_, _) =>
            {
                if (Window != window || _quitting()) return;
                Window = null;
                Show(false);
            };
        }
        _layout();
        PlaceChanged?.Invoke();
    }

    public void SetRow(double height) => Row.Height = new GridLength(Math.Round(height));

    /// <summary>The splitter: a finished drag is remembered, a double-click goes back to the default.</summary>
    public void Resize(double height, bool finished)
    {
        _settings.Current.ControllerHeight = Math.Round(height - Seam);
        if (finished) _settings.Save();
        _layout();
    }

    public void ResetHeight() => Resize(DefaultHeight + Seam, finished: true);
}
