// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.Linq;
using Avalonia.Controls;
using Nota.Presentation.OnScreenController;

namespace Nota.App.OnScreenController;

/// <summary>The device display with the buttons that take the room it leaves (specs/151, FR-024):
/// <see cref="DisplayPlan"/> says which and where, so nothing in the section is ever empty.</summary>
internal sealed class DisplaySection : Border
{
    private const double Gap = 5;

    private readonly ControllerSession _session;
    private readonly Stepper _track, _device;
    private readonly PageBar _pages;
    private readonly TransportTrio _trio;
    private readonly ControllerTransport _transport;
    private readonly ControllerKey _loop, _metronome;
    private readonly Canvas _canvas = new();

    public DisplaySection(ControllerSession session, ControllerTransport transport)
    {
        (_session, _transport) = (session, transport);
        _track = FocusSteppers.Track(session, groove: true);
        _device = FocusSteppers.Device(session);
        _pages = new(session);
        _trio = new(transport, flat: false);
        _loop = transport.Loop();
        _metronome = transport.Metronome();
        _canvas.Children.AddRange([Led, _track, _device, _pages, .. _trio.All, _loop, _metronome]);
        Child = _canvas;
    }

    public LedDisplay Led { get; } = new();

    public void Fit(LayoutRect section, DisplayPlan plan)
    {
        foreach (var child in _canvas.Children) child.IsVisible = false;
        Put(Led, plan.Glass);
        Control[] steppers = [_track, _device], pages = plan.Pages ? [_pages] : [];
        bool besideKeys = plan.Side is DisplaySide.Transport or DisplaySide.LoopAndMetronome;
        if (plan.AboveRows == 1) Row(plan.Above, steppers);
        else if (plan.AboveRows == 2 && besideKeys)
        {
            double half = (plan.Above.Height - Gap) / 2;
            Row(plan.Above with { Height = half }, steppers);
            Row(plan.Above with { Y = plan.Above.Y + half + Gap, Height = half }, pages);
        }
        else if (plan.AboveRows > 1) Column(plan.Above, [.. steppers, .. pages]);
        if (plan.Side == DisplaySide.Steppers) Column(plan.Beside, [.. steppers, .. pages]);
        else if (plan.Side == DisplaySide.Transport) Column(plan.Beside, _trio.All);
        else if (plan.Side == DisplaySide.LoopAndMetronome) Column(plan.Beside, [_loop, _metronome]);
        Sync(all: true);

        void Put(Control c, LayoutRect r)
        {
            c.IsVisible = true;
            Canvas.SetLeft(c, r.X - section.X);
            Canvas.SetTop(c, r.Y - section.Y);
            (c.Width, c.Height) = (Math.Max(0, r.Width), Math.Max(0, r.Height));
        }
        void Row(LayoutRect r, Control[] controls)
        {
            double w = (r.Width - Gap * (controls.Length - 1)) / controls.Length;
            for (int i = 0; i < controls.Length; i++) Put(controls[i], r with { X = r.X + i * (w + Gap), Width = w });
        }
        void Column(LayoutRect r, Control[] controls)
        {
            double h = (r.Height - Gap * (controls.Length - 1)) / controls.Length;
            for (int i = 0; i < controls.Length; i++) Put(controls[i], r with { Y = r.Y + i * (h + Gap), Height = h });
        }
    }

    public void Sync(bool all)
    {
        var device = _session.Device;
        Led.Show(device is null ? null : _session.Devices.Picture(device, Math.Clamp(_session.Focus.Page, 0, device.Pages.Count - 1)),
            ArrangementView.TrackBrush(_session.ColourIndex).Color);
        _trio.Sync();
        _loop.Light = _transport.Looping;
        _metronome.Light = _transport.Clicking;
        if (!all) return;
        FocusSteppers.ShowTrack(_track, _session);
        FocusSteppers.ShowDevice(_device, _session);
        _pages.Sync();
    }
}
