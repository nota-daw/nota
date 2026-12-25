// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The hold a value control has while it is dragged. It ends exactly once: the button goes up,
// the capture is taken away, or the control leaves the window. Cancel (Esc) puts the value back
// where the press found it and lets go. What a pointer move means stays with each control.

using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Nota.App.Input;

namespace Nota.App;

internal sealed class ValueGrab
{
    private static ValueGrab? _current;   // one pointer, so one hold at a time
    private static Key? _cancelKey;       // still down after a cancel: its repeats mean nothing more

    private readonly Control _owner;
    private readonly Action _ended;
    private IPointer? _pointer;
    private Action? _restore;

    static ValueGrab()
    {
        // Wherever the keyboard is, in any window, and before any control or window takes the key.
        InputElement.KeyDownEvent.AddClassHandler<TopLevel>(OnKeyDown, RoutingStrategies.Tunnel);
        InputElement.KeyUpEvent.AddClassHandler<TopLevel>((_, e) => { if (e.Key == _cancelKey) _cancelKey = null; },
            RoutingStrategies.Tunnel, handledEventsToo: true);
    }

    /// <param name="ended">Runs once when a hold ends, however it ends. The owner calls <see cref="LetGo"/>
    /// from its own release handler, which keeps the right-click menu to ValueEntry.</param>
    public ValueGrab(Control owner, Action ended)
    {
        (_owner, _ended) = (owner, ended);
        owner.PointerCaptureLost += (_, _) => LetGo();
        owner.DetachedFromVisualTree += (_, _) => LetGo();
    }

    /// <summary>A hold began, before its owner tells anyone; one is about to be cancelled, its value still where
    /// the drag left it; one ended, after its owner did, by a cancel or not.</summary>
    public static event Action? Taken, Cancelling;
    public static event Action<bool>? Ended;

    public bool Held => _pointer is not null;

    /// <summary>Take hold for a left press. <paramref name="restore"/> puts the value back as this press
    /// found it. False when there is nothing to start: another button, or already held.</summary>
    public bool Take(PointerPressedEventArgs e, Action restore)
    {
        if (Held) { e.Handled = true; return false; }
        if (!e.GetCurrentPoint(_owner).Properties.IsLeftButtonPressed) return false;
        _current?.LetGo();
        e.Pointer.Capture(_owner);
        (_pointer, _restore, _current) = (e.Pointer, restore, this);
        Taken?.Invoke();
        e.Handled = true;
        return true;
    }

    /// <summary>End the hold where the value is.</summary>
    public void LetGo() => End(cancelled: false);

    private void End(bool cancelled)
    {
        if (_pointer is not { } pointer) return;
        (_pointer, _restore) = (null, null);
        if (_current == this) _current = null;
        if (ReferenceEquals(pointer.Captured, _owner)) pointer.Capture(null);
        try { _ended(); }
        finally { Ended?.Invoke(cancelled); }
    }

    /// <summary>End the hold with the value it started from. False when nothing was held.</summary>
    public bool Cancel()
    {
        if (!Held) return false;
        Cancelling?.Invoke();
        _restore!();
        End(cancelled: true);
        return true;
    }

    private static void OnKeyDown(TopLevel top, KeyEventArgs e)
    {
        if (e.Key == _cancelKey) { e.Handled = true; return; }
        _cancelKey = null;
        if (_current is null || !Keys.Is(e, "edit.cancel") || !_current.Cancel()) return;
        _cancelKey = e.Key;
        e.Handled = true;
        if (top is not WindowBase window) return;
        window.Deactivated -= KeyboardGone;
        window.Deactivated += KeyboardGone;
    }

    // Its release goes to another app, so the next press is a new one.
    private static void KeyboardGone(object? sender, EventArgs e)
    {
        _cancelKey = null;
        ((WindowBase)sender!).Deactivated -= KeyboardGone;
    }
}
