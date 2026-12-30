// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace Nota.App;

/// <summary>Whether a Return in the panel's window is the auto-repeat of one that is still down: a key held on
/// one confirmation, or on the message that led to it, must not allow the next.</summary>
internal sealed class HeldReturn
{
    private bool _down;
    private Window? _window;

    public bool Repeats { get; private set; }

    public HeldReturn(Control panel)
    {
        panel.AttachedToVisualTree += (_, _) => Watch(TopLevel.GetTopLevel(panel) as Window);
        panel.DetachedFromVisualTree += (_, _) => Watch(null);
    }

    // The window, not the panel: a card that goes takes the focus with it for a moment.
    private void Watch(Window? window)
    {
        if (_window is { } old)
        {
            old.RemoveHandler(InputElement.KeyDownEvent, Down);
            old.RemoveHandler(InputElement.KeyUpEvent, Up);
            old.Deactivated -= Left;
        }
        _down = false;
        if ((_window = window) is null) return;
        window!.AddHandler(InputElement.KeyDownEvent, Down, RoutingStrategies.Tunnel, handledEventsToo: true);
        window.AddHandler(InputElement.KeyUpEvent, Up, RoutingStrategies.Tunnel, handledEventsToo: true);
        window.Deactivated += Left;   // the release goes to the other window
    }

    private void Down(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) (Repeats, _down) = (_down, true);
    }

    private void Up(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) _down = false;
    }

    private void Left(object? sender, EventArgs e) => _down = false;
}
