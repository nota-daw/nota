// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Nota.Application.Localization;
using Nota.Presentation.OnScreenController;

namespace Nota.App.OnScreenController;

/// <summary>The steppers of the shown track and device, and the device's pages (specs/151, FR-017).
/// The header, the display and the knobs each show the ones they have room for.</summary>
internal static class FocusSteppers
{
    public static Stepper Track(ControllerSession session, bool groove) =>
        new(Loc.T("controller.track"), Loc.T("controller.previous_track"), Loc.T("controller.next_track"), session.Focus.StepTrack, groove);

    public static Stepper Device(ControllerSession session) =>
        new(Loc.T("controller.device"), Loc.T("controller.previous_device"), Loc.T("controller.next_device"), session.Focus.StepDevice, groove: true);

    public static void ShowTrack(Stepper stepper, ControllerSession session)
    {
        var focus = session.Focus;
        bool none = session.Track is null;
        stepper.Show(none ? Loc.T("controller.no_track") : session.TrackName,
            none ? null : ArrangementView.TrackBrush(session.ColourIndex), focus.CanStepTrack(-1), focus.CanStepTrack(+1));
    }

    public static void ShowDevice(Stepper stepper, ControllerSession session)
    {
        var focus = session.Focus;
        stepper.Show(session.Device?.Name.Replace("Nota ", "", StringComparison.Ordinal) ?? Loc.T("controller.no_devices"), null,
            focus.CanStepDevice(-1), focus.CanStepDevice(+1), focus.DeviceCount > 1 ? $"{focus.DeviceIndex + 1}/{focus.DeviceCount}" : "");
    }
}

/// <summary>The device's pages: a button each while there are few and they fit, else a stepper.</summary>
internal sealed class PageBar : Panel
{
    private const int MostButtons = 5;
    private const double ButtonWidth = 48;

    private readonly ControllerSession _session;
    private readonly Stepper _stepper;
    private IReadOnlyList<string> _names = [];
    private Control? _buttons;
    private Action? _paint;

    public PageBar(ControllerSession session)
    {
        _session = session;
        _stepper = new(Loc.T("controller.page"), Loc.T("controller.previous_page"), Loc.T("controller.next_page"), session.Focus.StepPage, groove: true);
        AutomationProperties.SetName(this, Loc.T("controller.pages"));
        Children.Add(_stepper);
    }

    public void Sync()
    {
        IReadOnlyList<string> names = _session.Device?.Pages.Select(p => p.Name).ToArray() ?? [];
        if (!names.SequenceEqual(_names))
        {
            _names = names;
            if (_buttons is not null) Children.Remove(_buttons);
            (_buttons, _paint) = (null, null);
            if (names.Count is > 0 and <= MostButtons)
            {
                var segments = DeviceCardKit.Segments([.. names], () => _session.Focus.Page, _session.Focus.SetPage, out _paint, fill: true, padX: 4, fontSize: NotaType.Caption);
                segments.VerticalAlignment = VerticalAlignment.Stretch;
                segments.CornerRadius = NotaRadius.Group;
                for (int i = 0; i < names.Count; i++) ToolTip.SetTip(((Panel)segments.Child!).Children[i], names[i]);
                Children.Add(_buttons = segments);
            }
        }
        var focus = _session.Focus;
        bool buttons = _buttons is not null && names.Count * ButtonWidth <= Bounds.Width;
        if (_buttons is not null) _buttons.IsVisible = buttons;
        _stepper.IsVisible = !buttons && names.Count > 0;
        _paint?.Invoke();
        if (_stepper.IsVisible)
            _stepper.Show(names[Math.Clamp(focus.Page, 0, names.Count - 1)], null, focus.CanStepPage(-1), focus.CanStepPage(+1), $"{focus.Page + 1}/{names.Count}");
    }

    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        if (e.WidthChanged) Sync();
    }
}
