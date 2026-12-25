// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace Nota.App;

/// <summary>A panel's top edge that sizes that panel alone, where a GridSplitter would trade its
/// height with the panel above.</summary>
/// <param name="edge">The strip to grab.</param>
/// <param name="within">What the pointer is measured in; it does not move with the panel.</param>
/// <param name="height">The panel's height now.</param>
/// <param name="resize">Takes the new height, and whether the drag has ended.</param>
/// <param name="reset">A double-click.</param>
internal sealed class PanelEdge
{
    private double _startY, _startHeight, _height;

    public PanelEdge(Border edge, Visual within, Func<double> height, Action<double, bool> resize, Action reset)
    {
        edge.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(edge).Properties.IsLeftButtonPressed) return;
            e.Handled = true;
            if (e.ClickCount == 2) { reset(); return; }
            (_startY, _startHeight) = (e.GetPosition(within).Y, _height = height());
            e.Pointer.Capture(edge);
        };
        edge.PointerMoved += (_, e) =>
        {
            if (ReferenceEquals(e.Pointer.Captured, edge)) resize(_height = _startHeight + _startY - e.GetPosition(within).Y, false);
        };
        edge.PointerReleased += (_, e) =>
        {
            if (!ReferenceEquals(e.Pointer.Captured, edge)) return;
            e.Pointer.Capture(null);
            e.Handled = true;
            if (_height != _startHeight) resize(height(), true);
        };
    }
}
