// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.Presentation.Shell;

/// <summary>UI-thread ownership of offline rendering. The clock must keep running
/// while hosted plug-ins settle, but another render cannot enter during that wait.</summary>
public sealed class RenderGate
{
    private TaskCompletionSource? _active;
    private bool _closing;
    public bool Suspended { get; private set; }

    public async Task<IDisposable?> TryAcquireAsync(Func<Task> settle)
    {
        if (_closing || _active is not null) return null;
        _active = new(TaskCreationOptions.RunContinuationsAsynchronously);
        var lease = new Lease(this, _active);
        try
        {
            await settle();
            Suspended = true;
            return lease;
        }
        catch
        {
            lease.Dispose();
            throw;
        }
    }

    /// <summary>Reserves the engine once nothing is <paramref name="unfinished"/>: work a render would not hear,
    /// some of which only starts when what <paramref name="settle"/> waits for is there. <paramref name="finish"/>
    /// waits for it with the engine free, and returns false to give up.</summary>
    public async Task<IDisposable?> TryAcquireAsync(Func<Task> settle, Func<bool> unfinished, Func<Task<bool>> finish)
    {
        while (!unfinished() || await finish())
        {
            var lease = await TryAcquireAsync(settle);
            if (lease is null || !unfinished()) return lease;
            lease.Dispose();
        }
        return null;
    }

    public Task Stop()
    {
        _closing = true;
        return _active?.Task ?? Task.CompletedTask;
    }

    private sealed class Lease(RenderGate gate, TaskCompletionSource active) : IDisposable
    {
        public void Dispose()
        {
            if (gate._active != active) return;
            gate.Suspended = false;
            gate._active = null;
            active.SetResult();
        }
    }
}
