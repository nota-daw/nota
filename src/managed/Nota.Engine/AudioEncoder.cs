// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) 2026 Egor Khindikaynen (Nota). See LICENSES/ for license terms.

using System.Runtime.InteropServices;
using Nota.Engine.Interop;

namespace Nota.Engine;

/// <summary>Streaming stereo FLAC or MP3 encoding on an export worker.</summary>
public sealed class AudioEncoder : IDisposable
{
    private readonly EncoderHandle _handle;
    private readonly object _gate = new();

    private AudioEncoder(IntPtr address) => _handle = new EncoderHandle(address);

    public static AudioEncoder OpenFlac(string path, int sampleRate, int bitsPerSample, bool dither = false)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        if (bitsPerSample is not (16 or 24))
            throw new ArgumentOutOfRangeException(nameof(bitsPerSample), "FLAC supports 16-bit or 24-bit PCM output.");
        var address = NativeMethods.EncoderOpenFlac(path, sampleRate, bitsPerSample, dither ? 1 : 0);
        return Opened(address, path, "FLAC");
    }

    public static AudioEncoder OpenMp3(string path, int sampleRate, int bitrateKbps)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        var address = NativeMethods.EncoderOpenMp3(path, sampleRate, bitrateKbps);
        return Opened(address, path, "MP3");
    }

    /// <summary>Append a block of complete interleaved stereo frames.</summary>
    public void Write(ReadOnlySpan<float> stereo)
    {
        if (stereo.Length % 2 != 0)
            throw new ArgumentException("An interleaved stereo buffer must contain complete frames.", nameof(stereo));
        Write(stereo, stereo.Length / 2);
    }

    /// <summary>Append a prefix of the interleaved stereo buffer.</summary>
    public unsafe void Write(ReadOnlySpan<float> stereo, int frames)
    {
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_handle.IsClosed, this);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(frames, stereo.Length / 2);
            fixed (float* samples = stereo)
                Check(NativeMethods.EncoderWrite(_handle, samples, frames), "write");
        }
    }

    /// <summary>Flush and close the output. The native encoder is consumed even if flushing fails.</summary>
    public void Close()
    {
        lock (_gate)
        {
            if (_handle.IsClosed) return;
            IntPtr address = _handle.DangerousGetHandle();
            _handle.SetHandleAsInvalid();
            Check(NativeMethods.EncoderClose(address), "close");
        }
    }

    /// <summary>Release the encoder without finishing the output file.</summary>
    public void Discard()
    {
        lock (_gate) _handle.Dispose();
    }

    public void Dispose() => Close();

    private static AudioEncoder Opened(IntPtr address, string path, string format) => address == IntPtr.Zero
        ? throw new IOException($"{format} encoder failed to open '{path}'.") : new AudioEncoder(address);

    private static void Check(EngineResult result, string operation)
    {
        if (result != EngineResult.Ok)
            throw new IOException($"encoder {operation} failed ({result}).");
    }
}

internal sealed class EncoderHandle : SafeHandle
{
    internal EncoderHandle(IntPtr value) : base(IntPtr.Zero, ownsHandle: true) => SetHandle(value);
    public override bool IsInvalid => handle == IntPtr.Zero;

    protected override bool ReleaseHandle()
    {
        NativeMethods.EncoderDiscard(handle);
        return true;
    }
}
