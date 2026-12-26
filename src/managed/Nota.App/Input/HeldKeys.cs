// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;

namespace Nota.App.Input;

/// <summary>The computer keys that are down in the windows the main window takes keys from. A press
/// counts once however often it repeats. A window that loses the keyboard may never see a key come up,
/// so what the keys hold ends there and then.</summary>
/// <param name="letGo">Ends what is being held. The keys themselves may still be down.</param>
internal sealed class HeldKeys(Action letGo)
{
    private readonly HashSet<Key> _down = [];
    private readonly List<Window> _windows = [];

    /// <summary>False when the key is already down: this is its auto-repeat.</summary>
    public bool Press(Key key) => _down.Add(key);

    public void Release(Key key) => _down.Remove(key);

    /// <summary>Watch a window that sends its keys here, until it closes.</summary>
    public void Follow(Window window)
    {
        _windows.Add(window);
        window.Deactivated += (_, _) => Leave();
        window.Closed += (_, _) =>
        {
            _windows.Remove(window);
            if (!_windows.Any(w => w.IsActive)) Leave();   // a window in the background may close by itself
        };
    }

    private void Leave()
    {
        letGo();
        // Going to another of these windows, a key that is still down repeats there and must not count
        // as a new press. The next window is active only after this one has left.
        Dispatcher.UIThread.Post(() => { if (!_windows.Any(w => w.IsActive)) _down.Clear(); });
    }
}
