// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Application;

namespace Nota.Presentation.Shell;

/// <summary>Service and recovery clocks share the render/device guard. Display
/// frames are requested by the visible window and never poll engine services.</summary>
public sealed class TransportClocks : IDisposable
{
    private readonly IPeriodicTimer _service;
    private readonly IPeriodicTimer _autosave;
    private bool _stopped;

    public TransportClocks(IPeriodicTimerFactory timers, Func<bool> suspended, Action poll, Action autosave)
    {
        _service = timers.Create(TimeSpan.FromMilliseconds(33), () =>
        {
            if (!_stopped && !suspended()) poll();
        });
        _autosave = timers.Create(TimeSpan.FromSeconds(30), () =>
        {
            if (!_stopped && !suspended()) autosave();
        });
        _service.Start();
        _autosave.Start();
    }

    public void Dispose()
    {
        if (_stopped) return;
        _stopped = true;
        _service.Stop();
        _autosave.Stop();
    }
}
