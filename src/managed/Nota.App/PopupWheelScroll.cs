// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.
//
// The mouse wheel does not scroll an open drop-down list. Avalonia 12 sends the wheel of a
// pop-up to the window's light-dismiss overlay instead of the list's scroller
// (AvaloniaUI/Avalonia#16646, #22744 — open since 2024), so the list could only be moved
// with its scrollbar. The events still reach the window unhandled, so we catch them there
// and scroll the open list ourselves, with the same device-normalised step the rest of the
// app uses (WheelInput): a mouse and a trackpad feel alike and can't teleport.

using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace Nota.App;

internal static class PopupWheelScroll
{
    /// <summary>Let the wheel scroll every open drop-down list in <paramref name="win"/>.
    /// Safe to call more than once; the handler simply runs a little longer.</summary>
    /// <remarks>One route only: a handler registered for both Tunnel and Bubble is invoked
    /// once per route, which would move the list twice per notch.</remarks>
    public static void Attach(Window win)
        => win.AddHandler(InputElement.PointerWheelChangedEvent, OnWheel,
            RoutingStrategies.Tunnel, handledEventsToo: true);

    private static void OnWheel(object? sender, PointerWheelEventArgs e)
    {
        if (sender is not Window win) return;
        var sv = FindOpenListScroller(win);
        if (sv is null) return;
        var off = sv.Offset;
        sv.Offset = new Vector(off.X, Math.Max(0, off.Y - WheelInput.Pixels(e.Delta.Y)));
        e.Handled = true;
    }

    // The pop-up's content lives in its own visual tree (the overlay layer's root), out of
    // reach of the window's tree — but the Popup control itself is a visual descendant of
    // its ComboBox, and the list's ScrollViewer is inside the Popup's Child.
    private static ScrollViewer? FindOpenListScroller(Window win)
    {
        foreach (var combo in win.GetVisualDescendants().OfType<ComboBox>())
        {
            if (!combo.IsDropDownOpen) continue;
            foreach (var popup in combo.GetVisualDescendants().OfType<Popup>())
            {
                if (popup.Child is null) continue;
                var sv = popup.Child.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault();
                if (sv is not null) return sv;
            }
        }
        return null;
    }
}