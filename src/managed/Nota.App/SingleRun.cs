// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System;
using System.Threading.Tasks;

namespace Nota.App;

/// <summary>Starts <paramref name="work"/> unless it is already running. A BPM drag asks for warped
/// clips to be re-stretched on every step (#1428): one loop follows it, since the loop always works
/// toward the tempo set last. UI thread only.</summary>
internal sealed class SingleRun(Func<Task> work)
{
    private bool _running;

    public async void Start()
    {
        if (_running) return;
        _running = true;
        try { await work(); }
        finally { _running = false; }
    }
}
