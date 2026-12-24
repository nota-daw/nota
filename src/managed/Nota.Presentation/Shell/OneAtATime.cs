// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

namespace Nota.Presentation.Shell;

/// <summary>Lets one run of an operation through at a time: a second one asked for while the
/// first is still running is turned away rather than queued (#1247, 016).</summary>
public sealed class OneAtATime
{
    private int _running;

    /// <summary>A pass that ends the run when disposed, or null while another run holds it.</summary>
    public IDisposable? TryEnter()
        => Interlocked.Exchange(ref _running, 1) == 0 ? new Pass(this) : null;

    /// <summary>True while a run holds the pass.</summary>
    public bool Running => Volatile.Read(ref _running) == 1;

    private sealed class Pass(OneAtATime owner) : IDisposable
    {
        private OneAtATime? _owner = owner;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _owner, null) is { } o) Volatile.Write(ref o._running, 0);
        }
    }
}
