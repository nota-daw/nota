// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The small dot a control wears when its parameter has automation (specs/138, #253): filled when
// the lane plays, hollow and grey when a hand move has taken the lane over until re-enabled.
// Set on bound controls by AutomationMarkers; drawn by the shared controls in their top-right
// corner, so a device card or mixer strip needs no code of its own.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Nota.Engine;

namespace Nota.App;

public enum AutomationState { None, Automated, Overridden }

public static class AutomationMarker
{
    public static readonly AttachedProperty<AutomationState> StateProperty =
        AvaloniaProperty.RegisterAttached<Control, AutomationState>(nameof(AutomationState), typeof(AutomationMarker));

    static AutomationMarker() => StateProperty.Changed.AddClassHandler<Control>((c, _) => c.InvalidateVisual());

    public static AutomationState GetState(Control c) => c.GetValue(StateProperty);
    public static void SetState(Control c, AutomationState v) => c.SetValue(StateProperty, v);

    /// <summary>The master lane a control drives when it has no MIDI Learn binding to say so (the
    /// transport's BPM, specs/146). It gets the marker and the automation menu all the same.</summary>
    public static readonly AttachedProperty<AutomationTarget?> MasterTargetProperty =
        AvaloniaProperty.RegisterAttached<Control, AutomationTarget?>("MasterTarget", typeof(AutomationMarker));

    public static AutomationTarget? GetMasterTarget(Control c) => c.GetValue(MasterTargetProperty);
    public static void SetMasterTarget(Control c, AutomationTarget v)
    {
        c.SetValue(MasterTargetProperty, v);
        AutomationMarkers.Register(c);
    }

    /// <summary>The send a control drives (specs/166): sends are not MIDI-learnable, so no binding
    /// says it.</summary>
    public static readonly AttachedProperty<SendTarget?> SendTargetProperty =
        AvaloniaProperty.RegisterAttached<Control, SendTarget?>("SendTarget", typeof(AutomationMarker));

    public static SendTarget? GetSendTarget(Control c) => c.GetValue(SendTargetProperty);
    public static void SetSendTarget(Control c, SendTarget v)
    {
        c.SetValue(SendTargetProperty, v);
        AutomationMarkers.Register(c);
    }

    private const double R = 2.5;

    /// <summary>Draw the marker of <paramref name="c"/>'s state in its top-right corner.</summary>
    public static void Draw(DrawingContext ctx, Control c)
    {
        var state = GetState(c);
        if (state == AutomationState.None || c.Bounds.Width < 4 * R) return;
        var centre = new Point(c.Bounds.Width - R - 0.5, R + 0.5);
        if (state == AutomationState.Automated)
            ctx.DrawEllipse(NotaPalette.AccentBright, null, centre, R, R);
        else
            ctx.DrawEllipse(null, new Pen(NotaPalette.TextMuted, 1.2), centre, R - 0.6, R - 0.6);
    }
}
