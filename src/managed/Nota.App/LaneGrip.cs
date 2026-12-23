// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Nota.Application.Localization;

namespace Nota.App;

// The 6 px grip above a lane row: drag it to resize; the lane area's own grip folds the lanes
// when pulled well past their floor, and its folded handle opens them by a click or a lift
// (#1231 4). It captures its own pointer, so no note or controller gesture starts, and the
// owner saves once at release, never on every frame of a resize.
internal sealed class LaneGrip : Border
{
    internal const double GripHeight = 6, FoldedHeight = 12;
    // How far a pull past the smallest usable height closes the lanes, and how far the handle
    // lifts before it opens them again.
    internal const double CollapsePull = 24, ReopenPull = 6;

    private readonly PianoRollView _view;
    private readonly Grid _row;
    private readonly Func<string> _key;
    private readonly bool _foldable;
    private double _startY, _startHeight;
    private string? _dragging;
    private bool _startedFolded;
    private ulong _gesture;

    internal LaneGrip(PianoRollView view, Grid row, Func<string> key, bool foldable)
    {
        _view = view; _row = row; _key = key; _foldable = foldable;
        Height = GripHeight;
        Background = Brushes.Transparent;
        BorderBrush = NotaPalette.BorderDefault;
        BorderThickness = new Thickness(0, 1, 0, 0);
        Cursor = new Cursor(StandardCursorType.SizeNorthSouth);
        ToolTip.SetTip(this, Loc.T("piano_roll.lanes.drag_to_resize"));
        PointerPressed += Press;
        PointerMoved += Drag;
        PointerReleased += Release;
        PointerCaptureLost += (_, _) => CaptureLost();
    }

    // Folded, the grip becomes a slim handle: a chevron and the tooltip to open the lanes again.
    internal void ShowFolded(bool folded)
    {
        Height = folded ? FoldedHeight : GripHeight;
        Child = folded
            ? new Glyph(GlyphKind.ChevronUp, 9)
            {
                Foreground = NotaPalette.TextTertiary, IsHitTestVisible = false,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            }
            : null;
        if (folded) ToolTip.SetTip(this, Loc.T("piano_roll.lanes.show"));
        else ToolTip.SetTip(this, Loc.T("piano_roll.lanes.drag_to_resize"));
    }

    private void Press(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        _dragging = _key(); _startY = e.GetPosition(_view).Y;
        _startedFolded = _foldable && _view.LanesCollapsed;
        _startHeight = _startedFolded ? 0 : _row.Height;
        _gesture++;
        e.Pointer.Capture(this); e.Handled = true;
    }

    private void Drag(object? sender, PointerEventArgs e)
    {
        if (_dragging is null) return;
        double y = e.GetPosition(_view).Y;
        double wanted = _startHeight + _startY - y;
        if (!_foldable) { _view.ResizeLane(_dragging, wanted); e.Handled = true; return; }
        if (_view.LanesCollapsed)
        {
            // Lifting the handle opens the lanes at their floor and hands the drag back to the resize.
            if (wanted > ReopenPull)
            {
                _view.SetLanesCollapsed(false, persist: false);
                _startedFolded = false;
                _startHeight = _row.Height; _startY = y;
                _view.ResizeLane(_dragging, Math.Max(wanted, _startHeight));
            }
        }
        else if (wanted < PianoRollView.PrimaryLaneMinimum - CollapsePull)
        {
            // Pulled well past the smallest usable height: the lanes fold into the handle, and
            // keep the height they had before the drag rather than the floor the drag passed.
            _view.SetLanesCollapsed(true, persist: false);
            _view.ResizeLane(_dragging, _startHeight);
            _startHeight = 0; _startY = y;
        }
        else _view.ResizeLane(_dragging, wanted);
        e.Handled = true;
    }

    private void Release(object? sender, PointerReleasedEventArgs e)
    {
        if (_dragging is null) return;
        // A click on the collapsed handle — even with a pixel or two of hand shake — opens the
        // lanes; Finish saves the change.
        if (_startedFolded && _view.LanesCollapsed) _view.SetLanesCollapsed(false, persist: false);
        Finish(); e.Pointer.Capture(null); e.Handled = true;
    }

    // macOS raises PointerCaptureLost before PointerReleased on a normal button-up: keep the
    // pending press so a release in the same input turn still turns a click on the folded
    // handle into a reopen. A loss that outlives the turn (alt-tab, another control taking
    // the pointer) finishes the gesture on the next dispatcher pass.
    private void CaptureLost()
    {
        if (_dragging is null) return;
        ulong gesture = _gesture;
        Dispatcher.UIThread.Post(() =>
        {
            if (_gesture == gesture) Finish();
        });
    }

    private void Finish()
    {
        if (_dragging is null) return;
        _dragging = null;
        _view.SaveLaneSettings();
    }
}
