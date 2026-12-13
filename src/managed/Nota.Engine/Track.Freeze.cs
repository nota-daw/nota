// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using Nota.Engine.Interop;

namespace Nota.Engine;

public sealed partial class Track
{
    public bool IsFrozen
    {
        get { EnsureAvailable(); return NativeMethods.TrackIsFrozen(_engine.Handle, Id) != 0; }
    }

    public long BeginFreeze(double lengthBeats)
    {
        EnsureAvailable();
        return NativeMethods.TrackFreezeBegin(_engine.Handle, Id, lengthBeats);
    }

    public void EndFreeze()
    {
        EnsureAvailable();
        NativeMethods.TrackFreezeEnd(_engine.Handle, Id);
    }

    public long BeginBounce(double lengthBeats)
    {
        EnsureAvailable();
        return NativeMethods.TrackBounceBegin(_engine.Handle, Id, lengthBeats);
    }

    public long BeginBounceRange(double startBeat, double endBeat)
    {
        EnsureAvailable();
        return NativeMethods.TrackBounceRangeBegin(_engine.Handle, Id, startBeat, endBeat);
    }

    public int PasteAudioFrames(float[] interleaved, long frames, double atBeat, string? name)
    {
        ArgumentNullException.ThrowIfNull(interleaved);
        if (frames * 2 > interleaved.Length)
            throw new ArgumentOutOfRangeException(nameof(frames));
        EnsureAvailable();
        return NativeMethods.TrackPasteAudioFrames(_engine.Handle, Id, interleaved, frames, atBeat, name);
    }

    public void Unfreeze()
    {
        EnsureAvailable();
        NativeMethods.TrackUnfreeze(_engine.Handle, Id);
    }

    public byte[] GetFreezeState()
    {
        EnsureAvailable();
        EngineHandle handle = _engine.Handle;
        int length = NativeMethods.TrackFreezeGetState(handle, Id, null, 0);
        if (length <= 0)
            return [];
        var buffer = new byte[length];
        NativeMethods.TrackFreezeGetState(handle, Id, buffer, length);
        return buffer;
    }

    public void SetFreezeState(byte[] data)
    {
        EnsureAvailable();
        if (data is { Length: > 0 })
            NativeMethods.TrackFreezeSetState(_engine.Handle, Id, data, data.Length);
    }
}
