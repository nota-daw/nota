// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The main window's automation helpers in one place (specs/138): the right-click menu on every
// automatable control, the markers on automated / overridden controls, the dimmed overridden
// lanes and the transport's Re-enable chip. MainWindow only creates it, attaches it to each
// window and ticks it.

using System;
using System.Collections.Generic;
using Avalonia.Controls;
using Nota.Application.Localization;
using Nota.Engine;

namespace Nota.App;

internal sealed class AutomationUi
{
    private readonly AutomationController _automation;
    private readonly Button _chip;
    private readonly Action _requestFit;
    private readonly ArrangementView _timeline;
    private readonly AutomationMarkers _markers;
    private readonly AutomationContextMenu _menu;
    private bool _headersLate;

    public AutomationUi(TrackCollection tracks, AutomationController automation, Mixer mixer, ArrangementView timeline,
        Action showArrangement, Button chip, Action requestFit, Func<MidiTarget, MenuItem?> controllerSubmenu)
    {
        _automation = automation;
        _timeline = timeline;
        _chip = chip;
        _requestFit = requestFit;
        _markers = new AutomationMarkers(tracks, automation, mixer);
        _markers.OverridesChanged += () =>   // dim / undim lanes; the chip says how many
        {
            // The header keys too, but a rebuilt header would end the drag that took the lane over:
            // those wait until the control is let go.
            _headersLate = ValueGrab.AnyHeld;
            timeline.Refresh(rebuildHeaders: !_headersLate);
            ToolTip.SetTip(chip, Loc.F("automation.chip.tip", AutomationMarkers.Overridden.Count));
        };
        timeline.AutoShown.Changed += () => timeline.Refresh();   // a header key showed / hid a lane
        var navigator = new AutomationNavigator(tracks, timeline, showArrangement, () => Sync(now: true));
        _menu = timeline.AutomationMenu = new AutomationContextMenu(tracks, navigator, mixer, controllerSubmenu);
    }

    /// <summary>Listen for right-clicks on automatable controls in <paramref name="root"/> (a
    /// window). Attach before the Controller menu so these items come first.</summary>
    public void Attach(Control root) => _menu.Attach(root);

    /// <summary>See <see cref="AutomationContextMenu.ShowNearby"/>.</summary>
    public Func<Control, AutomationAddress, bool> ShowNearby { set => _menu.ShowNearby = value; }

    /// <summary>See <see cref="AutomationContextMenu.ExtendMenu"/>.</summary>
    public Action<Control, MenuFlyout> ExtendMenu { set => _menu.ExtendMenu = value; }

    /// <summary>The automation items for a control whose view opens a menu of its own.</summary>
    public List<Control> Items(Control bound, MidiTarget target) => _menu.Items(bound, target);

    /// <summary>The Re-enable chip shows while any lane is overridden; markers follow. From the
    /// ~30 Hz tick (the markers themselves recompute a few times a second).</summary>
    public void Sync(bool now = false)
    {
        bool on = _automation.IsOverridden;
        if (_chip.IsVisible != on) { _chip.IsVisible = on; _requestFit(); }
        _markers.Tick(now);
        if (!_headersLate || ValueGrab.AnyHeld) return;
        _headersLate = false;
        _timeline.Refresh();
    }

    /// <summary>The chip: hand every overridden lane back.</summary>
    public void ReenableAll()
    {
        _automation.ReenableAll();
        Sync(now: true);
    }
}
