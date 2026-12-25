// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using Avalonia.Controls;
using Nota.Application;
using Nota.Presentation.Shell;

namespace Nota.App.OnScreenController;

/// <summary>The controller as a panel under the Detail panel (specs/151 R10): shown or hidden, its
/// row and its height. The main window lays the rows out and fits them together.</summary>
internal sealed class ControllerDock
{
    // The view's smallest height and the seam over it.
    private const double Seam = 1, MinHeight = Presentation.OnScreenController.ControllerLayout.MinHeight + Seam, DefaultHeight = 390;

    private readonly ControllerSession _session;
    private readonly Action _layout;
    private readonly ISettingsService _settings;

    public ControllerDock(Border panel, ControllerSession session, Action layout)
    {
        (_session, _settings, _layout) = (session, session.Settings, layout);
        View = new ControllerView(session);
        View.CloseRequested += () => Show(false);
        panel.Child = View;
    }

    public ControllerView View { get; }
    public RowDefinition Row { get; } = new(new GridLength(0));
    public bool Shown { get; private set; }

    /// <summary>Shown or hidden, by any way there is.</summary>
    public event Action? ShownChanged;

    /// <summary>What it asks of the room under the main view.</summary>
    public BottomPanel Asks => Shown ? new(true, _settings.Current.ControllerHeight + Seam, MinHeight, 0) : default;

    public void Toggle() => Show(!Shown);

    public void Show(bool shown, bool remember = true)
    {
        if (Shown != shown)
        {
            Shown = shown;
            _session.SetShown(shown);
            _layout();
            ShownChanged?.Invoke();
        }
        if (!remember || _settings.Current.ControllerShown == shown) return;
        _settings.Current.ControllerShown = shown;
        _settings.Save();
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
