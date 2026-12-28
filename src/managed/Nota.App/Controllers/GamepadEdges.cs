// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using System;
using Nota.Engine;

namespace Nota.App;

/// <summary>The gamepads' queued button presses and releases, read to the last one.</summary>
/// <param name="read">Fills the batch and says how many came.</param>
/// <param name="enabled">Whether they may do anything. The driver queues them either way.</param>
/// <param name="letGo">Releases every button that is still held.</param>
internal sealed class GamepadEdges(Func<GamepadButtonEdge[], int> read, Func<bool> enabled, Action<GamepadButtonEdge> handle, Action letGo)
{
    private readonly GamepadButtonEdge[] _batch = new GamepadButtonEdge[32];

    /// <summary>Handle what came since. Switched off, it is dropped, and what was held is let go.</summary>
    public void Read()
    {
        bool on = enabled();
        int n;
        do
        {
            n = read(_batch);
            for (int i = 0; on && i < n; i++) handle(_batch[i]);
        }
        while (n == _batch.Length);
        if (!on) letGo();
    }

    /// <summary>A pad left. What it had queued came before that, and nothing releases it later.</summary>
    public void PadLeft()
    {
        Read();
        letGo();
    }
}
