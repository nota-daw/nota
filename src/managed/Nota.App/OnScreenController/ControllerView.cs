// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Nota.Presentation.OnScreenController;

namespace Nota.App.OnScreenController;

/// <summary>The on-screen controller (specs/151): its header over the parts that
/// <see cref="ControllerLayout"/> places. One instance, wherever it is shown.</summary>
internal sealed class ControllerView : Canvas
{
    private const int SlowTicks = 8;   // names, pages and tracks change by hand: about four times a second is enough
    private const double BodyInset = 6;

    private readonly ControllerSession _session;
    private readonly ControllerHeader _header;
    private readonly TabStrip _tabs;
    private readonly Panel _tabRow = new();
    private readonly Border _body;
    private readonly DisplaySection _display;
    private readonly KnobSection _knobs;
    private readonly TransportSection _transport;
    private readonly PerformSection _perform;
    private readonly PadSurface _pads;
    private readonly Border _wheels;
    private readonly KeyboardStrip _strip;
    private readonly KeyboardSurface _surface;
    private readonly Dictionary<ControllerPart, Border> _parts;
    private ControllerLayout? _plan;
    private int _tick;

    public ControllerView(ControllerSession session, ControllerTransport transport)
    {
        _session = session;
        Background = NotaPalette.SurfaceDeep;
        ClipToBounds = true;

        _header = new(session, transport, () => CloseRequested?.Invoke(), floating => FloatRequested?.Invoke(floating));
        _tabs = new(PickTab);
        _body = new Border { Background = NotaPalette.SurfaceCard, CornerRadius = NotaRadius.Card };
        _body.BindResource(Border.BoxShadowProperty, "Shadow.Card");

        _surface = new KeyboardSurface(session);
        _strip = new KeyboardStrip(session, () => Sync(all: true));
        DockPanel.SetDock(_strip, Dock.Top);
        _display = new(session, transport);
        _knobs = new(session) { Padding = Inset };
        _transport = new(transport) { Padding = Inset };
        _perform = new(session, () => Sync(all: true)) { Padding = Inset };
        _pads = new(session);
        _wheels = new Border { Padding = Inset, Child = new WheelPair(session.Expression, spacing: 4) };
        _parts = new()
        {
            [ControllerPart.Transport] = _transport,
            [ControllerPart.Display] = _display,
            [ControllerPart.Knobs] = _knobs,
            [ControllerPart.Perform] = _perform,
            [ControllerPart.Pads] = new Border { Padding = Inset, Child = _pads },
            [ControllerPart.Keys] = new Border { Padding = Inset, Child = new DockPanel { VerticalSpacing = 5, Children = { _strip, _surface } } },
        };
        Children.AddRange([_body, _header, _tabRow]);
        foreach (var part in _parts.Values.Append(_wheels))
        {
            part.Background = NotaPalette.DeviceSection;
            part.CornerRadius = NotaRadius.Group;
            part.BindResource(Border.BoxShadowProperty, "Shadow.Section");
            Children.Add(part);
        }
        SizeChanged += (_, _) =>
        {
            session.Expression.SetBend(0);   // the wheel may go to a tab from under the hand that holds it
            Arrange();
        };
        Floating = false;
    }

    private static Thickness Inset => new(6, 5, 6, 6);

    public ControllerSession Session => _session;
    internal ControllerLayout? Plan => _plan;
    internal LedDisplay Led => _display.Led;
    internal KnobSection Knobs => _knobs;
    internal TabStrip Tabs => _tabs;
    internal PadSurface Pads => _pads;
    internal Border Part(ControllerPart part) => _parts[part];

    public bool Floating { set => _header.Floating = value; }

    /// <summary>The header's close button.</summary>
    public event Action? CloseRequested;

    /// <summary>The header's window (true) or dock (false) button.</summary>
    public event Action<bool>? FloatRequested;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _session.Changed += SyncAll;
        Arrange();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _session.Changed -= SyncAll;
        base.OnDetachedFromVisualTree(e);
    }

    /// <summary>The app's UI tick, about 30 times a second. Free while the controller cannot be seen.</summary>
    public void Tick()
    {
        if (!IsEffectivelyVisible || TopLevel.GetTopLevel(this) is not { } top || top is Window { WindowState: WindowState.Minimized }) return;
        _session.Expression.Hold();
        bool all = ++_tick % SlowTicks == 0;
        if (all) _session.Refresh();
        else _session.ReadDevice();
        Sync(all);
    }

    private void PickTab(ControllerTab tab)
    {
        _session.ReleaseAll();
        _session.Settings.Current.ControllerTab = tab.ToString();
        _session.Settings.Save();
        Arrange();
    }

    private void Arrange()
    {
        if (Bounds.Width <= 0 || Bounds.Height <= 0) return;
        ControllerTab? picked = Enum.TryParse<ControllerTab>(_session.Settings.Current.ControllerTab, out var tab) ? tab : null;
        var plan = _plan = ControllerLayout.Plan(Bounds.Width, Bounds.Height, picked, _session.Device is not null);
        _header.Fit(plan, _tabs);
        _tabs.Show(plan);
        _tabRow.IsVisible = plan.TabRow;
        if (plan.TabRow)
        {
            if (_tabs.Parent != _tabRow) _tabs.MoveTo(_tabRow);
            Place(_tabRow, new(8, ControllerLayout.HeaderHeight, plan.Width - 16, ControllerLayout.TabRowHeight - 4));
        }
        double top = ControllerLayout.HeaderHeight + (plan.TabRow ? ControllerLayout.TabRowHeight : 0);
        Place(_body, new(BodyInset, top, plan.Width - 2 * BodyInset, plan.Height - top - BodyInset));

        foreach (var (part, section) in _parts)
        {
            section.IsVisible = plan.Shows(part);
            if (section.IsVisible) Place(section, plan.Parts[part]);
        }
        _wheels.IsVisible = plan.Wheels is not null;
        if (plan.Wheels is { } wheels) Place(_wheels, wheels);
        _strip.Fit(plan.Strip);
        if (plan.Display is { } display) _display.Fit(plan.Parts[ControllerPart.Display], display);
        if (plan.Parts.TryGetValue(ControllerPart.Knobs, out var knobs)) _knobs.Fit(knobs.Width, knobs.Height, plan.Shows(ControllerPart.Display));
        if (plan.Parts.TryGetValue(ControllerPart.Transport, out var transport)) _transport.Fit(transport.Width, transport.Height);
        Sync(all: true);
    }

    private static void Place(Control c, LayoutRect r)
    {
        SetLeft(c, r.X);
        SetTop(c, r.Y);
        (c.Width, c.Height) = (Math.Max(0, r.Width), Math.Max(0, r.Height));
    }

    private void SyncAll()
    {
        // A track without devices has no pages to step, which changes what stands by the glass.
        if (_plan is { Display: not null } && _hadDevice != _session.Device is not null) Arrange();
        else Sync(all: true);
    }

    private bool _hadDevice;

    private void Sync(bool all)
    {
        if (_plan is not { } plan) return;
        if (plan.Shows(ControllerPart.Display)) _display.Sync(all);
        if (plan.Shows(ControllerPart.Knobs)) _knobs.Sync(all);
        if (plan.Shows(ControllerPart.Transport)) _transport.Sync();
        _header.Tick();
        if (!all) return;
        _hadDevice = _session.Device is not null;
        _header.Sync();
        _strip.Sync();
        _perform.Sync();
        if (plan.Shows(ControllerPart.Pads)) _pads.Sync();
        _surface.InvalidateVisual();
    }
}
