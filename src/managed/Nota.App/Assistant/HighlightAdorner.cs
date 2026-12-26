// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Show me's highlight (specs/098, research R7): an accent outline around the control a step
// names — an outline only, as the adorner sits above the control and a fill would hide it —
// drawn on the control's adorner layer so it follows the control as the layout moves. It never
// takes a click: the user does the step on the control itself (US3 #5).

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;

namespace Nota.App;

internal static class HighlightAdorner
{
    private static Border? _current;
    private static Visual? _target;
    private static AdornerLayer? _layer;

    /// <summary>The control outlined now, or null (tests).</summary>
    public static Visual? Current => _target;

    /// <summary>Outline <paramref name="target"/>; the previous highlight goes.</summary>
    public static void Show(Control target)
    {
        Hide();
        if (AdornerLayer.GetAdornerLayer(target) is not { } layer) return;
        var ring = new Border
        {
            BorderBrush = NotaPalette.Accent,
            BorderThickness = new Thickness(2),
            CornerRadius = target is TemplatedControl t && t.CornerRadius != default ? Grow(t.CornerRadius) : NotaRadius.Group,
            Margin = new Thickness(-3),
            IsHitTestVisible = false,
        };
        AdornerLayer.SetAdornedElement(ring, target);
        AdornerLayer.SetIsClipEnabled(ring, false);   // the ring sits 3px outside the control
        layer.Children.Add(ring);
        _current = ring;
        _target = target;
        _layer = layer;
        layer.LayoutUpdated += FollowVisibility;
        target.DetachedFromVisualTree += OnGone;
    }

    public static void Hide()
    {
        if (_layer is not null)
        {
            _layer.LayoutUpdated -= FollowVisibility;
            _layer.Children.Remove(_current!);   // the target may have left the window already
        }
        if (_target is not null) _target.DetachedFromVisualTree -= OnGone;
        (_current, _target, _layer) = (null, null, null);
    }

    // The control's view may be switched away and come back while its step is shown.
    private static void FollowVisibility(object? sender, EventArgs e)
    {
        if (_current is not null && _target is not null) _current.IsVisible = _target.IsEffectivelyVisible;
    }

    private static void OnGone(object? sender, VisualTreeAttachmentEventArgs e) => Hide();

    private static CornerRadius Grow(CornerRadius r) => new(r.TopLeft + 3, r.TopRight + 3, r.BottomRight + 3, r.BottomLeft + 3);
}
