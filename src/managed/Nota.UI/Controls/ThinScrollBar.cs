// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The arrangement's horizontal scrollbar: a 5px pill on a bare track, no arrows. It
// keeps the ScrollBar members the arrangement drives (Maximum / ViewportSize / Value and
// a Scroll event raised for user moves only), so the timeline treats it as a drop-in.
// Drag the pill to scroll; press the track elsewhere to centre the pill there and keep
// dragging. Colour is the only state: Border Strong at rest, Ink 5 under the pointer or
// while dragging.

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Media;

namespace Nota.UI;

/// <summary>A thin horizontal scroll bar without arrows.</summary>
public sealed class ThinScrollBar : Control
{
    private static readonly IBrush ThumbRest = NotaPalette.BorderStrong;
    private static readonly IBrush ThumbHot = NotaPalette.TextTertiary;

    private const double PadX = 4;       // inset of the track from both ends
    private const double ThumbH = 5;
    private const double MinThumbW = 24;

    private bool _hot, _dragging;
    private double _grabDx;              // pointer offset inside the pill at press

    /// <summary>Raised when the user moves the pill (not for programmatic Value changes).</summary>
    public event EventHandler? Scroll;

    /// <summary>The user pressed the bar.</summary>
    public event EventHandler? ChangeStarted;

    /// <summary>The user let the bar go.</summary>
    public event EventHandler? ChangeCompleted;

    /// <summary>The largest <see cref="Value"/>: the content's length less the part in view.</summary>
    public static readonly StyledProperty<double> MaximumProperty =
        AvaloniaProperty.Register<ThinScrollBar, double>(nameof(Maximum), coerce: (_, v) => Math.Max(0, v));

    /// <summary>The length of the part in view.</summary>
    public static readonly StyledProperty<double> ViewportSizeProperty =
        AvaloniaProperty.Register<ThinScrollBar, double>(nameof(ViewportSize), coerce: (_, v) => Math.Max(0, v));

    /// <summary>Where the part in view starts, from 0 to <see cref="Maximum"/>.</summary>
    public static readonly StyledProperty<double> ValueProperty =
        AvaloniaProperty.Register<ThinScrollBar, double>(nameof(Value), defaultBindingMode: BindingMode.TwoWay,
            coerce: (o, v) => Math.Clamp(v, 0, o.GetValue(MaximumProperty)));

    static ThinScrollBar() => AffectsRender<ThinScrollBar>(MaximumProperty, ViewportSizeProperty, ValueProperty);

    /// <summary>The largest <see cref="Value"/>: the content's length less the part in view.</summary>
    public double Maximum { get => GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }

    /// <summary>The length of the part in view.</summary>
    public double ViewportSize { get => GetValue(ViewportSizeProperty); set => SetValue(ViewportSizeProperty, value); }

    /// <summary>Where the part in view starts, from 0 to <see cref="Maximum"/>.</summary>
    public double Value { get => GetValue(ValueProperty); set => SetValue(ValueProperty, value); }

    /// <inheritdoc/>
    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        // A shorter content moves the value for good: it does not come back when the content grows.
        if (change.Property == MaximumProperty) SetCurrentValue(ValueProperty, Math.Clamp(Value, 0, Maximum));
    }

    /// <summary>A bar with nothing to scroll.</summary>
    public ThinScrollBar()
    {
        Height = 12;
        ClipToBounds = true;
    }

    private (double x, double w) Thumb()
    {
        double track = Math.Max(0, Bounds.Width - 2 * PadX);
        double total = Maximum + ViewportSize;
        double w = total > 0 ? track * ViewportSize / total : track;
        w = Math.Clamp(w, Math.Min(MinThumbW, track), track);
        double x = PadX + (Maximum > 0 ? (track - w) * Value / Maximum : 0);
        return (x, w);
    }

    private void MoveTo(double thumbX)
    {
        double track = Math.Max(0, Bounds.Width - 2 * PadX);
        var (_, w) = Thumb();
        double room = track - w;
        double v = room > 0 ? (thumbX - PadX) / room * Maximum : 0;
        v = Math.Clamp(v, 0, Maximum);
        if (Math.Abs(v - Value) < 1e-9) return;
        SetCurrentValue(ValueProperty, v);
        Scroll?.Invoke(this, EventArgs.Empty);
    }

    /// <inheritdoc/>
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || Maximum <= 0) return;
        ChangeStarted?.Invoke(this, EventArgs.Empty);
        double px = e.GetPosition(this).X;
        var (x, w) = Thumb();
        if (px < x || px > x + w)
        {
            // Off the pill: jump so the pill centres on the press, then drag from its middle.
            MoveTo(px - w / 2);
            (x, w) = Thumb();
        }
        _grabDx = px - x;
        _dragging = true;
        e.Pointer.Capture(this);
        e.PreventGestureRecognition();
        e.Handled = true;
        InvalidateVisual();
    }

    /// <inheritdoc/>
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        double px = e.GetPosition(this).X;
        if (_dragging) { MoveTo(px - _grabDx); return; }
        var (x, w) = Thumb();
        bool hot = px >= x && px <= x + w;
        if (hot != _hot) { _hot = hot; InvalidateVisual(); }
    }

    /// <inheritdoc/>
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        if (!_dragging) return;
        EndDrag();
        e.Pointer.Capture(null);
    }

    private void EndDrag()
    {
        _dragging = false;
        InvalidateVisual();
        ChangeCompleted?.Invoke(this, EventArgs.Empty);
    }

    /// <inheritdoc/>
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        // Capture taken away mid-drag (the window deactivates): end the drag and drop the accent.
        if (_dragging) EndDrag();
        base.OnPointerCaptureLost(e);
    }

    /// <inheritdoc/>
    protected override void OnPointerExited(PointerEventArgs e)
    {
        if (_hot) { _hot = false; InvalidateVisual(); }
    }

    /// <inheritdoc/>
    public override void Render(DrawingContext ctx)
    {
        ctx.FillRectangle(Brushes.Transparent, new Rect(Bounds.Size));   // the whole track takes presses
        if (Bounds.Width <= 2 * PadX) return;
        var (x, w) = Thumb();
        double y = Math.Round((Bounds.Height - ThumbH) / 2);
        ctx.DrawRectangle(_hot || _dragging ? ThumbHot : ThumbRest, null,
            new RoundedRect(new Rect(x, y, w, ThumbH), ThumbH / 2));
    }
}
