// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Engine.Interop;

namespace Nota.Engine;

public sealed partial class TrackCollection
{
    /// <summary>Control-thread publication counter for detecting intervening graph edits.</summary>
    public ulong GraphRevision => NativeMethods.GraphRevision(_engine.Handle);

    /// <summary>Only add and configure new tracks. Do not yield control until disposed.</summary>
    public TrackInsertion BeginInsertion() => new(_engine.Handle);
}

/// <summary>Publishes new tracks together or discards the pending graph on disposal.</summary>
public sealed class TrackInsertion : IDisposable
{
    private EngineHandle? _handle;

    internal TrackInsertion(EngineHandle handle)
    {
        EngineException.Check(NativeMethods.BeginInsertion(handle), nameof(TrackCollection.BeginInsertion));
        _handle = handle;
    }

    public void Commit()
    {
        ObjectDisposedException.ThrowIf(_handle is null, this);
        EngineException.Check(NativeMethods.CommitInsertion(_handle), nameof(Commit));
        _handle = null;
    }

    public void Dispose()
    {
        if (_handle is not { } handle) return;
        _handle = null;
        NativeMethods.AbortInsertion(handle);
    }
}
