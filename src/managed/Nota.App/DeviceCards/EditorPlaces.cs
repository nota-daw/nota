// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// Parts shared by the places a device's editor can be besides its card: the panel above the chain
// (XL, ARA2) and its own window.

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using static Nota.App.DeviceCardKit;

namespace Nota.App;

internal static class EditorPlaces
{
    /// <summary>Cancel (Esc) in the panel closes it; a text box that takes the key keeps it.</summary>
    public static void CloseOnCancel(Control panel, Action close) => panel.KeyDown += (_, e) =>
    {
        if (e.Handled || !Nota.App.Input.Keys.Is(e, "edit.cancel")) return;
        e.Handled = true;
        close();
    };

    /// <summary>What a card shows while the device's editor is somewhere else.</summary>
    public static Border ElsewhereBody(string text, string? tip, Action<PointerPressedEventArgs> pressed)
    {
        var caption = new TextBlock
        {
            Text = text, FontSize = NotaType.Caption, Foreground = TextSecondary,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Center,
        };
        var body = new Border { Background = Brushes.Transparent, Child = Section(caption), Cursor = new Cursor(StandardCursorType.Hand) };
        if (tip is not null) ToolTip.SetTip(body, tip);
        body.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(body).Properties.IsLeftButtonPressed) return;
            e.Handled = true;
            pressed(e);
        };
        return body;
    }
}
