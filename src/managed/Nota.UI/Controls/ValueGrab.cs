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

namespace Nota.UI;

internal sealed class ValueGrab
{
    private static ValueGrab? _current;   // one pointer, so one hold at a time
    private static Key? _cancelKey;       // still down after a cancel: its repeats mean nothing more
    private static bool _pointing;        // a press or a move is being handled

    private readonly Control _owner;
    private readonly Action _ended;
    private IPointer? _pointer;
    private Action? _restore;

    /// <summary>Whether a key puts the held value back: Esc, unless the app lets its user choose.</summary>
    public static Func<KeyEventArgs, bool> IsCancel { get; set; } = e => e.Key == Key.Escape;

    static ValueGrab()
    {
        // Wherever the keyboard is, in any window, and before any control or window takes the key.
        InputElement.KeyDownEvent.AddClassHandler<TopLevel>(OnKeyDown, RoutingStrategies.Tunnel);
        InputElement.KeyUpEvent.AddClassHandler<TopLevel>((_, e) => { if (e.Key == _cancelKey) _cancelKey = null; },
            RoutingStrategies.Tunnel, handledEventsToo: true);
        // The window hears a press or a move first and last.
        InputElement.PointerPressedEvent.AddClassHandler<TopLevel>((_, _) => _pointing = true, RoutingStrategies.Tunnel, handledEventsToo: true);
        InputElement.PointerPressedEvent.AddClassHandler<TopLevel>((_, _) => Pointed(), RoutingStrategies.Bubble, handledEventsToo: true);
        InputElement.PointerMovedEvent.AddClassHandler<TopLevel>((_, _) => { _pointing = true; if (_current is not null) Moving?.Invoke(); }, RoutingStrategies.Tunnel, handledEventsToo: true);
        InputElement.PointerMovedEvent.AddClassHandler<TopLevel>((_, _) => Pointed(), RoutingStrategies.Bubble, handledEventsToo: true);
    }

    private static void Pointed()
    {
        _pointing = false;
        if (_current is not null) Moved?.Invoke();
    }

    /// <summary><paramref name="ended"/> runs once when a hold ends, however it ends. The owner calls <see cref="LetGo"/>
    /// from its own release handler, which keeps the right-click menu to ValueEntry.</summary>
    public ValueGrab(Control owner, Action ended)
    {
        (_owner, _ended) = (owner, ended);
        owner.PointerCaptureLost += (_, _) => LetGo();
        owner.DetachedFromVisualTree += (_, _) => LetGo();
    }

    /// <summary>A hold began, before its owner tells anyone; its pointer moved, before its owner hears of it;
    /// its owner did what a press or a move asks; one is about to be cancelled, its value still where the drag left it; one ended, after its owner did, by
    /// a cancel or not.</summary>
    public static event Action? Taken, Moving, Moved, Cancelling;
    public static event Action<bool>? Ended;

    public bool Held => _pointer is not null;

    /// <summary>Whether any control is held. Replacing a held control ends its drag.</summary>
    public static bool AnyHeld => _current is not null;

    /// <summary>A hold is being cancelled: the values it puts back and its end are heard meanwhile.</summary>
    public static bool TakingBack { get; private set; }

    /// <summary>Whether what happens now comes from the hand on the held control, not from a controller, a key
    /// or a tool.</summary>
    public static bool ByHand => _pointing && _current is not null;

    /// <summary>While an owner is told that its hold ended: whether by a cancel, so there is nothing to write.</summary>
    public static bool Cancelled { get; private set; }

    /// <summary>What an owner that writes on release does when a drag ends: <paramref name="write"/>, but not after a
    /// cancel. Then <paramref name="takenBack"/> drops what it showed meanwhile.</summary>
    public static Action Kept(Action write, Action? takenBack = null) => () => (Cancelled ? takenBack : write)?.Invoke();

    /// <summary>Take hold for a left press. <paramref name="restore"/> puts the value back as this press
    /// found it. False when there is nothing to start: another button, or already held.</summary>
    public bool Take(PointerPressedEventArgs e, Action restore)
    {
        if (Held) { e.Handled = true; return false; }
        if (!e.GetCurrentPoint(_owner).Properties.IsLeftButtonPressed) return false;
        _current?.LetGo();
        e.Pointer.Capture(_owner);
        e.PreventGestureRecognition();   // or a finger's drag would scroll the page around the control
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
        Cancelled = cancelled;
        try { _ended(); }
        finally { Cancelled = false; Ended?.Invoke(cancelled); }
    }

    /// <summary>End the hold with the value it started from. False when nothing was held.</summary>
    public bool Cancel()
    {
        if (!Held) return false;
        Cancelling?.Invoke();
        TakingBack = true;
        try
        {
            _restore!();
            End(cancelled: true);
        }
        finally { TakingBack = false; }
        return true;
    }

    private static void OnKeyDown(TopLevel top, KeyEventArgs e)
    {
        if (e.Key == _cancelKey) { e.Handled = true; return; }
        _cancelKey = null;
        if (_current is null || !IsCancel(e) || !_current.Cancel()) return;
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
