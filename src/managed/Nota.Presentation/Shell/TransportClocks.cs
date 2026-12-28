// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Application;

namespace Nota.Presentation.Shell;

/// <summary>Service and recovery clocks share the render/device guard. Display
/// frames are requested by the visible window and never poll engine services. A tick that
/// throws is reported and the clock carries on: the UI timer behind it never fires again
/// once an exception leaves its handler (#1410).</summary>
public sealed class TransportClocks : IDisposable
{
    private readonly IPeriodicTimer _service;
    private readonly IPeriodicTimer _autosave;
    private bool _stopped;

    public TransportClocks(IPeriodicTimerFactory timers, Func<bool> suspended, Action poll, Action autosave,
                           Action<Exception> failed)
    {
        _service = timers.Create(TimeSpan.FromMilliseconds(33), Guarded(poll));
        _autosave = timers.Create(TimeSpan.FromSeconds(30), Guarded(autosave));
        _service.Start();
        _autosave.Start();

        Action Guarded(Action tick)
        {
            string? reported = null;   // failing the same way ~30 times a second is reported once, until a tick succeeds
            return () =>
            {
                if (_stopped || suspended()) return;
                try { tick(); reported = null; }
                catch (Exception ex)
                {
                    string failure = $"{ex.GetType()}\n{ex.StackTrace}";
                    if (failure == reported) return;
                    reported = failure;
                    failed(ex);
                }
            };
        }
    }

    public void Dispose()
    {
        if (_stopped) return;
        _stopped = true;
        _service.Stop();
        _autosave.Stop();
    }
}
