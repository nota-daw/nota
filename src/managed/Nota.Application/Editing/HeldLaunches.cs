// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.
//
// The Session clips a key or a pointer button holds down (#1102, #1247): a Gate or Repeat clip stops
// when that button lets go. The button owns the launch, not the cell it was pressed on, because the
// grid may be built again, folded or have its rows moved while it is down.

using System;
using System.Collections.Generic;
using System.Linq;

namespace Nota.Application.Editing;

/// <summary>Which slots each held button launched. <typeparamref name="TButton"/> is a key or a pointer.</summary>
public sealed class HeldLaunches<TButton> where TButton : notnull
{
    private readonly Dictionary<TButton, (int[] Tracks, int Scene)> _held = new();

    public IReadOnlyCollection<TButton> Buttons => _held.Keys;

    public void Press(TButton button, int[] tracks, int scene) => _held[button] = (tracks, scene);

    /// <summary>The button went up. False when it held nothing or was let go before; no tracks when
    /// it launched nothing to release or its scene was deleted.</summary>
    public bool LetGo(TButton button, out int[] tracks, out int scene)
    {
        bool held = _held.Remove(button, out var launch);
        (tracks, scene) = (launch.Tracks ?? [], launch.Scene);
        return held;
    }

    /// <summary>Scenes moved: where each one is now, −1 for a deleted one. A deleted launch stays
    /// until its button goes up, without touching the scene that took its place.</summary>
    public void RowsMoved(Func<int, int> map)
    {
        foreach (var (button, launch) in _held.ToArray())
            if (launch.Tracks.Length > 0)
                _held[button] = map(launch.Scene) is >= 0 and var scene ? (launch.Tracks, scene) : ([], -1);
    }
}
