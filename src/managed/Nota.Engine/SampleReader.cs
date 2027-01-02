// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Nota DAW Team and contributors. See AUTHORS and LICENSES/.

using Nota.Engine.Interop;

namespace Nota.Engine;

public sealed partial class AudioIo
{
    /// <summary>Retain an immutable sample on the control thread for sequential worker reads.</summary>
    public SampleReader OpenSampleReader(long id)
    {
        if (!TryGetSampleInfo(id, out var info)) throw new InvalidOperationException("Sample unavailable.");
        var handle = NativeMethods.OpenSampleReader(_engine.Handle, id);
        if (!handle.IsInvalid) return new SampleReader(handle, info);
        handle.Dispose();
        throw new InvalidOperationException("Sample unavailable.");
    }
}

public sealed class SampleReader : IDisposable
{
    private readonly SampleReaderHandle _handle;
    public SampleInfo Info { get; }

    internal SampleReader(SampleReaderHandle handle, SampleInfo info) => (_handle, Info) = (handle, info);

    /// <summary>Returns complete interleaved frames, or zero at the end of the sample.</summary>
    public int ReadFrames(float[] buffer)
    {
        long frames = NativeMethods.ReadSampleBlock(_handle, buffer, buffer.LongLength);
        return frames < 0 ? throw new IOException("Could not read the sample.") : checked((int)frames);
    }

    public void Dispose() => _handle.Dispose();
}
