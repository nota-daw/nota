// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Nota.Application.Localization;
using Nota.Presentation.OnScreenController;

namespace Nota.App.OnScreenController;

/// <summary>The controller's top row (specs/151): its tabs, what the surface has no room for (the
/// track, stop, play and record), Follow, and where the controller lives.</summary>
internal sealed class ControllerHeader : Grid
{
    private const double NameFrom = 860, WideTrackFrom = 480;   // narrower, there is no room for the title

    private readonly ControllerSession _session;
    private readonly Control _name;
    private readonly Stepper _track;
    private readonly TransportTrio _trio;
    private readonly StackPanel _transport;
    private readonly ControllerKey _follow, _dock, _float, _close;
    private readonly Panel _tabHost = new() { VerticalAlignment = VerticalAlignment.Center };

    public ControllerHeader(ControllerSession session, ControllerTransport transport, Action close, Action<bool> floating)
    {
        _session = session;
        Height = ControllerLayout.HeaderHeight;
        Margin = new Thickness(12, 0, 6, 0);
        ColumnSpacing = 6;
        ColumnDefinitions = new("Auto,Auto,*,Auto,Auto,Auto,Auto,Auto,Auto");
        _name = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 7, VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new Glyph { Kind = GlyphKind.Keyboard, Size = 16, Foreground = NotaPalette.TextSecondary },
                new TextBlock { Text = Loc.T("controller.title"), Classes = { "Title" }, VerticalAlignment = VerticalAlignment.Center },
            },
        };
        _track = FocusSteppers.Track(session, groove: false);
        _trio = new(transport, flat: true);
        _transport = new StackPanel { Orientation = Orientation.Horizontal };
        _transport.Children.AddRange(_trio.All);
        _follow = Icon(GlyphKind.Follow, 16, Loc.T("controller.follow"), Loc.T("controller.follow_tip"), () => session.SetFollow(!session.Focus.Follow));
        _float = Icon(GlyphKind.PopOut, 16, Loc.T("controller.open_in_window"), null, () => floating(true));
        _dock = Icon(GlyphKind.DockIn, 16, Loc.T("controller.dock"), null, () => floating(false));
        _close = Icon(GlyphKind.Close, 13, Loc.T("controller.hide"), null, close);
        Control[] all = [_name, _tabHost, _track, _transport, _follow, _float, _dock, _close];
        int[] columns = [0, 1, 3, 4, 5, 6, 7, 8];
        for (int i = 0; i < all.Length; i++) { SetColumn(all[i], columns[i]); Children.Add(all[i]); }

        static ControllerKey Icon(GlyphKind kind, double size, string name, string? tip, Action click)
        {
            var key = new ControllerKey(new Glyph { Kind = kind, Size = size }, name, click, flat: true) { VerticalAlignment = VerticalAlignment.Center };
            ToolTip.SetTip(key, tip ?? name);
            return key;
        }
    }

    /// <summary>In its own window the OS has the close button.</summary>
    public bool Floating
    {
        set
        {
            _dock.IsVisible = value;
            _float.IsVisible = _close.IsVisible = !value;
        }
    }

    public void Fit(ControllerLayout plan, TabStrip tabs)
    {
        Width = plan.Width - Margin.Left - Margin.Right;
        _name.IsVisible = plan.Width >= NameFrom;
        _track.IsVisible = plan.TrackInHeader;
        _track.Width = plan.Width < WideTrackFrom ? 118 : 160;
        _transport.IsVisible = plan.TransportInHeader;
        bool here = plan.Tabs.Count > 0 && !plan.TabRow;
        if (here && tabs.Parent != _tabHost) tabs.MoveTo(_tabHost);
        _tabHost.IsVisible = here;
    }

    public void Sync()
    {
        FocusSteppers.ShowTrack(_track, _session);
        _follow.Light = _session.Focus.Follow ? KeyLight.On : KeyLight.Off;
    }

    public void Tick() => _trio.Sync();
}

/// <summary>The tabs of the parts that did not fit: in the header, or in a row of their own that
/// they fill.</summary>
internal sealed class TabStrip : Border
{
    private readonly Action<ControllerTab> _pick;
    private readonly Grid _row = new();
    private readonly List<(ControllerTab Tab, ToggleButton Button)> _tabs = [];

    public TabStrip(Action<ControllerTab> pick)
    {
        _pick = pick;
        Classes.Add("segmented");
        VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetName(this, Loc.T("controller.parts"));
        Child = _row;
    }

    public void MoveTo(Panel host)
    {
        (Parent as Panel)?.Children.Remove(this);
        host.Children.Add(this);
    }

    public void Show(ControllerLayout plan)
    {
        var length = plan.TabRow ? GridLength.Star : GridLength.Auto;
        if (!_tabs.Select(t => t.Tab).SequenceEqual(plan.Tabs))
        {
            _tabs.Clear();
            _row.Children.Clear();
            _row.ColumnDefinitions.Clear();
            foreach (var tab in plan.Tabs)
            {
                var button = new ToggleButton { Classes = { "seg" }, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center };
                button.Click += (_, _) => { button.IsChecked = true; _pick(tab); };
                Grid.SetColumn(button, _tabs.Count);
                _row.ColumnDefinitions.Add(new ColumnDefinition());
                _row.Children.Add(button);
                _tabs.Add((tab, button));
            }
        }
        for (int i = 0; i < _tabs.Count; i++)
        {
            var (tab, button) = _tabs[i];
            string text = Label(tab == ControllerTab.Main ? plan.MainTab : tab);
            _row.ColumnDefinitions[i].Width = length;
            button.Padding = new Thickness(plan.TabRow ? 4 : 8, 0);
            button.Content = text;
            button.IsChecked = tab == plan.ActiveTab;
            AutomationProperties.SetName(button, text);
            ToolTip.SetTip(button, text);
        }
    }

    internal IReadOnlyList<ControllerTab> Tabs => [.. _tabs.Select(t => t.Tab)];
    internal ToggleButton Button(ControllerTab tab) => _tabs.First(t => t.Tab == tab).Button;

    private static string Label(ControllerTab tab) => tab switch
    {
        ControllerTab.Main => Loc.T("controller.device"),
        ControllerTab.Keys => Loc.T("controller.mode_keys"),
        ControllerTab.Transport => Loc.T("common.transport"),
        ControllerTab.Display => Loc.T("controller.tab_display"),
        ControllerTab.Knobs => Loc.T("controller.tab_knobs"),
        ControllerTab.Perform => Loc.T("controller.tab_perform"),
        _ => Loc.T("controller.tab_pads"),
    };
}
